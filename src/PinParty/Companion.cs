using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Win32;
using PinParty.Core;
using PinParty.Match;

namespace PinParty
{
    /// <summary>The state of one game on this PC, as shown to the player and reported to the website.</summary>
    sealed class GameState
    {
        public Edition Edition;
        public string Folder;
        public ContentReport Content;
        public bool Ready => Folder != null && Content != null && Content.Ready;
    }

    /// <summary>Finds the games and keeps their PinParty content current. No window code here.</summary>
    sealed class Companion : IInstallState, IMapLayout
    {
        public static readonly string AppFolder = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        public static readonly string DataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PinParty");
        public bool Pending { get; private set; }
        static readonly string[] GameProcesses = { "Peggle", "PeggleNights", "popcapgame1" };

        public readonly Manifest Manifest = Manifest.Parse(File.ReadAllText(Path.Combine(AppFolder, "content.json")));
        ContentInstaller installer;
        volatile List<GameState> games = new List<GameState>();

        public Companion() { installer = new ContentInstaller(Updates.Load(Manifest, DataFolder), AppFolder, DataFolder); }

        // What the lobby is told. Read from the match thread, so it only looks at the last finished check.
        GameState State(string edition) => games.FirstOrDefault(g => g.Edition.Id == edition);
        public string AppVersion => Manifest.Version;
        public string GameFolder(string edition) => State(edition)?.Folder;
        public IDictionary<string, string> Components(string edition) =>
            new Dictionary<string, string>(State(edition)?.Content?.Components ?? new Dictionary<string, string>());

        public bool SingleMoonfallPack()
        {
            var folder = GameFolder("nights");
            // Pending means disk writes are deferred. A running game can still
            // use the original pack when both its report and bytes match.
            if (folder == null || !Components("nights").ContainsKey("moonfall-shrine")) return false;
            try
            {
                var dir = Path.Combine(folder, "levelpacks");
                if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) return false;
                var packs = Directory.GetFiles(dir, "*.pak");
                return packs.Length == 1 && string.Equals(Path.GetFileName(packs[0]), "Moonfall.pak", StringComparison.OrdinalIgnoreCase)
                    && (File.GetAttributes(packs[0]) & FileAttributes.ReparsePoint) == 0
                    && Hashes.OfFile(packs[0]) == "67e5ca95601f7ae6b92151f773a67fe92c04ac36c67d2bbb0e2eecc94546ef2d";
            }
            catch (Exception e) when (Errors.IsFileProblem(e)) { return false; }
        }

        public static bool GameRunning()
        {
            var running = GameProcesses.SelectMany(Process.GetProcessesByName).ToList();
            foreach (var process in running) process.Dispose();
            return running.Count > 0;
        }

        /// <summary>Detects games, then installs or repairs content. While a game is open it only looks.</summary>
        public IReadOnlyList<GameState> Refresh(bool verifyOnly = false)
        {
            installer = new ContentInstaller(Updates.Load(Manifest, DataFolder), AppFolder, DataFolder);
            var libraries = Steam.Libraries(SteamFolders());
            Pending = !verifyOnly && GameRunning();
            var found = new List<GameState>();
            foreach (var edition in Edition.All)
            {
                var state = new GameState { Edition = edition, Folder = ChosenFolder(edition) ?? Steam.FindGame(edition, libraries) };
                if (state.Folder != null)
                {
                    try
                    {
                        if (!verifyOnly && GameRunning()) Pending = true;
                        state.Content = verifyOnly || Pending
                            ? installer.Verify(edition, state.Folder)
                            : installer.Apply(edition, state.Folder);
                    }
                    catch (Exception e) when (Errors.IsFileProblem(e))
                    {
                        state.Content = new ContentReport();
                        state.Content.Problems.Add(e.Message);
                    }
                }
                found.Add(state);
            }
            return games = found;
        }

        public void ChooseFolder(Edition edition, string folder)
        {
            if (!edition.IsIn(folder)) throw new IOException("That folder does not contain " + edition.Exe + ".");
            AtomicFile.Write(FolderSetting(edition), folder);
        }

        /// <summary>Takes PinParty's files out of every game folder.</summary>
        public List<string> RemoveAll()
        {
            if (GameRunning()) throw new IOException("Close Peggle first, then try again.");
            var left = Edition.All.SelectMany(installer.Remove).ToList();
            foreach (var edition in Edition.All) File.Delete(FolderSetting(edition));
            return left;
        }

        static string FolderSetting(Edition edition) => Path.Combine(DataFolder, edition.Id + ".folder");

        static string ChosenFolder(Edition edition)
        {
            var file = FolderSetting(edition);
            if (!File.Exists(file)) return null;
            var folder = File.ReadAllText(file).Trim();
            return edition.IsIn(folder) ? folder : null;
        }

        static IEnumerable<string> SteamFolders()
        {
            yield return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
            yield return Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string;
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
        }
    }
}
