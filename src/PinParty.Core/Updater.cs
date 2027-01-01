using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace PinParty.Core
{
    [DataContract]
    public sealed class UpdateState
    {
        /// <summary>A version the player rolled back from. It is not offered automatically again.</summary>
        [DataMember(Name = "skip", EmitDefaultValue = false)] public string Skip;
    }

    /// <summary>
    /// Finds and downloads approved releases. GitHub's "latest" address only ever points at a published,
    /// non-preview release, so drafts and previews never reach players.
    /// </summary>
    public sealed class Updater
    {
        public const string Feed = "https://github.com/Jugaddict/PinParty-Launcher/releases/";
        const long MaxInstaller = 200L * 1024 * 1024;
        readonly HttpClient http;
        readonly string dataFolder;
        readonly SemVer current;

        public Updater(HttpClient http, string dataFolder, string currentVersion)
        {
            this.http = http;
            this.dataFolder = dataFolder;
            current = SemVer.Parse(currentVersion);
        }

        string InstallerFolder => Path.Combine(dataFolder, "installers");
        string StatePath => Path.Combine(dataFolder, "update.json");

        /// <summary>Returns the newer approved release, or null when this version is current or none is published.</summary>
        public async Task<Manifest> Check(bool includeSkipped, CancellationToken cancel)
        {
            string json;
            using (var response = await http.GetAsync(Feed + "latest/download/release.json", cancel).ConfigureAwait(false))
            {
                if (response.StatusCode == HttpStatusCode.NotFound) return null;
                response.EnsureSuccessStatusCode();
                json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            }
            var release = Manifest.Parse(json);
            var version = SemVer.Parse(release.Version);
            if (release.Installer == null || version.IsPrerelease || version.CompareTo(current) <= 0) return null;
            if (!includeSkipped && LoadState().Skip == release.Version) return null;
            return release;
        }

        /// <summary>Downloads the installer and returns its path once its size and SHA-256 match the release.</summary>
        public async Task<string> Download(Manifest release, CancellationToken cancel)
        {
            var asset = release.Installer;
            if (asset.Size > MaxInstaller) throw new InvalidDataException("The update is larger than expected.");
            Directory.CreateDirectory(InstallerFolder);
            string target = Path.Combine(InstallerFolder, asset.Name), temp = target + ".part";
            if (File.Exists(target) && Hashes.OfFile(target) == asset.Sha256) return target;
            try
            {
                var url = Feed + "download/v" + release.Version + "/" + asset.Name;
                using (var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false))
                {
                    response.EnsureSuccessStatusCode();
                    using (var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (var output = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        var buffer = new byte[81920];
                        long total = 0;
                        int read;
                        while ((read = await input.ReadAsync(buffer, 0, buffer.Length, cancel).ConfigureAwait(false)) > 0)
                        {
                            if ((total += read) > asset.Size) throw new InvalidDataException("The update did not match its published size.");
                            output.Write(buffer, 0, read);
                        }
                    }
                }
                if (Hashes.OfFile(temp) != asset.Sha256) throw new InvalidDataException("The update did not match its published hash, so it was not installed.");
                if (File.Exists(target)) File.Delete(target);
                File.Move(temp, target);
                return target;
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        /// <summary>
        /// Remembers the installer of the version now running, and keeps only it and the one before it.
        /// The setup program saves a copy of itself here so rollback works without a download.
        /// </summary>
        public void RememberInstalled()
        {
            string mine = Path.Combine(InstallerFolder, FileFor(current));
            if (!File.Exists(mine)) return;
            AtomicFile.Write(mine + ".sha256", Hashes.OfFile(mine));
            string previous = PreviousInstaller();
            foreach (var file in Directory.GetFiles(InstallerFolder, "PinPartySetup-*.exe"))
                if (file != mine && file != previous) { File.Delete(file); File.Delete(file + ".sha256"); }
        }

        /// <summary>The newest saved installer older than this version whose recorded hash still matches, or null.</summary>
        public string PreviousInstaller()
        {
            if (!Directory.Exists(InstallerFolder)) return null;
            return Directory.GetFiles(InstallerFolder, "PinPartySetup-*.exe")
                .Select(path => new { path, version = VersionOf(path) })
                .Where(x => x.version != null && x.version.CompareTo(current) < 0 && File.Exists(x.path + ".sha256"))
                .OrderByDescending(x => x.version)
                .Where(x => File.ReadAllText(x.path + ".sha256").Trim() == Hashes.OfFile(x.path))
                .Select(x => x.path).FirstOrDefault();
        }

        public void SkipCurrentVersion(string currentVersion) => AtomicFile.Write(StatePath, Json.Write(new UpdateState { Skip = currentVersion }));

        UpdateState LoadState()
        {
            try { return File.Exists(StatePath) ? Json.Read<UpdateState>(File.ReadAllText(StatePath)) : new UpdateState(); }
            catch (Exception e) when (e is InvalidDataException || e is IOException) { return new UpdateState(); }
        }

        string FileFor(SemVer version) => Directory.Exists(InstallerFolder)
            ? Directory.GetFiles(InstallerFolder, "PinPartySetup-*.exe").Where(p => VersionOf(p)?.CompareTo(version) == 0).Select(Path.GetFileName).FirstOrDefault() ?? "none"
            : "none";

        static SemVer VersionOf(string path)
        {
            SemVer.TryParse(Path.GetFileNameWithoutExtension(path).Substring("PinPartySetup-".Length), out var version);
            return version;
        }
    }
}
