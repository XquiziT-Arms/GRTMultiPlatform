// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

/// <summary>The Caliber picker's columns, as GRT's Caliber Database window shows them.</summary>
public sealed class CaliberInfoTests
{
    static CaliberInfo Info(string name = "6 mm Musgrave", string alt = "", string type = "1 rimless", string rev = "2021-1-8",
        string pdf = "", string standard = "CIP", string origin = "US", string mdate = "") =>
        CaliberInfo.From(new Dictionary<string, string>
        {
            ["cipname"] = name, ["altname"] = alt, ["standard"] = standard, ["ciptype"] = type, ["ciporigin"] = origin,
            ["ciprevdate"] = rev, ["cippdf"] = pdf, ["mdate"] = mdate,
        }.GetValueOrDefault);

    [Fact]
    public void Columns_ComeFromTheirFields()
    {
        var i = Info(standard: "WildCat", origin: "RSA", mdate: "2026-10-14");
        Assert.Equal(("WildCat", "rimless", "RSA", "2021-1-8", "2026-10-14"), (i.Org, i.Type, i.Origin, i.Date, i.Changed));
    }

    [Theory]
    [InlineData("", "6 mm Musgrave")]
    [InlineData("243-303", "6 mm Musgrave (243-303)")]
    public void Label_IsTheNameWithTheAltNameInBrackets(string alt, string label) => Assert.Equal(label, Info(alt: alt).Label);

    [Theory]
    [InlineData("1 rimless", "rimless")]
    [InlineData("12 rimfire", "rimfire")]
    [InlineData("4 pistol/revolver", "pistol/revolver")]
    [InlineData("other", "other")]
    public void Type_DropsTheLeadingNumber(string stored, string shown) => Assert.Equal(shown, Info(type: stored).Type);

    [Theory]
    [InlineData("")]
    [InlineData("0-0-0")]
    [InlineData("2-0-0")]
    [InlineData("0000-00-00")]
    [InlineData("1900-01-01")]
    [InlineData("1900-1-1")]
    public void Date_WithNoRealYear_IsUnknown(string stored) => Assert.Equal("unknown", Info(rev: stored).Date);

    [Theory]
    [InlineData("https://bobp.cip-bobp.org/uploads/tdcc/tab-i/6-5-creedmoor-200418-en.pdf", true)]
    [InlineData("http://example.org/a.pdf", true)]
    [InlineData("300-whisper-de.pdf", true)]   // a file in GRT's datasheet folder (the SAAMI booklets, .20 GT)
    [InlineData(" .22 GT DS.pdf ", true)]
    [InlineData("ftp://example.org/a.pdf", false)]
    [InlineData("", false)]
    public void Datasheet_IsALinkOrALocalFileName(string stored, bool has)
    {
        var i = Info(pdf: stored);
        Assert.Equal(stored.Trim(), i.Pdf);
        Assert.Equal(has, i.HasDatasheet);
    }

    [Fact]
    public void UserCalibers_CarryTheirColumns()
    {
        var dir = Directory.CreateTempSubdirectory("grt-userdb-").FullName;
        try
        {
            var db = new UserDb(dir, () => new DateTime(2026, 10, 14));
            var added = db.Add("caliber", DbEntry.Blank("caliber").With("cipname", "Test Cal").With("altname", "TC")
                .With("standard", "WildCat").With("ciptype", "2 rimmed").With("cippdf", "https://example.org/tc.pdf"));
            db.Update("caliber", added, added.With("ciporigin", "DE"));
            var info = Assert.Single(db.Search("caliber", "")).Info!;
            Assert.Equal(("Test Cal (TC)", "WildCat", "rimmed", "DE", "2026-10-14"), (info.Label, info.Org, info.Type, info.Origin, info.Changed));
            Assert.Equal("https://example.org/tc.pdf", info.Pdf);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void OtherTables_HaveNoCaliberColumns()
    {
        var dir = Directory.CreateTempSubdirectory("grt-userdb-").FullName;
        try
        {
            var db = new UserDb(dir);
            db.Add("projectile", DbEntry.Blank("projectile").With("pname", "A"));
            Assert.Null(Assert.Single(db.Search("projectile", "")).Info);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }
}
