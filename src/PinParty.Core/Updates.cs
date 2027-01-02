using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace PinParty.Core
{
    [DataContract]
    public sealed class Catalog
    {
        [DataMember] public Pack[] packs;
        [DataMember] public Character[] characters;
        [DataMember] public Compatibility companion;
    }
    [DataContract] public sealed class Compatibility { [DataMember] public string minVersion; [DataMember] public int protocol; }
    [DataContract] public sealed class Character
    {
        [DataMember] public string id, name, version;
        [DataMember] public bool custom;
    }
    [DataContract] public sealed class Pack
    {
        [DataMember] public string id, game, file, version, sha256, url;
    }
    [DataContract] public sealed class Release
    {
        [DataMember] public string tag_name;
        [DataMember] public bool draft, prerelease;
        [DataMember] public Asset[] assets;
    }
    [DataContract] public sealed class Asset { [DataMember] public string name; }

    public static class Updates
    {
        public const string Source = "https://raw.githubusercontent.com/Jugaddict/PinParty-Launcher/stable/docs/packs/";
        public const int Limit = 12 * 1024 * 1024;
        public static string NewRelease(string json, string current)
        {
            var r = Json.Read<Release>(json);
            var tag = r.tag_name ?? "";
            var v = tag.StartsWith("v", StringComparison.Ordinal) ? tag.Substring(1) : tag;
            if (r.draft || r.prerelease || !SemVer.TryParse(v, out var version) || version.IsPrerelease ||
                version.CompareTo(SemVer.Parse(current)) <= 0 || r.assets == null ||
                !r.assets.Any(a => a?.name == "PinParty-" + v + ".zip") ||
                !r.assets.Any(a => a?.name == "SHA256SUMS.txt")) return null;
            return v;
        }

        public static string Characters(Catalog catalog, Manifest installed)
        {
            if (catalog.characters == null) throw new InvalidDataException("Missing roster.");
            return string.Join(", ", catalog.characters.Where(c => c?.custom == true &&
                Regex.IsMatch(c.name ?? "", @"^[\p{L}0-9 .'-]{1,40}\z") &&
                SemVer.TryParse(c.version, out var v) && !v.IsPrerelease &&
                !installed.Components.Any(i => i.Kind == "character" && i.Id == c.id &&
                    SemVer.Parse(i.Version).CompareTo(v) >= 0)).Select(c => c.name).Distinct());
        }

        static string Index(string data, Component c) => Path.Combine(data, "maps", c.Id + ".json");
        public static string Cached(string data, string hash) => Path.Combine(data, "maps", hash + ".pak");

        // Only upgrade a location and edition already defined by the local ZIP.
        // Never use remote paths, dependencies, previous hashes or executable files.
        static bool Newer(Component c, Pack p)
        {
            if (c.Files.Count != 1 || c.Files[0].Root != "game" || c.Editions.Count != 1 ||
                p.id != c.Id || p.game != c.Editions[0] || p.file != Path.GetFileName(c.Files[0].Path) ||
                p.url != Source + p.file || !Hashes.IsValid(p.sha256) ||
                !SemVer.TryParse(p.version, out var v) || v.IsPrerelease)
                throw new InvalidDataException("Invalid map metadata.");
            int order = v.CompareTo(SemVer.Parse(c.Version));
            if (order == 0 && p.sha256 != c.Files[0].Sha256)
                throw new InvalidDataException("Map changed without a version increase.");
            return order > 0;
        }

        public static Manifest Load(Manifest bundled, string data)
        {
            var active = Manifest.Parse(Json.Write(bundled));
            foreach (var c in active.Components.Where(m => m.Kind == "map"))
            {
                var index = Index(data, c);
                if (!File.Exists(index)) continue;
                var p = Json.Read<Pack>(File.ReadAllText(index));
                if (!Newer(c, p)) continue;
                c.Version = p.version;
                c.Files[0].Sha256 = p.sha256;
                var file = new FileInfo(Cached(data, p.sha256));
                c.Files[0].Size = file.Exists ? file.Length : 0;
            }
            return active;
        }

        public static async Task<bool> Sync(Manifest bundled, string data, Catalog catalog, Func<string,Task<byte[]>> get)
        {
            if (catalog.packs == null || catalog.companion?.protocol != 1 ||
                !SemVer.TryParse(catalog.companion.minVersion, out var min) ||
                min.CompareTo(SemVer.Parse(bundled.Version)) > 0)
                throw new InvalidDataException("Check the app version before updating maps.");
            bool changed = false;
            foreach (var c in Load(bundled, data).Components.Where(m => m.Kind == "map"))
            {
                var matches = catalog.packs.Where(p => p?.id == c.Id).ToList();
                if (matches.Count == 0) continue;
                if (matches.Count > 1) throw new InvalidDataException("Duplicate map.");
                var p = matches[0];
                bool newer = Newer(c, p);
                var target = Cached(data, p.sha256);
                if (!newer && (p.version != c.Version || !File.Exists(Index(data, c)) ||
                    (File.Exists(target) && Hashes.OfFile(target) == p.sha256))) continue;
                var bytes = await get(Source + p.file).ConfigureAwait(false);
                if (bytes.Length == 0 || bytes.Length > Limit || Hashes.Of(new MemoryStream(bytes)) != p.sha256)
                    throw new InvalidDataException("Map verification failed.");
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                string temp = target + "." + Guid.NewGuid().ToString("N");
                try
                {
                    File.WriteAllBytes(temp, bytes);
                    if (File.Exists(target)) File.Replace(temp, target, null); else File.Move(temp, target);
                    AtomicFile.Write(Index(data, c), Json.Write(p));
                    changed = true;
                }
                finally { File.Delete(temp); }
            }
            return changed;
        }
    }
}
