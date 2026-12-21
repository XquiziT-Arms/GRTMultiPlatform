// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using TestSupport;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>GRT's database text holds JSON escapes such as "Berry\u0027s Bullets"; every list, entry, load,
/// plain file and user file now shows and saves the real character, and names typed with an apostrophe keep it.</summary>
public sealed class JsonEscapeTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("grt245-").FullName;
    public void Dispose() => Directory.Delete(_tmp, recursive: true);

    const string Escaped = "Berry\\u0027s Bullets";
    const string Shown = "Berry's Bullets";

    const string Rows =
        "INSERT INTO projectile(id,mname,pname,lotid,caliber,gdia,glen,gmass,mode) VALUES" +
        "(7,'Berry\\u0027s Bullets','Plated RN \\u0026 HP','','.355',9.03,15.0,124,'');" +
        "INSERT INTO propellant(id,mname,pname,lotid,mode) VALUES(1,'Hodgdon','H4831','','');" +
        "INSERT INTO caliber(id,cipname,altname,standard,mode) VALUES(1,'9 mm Luger','','CIP','');";

    ReloadingDb Db() => ReloadingDb.Open(GrtTestDb.Create(_tmp, Rows));

    [Theory]
    [InlineData("Berry\\u0027s Bullets", "Berry's Bullets")]
    [InlineData("A \\u0026 B \\u003Cx\\u003E", "A & B <x>")]
    [InlineData("M\\u00FCller", "Müller")]
    [InlineData("no escapes", "no escapes")]
    [InlineData("C:\\users\\x", "C:\\users\\x")]          // not 4 hex digits: kept
    [InlineData("\\u0022q\\u0022 \\u005C \\u000A", "\\u0022q\\u0022 \\u005C \\u000A")]   // quote, backslash, control: kept
    [InlineData("end \\u00", "end \\u00")]
    public void Decode_TurnsJsonEscapesIntoTheirCharacters(string text, string expected) =>
        Assert.Equal(expected, JsonEscapes.Decode(text));

    [Fact]
    public void DatabaseList_EntryAndLoad_ShowTheApostrophe()
    {
        using var db = Db();
        var item = db.Search("projectile", "").Single();
        Assert.Equal(Shown, item.Maker);
        Assert.Equal("Plated RN & HP", item.Name);
        Assert.Equal(Shown, db.Search("projectile", "berry's").Single().Maker);
        Assert.Equal(Shown, db.Entry("projectile", 7).Get("mname"));

        var doc = LoadDocument.CreateNew();
        db.Apply("projectile", 7, doc);
        Assert.Equal(Shown, doc.Get("projectile", "mname"));
        var path = Path.Combine(_tmp, "berry.grtload");
        GrtLoadFile.Save(doc, path);
        Assert.DoesNotContain("u0027", File.ReadAllText(path));
        Assert.Equal(Shown, GrtLoadFile.Open(path).Get("projectile", "mname"));
    }

    [Fact]
    public void PlainDatabaseFiles_SaveAndReadTheApostrophe()
    {
        using var db = Db();
        var folder = Path.Combine(_tmp, "Database");
        db.SavePlainFiles(folder, cancel: TestContext.Current.CancellationToken);
        Assert.DoesNotContain("u0027", File.ReadAllText(Path.Combine(folder, "projectile.xml")));
        using var plain = ReloadingDb.Open(folder);
        Assert.Equal(Shown, plain.Search("projectile", "").Single().Maker);
    }

    [Fact]
    public void UserFile_OldEscapedEntryShowsApostrophe_TypedApostropheKeptOnSaveAndReload()
    {
        var folder = Path.Combine(_tmp, "user");
        var user = new UserDb(folder);
        user.Add("projectile", DbEntry.Blank("projectile").With("mname", Escaped).With("pname", "Old").With("caliber", ".355"));
        user.Add("projectile", DbEntry.Blank("projectile").With("mname", "O'Brien's").With("pname", "Typed").With("caliber", ".355"));

        var again = new UserDb(folder);
        var makers = again.Search("projectile", "").ToDictionary(i => i.Name, i => i.Maker);
        Assert.Equal(Shown, makers["Old"]);
        Assert.Equal("O'Brien's", makers["Typed"]);
        Assert.Equal("Old", again.Search("projectile", "berry's").Single().Name);
    }

    [Fact]
    public void OldLoadFile_WithEscapedMaker_ShowsTheApostrophe()
    {
        var doc = LoadDocument.CreateNew();
        doc.Set("projectile", "mname", Escaped);
        Assert.Equal(Shown, doc.Get("projectile", "mname"));
    }
}
