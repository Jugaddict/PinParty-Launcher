using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PinParty.Core
{
    public sealed class Edition
    {
        public readonly string Id, Title, Exe;
        public readonly int AppId;
        Edition(string id, string title, string exe, int appId) { Id = id; Title = title; Exe = exe; AppId = appId; }

        public static readonly Edition Deluxe = new Edition("deluxe", "Peggle Deluxe", "Peggle.exe", 3480);
        public static readonly Edition Nights = new Edition("nights", "Peggle Nights", "PeggleNights.exe", 3540);
        public static readonly Edition[] All = { Nights, Deluxe };
        public static Edition Find(string id) => All.FirstOrDefault(e => e.Id == id);
        public bool IsIn(string folder) => !string.IsNullOrEmpty(folder) && File.Exists(Path.Combine(folder, Exe));
    }

    /// <summary>Finds Steam games by reading Steam's own library files. Never writes to them.</summary>
    public static class Steam
    {
        public static List<string> Libraries(IEnumerable<string> steamFolders)
        {
            var found = new List<string>();
            foreach (var steam in steamFolders)
            {
                if (string.IsNullOrWhiteSpace(steam)) continue;
                Add(found, steam);
                foreach (var file in new[] { Path.Combine(steam, "steamapps", "libraryfolders.vdf"), Path.Combine(steam, "config", "libraryfolders.vdf") })
                {
                    var root = Read(file)?["libraryfolders"];
                    if (root == null) continue;
                    // Older Steam versions store "1" "D:\\Games"; newer ones store "1" { "path" "D:\\Games" }.
                    foreach (var entry in root.Children.Where(c => int.TryParse(c.Key, out _)))
                        Add(found, entry.Value.Value ?? entry.Value["path"]?.Value);
                }
            }
            return found;
        }

        /// <summary>Returns the installed folder for one edition, or null when Steam does not have it installed.</summary>
        public static string FindGame(Edition edition, IEnumerable<string> libraries)
        {
            foreach (var library in libraries)
            {
                var apps = Path.Combine(library, "steamapps");
                var name = Read(Path.Combine(apps, "appmanifest_" + edition.AppId + ".acf"))?["AppState"]?["installdir"]?.Value;
                if (string.IsNullOrWhiteSpace(name) || name == "." || name == ".." || name.IndexOfAny(new[] { '/', '\\', ':' }) >= 0) continue;
                var folder = Path.Combine(apps, "common", name);
                if (edition.IsIn(folder)) return folder;
            }
            return null;
        }

        static void Add(List<string> list, string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try { path = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is IOException) { return; }
            if (!list.Contains(path, StringComparer.OrdinalIgnoreCase)) list.Add(path);
        }

        static VdfNode Read(string file)
        {
            // One damaged or locked file must not hide games in the other libraries.
            try { return File.Exists(file) ? Vdf.Parse(File.ReadAllText(file)) : null; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException) { return null; }
        }
    }
}
