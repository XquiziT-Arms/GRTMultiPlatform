// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using TestSupport;
using Xunit;

namespace Grt.Core.Tests;

public sealed class PropellantPhotoTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("grtpic-").FullName;
    public void Dispose() => Directory.Delete(_tmp, recursive: true);

    static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];
    static readonly string B64 = Convert.ToBase64String(Jpeg);

    ReloadingDb Db() => ReloadingDb.Open(GrtTestDb.Create(_tmp,
        "INSERT INTO image(uuid,name,data,geloescht) VALUES('aaa','B S.jpg','" + B64 + "',0),('bbb','A D.jpg','" + B64 + "',0)," +
        "('ccc','Gone.jpg','" + B64 + "',1),('ddd','Bad.jpg','not base64!',0);"));

    static UserEntry Propellant(string uuid = "", string detail = "") =>
        UserEntry.FromValues([("mname", "M"), ("pname", "P"), ("imageUuid", uuid), ("imageDetailUuid", detail)]);

    [Fact]
    public void Image_FindsByUuid_NullWhenMissingDeletedOrBad()
    {
        using var db = Db();
        Assert.Equal(Jpeg, db.Image("aaa"));
        Assert.Null(db.Image("ccc"));
        Assert.Null(db.Image("ddd"));
        Assert.Null(db.Image("zzz"));
        Assert.Null(db.Image(""));
    }

    [Fact]
    public void Images_AreUndeletedByName()
    {
        using var db = Db();
        Assert.Equal(new[] { ("bbb", "A D.jpg"), ("aaa", "B S.jpg"), ("ddd", "Bad.jpg") }, db.Images());
    }

    [Fact]
    public void Get_UsesDbByUuid_ForEachTab()
    {
        using var db = Db();
        var e = Propellant("aaa", "zzz");
        Assert.Equal(Jpeg, PropellantPhoto.Get(e, PropellantPhoto.Picture, db));
        Assert.Null(PropellantPhoto.Get(e, PropellantPhoto.Detail, db));
        Assert.Null(PropellantPhoto.Get(e, PropellantPhoto.Picture, null));
    }

    [Fact]
    public void Set_NestsTheJpeg_WithGrtsVars_AndANewUuid()
    {
        var e = PropellantPhoto.Set(Propellant("aaa"), PropellantPhoto.Detail, "My D.jpg", Jpeg,
            new DateTime(2026, 11, 2, 9, 5, 7), "grtuser");
        Assert.Equal("aaa", e.Get("imageUuid"));
        Assert.Matches("^[0-9a-f]{32}$", e.Get("imageDetailUuid"));
        var child = e.Child(PropellantPhoto.Detail)!;
        Assert.Equal(new[] { "name", "descr", "scale", "scaleunit", "cdate", "cby", "type", "mode", "status", "data" }, child.Names);
        Assert.Equal("My D.jpg", child.Get("name"));
        Assert.Equal("2026-11-02 09:05:07", child.Get("cdate"));
        Assert.Equal("jpg", child.Get("type"));
        Assert.Equal(Jpeg, PropellantPhoto.Get(e, PropellantPhoto.Detail, null));
        var back = UserDbFile.Parse(UserDbFile.Write([("propellant", e)]))[0].Entry;
        Assert.True(back.SameAs(e));
    }

    [Fact]
    public void Select_AndDelete_DropTheNestedPicture()
    {
        using var db = Db();
        var own = PropellantPhoto.Set(Propellant(), PropellantPhoto.Picture, "x.jpg", [1, 2], DateTime.Now, "u");
        var picked = PropellantPhoto.Select(own, PropellantPhoto.Picture, "aaa");
        Assert.Null(picked.Child(PropellantPhoto.Picture));
        Assert.Equal(Jpeg, PropellantPhoto.Get(picked, PropellantPhoto.Picture, db));
        var gone = PropellantPhoto.Delete(own, PropellantPhoto.Picture);
        Assert.Equal("", gone.Get("imageUuid"));
        Assert.Empty(gone.Children);
        Assert.Null(PropellantPhoto.Get(gone, PropellantPhoto.Picture, db));
    }
}
