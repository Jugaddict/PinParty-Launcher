using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PinParty.Core;
using Xunit;

public abstract class TempFolder : IDisposable
{
    protected readonly string Root = Path.Combine(Path.GetTempPath(), "pinparty-test-" + Guid.NewGuid().ToString("N"));
    protected TempFolder() => Directory.CreateDirectory(Root);
    public void Dispose() => Directory.Delete(Root, true);
    protected string Put(string relative, string text)
    {
        var path = Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, text);
        return path;
    }
    protected string At(string relative) => Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));
    protected static string Hash(string text) => Hashes.Of(new MemoryStream(Encoding.UTF8.GetBytes(text)));
}

public class SteamTests : TempFolder
{
    void Game(string library, Edition e, string dir)
    {
        Put($"{library}/steamapps/appmanifest_{e.AppId}.acf", $"\"AppState\"\n{{\n\t\"appid\"\t\"{e.AppId}\"\n\t\"installdir\"\t\"{dir}\"\n}}");
        Put($"{library}/steamapps/common/{dir}/{e.Exe}", "exe");
    }
    static string Escape(string path) => path.Replace("\\", "\\\\");

    [Fact]
    public void FindsEachGameInItsOwnLibrary()
    {
        Game("steam", Edition.Deluxe, "Peggle Deluxe");
        Game("second", Edition.Nights, "Peggle Nights");
        Put("steam/steamapps/libraryfolders.vdf", $"\"libraryfolders\"\n{{\n\"contentstatsid\" \"-1\"\n\"0\"\n{{\n\"path\" \"{Escape(At("steam"))}\"\n\"apps\" {{ \"3480\" \"1\" }}\n}}\n\"1\"\n{{\n\"path\" \"{Escape(At("second"))}\"\n}}\n}}");
        var libraries = Steam.Libraries(new[] { null, "", At("steam"), At("steam") });
        Assert.Equal(2, libraries.Count);
        Assert.Equal(At("steam/steamapps/common/Peggle Deluxe"), Steam.FindGame(Edition.Deluxe, libraries));
        Assert.Equal(At("second/steamapps/common/Peggle Nights"), Steam.FindGame(Edition.Nights, libraries));
    }

    [Fact]
    public void ReadsOldLibraryFormat()
    {
        Game("second", Edition.Nights, "Peggle Nights");
        Put("steam/steamapps/libraryfolders.vdf", $"\"LibraryFolders\" {{ \"1\" \"{Escape(At("second"))}\" }}");
        Assert.NotNull(Steam.FindGame(Edition.Nights, Steam.Libraries(new[] { At("steam") })));
    }

    [Fact]
    public void MissingGameAndDamagedFilesAreNotErrors()
    {
        Put("steam/steamapps/libraryfolders.vdf", "\"libraryfolders\" { \"1\" {");
        Put("steam/steamapps/appmanifest_3540.acf", "\"AppState\" { \"installdir\" \"..\" }");
        var libraries = Steam.Libraries(new[] { At("steam"), At("nowhere") });
        Assert.All(Edition.All, e => Assert.Null(Steam.FindGame(e, libraries)));
    }

    [Fact]
    public void UninstalledGameWithLeftoverManifestIsNotFound()
    {
        Put("steam/steamapps/appmanifest_3540.acf", "\"AppState\" { \"installdir\" \"Peggle Nights\" }");
        Assert.Null(Steam.FindGame(Edition.Nights, Steam.Libraries(new[] { At("steam") })));
    }
}

public class ContentTests : TempFolder
{
    const string Pak = "game/levelpacks/Moonfall.pak";
    public ContentTests()
    {
        Put("game/PeggleNights.exe", "exe");
        Put("game/levelpacks/Theirs.pak", "their map");
        Put("game/userdata/profile.dat", "save");
        Put("game/mods/Other.dll", "their mod");
    }

    static Component Map(string text, params string[] previous) => new Component
    {
        Id = "shrine", Name = "Shrine", Version = "1.0.0", Kind = "map", Editions = new List<string> { "nights" },
        Files = new List<ComponentFile> { new ComponentFile { Root = "game", Path = "levelpacks/Moonfall.pak", Sha256 = Hash(text), Size = 1, Previous = previous.Select(Hash).ToList() } }
    };

    /// <summary>Simulates an app version whose shipped map has the given contents.</summary>
    ContentInstaller App(string text, params Component[] components)
    {
        if (text != null) Put("app/content/nights/Moonfall.pak", text);
        var m = new Manifest { Schema = 1, Version = "1.0.0", MinVersion = "1.0.0", Components = components.ToList() };
        return new ContentInstaller(Manifest.Parse(Json.Write(m)), At("app"), At("data"));
    }
    ContentReport Apply(ContentInstaller i) => i.Apply(Edition.Nights, At("game"));
    string Snapshot() => string.Join("|", Directory.GetFiles(At("game"), "*", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal).Select(f => f + "=" + File.ReadAllText(f)));

    [Fact]
    public void InstallThenRemoveLeavesGameAsItWas()
    {
        var before = Snapshot();
        var app = App("v1", Map("v1"));
        var report = Apply(app);
        Assert.True(report.Ready);
        Assert.Equal("1.0.0", report.Components["shrine"]);
        Assert.Equal("v1", File.ReadAllText(At(Pak)));
        Assert.Empty(app.Remove(Edition.Nights));
        Assert.Equal(before, Snapshot());
        Assert.False(File.Exists(At("data/nights.installed.json")));
    }

    [Fact]
    public void RepairsMissingFileAndVerifyChangesNothing()
    {
        var app = App("v1", Map("v1"));
        Apply(app);
        File.Delete(At(Pak));
        Assert.False(app.Verify(Edition.Nights, At("game")).Ready);
        Assert.False(File.Exists(At(Pak)));
        Assert.True(Apply(app).Ready);
        Assert.True(File.Exists(At(Pak)));
    }

    [Fact]
    public void UpdatesAndRollsBackItsOwnFile()
    {
        Apply(App("v1", Map("v1")));
        Assert.True(Apply(App("v2", Map("v2"))).Ready);
        Assert.Equal("v2", File.ReadAllText(At(Pak)));
        Assert.True(Apply(App("v1", Map("v1"))).Ready);
        Assert.Equal("v1", File.ReadAllText(At(Pak)));
    }

    [Fact]
    public void KeepsUnknownFileOnInstallAndRemove()
    {
        Put(Pak, "player's own");
        var app = App("v1", Map("v1"));
        var report = Apply(app);
        Assert.Contains("left alone", Assert.Single(report.Problems));
        Assert.Empty(report.Components);
        app.Remove(Edition.Nights);
        Assert.Equal("player's own", File.ReadAllText(At(Pak)));
    }

    [Fact]
    public void MatchingFileInstalledByAnotherToolIsUsedButNeverRemoved()
    {
        Put(Pak, "v1");
        var app = App("v1", Map("v1"));
        Assert.True(Apply(app).Ready);
        app.Remove(Edition.Nights);
        Assert.Equal("v1", File.ReadAllText(At(Pak)));
    }

    [Fact]
    public void DamagedBackupDoesNotDestroyInstalledMap()
    {
        Put(Pak, "v0");
        var app = App("v1", Map("v1", "v0"));
        Assert.True(Apply(app).Ready);
        Put("data/backups/nights/" + Hash("v0") + ".bak", "changed");
        Assert.Single(app.Remove(Edition.Nights));
        Assert.Equal("v1", File.ReadAllText(At(Pak)));
    }

    [Fact]
    public void RejectNonMapRemoval()
    {
        var app = App("v1", Map("v1"));
        Apply(app);
        const string path = "data/nights.installed.json";
        Put(path, File.ReadAllText(At(path)).Replace("Moonfall.pak","Moonfall.dll"));
        Assert.Throws<InvalidDataException>(() => app.Remove(Edition.Nights));
        Assert.True(File.Exists(At(Pak)));
    }

    [Fact]
    public void KnownOlderFileIsReplacedThenRestored()
    {
        Put(Pak, "v0");
        var app = App("v1", Map("v1", "v0"));
        Assert.True(Apply(app).Ready);
        Assert.Equal("v1", File.ReadAllText(At(Pak)));
        app.Remove(Edition.Nights);
        Assert.Equal("v0", File.ReadAllText(At(Pak)));
    }

    [Fact]
    public void FileEditedAfterInstallIsKept()
    {
        var app = App("v1", Map("v1"));
        Apply(app);
        Put(Pak, "edited");
        Assert.False(Apply(app).Ready);
        Assert.Contains("left in place", Assert.Single(app.Remove(Edition.Nights)));
        Assert.Equal("edited", File.ReadAllText(At(Pak)));
    }

    [Fact]
    public void RecoversWhenStoppedBetweenRecordAndWrite()
    {
        // The record is saved before the file is moved into place.
        var app = App("v1", Map("v1"));
        Apply(app);
        File.Delete(At(Pak));
        Assert.Empty(app.Remove(Edition.Nights));
        // Stopped after an update replaced the file but before the record was saved.
        Apply(App("v1", Map("v1")));
        Put(Pak, "v2");
        var next = App("v2", Map("v2"));
        Assert.True(Apply(next).Ready);
        next.Remove(Edition.Nights);
        Assert.False(File.Exists(At(Pak)));
    }

    [Fact]
    public void DroppedComponentIsRemovedByNextVersion()
    {
        Apply(App("v1", Map("v1")));
        Assert.True(Apply(App(null)).Ready);
        Assert.False(File.Exists(At(Pak)));
        Assert.True(File.Exists(At("game/levelpacks/Theirs.pak")));
    }

    [Fact]
    public void DamagedShippedFileIsNotInstalled()
    {
        var report = Apply(App("tampered", Map("v1")));
        Assert.False(report.Ready);
        Assert.False(File.Exists(At(Pak)));
    }

    [Fact]
    public void MovedGameIsCleanedAtTheOldPlace()
    {
        var app = App("v1", Map("v1"));
        Apply(app);
        Put("moved/PeggleNights.exe", "exe");
        Assert.True(app.Apply(Edition.Nights, At("moved")).Ready);
        Assert.False(File.Exists(At(Pak)));
        Assert.True(File.Exists(At("moved/levelpacks/Moonfall.pak")));
    }

    [Fact]
    public void SignedBundleContentsMoveTogetherAndPreserveUserFiles()
    {
        var bridge = new Component { Id = "bridge", Name = "Connection", Version = "1.0.0", Kind = "integration", Editions = new List<string> { "nights" },
            Files = new List<ComponentFile> { new ComponentFile { Root = "app", Path = "Bridge.dll", Sha256 = Hash("one"), Size = 3 } } };
        var akari = new Component { Id = "akari", Name = "Mini Akari", Version = "0.8.1", Kind = "character", Editions = new List<string> { "nights" }, Requires = new List<string> { "bridge" } };
        Put(Pak + ".pinparty-new", "player data");
        string before = Snapshot();
        Put("app/Bridge.dll", "one");
        var first = App("a", Map("a"), bridge, akari);
        Assert.Equal("0.8.1", Apply(first).Components["akari"]);
        akari.Version = "0.8.2";
        bridge.Files[0].Sha256 = Hash("two");
        var second = App("b", Map("b", "a"), bridge, akari);
        Assert.False(second.Verify(Edition.Nights, At("game")).Components.ContainsKey("akari"));
        Assert.Equal("a", File.ReadAllText(At(Pak)));
        Put("app/Bridge.dll", "two");
        Assert.Equal("0.8.2", Apply(second).Components["akari"]);
        Assert.Equal("b", File.ReadAllText(At(Pak)));
        Assert.Empty(second.Remove(Edition.Nights));
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void ComponentNeedsItsDependency()
    {
        var bridge = new Component { Id = "bridge", Name = "Bridge", Version = "1.0.0", Kind = "integration", Editions = new List<string> { "nights", "deluxe" },
            Files = new List<ComponentFile> { new ComponentFile { Root = "app", Path = "Bridge.dll", Sha256 = Hash("dll"), Size = 1 } } };
        var hero = new Component { Id = "akari", Name = "Akari", Version = "1.0.0", Kind = "character", Editions = new List<string> { "nights" }, Requires = new List<string> { "bridge" } };
        var app = App(null, bridge, hero);
        Assert.Empty(Apply(app).Components);
        Put("app/Bridge.dll", "dll");
        Assert.Equal(new[] { "akari", "bridge" }, Apply(app).Components.Keys.OrderBy(x => x));
    }

    [Theory]
    [InlineData("levelpacks/../PeggleNights.exe")]
    [InlineData("levelpacks/evil.dll")]
    [InlineData("levelpacks/a/b.pak")]
    [InlineData("levelpacks/a.pak\n")]
    [InlineData("main.pak")]
    [InlineData("C:/x.pak")]
    public void ManifestCannotNameOtherGameFiles(string path)
    {
        var map = Map("v1");
        map.Files[0].Path = path;
        Assert.Throws<InvalidDataException>(() => App("v1", map));
    }
}

public class VersionTests
{
    [Fact]
    public void OrdersLikeSemVer()
    {
        var ordered = new[] { "0.9.9", "1.0.0-alpha", "1.0.0-alpha.1", "1.0.0-beta.2", "1.0.0-beta.11", "1.0.0-rc.1", "1.0.0", "1.0.10", "1.2.0", "10.0.0" };
        for (int i = 1; i < ordered.Length; i++)
            Assert.True(SemVer.Parse(ordered[i - 1]).CompareTo(SemVer.Parse(ordered[i])) < 0, ordered[i]);
        foreach (var bad in new[] { "1.0", "v1.0.0", "01.0.0", "1.0.0 ", "1.0.0\n", "", null }) Assert.False(SemVer.TryParse(bad, out _));
    }
}
