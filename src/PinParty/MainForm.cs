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
        const string Website = "https://pinparty-game-night.meshedhamster128.chatgpt.site/";
        static readonly Color Back = Color.FromArgb(28, 20, 61), Card = Color.FromArgb(44, 34, 88), Gold = Color.FromArgb(255, 205, 86);

        readonly Companion companion;
        readonly Updater updater;
        readonly MatchHost match;
        readonly CancellationTokenSource closing = new CancellationTokenSource();
        readonly Dictionary<Edition, Label> cards = new Dictionary<Edition, Label>();
        readonly Label headline = new Label(), message = new Label(), lobby = new Label();
        readonly List<Button> actions = new List<Button>();
        readonly Button rollback;
        bool busy;

        public MainForm(Companion companion, string link)
        {
            this.companion = companion;
            var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("PinParty/" + companion.Manifest.Version);
            updater = new Updater(http, Companion.DataFolder, companion.Manifest.Version);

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
            Add("Check for updates", 152, 396, 170, 32, () => Update(true));
            rollback = Add("Previous version", 330, 396, 150, 32, RollBack);
            Add("Help", 488, 396, 88, 32, () => { Open("https://github.com/Jugaddict/PinParty-Launcher#troubleshooting"); return Task.CompletedTask; });

            match = new MatchHost(companion, Path.Combine(Companion.AppFolder, "PinPartyBridge.dll"));
            match.StatusChanged += line => OnWindow(() => lobby.Text = line);

            Shown += async (s, e) => await Run(() => Start(link));
            FormClosed += (s, e) => { closing.Cancel(); match.Dispose(); };
        }

        async Task Start(string link)
        {
            _ = Links.Listen(received => OnWindow(() => OnLink(received)), closing.Token);
            await Task.Run(() => updater.RememberInstalled());
            await Refresh("");
            // A player arriving from a lobby link should not lose it to a restart, so only tell them.
            await Update(false, install: link == null);
            if (IsDisposed) return; // An update is replacing this copy.
            if (link != null) OnLink(link);
            match.Start();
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

        async Task Refresh(string done)
        {
            var games = await Task.Run(() => companion.Refresh());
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
            message.Text = Companion.GameRunning() ? "Peggle is open, so nothing was changed. Close it and choose Repair to finish." : done;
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

        async Task Update(bool manual, bool install = true)
        {
            Manifest release;
            try { release = await updater.Check(manual, closing.Token); }
            catch (Exception e) when (IsExpected(e))
            {
                if (manual) message.Text = "Could not check for updates. Check your internet connection and try again.";
                return;
            }
            if (release == null) { if (manual) message.Text = "You have the latest version."; return; }
            if (!install || Companion.GameRunning())
            {
                message.Text = "PinParty " + release.Version + " is available. Choose Check for updates when you are not playing.";
                return;
            }
            message.Text = "Updating to PinParty " + release.Version + ". It will reopen by itself.";
            await Launch(await updater.Download(release, closing.Token));
        }

        async Task RollBack()
        {
            var installer = updater.PreviousInstaller();
            if (installer == null) { message.Text = "No earlier version is saved on this PC."; return; }
            if (Companion.GameRunning()) { message.Text = "Close Peggle first."; return; }
            if (MessageBox.Show(this, "Go back to the previous version? PinParty will not reinstall " + companion.Manifest.Version + " by itself. A lobby may ask you to update before playing.",
                "PinParty", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            updater.SkipCurrentVersion(companion.Manifest.Version);
            await Launch(installer);
        }

        async Task Launch(string installer)
        {
            await Task.Run(() => Signature.RequireSamePublisher(Application.ExecutablePath, installer));
            Process.Start(new ProcessStartInfo(installer, "/SILENT /NORESTART /RELAUNCH") { UseShellExecute = false });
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
                rollback.Enabled = updater.PreviousInstaller() != null;
            }
        }

        static bool IsExpected(Exception e) => Errors.IsFileProblem(e) || e is HttpRequestException ||
            e is OperationCanceledException || e is System.ComponentModel.Win32Exception;

        static void Open(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }
}
