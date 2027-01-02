using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;
using PinParty.Match;

// Program.exe                    rules, with everything faked
// Program.exe --attach DLL EXE   real attach to the stand-in game window
// Program.exe --several DLL EXE  two custom characters in the select screen, and a round played by hand
// Program.exe --play DLL nights akari 0 0    follows one round in the real game, without the website.
//                                            Open the map and choose the character yourself (-1 -1: a custom map)
class Program {
    class Pc : IInstallState, IMapLayout {
        public bool single, deluxe;
        public bool SingleMoonfallPack() { return single; }
        public Dictionary<string, string> have = new Dictionary<string, string> { { "akari", "1.0.0" }, { "moonfall-shrine", "1.0.0" } };
        public string AppVersion { get { return "1.0.0"; } }
        public string GameFolder(string e) { return e == "nights" || deluxe ? "C:\\Nights" : null; }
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
        if (args.Length == 3 && args[0] == "--several") return Several(args[1], args[2]);
        if (args.Length == 6 && args[0] == "--play") return Play(args);
        Rules(); Website(); SwitchTests();
        var host = new Games { link = new Link() };
        using (var r = new RoundRunner(host, new Pc())) {
            r.Assign(R("fast")); r.Tick();
            host.link.next = new RoundStatus { Phase="finished", Score=88000, Final=true, MapConfirmed=true, CharacterConfirmed=true };
            r.Tick();
            while (r.Peek().Value.Value.Phase!="playing") r.Acknowledge(r.Peek().Value.Key);
            var start=r.Peek().Value;
            Check(start.Value.Score==0 && !start.Value.Final,"fresh start after missed updates");
            r.Acknowledge(start.Key);
            var final=r.Peek().Value;
            Check(final.Value.Final && final.Value.Score==88000 && r.Peek().Value.Key==final.Key,"retry keeps full final");
        }
        Console.WriteLine("PASS missed polling interval and final score retry");
        Console.WriteLine("PASS launch, assignment, errors, reconnection and website messages");
        return 0;
    }

    class Anything : IInstallState {
        public string AppVersion { get { return "0.0.0"; } }
        public string GameFolder(string e) { return "real game check"; }
        public IDictionary<string, string> Components(string e) { return new Dictionary<string, string> { { "akari", "0" }, { "custom", "0" } }; }
    }
    class Watched : IGameHost {
        readonly SteamGames real; public BridgeLink Link;
        public Watched(string dll) { real = new SteamGames(dll); }
        public void Launch(string e) { real.Launch(e); }
        public IGameLink TryAttach(string e) { return Link = (BridgeLink)real.TryAttach(e); }
    }
    static int Play(string[] a) {
        var games = new Watched(a[1]);
        using (var run = new RoundRunner(games, new Anything())) {
            run.Assign(new RoundAssignment { Id = "check", Game = a[2], Character = a[3], MapId = "custom", Stage = int.Parse(a[4]), Slot = int.Parse(a[5]) });
            RoundStatus last = null;
            while (!run.Status.Final && run.Status.Phase != "failed") {
                run.Tick(); var s = run.Status;
                if (!s.Equals(last)) Console.WriteLine(DateTime.Now.ToString("HH:mm:ss.f") + " " + s.Phase + " score=" + s.Score + " map=" + s.MapConfirmed + " character=" + s.CharacterConfirmed + " error=" + s.Error + " " + (games.Link == null ? "" : games.Link.Details));
                last = s; Thread.Sleep(100);
            }
            return run.Status.Final ? 0 : 1;
        }
    }

    static RoundAssignment R(string id, string who = "kat") { return new RoundAssignment { Id = id, Game = "nights", MapId = "nights-1-1", Stage = 0, Slot = 0, Character = who }; }

    static void Rules() {
        var now = new DateTime(2027, 1, 1); var games = new Games(); var pc = new Pc();
        var run = new RoundRunner(games, pc, () => now);
        run.Assign(R("0")); now = now.AddHours(1); run.Tick(); Check(games.launches == 0 && run.Status.Phase == "waiting", "waits for the player to open the game");
        games.link = new Link(); run.Tick(); run.Tick(); Check(games.link.begun.ByHand && games.launches == 0, "the player chooses"); games.link.alive = false; games.link = null;
        run.Assign(null); run.Tick(); run.Automatic = true;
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
        run.Tick(); run.Assign(R("b")); Check(run.Status.Score == 900, "lower readings ignored");
        games.link.alive = false; games.link = null; run.Tick();
        Check(run.Status.Error == "closed" && run.Status.Score == 900, "keeps score when the game closes");
        var link = games.link = new Link(); run.Assign(R("c")); run.Tick(); run.Assign(null); Check(link.stops == 1 && run.Round == null, "stop");
        pc.have.Clear(); run.Assign(R("d", "akari")); Check(run.Status.Error == "character-missing", "missing Akari");
        run.Assign(new RoundAssignment { Id = "e", Game = "nights", MapId = "moonfall-shrine", Character = "kat" }); Check(run.Status.Error == "map-missing", "missing map");
        run.Assign(new RoundAssignment { Id = "f", Game = "deluxe", MapId = "x", Stage = 0, Slot = 0, Character = "kat" }); Check(run.Status.Error == "game-missing", "missing game");
    }

    static void SwitchTests() {
        var pc = new Pc { deluxe = true, single = true };
        var games = new Games { link = new Link() };
        using (var r = new RoundRunner(games, pc) { AutoSelect = true }) {
            var a = R("a"); a.Game = "deluxe"; a.MapId = "deluxe/11-5"; a.Stage = 10; a.Slot = 4;
            r.Assign(a); r.Tick();
            Check(!games.link.begun.ByHand && games.link.begun.Stage == 10, "Deluxe");
            r.Assign(a); r.Tick(); Check(games.link.stops == 0, "duplicate poll");
            r.Assign(null); r.Assign(R("b")); r.Tick();
            Check(games.link.stops == 1 && !games.link.begun.ByHand && games.link.begun.Game == "nights", "next game");
            Func<string, RoundAssignment> shrine = id => new RoundAssignment { Id=id, Game="nights", Character="akari", MapId="moonfall-shrine" };
            r.Assign(shrine("c")); r.Tick();
            Check(!games.link.begun.ByHand && games.link.begun.Stage == 12 && games.link.begun.Slot == 0, "single pack");
            pc.single = false; r.Assign(shrine("d")); r.Tick();
            Check(games.link.begun.ByHand && games.link.begun.Stage == -1, "unknown layout");
            var spoof = shrine("e"); spoof.Stage=12; spoof.Slot=0;
            r.Assign(spoof); Check(r.Status.Error == "map-unavailable", "no remote pack index");
            r.AutoSelect = false; r.Assign(R("f")); r.Tick();
            Check(games.link.begun.ByHand && games.launches == 0, "manual setting");
        }
        var waiting = new Games();
        using (var r = new RoundRunner(waiting,pc)) {
            r.Assign(R("waiting")); r.Tick(); r.AutoSelect=true;
            var link = waiting.link = new Link(); r.Tick();
            Check(!link.begun.ByHand, "setting changed before game opened");
            link.next = new RoundStatus { Phase="menu" }; r.AutoSelect=false; r.Tick();
            Check(link.stops==1 && link.begun.ByHand, "switch off at menu");
            link.next = new RoundStatus { Phase="choose-map" }; r.AutoSelect=true; r.Tick();
            Check(link.stops==2 && !link.begun.ByHand, "switch on before picking");
            link.next = new RoundStatus { Phase="playing", Score=120 }; r.AutoSelect=false; r.Tick();
            Check(link.stops==2 && r.Status.Score==120 && r.SelectingAutomatically, "never interrupt live board");
            r.Assign(R("next"));r.Tick();Check(link.begun.ByHand, "deferred choice applied");
        }
        Console.WriteLine("PASS live Auto-select preference before launch, menu, manual picker and play");
        Console.WriteLine("PASS consecutive map selection, fallback and invalid positions");
    }

    static void Website() {
        var sent = new List<string>(); var at = new List<string>(); string reply = "{}"; bool down = false;
        var games = new Games { link = new Link() };
        var host = new MatchHost(new Pc(), games, (site, body) => { sent.Add(body); at.Add(site); if (down) throw new WebException("down"); return body.Contains("\"pair\"") ? "{\"token\":\"t1\"}" : reply; }, new[] { MatchHost.Sites[0], "https://new.example" });
        var lines = new List<string>(); host.StatusChanged += lines.Add;
        Check(!host.OpenLink("pinparty://pair?origin=https%3A%2F%2Fevil.example&code=x"), "other sites are refused");
        Check(!host.OpenLink("https://pair/?code=x"), "other schemes are refused");
        host.Exchange(); Check(sent.Count == 0, "silent until paired");
        string good = "pinparty://pair?origin=" + Uri.EscapeDataString(MatchHost.Sites[0]) + "&code=abc";
        Check(host.OpenLink(good), "pairs");
        down = true; Check(!host.Exchange(), "website down"); down = false; sent.Clear();
        reply = "{\"v\":1,\"round\":{\"id\":\"r1\",\"game\":\"nights\",\"map\":{\"id\":\"moonfall-shrine\"},\"character\":\"akari\"}}";
        Check(host.Exchange() && sent.Count == 2 && sent[0].Contains("abc"), "retries pairing");
        Check(sent[1].Contains("\"token\":\"t1\"") && sent[1].Contains("\"deluxe\":{\"installed\":false,\"components\":{}}") && sent[1].Contains("\"v\":1") && !sent[1].Contains("status"), "compatibility report");
        Check(lines[lines.Count - 1] == "Open Peggle Nights from Steam.", "asks for the game");
        host.Exchange(); Check(sent[2].Contains("\"round\":\"r1\"") && sent[2].Contains("\"seq\":1") && sent[2].Contains("\"character\":null"), "reports the round");
        reply = "{\"v\":1,\"round\":{\"id\":5}}"; Check(!host.Exchange(), "malformed reply");
        reply = "[]"; Check(!host.Exchange(), "wrong reply type");
        Check(at.TrueForAll(x => x == MatchHost.Sites[0]), "stays with the site that opened the link"); at.Clear(); sent.Clear(); reply = "{}";
        Check(!host.OpenLink("pinparty://pair?origin=https%3A%2F%2Fnew.example.evil.example&code=x"), "near matches are refused");
        Check(host.OpenLink("pinparty://pair?origin=https%3A%2F%2Fnew.example&code=x") && host.Exchange(), "pairs with the other listed site");
        Check(at.Count == 2 && at.TrueForAll(x => x == "https://new.example") && !sent[0].Contains("t1"), "moves over without the old token");
    }

    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string kind, string title);
    [DllImport("user32")] static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr w, IntPtr l);
    // The player opens a board without a round, presses Akari's button and then Play.
    static bool Button(RoundRunner run, System.Diagnostics.Process p, Func<string> heard) {
        IntPtr game = IntPtr.Zero, tile = IntPtr.Zero;
        for (int i = 0; i < 100 && tile == IntPtr.Zero; i++) {
            run.Tick(); Thread.Sleep(100);
            var found = GameWindow.Find().Find(w => w.ProcessId == p.Id);
            if (found != null) tile = FindWindowEx(game = found.Handle, IntPtr.Zero, "PinParty.Character", "AKARI");
        }
        Console.WriteLine("BUTTON shown=" + (tile != IntPtr.Zero));
        if (tile == IntPtr.Zero) return false;
        SendMessage(tile, 0x202, IntPtr.Zero, IntPtr.Zero);
        SendMessage(tile, 0x202, IntPtr.Zero, IntPtr.Zero); // a second click must not undo the first
        for (int i = 0; i < 5; i++) { run.Tick(); Thread.Sleep(100); }
        bool banner = FindWindowEx(game, IntPtr.Zero, "PinParty.Banner", null) != IntPtr.Zero;
        Console.WriteLine("BUTTON banner=" + banner);
        SendMessage(game, 0x202, IntPtr.Zero, new IntPtr(474 | 536 << 16));
        bool face = false;
        for (int i = 0; i < 60; i++) { run.Tick(); Thread.Sleep(100); face |= FindWindowEx(game, IntPtr.Zero, "PinParty.Portrait", "AKARI") != IntPtr.Zero && FindWindowEx(game, IntPtr.Zero, "PinParty.Portrait", "Power") != IntPtr.Zero; }
        bool gone = FindWindowEx(game, IntPtr.Zero, "PinParty.Character", "AKARI") == IntPtr.Zero;
        bool works = heard().Contains(Mini) && !heard().Contains("registers lost") && !p.HasExited;
        Console.WriteLine("BUTTON hidden in play=" + gone + " portrait=" + face + " ability=" + works);
        return banner && gone && face && works;
    }

    // The lobby asks for Akari. The player opens the map and chooses in the game's own screen.
    const string Mini = "GAME power 3 0\nGAME radius 19 0\nGAME teleport 1 24\nGAME power 5 0\nGAME ball drawn 100 300\nGAME picture 40 1\nGAME mini drawn 1 24\nGAME turn";
    static int Several(string dll, string game) {
        int bad = 0;
        foreach (string pick in new[] { "AKARI", "SAMPLE" })
        using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(game, "--manual") { UseShellExecute = false, RedirectStandardOutput = true }))
        using (var run = new RoundRunner(new SteamGames(dll), new Pc())) {
            string heard = "", trail = "", last = null; bool both = false; int top = -1;
            p.OutputDataReceived += (o, e) => { if (e.Data != null) heard += e.Data + "\n"; };
            p.BeginOutputReadLine(); Thread.Sleep(1000);
            run.Assign(R(pick, "akari"));
            for (var end = DateTime.UtcNow.AddSeconds(35); DateTime.UtcNow < end && !run.Status.Final && run.Status.Phase != "failed" && run.Status.Error == null; Thread.Sleep(100)) {
                run.Tick(); if (run.Status.Phase != last) trail += (last = run.Status.Phase) + " ";
                top = run.Status.Score ?? top;
                if (both || last != "choosing") continue;
                IntPtr w = GameWindow.Find().Find(x => x.ProcessId == p.Id).Handle;
                IntPtr a = FindWindowEx(w, IntPtr.Zero, "PinParty.Character", "AKARI"), b = FindWindowEx(w, IntPtr.Zero, "PinParty.Character", "SAMPLE");
                if (a == IntPtr.Zero || b == IntPtr.Zero) break;
                both = true;
                SendMessage(pick == "AKARI" ? b : a, 0x202, IntPtr.Zero, IntPtr.Zero); // changes their mind once
                SendMessage(pick == "AKARI" ? a : b, 0x202, IntPtr.Zero, IntPtr.Zero);
                SendMessage(w, 0x202, IntPtr.Zero, new IntPtr(474 | 536 << 16));
            }
            var s = run.Status;
            Console.WriteLine("LINK by hand, " + pick + ": " + trail + "both shown=" + both + " score=" + top + " error=" + s.Error + " map=" + s.MapConfirmed + " character=" + s.CharacterConfirmed);
            bool ok = both && !p.HasExited && (pick == "AKARI" ? s.Final && top == 125000 && s.MapConfirmed && s.CharacterConfirmed : s.Error == "character-mismatch" && s.Phase == "choose-map" && top <= 0 && !s.Final);
            if (!ok) { bad++; Console.WriteLine(heard); }
            if (!p.HasExited) p.Kill(); p.WaitForExit(5000);
        }
        Console.WriteLine(bad == 0 ? "PASS several characters" : "FAIL several characters"); return bad;
    }

    static int Attach(string dll, string game) {
        int bad = 0;
        foreach (var test in new[] { "akari", "kat", "locked", "custom", "shrine", "handoff", "button" }) {
            using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(game, test == "handoff" ? "--hold-results" : test == "locked" ? "--locked" : test == "button" ? "--manual" : "") { UseShellExecute = false, RedirectStandardOutput = true }))
            using (var run = new RoundRunner(new SteamGames(dll), new Pc { single = test == "shrine" || test == "handoff" }) { Automatic = true }) {
                string heard = "";
                p.OutputDataReceived += (o, e) => { if (e.Data != null) heard += e.Data + "\n"; };
                p.BeginOutputReadLine(); Thread.Sleep(1500);
                if (test == "button") { if (!Button(run, p, () => heard)) { bad++; Console.WriteLine(heard); } if (!p.HasExited) p.Kill(); continue; }
                var round = R(test, test == "locked" || test == "custom" ? "hu" : test == "shrine" || test == "handoff" ? "kat" : test); round.Stage = 2; round.Slot = 3;
                if (test == "custom" || test == "shrine") { round.Stage = round.Slot = -1; round.MapId = "moonfall-shrine"; }
                run.Assign(round);
                string trail = "", last = null; int top = -1; var end = DateTime.UtcNow.AddSeconds(test == "custom" ? 6 : 35);
                while (DateTime.UtcNow < end && !run.Status.Final && run.Status.Phase != "failed") {
                    run.Tick(); if (run.Status.Phase != last) trail += (last = run.Status.Phase) + " ";
                    top = run.Status.Score ?? top; Thread.Sleep(100);
                }
                var s = run.Status;
                Console.WriteLine("LINK " + test + ": " + trail + "score=" + top + " error=" + s.Error + " map=" + s.MapConfirmed + " character=" + s.CharacterConfirmed);
                bool ok = test == "locked" ? s.Error == "character-mismatch" : test == "custom" ? s.Phase == "choose-map" : s.Final && top == 125000 && s.MapConfirmed && s.CharacterConfirmed;
                // Akari's green must make one extra ball, move only it to the top and draw it as her.
                // Everyone else's must reach the game unchanged.
                if (test == "akari") ok &= heard.Contains(Mini) && !heard.Contains("activate");
                if (test == "akari") ok &= !heard.Contains("registers lost");
                if (test == "handoff" && ok) {
                    run.Assign(null);
                    for (int i=0;i<20;++i) { run.Tick(); Thread.Sleep(100); }
                    ok &= !heard.Contains("GAME menu") && !heard.Contains("GAME board 12 0");
                    var second = new RoundAssignment { Id="next", Game="nights", MapId="moonfall-shrine", Character="akari" };
                    run.Assign(second);
                    end=DateTime.UtcNow.AddSeconds(35);
                    while(DateTime.UtcNow<end && !run.Status.Final && run.Status.Phase!="failed"){
                        run.Assign(second); run.Tick(); Thread.Sleep(100);
                    }
                    ok &= run.Status.Final && run.Status.MapConfirmed && run.Status.CharacterConfirmed &&
                        run.Status.Score == 125000 && heard.Contains(Mini) && heard.Contains("GAME board 12 0") &&
                        heard.IndexOf("GAME board 12 0",StringComparison.Ordinal)==heard.LastIndexOf("GAME board 12 0",StringComparison.Ordinal) && !heard.Contains("GAME menu");
                    Console.WriteLine((ok ? "PASS" : "FAIL")+" results to Moonfall and Mini Akari in same game window");
                }
                if (test == "shrine") ok &= heard.Contains("GAME board 12 0");
                if (test == "kat") ok &= heard.Contains("GAME power 0 0") && !heard.Contains("mini") && !heard.Contains("teleport") && !heard.Contains("activate");
                if (!ok) { bad++; Console.WriteLine(heard); }
                if (!p.HasExited) p.Kill(); p.WaitForExit(5000);
            }
        }
        Console.WriteLine(bad == 0 ? "PASS stand-in game" : "FAIL stand-in game"); return bad;
    }
}
