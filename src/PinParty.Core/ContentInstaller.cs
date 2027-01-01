using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;

namespace PinParty.Core
{
    [DataContract]
    public sealed class OwnedFile
    {
        [DataMember(Name = "path")] public string Path;
        [DataMember(Name = "sha256")] public string Sha256;
        /// <summary>Name of the saved copy of the file that was here before PinParty, if there was one.</summary>
        [DataMember(Name = "backup", EmitDefaultValue = false)] public string Backup;
    }

    /// <summary>What PinParty has put in one game folder.</summary>
    [DataContract]
    public sealed class FolderRecord
    {
        [DataMember(Name = "folder")] public string Folder;
        [DataMember(Name = "files")] public List<OwnedFile> Files;
    }

    public sealed class ContentReport
    {
        /// <summary>Verified component versions by id.</summary>
        public readonly Dictionary<string, string> Components = new Dictionary<string, string>();
        /// <summary>Plain sentences for the player, one per file that needs attention.</summary>
        public readonly List<string> Problems = new List<string>();
        public bool Ready => Problems.Count == 0;
    }

    /// <summary>
    /// Copies approved content into a game folder and takes it out again.
    /// It changes only files it wrote itself or that match a published hash. Everything else is left alone.
    /// </summary>
    public sealed class ContentInstaller
    {
        readonly Manifest manifest;
        readonly string appFolder, dataFolder;

        public ContentInstaller(Manifest manifest, string appFolder, string dataFolder)
        {
            this.manifest = manifest;
            this.appFolder = appFolder;
            this.dataFolder = dataFolder;
        }

        /// <summary>Installs, updates and repairs. Safe to run on every launch.</summary>
        public ContentReport Apply(Edition edition, string gameFolder)
        {
            if (!edition.IsIn(gameFolder)) throw new IOException("Cannot find " + edition.Exe + " in that folder.");
            gameFolder = Path.GetFullPath(gameFolder);
            var record = Load(edition);
            var problems = new List<string>();
            if (record != null && !SamePath(record.Folder, gameFolder))
            {
                // The game moved. Clean the old folder when it still exists, then start fresh.
                if (Directory.Exists(record.Folder)) problems.AddRange(Remove(edition));
                else Delete(edition);
                record = Load(edition);
                if (record != null) return Report(edition, gameFolder, problems);
            }
            record = record ?? new FolderRecord { Folder = gameFolder, Files = new List<OwnedFile>() };

            var wanted = GameFiles(edition).ToList();
            foreach (var old in record.Files.Where(o => !wanted.Any(w => SamePath(w.Path, o.Path))).ToList())
                Attempt(problems, old.Path, () => TakeOut(edition, record, old, problems));
            foreach (var file in wanted)
                Attempt(problems, file.Path, () => PutIn(edition, record, file));
            return Report(edition, gameFolder, problems);
        }

        /// <summary>Checks files without changing anything.</summary>
        public ContentReport Verify(Edition edition, string gameFolder) => Report(edition, gameFolder, new List<string>());

        /// <summary>Removes PinParty's files and restores what was there before. Returns anything left in place.</summary>
        public List<string> Remove(Edition edition)
        {
            var problems = new List<string>();
            var record = Load(edition);
            if (record == null) return problems;
            foreach (var file in record.Files.ToList())
                Attempt(problems, file.Path, () => TakeOut(edition, record, file, problems));
            if (record.Files.Count == 0) Delete(edition);
            return problems;
        }

        void PutIn(Edition edition, FolderRecord record, ComponentFile file)
        {
            string target = Target(record.Folder, file.Path);
            string source = Path.Combine(appFolder, "content", edition.Id, Path.GetFileName(file.Path));
            string cached = Updates.Cached(dataFolder, file.Sha256);
            if (File.Exists(cached) && Hashes.OfFile(cached) == file.Sha256) source = cached;
            var owned = record.Files.FirstOrDefault(o => SamePath(o.Path, file.Path));
            string current = File.Exists(target) ? Hashes.OfFile(target) : null;
            if (current == file.Sha256)
            {
                // Record our own completed update. A matching file we never wrote stays the player's.
                if (owned != null && owned.Sha256 != current) { owned.Sha256 = current; Save(edition, record); }
                return;
            }
            if (!File.Exists(source) || Hashes.OfFile(source) != file.Sha256)
                throw new IOException("PinParty's own copy is damaged. Download PinParty again.");
            if (current != null && !(owned != null && owned.Sha256 == current) && !file.Previous.Contains(current))
                throw new IOException("A different file with this name is already there, so it was left alone. Move it elsewhere and choose Repair.");

            bool isNew = owned == null;
            if (isNew)
            {
                owned = new OwnedFile { Path = file.Path };
                if (current != null) owned.Backup = SaveBackup(edition, target, current);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            string temp = target + "." + Guid.NewGuid().ToString("N") + ".pinparty-new";
            try
            {
                File.Copy(source, temp, false);
                if (Hashes.OfFile(temp) != file.Sha256) throw new IOException("The copied file did not match. Try again.");
                if (current != null && (!File.Exists(target) || Hashes.OfFile(target) != current))
                    throw new IOException("The existing map changed during installation. Check your files before repair.");
                // Record first: if we stop between these steps, the next run still knows the file is ours.
                if (isNew) { owned.Sha256 = file.Sha256; record.Files.Add(owned); Save(edition, record); }
                if (current != null) File.Replace(temp, target, null); else File.Move(temp, target);
                owned.Sha256 = file.Sha256;
                Save(edition, record);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        void TakeOut(Edition edition, FolderRecord record, OwnedFile file, List<string> problems)
        {
            string target = Target(record.Folder, file.Path);
            string backup = file.Backup == null ? null : Path.Combine(BackupFolder(edition), Path.GetFileName(file.Backup));
            if (backup != null && (!File.Exists(backup) || Hashes.OfFile(backup) + ".bak" != file.Backup))
                throw new IOException("Original map backup missing or changed. No files removed.");
            if (File.Exists(target))
            {
                string current = Hashes.OfFile(target);
                bool restored = backup != null && File.Exists(backup) && Hashes.OfFile(backup) == current;
                if (current != file.Sha256 && !restored)
                {
                    problems.Add(file.Path + ": changed since PinParty installed it, so it was left in place.");
                    backup = null; // Keep the saved copy too. The player may want it.
                }
                else if (!restored) File.Delete(target);
            }
            if (backup != null && File.Exists(backup))
            {
                if (!File.Exists(target)) File.Copy(backup, target);
                File.Delete(backup);
            }
            record.Files.Remove(file);
            Save(edition, record);
        }

        ContentReport Report(Edition edition, string gameFolder, List<string> problems)
        {
            var report = new ContentReport();
            report.Problems.AddRange(problems);
            var good = new HashSet<string>();
            foreach (var c in manifest.Components.Where(c => c.Editions.Contains(edition.Id)))
                if (c.Files.All(f => Matches(f, gameFolder))) good.Add(c.Id);
                else if (!c.Files.Any(f => problems.Any(p => p.StartsWith(f.Path + ":")))) report.Problems.Add(c.Name + ": files are missing or changed. Choose Repair.");
            // A component whose dependency failed is not usable either.
            while (good.RemoveWhere(id => manifest.Components.First(c => c.Id == id).Requires.Any(r => !good.Contains(r))) > 0) { }
            foreach (var id in good) report.Components[id] = manifest.Components.First(c => c.Id == id).Version;
            return report;
        }

        bool Matches(ComponentFile file, string gameFolder)
        {
            try
            {
                string path = file.Root == "app" ? Path.Combine(appFolder, file.Path) : Target(gameFolder, file.Path);
                return File.Exists(path) && Hashes.OfFile(path) == file.Sha256;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return false; }
        }

        IEnumerable<ComponentFile> GameFiles(Edition edition) =>
            manifest.Components.Where(c => c.Editions.Contains(edition.Id)).SelectMany(c => c.Files).Where(f => f.Root == "game");

        static string Target(string gameFolder, string relative)
        {
            string root = Path.GetFullPath(gameFolder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new IOException("File location not allowed.");
            foreach (var path in new[] { Path.GetDirectoryName(full), full })
                if ((File.Exists(path) || Directory.Exists(path)) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("This is a linked folder or file, which PinParty does not change.");
            return full;
        }

        static void Attempt(List<string> problems, string path, Action action)
        {
            try { action(); }
            catch (UnauthorizedAccessException) { problems.Add(path + ": Windows did not allow the change. Close the game and try again."); }
            catch (IOException e) { problems.Add(path + ": " + e.Message); }
        }

        static bool SamePath(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        string BackupFolder(Edition edition) => Path.Combine(dataFolder, "backups", edition.Id);
        string RecordPath(Edition edition) => Path.Combine(dataFolder, edition.Id + ".installed.json");

        string SaveBackup(Edition edition, string target, string hash)
        {
            Directory.CreateDirectory(BackupFolder(edition));
            string name = hash + ".bak";
            File.Copy(target, Path.Combine(BackupFolder(edition), name), true);
            return name;
        }

        FolderRecord Load(Edition edition)
        {
            string path = RecordPath(edition);
            if (!File.Exists(path)) return null;
            var record = Json.Read<FolderRecord>(File.ReadAllText(path));
            if (record.Folder == null || record.Files == null || record.Files.Any(f =>
                !Regex.IsMatch(f?.Path ?? "", @"^levelpacks/[A-Za-z0-9][A-Za-z0-9 _-]*\.pak\z") ||
                !Hashes.IsValid(f.Sha256) ||
                (f.Backup != null && !Regex.IsMatch(f.Backup, @"^[a-f0-9]{64}\.bak\z")))) throw new InvalidDataException("The file is damaged.");
            return record;
        }

        void Save(Edition edition, FolderRecord record) => AtomicFile.Write(RecordPath(edition), Json.Write(record));
        void Delete(Edition edition) => File.Delete(RecordPath(edition));
    }

    public static class AtomicFile
    {
        public static void Write(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".new";
            File.WriteAllText(temp, text);
            if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
        }
    }
}
