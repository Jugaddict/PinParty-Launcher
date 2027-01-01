using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using PinParty.Core;
using PinParty.Match;

namespace PinParty
{
    sealed class MainForm : Form
    {
        static readonly string Website = MatchHost.Sites[0] + "/";
        static readonly Color Back = Color.FromArgb(28, 20, 61), Card = Color.FromArgb(44, 34, 88), Gold = Color.FromArgb(255, 205, 86);

        readonly Companion companion;
        readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        const string Releases = "https://github.com/Jugaddict/PinParty-Launcher/releases/latest";
        readonly MatchHost match;
        readonly CancellationTokenSource closing = new CancellationTokenSource();
        readonly Dictionary<Edition, Label> cards = new Dictionary<Edition, Label>();
        readonly Label headline = new Label(), message = new Label(), lobby = new Label();
        readonly List<Button> actions = new List<Button>();
        bool busy;
        readonly System.Windows.Forms.Timer deferred = new System.Windows.Forms.Timer { Interval = 5000 };

        public MainForm(Companion companion, string link)
        {
            this.companion = companion;
            http.DefaultRequestHeaders.UserAgent.ParseAdd("PinParty/" + companion.Manifest.Version);

            Text = "PinParty " + companion.Manifest.Version;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Font = new Font("Segoe UI", 10);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96, 96);
            ClientSize = new Size(600, 440);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Back;
            ForeColor = Color.White;

            headline.SetBounds(24, 18, 552, 40);
            headline.Font = new Font("Segoe UI", 17, FontStyle.Bold);
            headline.ForeColor = Gold;
            headline.Text = "Checking your games";
            Controls.Add(headline);

            int y = 70;
            foreach (var edition in Edition.All)
            {
                var card = new Label { BackColor = Card, Padding = new Padding(12, 8, 12, 8), Text = edition.Title };
                card.SetBounds(24, y, 442, 92);
                Controls.Add(card);
                cards[edition] = card;
                Add("Choose folder", 474, y, 102, 92, () => Choose(edition));
                y += 104;
            }
            lobby.SetBounds(24, 278, 552, 24);
            lobby.ForeColor = Gold;
            Controls.Add(lobby);
            message.SetBounds(24, 302, 552, 42);
            Controls.Add(message);

            var play = Add("Open PinParty", 24, 348, 552, 40, () => { Open(Website); return Task.CompletedTask; });
            play.BackColor = Gold;
            play.ForeColor = Color.Black;
            Add("Repair", 24, 396, 120, 32, () => Refresh("Checked and repaired."));
            Add("Check for updates", 152, 396, 170, 32, () => CheckVersion(true));
            Add("Remove from PC", 330, 396, 150, 32, RemoveAll);
            Add("Help", 488, 396, 88, 32, () => { Open("https://github.com/Jugaddict/PinParty-Launcher#troubleshooting"); return Task.CompletedTask; });

            match = new MatchHost(companion, Path.Combine(Companion.AppFolder, "PinPartyBridge.dll"));
            match.StatusChanged += line => OnWindow(() => lobby.Text = line);

            Shown += async (s, e) => await Run(() => Start(link));
            deferred.Tick += async (s, e) =>
            {
                if (busy || Companion.GameRunning()) return;
                deferred.Stop();
                await Run(() => Refresh("Checked installed characters and maps after Peggle closed."));
            };
            FormClosed += (s, e) => { deferred.Dispose(); closing.Cancel(); match.Dispose(); };
        }

        async Task Start(string link)
        {
            _ = Links.Listen(received => OnWindow(() => OnLink(received)), closing.Token);
            await Refresh("", verifyOnly: link != null);
            if (link != null) OnLink(link);
            match.Start();
            await CheckVersion(false);
        }

        void OnLink(string link)
        {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            if (!string.IsNullOrEmpty(link) && !match.OpenLink(link)) message.Text = "That link is not from the PinParty lobby, so it was ignored.";
        }

        void OnWindow(Action action)
        {
            try { if (IsHandleCreated && !IsDisposed) BeginInvoke(action); }
            catch (InvalidOperationException) { } // The window closed in the meantime.
        }

        async Task Refresh(string done, bool verifyOnly = false)
        {
            var games = await Task.Run(() => companion.Refresh(verifyOnly));
            if (IsDisposed || closing.IsCancellationRequested) return;
            deferred.Enabled = companion.Pending;
            foreach (var game in games)
            {
                string text = game.Edition.Title + "\n";
                if (game.Folder == null) text += "Not found in Steam. Install it there, or choose its folder.";
                else if (!game.Ready) text += string.Join("\n", game.Content.Problems);
                else
                {
                    var names = companion.Manifest.Components.Where(c => c.Kind != "integration" && game.Content.Components.ContainsKey(c.Id)).Select(c => c.Name).ToList();
                    text += "Ready" + (names.Count > 0 ? ". Added: " + string.Join(", ", names) : ".");
                }
                cards[game.Edition].Text = text;
            }
            headline.Text = games.Any(g => g.Folder != null && !g.Ready) ? "Something needs attention"
                : games.Any(g => g.Ready) ? "You're ready to play" : "No Peggle game found";
            message.Text = companion.Pending ? "Updates paused. Leave PinParty open and close Peggle to finish automatically."
                : verifyOnly ? "Connected in check-only mode. For missing files, close Peggle and choose Repair." : done;
        }

        async Task Choose(Edition edition)
        {
            using (var dialog = new FolderBrowserDialog { Description = "Choose the folder that contains " + edition.Exe, ShowNewFolderButton = false })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                companion.ChooseFolder(edition, dialog.SelectedPath);
            }
            await Refresh("Folder saved.");
        }

        // App Installer checks the signed package on launch. ZIP users keep their manual update flow.
        async Task CheckVersion(bool manual)
        {
            if (Companion.Packaged)
            {
                if (manual) message.Text = "Windows checks for PinParty, character and map updates on launch. Close Peggle and reopen PinParty to check now.";
                return;
            }
            string latest;
            try
            {
                var json = await http.GetStringAsync("https://api.github.com/repos/Jugaddict/PinParty-Launcher/releases/latest");
                latest = System.Text.RegularExpressions.Regex.Match(json, "\"tag_name\"\\s*:\\s*\"v?([^\"]+)\"").Groups[1].Value;
            }
            catch (Exception e) when (IsExpected(e))
            {
                if (manual) message.Text = "Could not check for updates. Check your internet connection and try again.";
                return;
            }
            if (!SemVer.TryParse(latest, out var found) || found.CompareTo(SemVer.Parse(companion.Manifest.Version)) <= 0)
            {
                if (manual) message.Text = "You have the latest version.";
                return;
            }
            message.Text = "PinParty " + latest + " is available. Close Peggle and PinParty, then unzip the new download over this folder.";
            if (manual) Open(Releases);
        }

        async Task RemoveAll()
        {
            if (MessageBox.Show(this, Companion.Packaged ? "Remove installed maps? Then uninstall PinParty in Windows Settings before opening it again." : "Remove PinParty's maps from your games and disconnect lobby links? Your saves and other mods stay. Afterwards, delete the PinParty folder.",
                "PinParty", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            var left = await Task.Run(() => companion.RemoveAll());
            if (!Companion.Packaged) LobbyLinks.Remove();
            MessageBox.Show(this, left.Count == 0 ? (Companion.Packaged ? "Now uninstall PinParty in Windows Settings." : "Done. You can delete the PinParty folder now.") : "Done, except:\n" + string.Join("\n", left), "PinParty");
            Close();
        }

        Button Add(string text, int x, int y, int width, int height, Func<Task> action)
        {
            var button = new Button { Text = text, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(90, 71, 150) };
            button.FlatAppearance.BorderSize = 0;
            button.SetBounds(x, y, width, height);
            button.Click += async (s, e) => await Run(action);
            Controls.Add(button);
            actions.Add(button);
            return button;
        }

        async Task Run(Func<Task> action)
        {
            if (busy) return;
            busy = true;
            foreach (var b in actions) b.Enabled = false;
            try { await action(); }
            catch (Exception e) when (IsExpected(e)) { message.Text = e.Message; }
            finally
            {
                busy = false;
                foreach (var b in actions) b.Enabled = true;
            }
        }

        static bool IsExpected(Exception e) => Errors.IsFileProblem(e) || e is HttpRequestException ||
            e is OperationCanceledException || e is System.ComponentModel.Win32Exception;

        static void Open(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }
}
