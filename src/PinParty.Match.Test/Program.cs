using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Threading;
using PinParty.Match;

// Program.exe                    rules, with everything faked
// Program.exe --attach DLL EXE   real attach to the stand-in game window
class Program {
    class Pc : IInstallState {
        public Dictionary<string, string> have = new Dictionary<string, string> { { "akari", "1.0.0" }, { "moonfall-shrine", "1.0.0" } };
        public string AppVersion { get { return "1.0.0"; } }
        public string GameFolder(string e) { return e == "nights" ? "C:\\Nights" : null; }
        public IDictionary<string, string> Components(string e) { return have; }
    }
    class Link : IGameLink {
        public bool alive = true; public RoundAssignment begun; public int stops; public RoundStatus next;
        public bool Alive { get { return alive; } }
        public void Begin(RoundAssignment r) { begun = r; }
        public void Stop() { stops++; }
        public RoundStatus Read() { return next; }
        public void Dispose() { }
    }
    class Games : IGameHost {
        public int launches; public Link link;
        public void Launch(string e) { launches++; }
        public IGameLink TryAttach(string e) { return link; }
    }
    static void Check(bool ok, string what) { if (!ok) { Console.WriteLine("FAIL " + what); Environment.Exit(1); } }

    static int Main(string[] args) {
        if (args.Length == 3 && args[0] == "--attach") return Attach(args[1], args[2]);
        Rules(); Website();
        Console.WriteLine("PASS launch, assignment, errors, reconnection and website messages");
        return 0;
    }

    static RoundAssignment R(string id, string who = "kat") { return new RoundAssignment { Id = id, Game = "nights", MapId = "nights-1-1", Stage = 0, Slot = 0, Character = who }; }

    static void Rules() {
        var now = new DateTime(2027, 1, 1); var games = new Games(); var pc = new Pc();
        var run = new RoundRunner(games, pc, () => now);
        run.Assign(R("a")); run.Tick(); run.Tick();
        Check(games.launches == 1 && run.Status.Phase == "launching", "launches once");
        now = now.AddSeconds(200); run.Tick(); Check(run.Status.Error == "timeout", "launch timeout");
        games.link = new Link(); run.Assign(R("b")); run.Tick();
        Check(games.launches == 1 && games.link.begun.Id == "b", "uses the open game");
        games.link.next = new RoundStatus { Phase = "playing", Score = 500 }; run.Tick(); int seq = run.Unsent; run.Tick();
        Check(run.Status.Score == 500 && run.Unsent == seq, "no duplicate events");
        while (run.Peek().Value.Value.Phase != "playing") run.Acknowledge(run.Peek().Value.Key);
        Check(run.Peek().Value.Value.Score == 0, "scoring opens on zero"); int zero = run.Peek().Value.Key;
        run.Acknowledge(zero + 1); Check(run.Peek().Value.Key == zero, "retry keeps its number"); run.Acknowledge(zero);
        games.link.next = new RoundStatus { Phase = "playing", Score = 900 }; run.Tick();
        Check(run.Peek().Value.Value.Score == 900 && run.Peek().Value.Key == zero + 2, "replaced scores are skipped"); games.link.next = new RoundStatus { Phase = "playing", Score = 500 };
        run.Tick(); run.Assign(R("b")); Check(run.Status.Score == 500, "same round is not restarted");
        games.link.alive = false; games.link = null; run.Tick();
        Check(run.Status.Error == "closed" && run.Status.Score == 500, "keeps score when the game closes");
        var link = games.link = new Link(); run.Assign(R("c")); run.Tick(); run.Assign(null); Check(link.stops == 1 && run.Round == null, "stop");
        pc.have.Clear(); run.Assign(R("d", "akari")); Check(run.Status.Error == "character-missing", "missing Akari");
        run.Assign(new RoundAssignment { Id = "e", Game = "nights", MapId = "moonfall-shrine", Character = "kat" }); Check(run.Status.Error == "map-missing", "missing map");
        run.Assign(new RoundAssignment { Id = "f", Game = "deluxe", MapId = "x", Stage = 0, Slot = 0, Character = "kat" }); Check(run.Status.Error == "game-missing", "missing game");
    }

    static void Website() {
        var sent = new List<string>(); string reply = "{}"; bool down = false;
        var games = new Games { link = new Link() };
        var host = new MatchHost(new Pc(), games, body => { sent.Add(body); if (down) throw new WebException("down"); return body.Contains("\"pair\"") ? "{\"token\":\"t1\"}" : reply; });
        Check(!host.OpenLink("pinparty://pair?origin=https%3A%2F%2Fevil.example&code=x"), "other sites are refused");
        Check(!host.OpenLink("https://pair/?code=x"), "other schemes are refused");
        host.Exchange(); Check(sent.Count == 0, "silent until paired");
        string good = "pinparty://pair?origin=" + Uri.EscapeDataString(MatchHost.Site) + "&code=abc";
        Check(host.OpenLink(good), "pairs");
        down = true; Check(!host.Exchange(), "website down"); down = false; sent.Clear();
        reply = "{\"v\":1,\"round\":{\"id\":\"r1\",\"game\":\"nights\",\"map\":{\"id\":\"moonfall-shrine\"},\"character\":\"akari\"}}";
        Check(host.Exchange() && sent.Count == 2 && sent[0].Contains("abc"), "retries pairing");
        Check(sent[1].Contains("\"token\":\"t1\"") && sent[1].Contains("\"deluxe\":{\"installed\":false,\"components\":{}}") && sent[1].Contains("\"v\":1") && !sent[1].Contains("status"), "compatibility report");
        host.Exchange(); Check(sent[2].Contains("\"round\":\"r1\"") && sent[2].Contains("\"seq\":1") && sent[2].Contains("\"character\":null"), "reports the round");
        reply = "{\"v\":1,\"round\":{\"id\":5}}"; Check(!host.Exchange(), "malformed reply");
        reply = "[]"; Check(!host.Exchange(), "wrong reply type");
    }

    static int Attach(string dll, string game) {
        int bad = 0;
        foreach (var test in new[] { "akari", "kat", "locked", "custom" }) {
            using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(game, test == "locked" ? "--locked" : "") { UseShellExecute = false, RedirectStandardOutput = true }))
            using (var run = new RoundRunner(new SteamGames(dll), new Pc())) {
                string heard = "";
                p.OutputDataReceived += (o, e) => { if (e.Data != null) heard += e.Data + "\n"; };
                p.BeginOutputReadLine(); Thread.Sleep(1500);
                var round = R(test, test == "locked" || test == "custom" ? "hu" : test); round.Stage = 2; round.Slot = 3;
                if (test == "custom") { round.Stage = round.Slot = -1; round.MapId = "moonfall-shrine"; }
                run.Assign(round);
                string trail = "", last = null; int top = -1; var end = DateTime.UtcNow.AddSeconds(test == "custom" ? 6 : 35);
                while (DateTime.UtcNow < end && !run.Status.Final && run.Status.Phase != "failed") {
                    run.Tick(); if (run.Status.Phase != last) trail += (last = run.Status.Phase) + " ";
                    top = run.Status.Score ?? top; Thread.Sleep(100);
                }
                var s = run.Status;
                Console.WriteLine("LINK " + test + ": " + trail + "score=" + top + " error=" + s.Error + " map=" + s.MapConfirmed + " character=" + s.CharacterConfirmed);
                bool ok = test == "locked" ? s.Error == "character-mismatch" : test == "custom" ? s.Phase == "choose-map" : s.Final && top == 125000 && s.MapConfirmed && s.CharacterConfirmed;
                // Akari's green must split (3) and grant a guide next turn. Everyone else's must reach the game unchanged.
                if (test == "akari") ok &= heard.Contains("GAME power 3 0\nGAME power 5 0\nGAME turn 0 0\nGAME activate 1 1");
                if (test == "kat") ok &= heard.Contains("GAME power 0 0") && !heard.Contains("activate");
                if (!ok) { bad++; Console.WriteLine(heard); }
                if (!p.HasExited) p.Kill(); p.WaitForExit();
            }
        }
        Console.WriteLine(bad == 0 ? "PASS stand-in game" : "FAIL stand-in game"); return bad;
    }
}
