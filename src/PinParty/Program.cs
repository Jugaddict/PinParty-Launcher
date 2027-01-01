using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Windows.Forms;
using PinParty.Core;

namespace PinParty
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            if (args.Length == 2 && args[0] == "--check") return Check(args[1]);
            if (args.Length == 1 && args[0] == "--remove-content") return RemoveContent();

            string link = args.Length == 1 && Links.IsLink(args[0]) ? args[0] : null;
            using (var mutex = new Mutex(true, @"Local\PinPartyCompanion", out bool first))
            {
                if (!first) { Links.Send(link); return 0; }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                try { if (!Companion.Packaged) LobbyLinks.Register(); Application.Run(new MainForm(new Companion(), link)); }
                catch (Exception e) when (Errors.IsFileProblem(e))
                {
                    MessageBox.Show("PinParty could not start: " + e.Message + "\n\nUnzip the whole PinParty download into a folder and run it from there.", "PinParty", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return 1;
                }
                return 0;
            }
        }

        /// <summary>Runs setup without a window and writes a plain report. Exit code 0 means at least one game is ready.</summary>
        static int Check(string report)
        {
            try
            {
                var companion = new Companion();
                var games = companion.Refresh();
                var lines = games.SelectMany(g => new[] { g.Edition.Id + ": " + (g.Folder == null ? "not installed" : g.Ready ? "ready" : "needs attention") }
                    .Concat(g.Content == null ? new string[0] : g.Content.Components.Select(c => "  " + c.Key + " " + c.Value).Concat(g.Content.Problems.Select(p => "  ! " + p))));
                File.WriteAllLines(report, new[] { "PinParty " + companion.Manifest.Version }.Concat(lines));
                return games.Any(g => g.Ready) ? 0 : 1;
            }
            catch (Exception e) when (Errors.IsFileProblem(e)) { File.WriteAllText(report, "error: " + e.Message); return 2; }
        }

        static int RemoveContent()
        {
            try
            {
                var left = new Companion().RemoveAll();
                if (!Companion.Packaged) LobbyLinks.Remove();
                if (left.Count > 0) File.WriteAllLines(Path.Combine(Companion.DataFolder, "left-in-place.txt"), left);
                return 0;
            }
            catch (Exception e) when (Errors.IsFileProblem(e)) { return 1; }
        }
    }
}
