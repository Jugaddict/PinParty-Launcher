using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace PinParty.Core
{
    [DataContract]
    public sealed class ComponentFile
    {
        /// <summary>"game" files go into the game folder. "app" files ship beside PinParty.exe and are only verified.</summary>
        [DataMember(Name = "root")] public string Root;
        [DataMember(Name = "path")] public string Path;
        [DataMember(Name = "sha256")] public string Sha256;
        [DataMember(Name = "size")] public long Size;
        /// <summary>Hashes of earlier published versions that may be replaced.</summary>
        [DataMember(Name = "previous")] public List<string> Previous;
    }

    [DataContract]
    public sealed class Component
    {
        [DataMember(Name = "id")] public string Id;
        [DataMember(Name = "name")] public string Name;
        [DataMember(Name = "version")] public string Version;
        [DataMember(Name = "kind")] public string Kind;
        [DataMember(Name = "editions")] public List<string> Editions;
        [DataMember(Name = "requires")] public List<string> Requires;
        [DataMember(Name = "description")] public string Description;
        [DataMember(Name = "files")] public List<ComponentFile> Files;
    }

    [DataContract]
    public sealed class InstallerAsset
    {
        [DataMember(Name = "name")] public string Name;
        [DataMember(Name = "sha256")] public string Sha256;
        [DataMember(Name = "size")] public long Size;
    }

    /// <summary>content.json ships with the app. release.json adds the installer entry and is published with the release.</summary>
    [DataContract]
    public sealed class Manifest
    {
        [DataMember(Name = "schema")] public int Schema;
        [DataMember(Name = "version")] public string Version;
        [DataMember(Name = "minVersion")] public string MinVersion;
        [DataMember(Name = "components")] public List<Component> Components;
        [DataMember(Name = "installer", EmitDefaultValue = false)] public InstallerAsset Installer;

        static readonly Regex Id = new Regex(@"^[a-z0-9]+(-[a-z0-9]+)*\z");
        // Game files are limited to level packs. No release can write anything else into a game folder.
        static readonly Regex GamePath = new Regex(@"^levelpacks/[A-Za-z0-9][A-Za-z0-9 _-]*\.pak\z");
        static readonly Regex AppPath = new Regex(@"^[A-Za-z0-9][A-Za-z0-9._-]*\z");
        static readonly Regex InstallerName = new Regex(@"^PinPartySetup-[0-9A-Za-z.-]+\.exe\z");

        public static Manifest Parse(string json)
        {
            var manifest = Json.Read<Manifest>(json);
            manifest.Validate();
            return manifest;
        }

        void Validate()
        {
            Require(Schema == 1, "This release uses a format this version cannot read.");
            Require(SemVer.TryParse(Version, out _) && SemVer.TryParse(MinVersion, out _), "Invalid release version.");
            Require(Components != null, "No components listed.");
            var ids = new HashSet<string>();
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in Components)
            {
                Require(c?.Id != null && Id.IsMatch(c.Id) && ids.Add(c.Id), "Invalid or repeated component id.");
                Require(SemVer.TryParse(c.Version, out _), c.Id + ": invalid version.");
                Require(!string.IsNullOrWhiteSpace(c.Name), c.Id + ": no name.");
                Require(c.Kind == "map" || c.Kind == "character" || c.Kind == "integration", c.Id + ": unknown kind.");
                Require(c.Editions?.Count > 0 && c.Editions.All(e => Edition.Find(e) != null), c.Id + ": unknown edition.");
                c.Requires = c.Requires ?? new List<string>();
                c.Files = c.Files ?? new List<ComponentFile>();
                foreach (var f in c.Files)
                {
                    Require(f?.Path != null && ((f.Root == "game" && GamePath.IsMatch(f.Path)) || (f.Root == "app" && AppPath.IsMatch(f.Path))), c.Id + ": file location not allowed.");
                    f.Previous = f.Previous ?? new List<string>();
                    Require(Hashes.IsValid(f.Sha256) && f.Previous.All(Hashes.IsValid) && f.Size > 0, c.Id + ": invalid file hash or size.");
                    foreach (var e in c.Editions) Require(paths.Add(e + "/" + f.Root + "/" + f.Path), c.Id + ": file listed twice.");
                }
            }
            foreach (var c in Components)
                Require(c.Requires.All(r => Components.Any(o => o.Id == r && c.Editions.All(o.Editions.Contains))), c.Id + ": missing dependency.");
            if (Installer != null)
                Require(Installer.Name != null && InstallerName.IsMatch(Installer.Name) && Hashes.IsValid(Installer.Sha256) && Installer.Size > 0, "Invalid installer entry.");
        }

        static void Require(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    }

    public static class Hashes
    {
        static readonly Regex Valid = new Regex(@"^[0-9a-f]{64}\z");
        public static bool IsValid(string hash) => hash != null && Valid.IsMatch(hash);
        public static string OfFile(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) return Of(stream);
        }
        public static string Of(Stream stream)
        {
            using (var sha = SHA256.Create()) return string.Concat(sha.ComputeHash(stream).Select(b => b.ToString("x2")));
        }
    }

    public static class Errors
    {
        /// <summary>File, permission and damaged-data problems that can happen on any PC and deserve a message, not a crash.</summary>
        public static bool IsFileProblem(Exception e) => e is IOException || e is UnauthorizedAccessException || e is InvalidDataException;
    }

    public static class Json
    {
        public static T Read<T>(string json) where T : class
        {
            try
            {
                using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                    return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream) ?? throw new InvalidDataException("Empty file.");
            }
            catch (SerializationException e) { throw new InvalidDataException("The file is damaged.", e); }
        }

        public static string Write<T>(T value)
        {
            using (var stream = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(T)).WriteObject(stream, value);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }
    }

    /// <summary>Semantic version ordering, including pre-release labels.</summary>
    public sealed class SemVer : IComparable<SemVer>
    {
        static readonly Regex Pattern = new Regex(@"^(0|[1-9]\d{0,8})\.(0|[1-9]\d{0,8})\.(0|[1-9]\d{0,8})(?:-([0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?\z");
        readonly int[] numbers;
        readonly string[] labels;
        SemVer(int[] numbers, string[] labels) { this.numbers = numbers; this.labels = labels; }
        public bool IsPrerelease => labels.Length > 0;

        public static bool TryParse(string text, out SemVer version)
        {
            var m = Pattern.Match(text ?? "");
            version = m.Success ? new SemVer(new[] { int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value) },
                m.Groups[4].Success ? m.Groups[4].Value.Split('.') : new string[0]) : null;
            return m.Success;
        }
        public static SemVer Parse(string text) => TryParse(text, out var v) ? v : throw new FormatException("Invalid version.");

        public int CompareTo(SemVer other)
        {
            for (int i = 0; i < 3; i++) if (numbers[i] != other.numbers[i]) return numbers[i].CompareTo(other.numbers[i]);
            if (IsPrerelease != other.IsPrerelease) return IsPrerelease ? -1 : 1;
            for (int i = 0; i < Math.Min(labels.Length, other.labels.Length); i++)
            {
                bool a = int.TryParse(labels[i], out int x), b = int.TryParse(other.labels[i], out int y);
                int order = a && b ? x.CompareTo(y) : a != b ? (a ? -1 : 1) : string.CompareOrdinal(labels[i], other.labels[i]);
                if (order != 0) return order;
            }
            return labels.Length.CompareTo(other.labels.Length);
        }
    }
}
