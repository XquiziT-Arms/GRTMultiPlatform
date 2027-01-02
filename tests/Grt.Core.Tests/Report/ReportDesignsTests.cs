// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core.Report;
using Xunit;

namespace Grt.Core.Tests.Report;

public sealed class ReportDesignsTests : IDisposable
{
    readonly string _folder = Path.Combine(Path.GetTempPath(), "grt-designs-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    ReportDesigns Store() => new(_folder);

    static ReportDesign Sample(string name) => new()
    {
        Name = name,
        Sections =
        [
            new ReportSection
            {
                Heading = "Load", Columns = 2,
                Items = [new ReportItem { Key = "field:caliber.casevol" }, new ReportItem { Key = "result:MaxPressure", Label = "Pmax", Decimals = 1 }],
            },
        ],
    };

    [Fact]
    public void List_StartsWithTheBuiltIn()
    {
        Assert.Equal([.. ReportDesigns.BuiltInNames], Store().List());
        Assert.True(Store().IsBuiltIn("gmp STANDARD"));
    }

    /// <summary>A name that is the built-in's once made safe ("GMP standard." loses its dot) is the built-in: it can't
    /// be saved over (the file would hide behind the built-in in the list) and loads the built-in.</summary>
    [Theory]
    [InlineData("GMP standard.")]
    [InlineData(" gmp standard ..")]
    public void BuiltIn_UnderASafeNameTwin_IsTheBuiltIn(string name)
    {
        var store = Store();
        Assert.Throws<InvalidOperationException>(() => store.Save(Sample(name)));
        Assert.False(File.Exists(Path.Combine(_folder, ReportDesigns.BuiltInName + ReportDesigns.Extension)));
        Assert.Equal(ReportDesigns.BuiltInName, store.Load(name)?.Name);
        Assert.True(store.Exists(name));
    }

    /// <summary>A reports folder that can't be read: just the built-in, no throw.</summary>
    [Fact]
    public void List_UnreadableFolder_OnlyTheBuiltIn()
    {
        if (OperatingSystem.IsWindows()) return;
        Store().Save(Sample("A"));
        File.SetUnixFileMode(_folder, UnixFileMode.None);
        try
        {
            try { Directory.GetFiles(_folder); return; }   // running as root: nothing to test
            catch (UnauthorizedAccessException) { }
            Assert.Equal([.. ReportDesigns.BuiltInNames], Store().List());
        }
        finally
        {
            File.SetUnixFileMode(_folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public void BuiltIn_LoadsAndCannotBeSaved()
    {
        var s = Store();
        var d = s.Load(ReportDesigns.BuiltInName);
        Assert.NotNull(d);
        Assert.NotEmpty(d!.Sections);
        Assert.Throws<InvalidOperationException>(() => s.Save(d));
        Assert.Throws<InvalidOperationException>(() => s.Delete(ReportDesigns.BuiltInName));
    }

    [Fact]
    public void Save_Load_RoundTrips()
    {
        var s = Store();
        s.Save(Sample("My report 1.5"));
        Assert.True(File.Exists(Path.Combine(_folder, "My report 1.5.gmpreport")));
        var d = s.Load("My report 1.5")!;
        Assert.Equal("My report 1.5", d.Name);
        var sec = Assert.Single(d.Sections);
        Assert.Equal("Load", sec.Heading);
        Assert.Equal(2, sec.Columns);
        Assert.Equal("result:MaxPressure", sec.Items[1].Key);
        Assert.Equal("Pmax", sec.Items[1].Label);
        Assert.Equal(1, sec.Items[1].Decimals);
        Assert.Null(sec.Items[0].Label);
        Assert.Equal([.. ReportDesigns.BuiltInNames, "My report 1.5"], s.List());
    }

    /// <summary>"Start on a new page" is saved and read back; off, it is left out of the file (older versions
    /// read the same file as before).</summary>
    [Fact]
    public void NewPage_RoundTrips_AndIsLeftOutWhenOff()
    {
        var s = Store();
        var d = Sample("Breaks");
        s.Save(d);
        Assert.DoesNotContain("NewPage", File.ReadAllText(Path.Combine(_folder, "Breaks.gmpreport")));
        Assert.False(s.Load("Breaks")!.Sections[0].NewPage);
        d.Sections[0].NewPage = true;
        s.Save(d);
        Assert.Contains("\"NewPage\": true", File.ReadAllText(Path.Combine(_folder, "Breaks.gmpreport")));
        Assert.True(s.Load("Breaks")!.Sections[0].NewPage);
        Assert.True(d.Sections[0].Clone().NewPage);
    }

    /// <summary>An item's "Start on a new page" is saved and read back; off, it is left out of the file.</summary>
    [Fact]
    public void ItemNewPage_RoundTrips_AndIsLeftOutWhenOff()
    {
        var s = Store();
        var d = Sample("ItemBreaks");
        s.Save(d);
        Assert.DoesNotContain("NewPage", File.ReadAllText(Path.Combine(_folder, "ItemBreaks.gmpreport")));
        d.Sections[0].Items[1].NewPage = true;
        s.Save(d);
        var back = s.Load("ItemBreaks")!.Sections[0];
        Assert.False(back.Items[0].NewPage);
        Assert.True(back.Items[1].NewPage);
        Assert.False(back.NewPage);
        Assert.True(d.Sections[0].Items[1].Clone().NewPage);
        Assert.True(d.Clone().Sections[0].Items[1].NewPage);
    }

    /// <summary>The marked tabs' "Start each tab on a new page" is saved and read back; off, it is left out of the
    /// file, so an earlier design reads and is written back unchanged.</summary>
    [Fact]
    public void EachTabNewPage_RoundTrips_AndAnEarlierDesignIsUnchanged()
    {
        var s = Store();
        var d = Sample("TabBreaks");
        d.Sections[0].Items[1] = new ReportItem { Key = "tabs:marked" };
        s.Save(d);
        var file = Path.Combine(_folder, "TabBreaks.gmpreport");
        var before = File.ReadAllText(file);
        Assert.DoesNotContain("EachTabNewPage", before);
        var old = s.Load("TabBreaks")!;
        Assert.False(old.Sections[0].Items[1].EachTabNewPage);
        s.Save(old);
        Assert.Equal(before, File.ReadAllText(file));
        d.Sections[0].Items[1].EachTabNewPage = true;
        s.Save(d);
        Assert.Contains("\"EachTabNewPage\": true", File.ReadAllText(file));
        var back = s.Load("TabBreaks")!.Sections[0].Items;
        Assert.False(back[0].EachTabNewPage);
        Assert.True(back[1].EachTabNewPage);
        Assert.False(back[1].NewPage);
        Assert.True(d.Clone().Sections[0].Items[1].EachTabNewPage);
    }

    [Fact]
    public void Save_LeavesNoTempFiles()
    {
        var s = Store();
        s.Save(Sample("A"));
        s.Save(Sample("A"));
        Assert.Single(Directory.GetFiles(_folder));
    }

    [Fact]
    public void SafeName_ReplacesOnlyBadCharacters()
    {
        Assert.Equal("a_b_c [1].x", ReportDesigns.SafeName(" a/b:c [1].x "));
        var s = Store();
        s.Save(Sample("x/y"));
        Assert.Equal([.. ReportDesigns.BuiltInNames, "x_y"], s.List());
        Assert.Equal("x_y", s.Load("x_y")!.Name);
    }

    [Fact]
    public void Load_ColumnsClampedAndUnknownKeysKept()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "Odd.gmpreport"),
            """{"Name":"Other","Extra":1,"Sections":[{"Heading":"H","Columns":7,"Items":[{"Key":"future:thing"}]}]}""");
        var d = Store().Load("Odd")!;
        Assert.Equal("Odd", d.Name);
        Assert.Equal(3, d.Sections[0].Columns);
        Assert.Equal("future:thing", d.Sections[0].Items[0].Key);
    }

    /// <summary>The label and value widths (percent of the page) are saved; files without them are automatic,
    /// and odd values are clamped to 1-100.</summary>
    [Fact]
    public void Widths_RoundTripAndOldFilesAreAutomatic()
    {
        var s = Store();
        var a = Sample("W");
        a.Sections[0].LabelWidth = 20;
        a.Sections[0].ValueWidth = 30;
        s.Save(a);
        var sec = s.Load("W")!.Sections[0];
        Assert.Equal((20, 30), (sec.LabelWidth, sec.ValueWidth));
        var copy = a.Clone().Sections[0];
        Assert.Equal((20, 30), (copy.LabelWidth, copy.ValueWidth));

        File.WriteAllText(Path.Combine(_folder, "Old.gmpreport"), """{"Sections":[{"Heading":"H","Columns":2,"Items":[]}]}""");
        var old = s.Load("Old")!.Sections[0];
        Assert.Null(old.LabelWidth);
        Assert.Null(old.ValueWidth);

        File.WriteAllText(Path.Combine(_folder, "Odd.gmpreport"), """{"Sections":[{"LabelWidth":0,"ValueWidth":250}]}""");
        var odd = s.Load("Odd")!.Sections[0];
        Assert.Equal((1, 100), (odd.LabelWidth, odd.ValueWidth));
    }

    [Fact]
    public void Load_MissingOrBroken_IsNull()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "Bad.gmpreport"), "{ not json");
        Assert.Null(Store().Load("Bad"));
        Assert.Null(Store().Load("Nope"));
    }

    /// <summary>A save replaces the file (temp written and synced, then renamed), as every other user file.</summary>
    [Fact]
    public void Save_ReplacesTheFile()
    {
        var s = Store();
        s.Save(Sample("A"));
        var d = s.Load("A")!;
        d.Sections[0].Heading = "changed";
        Grt.Core.Tests.Atomic.AssertReplaced(Path.Combine(_folder, "A" + ReportDesigns.Extension), () => s.Save(d));
    }

    /// <summary>The new name is written before the old file goes, so a crash in between leaves a design, never a
    /// hidden copy.</summary>
    [Fact]
    public void Rename_LeavesOnlyTheNewFile()
    {
        var s = Store();
        s.Save(Sample("A"));
        s.Rename("A", "B");
        Assert.Equal(["B" + ReportDesigns.Extension], Directory.GetFiles(_folder).Select(Path.GetFileName));
    }

    [Fact]
    public void Rename_MovesTheDesign()
    {
        var s = Store();
        s.Save(Sample("A"));
        Assert.Equal("B", s.Rename("A", "B"));
        Assert.Equal([.. ReportDesigns.BuiltInNames, "B"], s.List());
        Assert.Equal("B", s.Load("B")!.Name);
    }

    [Fact]
    public void Rename_ToATakenOrBlankName_Throws()
    {
        var s = Store();
        s.Save(Sample("A"));
        s.Save(Sample("B"));
        Assert.Throws<InvalidOperationException>(() => s.Rename("A", "b"));
        Assert.Throws<InvalidOperationException>(() => s.Rename("A", ReportDesigns.BuiltInName));
        Assert.Throws<InvalidOperationException>(() => s.Rename("A", "  "));
        Assert.Throws<InvalidOperationException>(() => s.Rename(ReportDesigns.BuiltInName, "C"));
    }

    [Fact]
    public void Rename_CaseOnly_Works()
    {
        var s = Store();
        s.Save(Sample("abc"));
        Assert.Equal("ABC", s.Rename("abc", "ABC"));
        Assert.Equal([.. ReportDesigns.BuiltInNames, "ABC"], s.List());
    }

    [Fact]
    public void Duplicate_MakesAnEditableCopy()
    {
        var s = Store();
        var copy = s.Duplicate(ReportDesigns.BuiltInName);
        Assert.Equal(ReportDesigns.BuiltInName + " copy", copy);
        Assert.False(s.IsBuiltIn(copy));
        Assert.Equal(s.Load(ReportDesigns.BuiltInName)!.Sections.Count, s.Load(copy)!.Sections.Count);
        Assert.Equal(ReportDesigns.BuiltInName + " copy 2", s.Duplicate(ReportDesigns.BuiltInName));
    }

    [Fact]
    public void Create_MakesANewEmptyDesign()
    {
        var s = Store();
        Assert.Equal("New report", s.Create("New report"));
        Assert.Equal("New report 2", s.Create("New report"));
        Assert.Single(s.Load("New report")!.Sections);
    }

    [Fact]
    public void Delete_RemovesTheFile()
    {
        var s = Store();
        s.Save(Sample("A"));
        s.Delete("A");
        Assert.Equal([.. ReportDesigns.BuiltInNames], s.List());
    }

    [Fact]
    public void NoFolder_OnlyTheBuiltIn()
    {
        var s = new ReportDesigns(null);
        Assert.Equal([.. ReportDesigns.BuiltInNames], s.List());
        Assert.Throws<InvalidOperationException>(() => s.Save(Sample("A")));
    }

    [Fact]
    public void PageIds()
    {
        Assert.Equal("design:My report", ReportDesigns.PageId("My report"));
        Assert.Equal("My report", ReportDesigns.DesignName("design:My report"));
        Assert.Equal("x", ReportDesigns.DesignName("DESIGN:x"));
        Assert.Null(ReportDesigns.DesignName("report:start"));
        Assert.Null(ReportDesigns.DesignName("design:"));
    }

    [Fact]
    public void Clone_IsDeep()
    {
        var a = Sample("A");
        var b = a.Clone();
        b.Sections[0].Items[0].Label = "changed";
        b.Sections[0].Heading = "x";
        Assert.Null(a.Sections[0].Items[0].Label);
        Assert.Equal("Load", a.Sections[0].Heading);
    }

    [Theory]
    [InlineData("""{"Sections":[null]}""")]
    [InlineData("""{"Sections":[{"Items":[null]}]}""")]
    [InlineData("""{"Sections":[{"Heading":null,"Items":[{"Key":null}]}]}""")]
    [InlineData("""{"Sections":null}""")]
    [InlineData("""{"Sections":[{"Heading":"H","Columns":9,"Items":null}]}""")]
    public void Load_HandEdited_IsCleanedUp(string json)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "Odd" + ReportDesigns.Extension), json);
        var d = Store().Load("Odd")!;
        Assert.All(d.Sections, s =>
        {
            Assert.NotNull(s);
            Assert.NotNull(s.Heading);
            Assert.InRange(s.Columns, 1, ReportSection.MaxColumns);
            Assert.All(s.Items, i => Assert.NotNull(i?.Key));
        });
    }

    [Theory]
    [InlineData("CON")]
    [InlineData("nul")]
    [InlineData("COM1")]
    [InlineData("Lpt9")]
    [InlineData("aux.txt")]
    public void ReservedNames_AreRefused(string name)
    {
        Assert.True(ReportDesigns.IsReserved(name));
        var e = Assert.Throws<InvalidOperationException>(() => Store().Save(new ReportDesign { Name = name }));
        Assert.Contains(name, e.Message);
        Assert.False(ReportDesigns.IsReserved("Console"));
        Assert.False(ReportDesigns.IsReserved("COM10"));
    }

    [Fact]
    public void BuiltIn_Headings_FollowTheGivenText()
    {
        Assert.Equal("File", ReportDesigns.BuiltIn().Sections[0].Heading);
        var store = new ReportDesigns(_folder, k => "<" + k + ">");
        Assert.Equal("<Rd_SecFile>", store.Load(ReportDesigns.BuiltInName)!.Sections[0].Heading);
        Assert.Equal("<Rd_SecLoadData>", store.Load(ReportDesigns.BuiltInName)!.Sections[1].Heading);
    }
}
