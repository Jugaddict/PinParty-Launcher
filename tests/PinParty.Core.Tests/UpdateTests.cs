using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using PinParty.Core;
using Xunit;

public class UpdateTests : TempFolder
{
    Manifest Bundle() => Manifest.Parse(@"{""schema"":1,""version"":""1.0.0"",""minVersion"":""1.0.0"",""components"":[
        {""id"":""akari"",""kind"":""character"",""name"":""Akari"",""version"":""0.8.1"",""editions"":[""nights""]},
        {""id"":""moonfall"",""kind"":""map"",""name"":""Moonfall"",""version"":""1.0.0"",""editions"":[""nights""],
        ""files"":[{""path"":""levelpacks/Moonfall.pak"",""root"":""game"",""size"":3,""sha256"":""HASH""}]}]}".Replace("HASH",Hash("old")));
    Catalog Feed() => new Catalog {
        companion = new Compatibility { protocol = 1, minVersion = "1.0.0" },
        packs = new[] { new Pack { id="moonfall", game="nights", file="Moonfall.pak", url=Updates.Source+"Moonfall.pak", version="1.1.0", sha256=Hash("new") } }
    };
    static Task<byte[]> Fetch(string url)
    {
        Assert.Equal(Updates.Source+"Moonfall.pak", url);
        return Task.FromResult(Encoding.UTF8.GetBytes("new"));
    }

    [Fact] public async Task OfflineUpgradeAndRollbackProtection()
    {
        var b = Bundle();
        var f = Feed();
        var game = At("game");
        var e = Edition.Find("nights");
        Put("game/"+e.Exe,"exe");
        Put("content/nights/Moonfall.pak","old");
        new ContentInstaller(b,Root,Root).Apply(e, game);
        Assert.True(await Updates.Sync(b,Root,f,Fetch));
        Assert.False(await Updates.Sync(b,Root,f,_=>throw new Exception()));
        f.packs[0].version = "1.0.0";
        Assert.False(await Updates.Sync(b,Root,f,_=>throw new Exception()));
        var active = Updates.Load(Bundle(),Root);
        Assert.Equal("1.1.0",active.Components[1].Version);
        var installer = new ContentInstaller(active,Root,Root);
        installer.Apply(e,game);
        Assert.Equal("new",File.ReadAllText(At("game/levelpacks/Moonfall.pak")));
        installer.Remove(e);
        Assert.False(File.Exists(At("game/levelpacks/Moonfall.pak")));
    }

    [Fact] public async Task RejectBadHashBeforeActivation()
    {
        await Assert.ThrowsAsync<InvalidDataException>(()=> Updates.Sync(Bundle(),Root,Feed(),_=>Task.FromResult(new byte[1])));
        Assert.Equal("1.0.0",Updates.Load(Bundle(),Root).Components[1].Version);
    }

    [Theory]
    [InlineData("url")]
    [InlineData("file")]
    [InlineData("version")]
    [InlineData("game")]
    [InlineData("minimum")]
    public async Task RejectBeforeDownloading(string field)
    {
        var f = Feed();
        if(field=="url") f.packs[0].url="https://example.org/Moonfall.pak";
        if(field=="file") f.packs[0].file="../PinParty.exe";
        if(field=="version") f.packs[0].version="1.0.0";
        if(field=="game") f.packs[0].game="deluxe";
        if(field=="minimum") f.companion.minVersion="2.0.0";
        await Assert.ThrowsAsync<InvalidDataException>(()=>Updates.Sync(Bundle(),Root,f,_=>throw new Exception()));
    }

    [Fact] public void Notices()
    {
        var c = Json.Read<Catalog>(@"{""characters"":[{""custom"":true,""name"":""Akari"",""id"":""akari"",""version"":""0.8.1""},{""custom"":true,""name"":""Nova"",""id"":""nova"",""version"":""1.0.0""}]}");
        Assert.Equal("Nova",Updates.Characters(c,Bundle()));
        c.characters[0].version="0.9.0";
        Assert.Equal("Akari, Nova",Updates.Characters(c,Bundle()));
        var json = @"{""tag_name"":""v1.2.0"",""assets"":[{""name"":""PinParty-1.2.0.zip""},{""name"":""SHA256SUMS.txt""}]}";
        Assert.Equal("1.2.0",Updates.NewRelease(json,"1.0.0"));
        Assert.Null(Updates.NewRelease(json,"1.2.0"));
        Assert.Null(Updates.NewRelease(json.Replace(".zip",".exe"),"1.0.0"));
    }
}
