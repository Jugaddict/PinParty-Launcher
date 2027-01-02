using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace PinParty.Match {
    public interface IGameLink : IDisposable {
        bool Alive { get; }
        void Begin(RoundAssignment round);
        void Stop();
        RoundStatus Read();
    }
    public interface IMapLayout {
        bool SingleMoonfallPack();
    }

    /// <summary>Starts and finds games. Replaced by a fake in the tests.</summary>
    public interface IGameHost {
        void Launch(string edition);
        IGameLink TryAttach(string edition);
    }

    public sealed class SteamGames : IGameHost {
        readonly string dll;
        public SteamGames(string bridgeDll) { dll = Path.GetFullPath(bridgeDll); }
        public void Launch(string edition) {
            // Steam checks ownership and starts the game exactly as its Play button does.
            Process.Start(new ProcessStartInfo("steam://rungameid/" + (edition == "nights" ? "3540" : "3480")) { UseShellExecute = true });
        }
        public IGameLink TryAttach(string edition) {
            foreach (var window in GameWindow.Find()) {
                var link = BridgeLink.Attach(dll, window, edition);
                if (link != null) return link;
            }
            return null;
        }
    }

    /// <summary>Takes one round from "everyone is ready" to a final score.</summary>
    public sealed class RoundRunner : IDisposable {
        static readonly HashSet<string> NightsOnly = new HashSet<string> { "marina", "akari" };
        static readonly HashSet<string> CustomCharacters = new HashSet<string> { "akari" };
        const int LaunchLimit = 180;

        readonly IGameHost games;
        readonly IInstallState installed;
        readonly Func<DateTime> clock;
        IGameLink link;
        string linkGame;
        DateTime since;
        bool launched, begun;
        /// <summary>Test mode also starts Steam. The desktop app leaves Steam launch to the player.</summary>
        public bool Automatic;
        public volatile bool AutoSelect;
        bool selected;
        int originalStage, originalSlot;
        public bool SelectingAutomatically => begun && Round != null ? !Round.ByHand : Automatic || AutoSelect;

        public RoundAssignment Round { get; private set; }
        public RoundStatus Status { get; private set; }
        /// <summary>Statuses the website has not acknowledged yet, oldest first.</summary>
        readonly Queue<KeyValuePair<int, RoundStatus>> unsent = new Queue<KeyValuePair<int, RoundStatus>>();
        int sequence;

        public RoundRunner(IGameHost games, IInstallState installed, Func<DateTime> clock = null) {
            this.games = games; this.installed = installed; this.clock = clock ?? (() => DateTime.UtcNow);
            Status = new RoundStatus();
        }

        /// <summary>Applies the website's current round. Null stops whatever is running.</summary>
        public void Assign(RoundAssignment next) {
            if (next?.Id == Round?.Id) return;
            if (link != null && begun) link.Stop();
            Round = next; Status = new RoundStatus(); sequence = 0; unsent.Clear();
            launched = begun = false; since = clock();
            if (next == null) return;
            originalStage = next.Stage; originalSlot = next.Slot;
            Queue(Status);
            string problem = Check(next);
            if (problem != null) Set(Status.With("failed", problem));
        }

        string Check(RoundAssignment r) {
            if (r.Game != "nights" && r.Game != "deluxe") return "game-missing";
            if (installed.GameFolder(r.Game) == null) return "game-missing";
            if (r.Game != "nights" && NightsOnly.Contains(r.Character)) return "character-unavailable";
            var have = installed.Components(r.Game);
            if (CustomCharacters.Contains(r.Character) && !have.ContainsKey(r.Character)) return "character-missing";
            if (r.Stage < 0) {
                if (r.Stage != -1 || r.Slot != -1 || r.MapId == null || !have.ContainsKey(r.MapId)) return "map-missing";
            } else if (r.Stage >= (r.Game == "nights" ? 12 : 11) || r.Slot < 0 || r.Slot > 4 || r.MapId == "moonfall-shrine") return "map-unavailable";
            return null;
        }

        void Set(RoundStatus next) {
            if (next.Equals(Status)) return;
            if (Status.Phase == "playing" && next.Phase == "playing" && next.Score < Status.Score) return;
            // The website opens scoring on a zero. The bridge saw one before it
            // reported "playing", even if the first shot has already landed.
            if (Status.Phase != "playing" && (next.Phase == "playing" && next.Score > 0 ||
                next.Phase == "finished" && next.Final && next.Score.HasValue)) {
                var fresh = next.With("playing"); fresh.Score = 0; fresh.Final = fresh.CountingBonuses = false; Queue(fresh);
            }
            Status = next; Queue(next);
        }
        void Queue(RoundStatus s) { unsent.Enqueue(new KeyValuePair<int, RoundStatus>(++sequence, s)); }

        public int Unsent { get { return unsent.Count; } }
        /// <summary>The next status to send. Scores that a newer one replaces are skipped.</summary>
        public KeyValuePair<int, RoundStatus>? Peek() {
            while (unsent.Count > 1) {
                var waiting = unsent.ToArray();
                if (waiting[0].Value.Phase != "playing" || waiting[1].Value.Phase != "playing" || waiting[0].Value.Score == 0 && waiting[1].Value.Score != 0) break;
                unsent.Dequeue();
            }
            return unsent.Count == 0 ? (KeyValuePair<int, RoundStatus>?)null : unsent.Peek();
        }
        public void Acknowledge(int seq) { if (unsent.Count > 0 && unsent.Peek().Key == seq) unsent.Dequeue(); }

        /// <summary>Call a few times a second.</summary>
        public void Tick() {
            if (link != null && !link.Alive) {
                link.Dispose(); link = null;
                if (begun && Round != null && Status.Phase != "failed" && !Status.Final) { Set(Status.With("failed", "closed")); return; }
            }
            if (link != null && Round == null) link.Read(); // keeps the bridge informed that PinParty is open
            if (link == null && Round == null) AttachQuietly();
            if (Round == null || Status.Final || Status.Phase == "failed") return;
            if (link != null && linkGame != Round.Game) { link.Dispose(); link = null; }
            if (link == null) {
                try { link = games.TryAttach(Round.Game); }
                catch (Win32Exception) { Set(Status.With("failed", "attach-denied")); return; }
                if (link == null) {
                    if (!Automatic) return; // the player opens the game from Steam
                    if (!launched) {
                        launched = true;
                        try { games.Launch(Round.Game); }
                        catch (Win32Exception) { Set(Status.With("failed", "steam-missing")); return; }
                        Set(Status.With("launching"));
                    } else if ((clock() - since).TotalSeconds > LaunchLimit) Set(Status.With("failed", "timeout"));
                    return;
                }
                linkGame = Round.Game;
                Set(Status.With("attaching"));
            }
            // Read the latest phase before applying a pending preference. Never
            // restart a loading board, picker, live score or completed round.
            if (begun) {
                var seen = link.Read();
                if (seen != null) Set(seen);
                if (selected == (Automatic || AutoSelect) ||
                    (Status.Phase != "menu" && Status.Phase != "choose-map")) return;
                link.Stop();
                begun = false;
                Set(new RoundStatus());
            }
            if (!begun) {
                selected = Automatic || AutoSelect;
                Round.Stage = originalStage; Round.Slot = originalSlot;
                begun = true;
                Round.ByHand = !selected;
                if (Round.Stage < 0) {
                    // Custom positions are local. Never accept an extra stage from the network.
                    if (selected && Round.Game == "nights" && Round.MapId == "moonfall-shrine" &&
                        installed is IMapLayout layout && layout.SingleMoonfallPack()) {
                        Round.Stage = 12; Round.Slot = 0;
                    } else Round.ByHand = true;
                }
                link.Begin(Round);
                return;
            }
        }

        DateTime nextLook;
        /// <summary>With no round running, a game the player opened still gets its custom characters.</summary>
        void AttachQuietly() {
            if (clock() < nextLook) return;
            nextLook = clock().AddSeconds(5);
            if (installed.GameFolder("nights") == null || !installed.Components("nights").ContainsKey("akari")) return;
            try { link = games.TryAttach("nights"); linkGame = "nights"; }
            catch (Win32Exception) { } // only worth reporting when a round needs the game
        }

        public void Dispose() { if (link != null) { if (begun) link.Stop(); link.Dispose(); link = null; } }
    }
}
