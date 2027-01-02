using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace PinParty.Match {
    /// <summary>Keeps one player's PC in step with their PinParty lobby.</summary>
    public sealed class MatchHost : IDisposable {
        /// <summary>The only websites PinParty talks to, newest first. Each one is an exact origin.</summary>
        public static readonly string[] Sites = { "https://pinparty-game-night.meshedhamster128.chatgpt.site" };
        readonly IInstallState installed;
        readonly RoundRunner runner;
        readonly Func<string, string, string> post; // site and request JSON to reply JSON
        readonly string[] sites;
        readonly object gate = new object();
        Thread worker;
        volatile bool stopping;
        string code, codeSite, token, site; // the site that opened the link is the one that is used

        /// <summary>Raised on a background thread with one short line for the player.</summary>
        public event Action<string> StatusChanged;
        string shown;
        public bool AutoSelect { get { return runner.AutoSelect; } set { runner.AutoSelect = value; } }

        public MatchHost(IInstallState installed, string bridgeDll) : this(installed, new SteamGames(bridgeDll), Post) { }
        public MatchHost(IInstallState installed, IGameHost games, Func<string, string, string> post, string[] sites = null) {
            this.installed = installed; this.post = post; this.sites = sites ?? Sites;
            runner = new RoundRunner(games, installed);
        }

        /// <summary>Handles pinparty://pair?origin=…&amp;code=… and ignores every other site.</summary>
        public bool OpenLink(string uri) {
            Uri link;
            if (!Uri.TryCreate(uri, UriKind.Absolute, out link) || link.Scheme != "pinparty" || link.Host != "pair") return false;
            string origin = null, value = null;
            foreach (var part in link.Query.TrimStart('?').Split('&')) {
                var pair = part.Split(new[] { '=' }, 2);
                if (pair.Length != 2) continue;
                if (pair[0] == "origin") origin = Uri.UnescapeDataString(pair[1]);
                if (pair[0] == "code") value = Uri.UnescapeDataString(pair[1]);
            }
            if (Array.IndexOf(sites, origin) < 0 || string.IsNullOrEmpty(value) || value.Length > 128) return false;
            lock (gate) { code = value; codeSite = origin; }
            return true;
        }

        public void Start() {
            if (worker != null) return;
            stopping = false;
            worker = new Thread(Loop) { IsBackground = true, Name = "PinParty match" };
            worker.Start();
        }
        public void Stop() {
            stopping = true;
            if (worker != null && worker.Join(8000)) worker = null;
        }
        public void Dispose() { Stop(); }

        void Loop() {
            var next = DateTime.MinValue;
            Show("Open your PinParty lobby and choose Connect.");
            while (!stopping) {
                runner.Tick();
                if (DateTime.UtcNow >= next || (runner.Unsent > 0 && DateTime.UtcNow >= next.AddSeconds(-1.2))) {
                    next = DateTime.UtcNow.AddSeconds(Exchange() ? 1.5 : 4);
                }
                Thread.Sleep(200);
            }
            runner.Dispose();
            try { if (token != null) Call(Message("bye")); } catch (WebException) { } // the site notices the silence anyway
        }

        /// <summary>One conversation with the website. Returns false when it should slow down.</summary>
        public bool Exchange() {
            string pairing, from;
            lock (gate) { pairing = code; from = codeSite; code = null; }
            try {
                if (pairing != null) {
                    token = null; site = from; // a token must never reach another site
                    var request = Message("pair");
                    request["code"] = pairing;
                    token = Text(Call(request), "token");
                    runner.Assign(null);
                }
                if (token == null) return true;
                var report = Message("sync");
                var status = runner.Round == null ? null : runner.Peek();
                if (status != null) report["status"] = Describe(status.Value.Key, status.Value.Value);
                var reply = Call(report);
                if (status != null) runner.Acknowledge(status.Value.Key);
                Apply(reply);
                var rejected = Name(reply, "rejected");
                if (rejected != null && rejected != "duplicate" && rejected != "locked" && rejected != "stale-round")
                    Show("Score sync rejected (" + rejected + "). Check the lobby before continuing.");
                return true;
            } catch (WebException e) {
                var http = e.Response as HttpWebResponse;
                int code = http == null ? 0 : (int)http.StatusCode;
                if (code == 401 || code == 404) {
                    token = null; runner.Assign(null);
                    Show("This connection has expired. Choose Connect in your lobby again.");
                } else if (code == 426) Show("Update PinParty to keep playing.");
                else {
                    if (pairing != null && token == null) lock (gate) { if (this.code == null) { this.code = pairing; codeSite = from; } }
                    Show("PinParty can't reach the website. Retrying.");
                }
                return false;
            } catch (Exception e) when (e is KeyNotFoundException || e is ArgumentException || e is InvalidOperationException || e is InvalidCastException || e is FormatException || e is OverflowException) {
                Show("The website sent something PinParty doesn't understand. Check for an update.");
                return false;
            }
        }

        /// <summary>Every message carries the protocol version and what is installed here.</summary>
        Dictionary<string, object> Message(string action) {
            var games = new Dictionary<string, object>();
            foreach (var edition in new[] { "nights", "deluxe" }) {
                bool here = installed.GameFolder(edition) != null;
                games[edition] = new Dictionary<string, object> { { "installed", here },
                    { "components", here ? installed.Components(edition) : new Dictionary<string, string>() } };
            }
            var message = new Dictionary<string, object> { { "v", 1 }, { "action", action }, { "app", installed.AppVersion }, { "games", games },
                { "autoSelect", runner.AutoSelect }, { "autoActive", runner.SelectingAutomatically } };
            if (token != null && action != "pair") message["token"] = token;
            return message;
        }
        Dictionary<string, object> Describe(int seq, RoundStatus s) {
            // Name the character and map only when they were read back from the game.
            var status = new Dictionary<string, object> {
                { "round", runner.Round.Id }, { "seq", seq }, { "phase", s.Phase }, { "final", s.Final },
                { "map", s.MapConfirmed ? runner.Round.MapId : null }, { "character", s.CharacterConfirmed ? runner.Round.Character : null }
            };
            if (s.Phase == "failed" && s.Error != null) status["error"] = s.Error;
            if (s.Score != null) status["score"] = s.Score;
            if (s.CountingBonuses) status["bonuses"] = true;
            if (s.Experimental) status["experimental"] = true;
            return status;
        }

        void Apply(Dictionary<string, object> reply) {
            object raw;
            reply.TryGetValue("round", out raw);
            var round = raw as Dictionary<string, object>;
            if (round == null) { runner.Assign(null); Show("Connected. Waiting for everyone to be ready."); return; }
            var map = (Dictionary<string, object>)round["map"];
            runner.Assign(new RoundAssignment {
                Id = Text(round, "id"), Game = Text(round, "game"), Character = Text(round, "character"), MapId = Text(map, "id"),
                MapName = Name(map, "name"), CharacterName = Name(round, "characterName"),
                Stage = map.ContainsKey("stage") ? Convert.ToInt32(map["stage"]) : -1,
                Slot = map.ContainsKey("slot") ? Convert.ToInt32(map["slot"]) : -1
            });
            Show(Describe(runner.Round, runner.Status));
        }

        static string Describe(RoundAssignment r, RoundStatus s) {
            string map = r.MapName ?? "the agreed map", who = r.CharacterName ?? "your character";
            switch (s.Phase) {
                case "menu": return "Opening " + map + " from results or the main menu. If stuck, return to the main menu.";
                case "waiting": return "Open " + (r.Game == "nights" ? "Peggle Nights" : "Peggle Deluxe") + " from Steam.";
                case "choose-map": if (r.ByHand && r.Stage < 0) return "Custom pack position unknown. Open " + map + " in Quick Play.";
                return (s.Error == "character-mismatch" ? "That wasn't " + who + ". Open " : "In Quick Play, open ") + map + (s.Error == "character-mismatch" ? " again and choose " : " and choose ") + who + ".";
                case "loading": return "Opening " + map + ".";
                case "choosing": return !r.ByHand ? "Selecting " + who + " on " + map + "." : "Choose " + who + ", then press Play.";
                case "playing": return (s.CountingBonuses ? "Counting bonuses. Leave results open. " : "Live score ") + (s.Score ?? 0).ToString("N0") + ".";
                case "finished": return "Finished with " + (s.Score ?? 0).ToString("N0") + ".";
                case "failed": if(s.Error=="score-unavailable") return "Score unavailable. Enter your final score in the lobby.";
                    return "This round could not be tracked (" + s.Error + ").";
                default: return "Setting up your game (" + s.Phase + ").";
            }
        }

        void Show(string line) {
            if (line == shown) return;
            shown = line; StatusChanged?.Invoke(line);
        }
        static string Name(Dictionary<string, object> from, string key) {
            object value;
            return from.TryGetValue(key, out value) ? value as string : null;
        }
        static string Text(Dictionary<string, object> from, string key) {
            object value;
            if (!from.TryGetValue(key, out value) || !(value is string)) throw new FormatException(key);
            return (string)value;
        }
        Dictionary<string, object> Call(object body) {
            var json = new JavaScriptSerializer { MaxJsonLength = 65536 };
            var reply = json.DeserializeObject(post(site, json.Serialize(body))) as Dictionary<string, object>;
            if (reply == null) throw new FormatException("reply");
            return reply;
        }
        static string Post(string site, string body) {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(site + "/api/companion");
            request.Method = "POST"; request.ContentType = "application/json"; request.UserAgent = "PinParty";
            request.Timeout = request.ReadWriteTimeout = 6000; request.AllowAutoRedirect = false;
            var bytes = Encoding.UTF8.GetBytes(body);
            using (var stream = request.GetRequestStream()) stream.Write(bytes, 0, bytes.Length);
            using (var response = request.GetResponse())
            using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8)) return reader.ReadToEnd();
        }
    }
}
