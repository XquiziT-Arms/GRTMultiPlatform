// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

/// <summary>"Is there a oops reversal command?" Each change on Gordon's side keeps its files as they
/// were, in Database/.gmp-undo; Undo puts the last change's files back.</summary>
public sealed class GordonsUndoTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("grtundo-").FullName;
    public void Dispose() => Directory.Delete(_tmp, recursive: true);

    static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 7, 7, 0xFF, 0xD9];
    static readonly DateTime When = new(2026, 11, 11, 9, 30, 0);

    string UserFolder => Path.Combine(_tmp, "user");
    string Folder => ReloadingDb.PlainFolder(UserFolder);
    string File_(string name) => Path.Combine(Folder, name);

    ReloadingDb PlainDb()
    {
        var file = TestSupport.GrtTestDb.Create(_tmp,
            "INSERT INTO caliber(id,cipname,standard,mode) VALUES(3,'.308 Win','CIP',''),(9,'.22 Creedmoor','SAAMI','');" +
            "INSERT INTO propellant(id,mname,pname,lotid,mode,Ba,imageUuid) VALUES(20,'Hodgdon','H4831','','',0.4369,''),(25,'Alliant','RL16','','',0.61,'');");
        using (var db = ReloadingDb.Open(file)) db.SavePlainFiles(Folder);
        var plain = ReloadingDb.Open(Folder);
        Assert.True(plain.Available, plain.Reason);
        return plain;
    }

    static UserEntry UserPowder(string name) => DbEntry.Blank("propellant").With("mname", "Mine").With("pname", name)
        .With("Ba", "0.5").With("mode", "userfile").With("cby", "grtuser");

    GordonsSide Side() => new(Folder, () => When);

    void Do(GordonsSide side, string what, string table, Action change)
    {
        using var step = side.Begin(what, table);
        try { change(); }
        finally { step.Commit(); }
    }

    [Fact]
    public void Delete_ThenUndo_PutsGordonsFileBackByteForByte_AndDropsTheStep()
    {
        using var db = PlainDb();
        var before = File.ReadAllBytes(File_("caliber.xml"));
        var side = Side();
        Assert.Null(side.History.Last);

        Do(side, "Delete: .22 Creedmoor", "caliber", () => side.Delete("caliber", [9]));
        db.ReloadFolder();
        Assert.Empty(db.SearchCalibers("Creedmoor"));

        var last = Assert.IsType<GordonsUndo.Change>(side.History.Last);
        Assert.Equal(("Delete: .22 Creedmoor", "caliber", When), (last.What, last.Table, last.When));
        Assert.Empty(side.History.ChangedSince());

        Assert.Equal(last, side.History.Undo());
        Assert.Equal(before, File.ReadAllBytes(File_("caliber.xml")));
        db.ReloadFolder();
        Assert.Single(db.SearchCalibers("Creedmoor"));
        Assert.Null(side.History.Last);
        Assert.Null(side.History.Undo());
    }

    [Fact]
    public void Steps_UndoNewestFirst_AcrossTables_AndSurviveANewInstance()
    {
        using var db = PlainDb();
        var caliber = File.ReadAllBytes(File_("caliber.xml"));
        var powder = File.ReadAllBytes(File_("propellant.xml"));
        var side = Side();
        Do(side, "one", "caliber", () => side.Delete("caliber", [3]));
        Do(side, "two", "propellant", () => side.Delete("propellant", [25]));
        Do(side, "three", "caliber", () => side.Delete("caliber", [9]));

        var later = new GordonsUndo(Folder);   // as after a restart
        Assert.Equal("three", later.Undo()!.What);
        Assert.Equal("two", later.Undo()!.What);
        Assert.Equal(powder, File.ReadAllBytes(File_("propellant.xml")));
        Assert.Equal("one", later.Undo()!.What);
        Assert.Equal(caliber, File.ReadAllBytes(File_("caliber.xml")));
        Assert.Null(later.Last);
    }

    [Fact]
    public void AStepThatChangedNothing_OrWasNeverCommitted_IsDropped()
    {
        using var db = PlainDb();
        var side = Side();
        Do(side, "nothing", "caliber", () => side.Delete("caliber", [12345]));   // no such id: the file is the same
        using (var step = side.Begin("failed", "caliber")) { }   // disposed without Commit

        Assert.Null(side.History.Last);
        Assert.Empty(Directory.GetDirectories(side.History.Folder));
    }

    [Fact]
    public void OnlyTheLastKeptStepsStay()
    {
        using var db = PlainDb();
        var side = Side();
        for (int i = 0; i < GordonsUndo.Kept + 3; i++)
        {
            var name = "P" + i;
            Do(side, name, "propellant", () => side.Add("propellant", [UserPowder(name)]));
        }

        Assert.Equal(GordonsUndo.Kept, Directory.GetDirectories(side.History.Folder).Length);
        Assert.Equal("P" + (GordonsUndo.Kept + 2), side.History.Last!.What);
        Do(side, "next", "propellant", () => side.Add("propellant", [UserPowder("next")]));   // numbers go on, never reused
        Assert.Equal("next", side.History.Last!.What);
    }

    [Fact]
    public void ChangedSince_NamesAFileChangedByHand_AndUndoStillPutsItBack()
    {
        using var db = PlainDb();
        var before = File.ReadAllBytes(File_("caliber.xml"));
        var side = Side();
        Do(side, "Delete", "caliber", () => side.Delete("caliber", [9]));
        File.AppendAllText(File_("caliber.xml"), "\n");

        Assert.Equal(["caliber.xml"], side.History.ChangedSince());
        side.History.Undo();
        Assert.Equal(before, File.ReadAllBytes(File_("caliber.xml")));
    }

    [Fact]
    public void Undo_DeletesAFileTheChangeMadeNew_AndPutsTheUserFileBackThroughTheUserDb()
    {
        using var db = PlainDb();
        var user = new UserDb(UserFolder);
        var mine = user.Add("propellant", PropellantPhoto.Set(UserPowder("Pic"), PropellantPhoto.Picture, "mine.jpg", Jpeg, When, "grtuser"));
        var uuid = mine.Get("imageUuid");
        var userFile = File.ReadAllBytes(user.PathOf("propellant"));
        var image = File.Exists(File_("image.xml")) ? File.ReadAllBytes(File_("image.xml")) : null;
        var changed = new List<string>();
        user.Changed += changed.Add;

        var side = Side();
        using (var step = side.Begin("Move: Pic", "propellant"))   // as Move does it
        {
            side.Add("propellant", [mine]);
            step.Keep(user.PathOf("propellant"));
            user.DeleteMany("propellant", [mine]);
            step.Commit();
        }
        var picture = File_(Path.Combine("pictures", uuid + ".jpg"));
        Assert.True(File.Exists(picture));
        Assert.Empty(user.Entries("propellant"));

        side.History.Undo(user);

        Assert.False(File.Exists(picture));   // there was none before the move
        Assert.Equal(image, File.Exists(File_("image.xml")) ? File.ReadAllBytes(File_("image.xml")) : null);
        Assert.Equal(userFile, File.ReadAllBytes(user.PathOf("propellant")));
        Assert.Equal("Pic", Assert.Single(user.Entries("propellant")).Get("pname"));   // not the cached empty list
        Assert.Contains("propellant", changed);
        db.ReloadFolder();
        Assert.Empty(db.SearchPropellants("Mine"));
    }

    /// <summary>A step folder a crash left without step.json (copies of the tables it kept) is deleted by
    /// the next commit once it is old; a recent one (perhaps another instance's step being written) stays.</summary>
    [Fact]
    public void Commit_DeletesAnOldStepFolderACrashLeft_KeepsARecentOne()
    {
        using var db = PlainDb();
        var side = Side();
        Do(side, "one", "caliber", () => side.Delete("caliber", [3]));

        var undo = Path.Combine(Folder, GordonsUndo.FolderName);
        string Dead(string name, TimeSpan age)
        {
            var dir = Directory.CreateDirectory(Path.Combine(undo, name)).FullName;
            File.Copy(File_("caliber.xml"), Path.Combine(dir, "0.bin"));
            Directory.SetLastWriteTimeUtc(dir, DateTime.UtcNow - age);
            return dir;
        }
        var old = Dead("000002", GordonsUndo.DeadAfter + TimeSpan.FromMinutes(1));
        var recent = Dead("000003", TimeSpan.Zero);

        Do(side, "two", "propellant", () => side.Delete("propellant", [25]));

        Assert.False(Directory.Exists(old));
        Assert.True(Directory.Exists(recent));
        Assert.Equal("two", side.History.Undo()!.What);
        Assert.Equal("one", side.History.Undo()!.What);
    }
}
