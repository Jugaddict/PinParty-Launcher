using System;
using System.ComponentModel;
using System.IO;
using System.Threading;
using PinParty.Match;

/// <summary>
/// Adds Akari's button to a Peggle Nights that Steam started, and writes down what
/// happened. It uses no network, installs nothing and changes no game file.
/// </summary>
class AkariTest {
    static string log;
    static void Say(string line) {
        line = DateTime.Now.ToString("HH:mm:ss") + "  " + line;
        Console.WriteLine(line);
        File.AppendAllText(log, line + Environment.NewLine);
    }

    static int Main() {
        string here = AppDomain.CurrentDomain.BaseDirectory;
        log = Path.Combine(here, "akari-test-log.txt");
        Console.Title = "PinParty Akari test";
        Say("Akari test started. Keep this window open while you play.");
        var games = new SteamGames(Path.Combine(here, "PinPartyBridge.dll"));
        BridgeLink link = null;
        try {
            for (int i = 0; link == null; i++) {
                try { link = (BridgeLink)games.TryAttach("nights"); }
                catch (Win32Exception e) { Say("PROBLEM: Windows did not allow the connection (" + e.NativeErrorCode + ": " + e.Message + ")."); return Wait(1); }
                if (i == 0 && link == null) Say("Start Peggle Nights from Steam, in a window. Waiting for it...");
                if (link == null) Thread.Sleep(1000);
            }
            Say("Connected to Peggle Nights. Open a Quick Play level to reach the character menu.");
            string[] words = { "Akari is showing in the character menu.", "Akari SELECTED. Now press Play.", "Akari's power is ON for this level.", "Green peg hit.", "Mini Akari dropped from the top.", "Another character was clicked, so Akari was let go.", "PROBLEM: Akari's power could not be turned on.", "PROBLEM: mini Akari could not drop or be drawn. Play continues with a plain extra ball." };
            string[] names = { "power", "turn", "close", "guide" };
            for (int i = 0; i < names.Length; i++) Say("  [" + names[i] + " " + link.FunctionStart(i) + "]");
            int faults = link.Faults;
            var before = link.Counters; string readings = "";
            while (link.Alive) {
                link.Read(); // also tells the bridge this window is still open
                var now = link.Counters;
                for (int i = 0; i < words.Length; i++) for (int n = before[i]; n < now[i]; n++) Say(words[i]);
                before = now;
                if (link.Readings != readings) Say("  [" + (readings = link.Readings) + "]");
                if (link.Faults != faults) { faults = link.Faults; Say("PROBLEM: memory error in the game, " + link.FaultDetails); }
                Thread.Sleep(50);
            }
            Say("Peggle Nights closed. Test finished.");
            return Wait(0);
        } finally { if (link != null) link.Dispose(); }
    }
    static int Wait(int code) { Console.WriteLine("The log is in " + log + ". Press Enter to close."); Console.ReadLine(); return code; }
}
