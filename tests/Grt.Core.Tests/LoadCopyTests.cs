// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using TestSupport;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>File tab ▸ Create copy / Create copy (with attachments): GRT serialises the load, the
/// plain copy without its appendix, and opens it unsaved named after the file with "(n)" counted up.</summary>
public class LoadCopyTests
{
    [Theory]
    [InlineData("308 Win", "308 Win (1)")]
    [InlineData("308 Win (1)", "308 Win (2)")]
    [InlineData("308 Win (9)", "308 Win (10)")]
    [InlineData("308 Win(3)", "308 Win(4)")]
    [InlineData("308 Win *", "308 Win (1)")]
    [InlineData("308 Win (2) *", "308 Win (3)")]
    [InlineData("(1) x", "(1) x (1)")]
    [InlineData("x (a)", "x (a) (1)")]
    [InlineData("", "noname (1)")]
    [InlineData(null, "noname (1)")]
    [InlineData(" * ", "noname (1)")]
    public void CopyName_CountsUp(string? name, string copy) => Assert.Equal(copy, LoadDocument.CopyName(name));

    static XElement? Appendix(LoadDocument d) => d.Xml.Root!.Element("InnerBallistikInput")!.Element("appendix");

    [SampleFact]
    public void Copy_IsTheSameLoad_Unsaved_NamedAfterTheFile_WithoutTheAppendix()
    {
        var doc = AppendixFixture.Doc(Repo.Load("006"));
        doc.SetVar("caliberfile", "standard", "CIP");
        var copy = doc.CreateCopy(withAppendix: false);
        Assert.Null(copy.Path);
        Assert.True(copy.Changed);
        Assert.Equal(Path.GetFileNameWithoutExtension(Repo.Load("006")) + " (1)", copy.Caption);
        Assert.Null(Appendix(copy));
        Assert.NotEmpty(Appendix(doc)!.Elements());
        Assert.Equal("CIP", copy.GetVar("caliberfile", "standard"));
        Assert.Equal(doc.Get("propellant", "mass"), copy.Get("propellant", "mass"));
        Assert.Equal(doc.Xml.Root!.Element("InnerBallistikInput")!.Elements().Where(e => e.Name != "appendix").Select(e => e.ToString()),
            copy.Xml.Root!.Element("InnerBallistikInput")!.Elements().Select(e => e.ToString()));
        Assert.False(copy.CanUndo);
    }

    [SampleFact]
    public void CopyWithAttachments_KeepsTheAppendix_AndIsIndependent()
    {
        var doc = AppendixFixture.Doc(Repo.Load("006"));
        var tabs = Appendix(doc)!.Elements().Count();
        var copy = doc.CreateCopy(withAppendix: true);
        Assert.True(XNode.DeepEquals(Appendix(doc), Appendix(copy)));
        copy.SetVar("caliberfile", "standard", "SAAMI");
        copy.RemoveAppendixTab(0);
        Assert.NotEqual("SAAMI", doc.GetVar("caliberfile", "standard"));
        Assert.Equal(tabs, Appendix(doc)!.Elements().Count());
        Assert.Equal(tabs - 1, Appendix(copy)!.Elements().Count());
    }

    [Fact]
    public void CopyOfACopy_AndOfAnUntitledLoad_CountOn()
    {
        var untitled = LoadDocument.CreateEmpty();
        Assert.Equal("noname", untitled.Caption);
        var first = untitled.CreateCopy(withAppendix: true);
        Assert.Equal("noname (1)", first.Caption);
        Assert.Equal("noname (2)", first.CreateCopy(withAppendix: false).Caption);
    }
    // A copy goes into the source's folder, and each copy gets the next free number.
    [SampleFact]
    public void Copy_TargetsTheSourceFolder_UnsavedUntilSaved()
    {
        var dir = Directory.CreateTempSubdirectory("grtcopy-").FullName;
        try
        {
            var path = System.IO.Path.Combine(dir, "308 Win.grtload");
            File.Copy(Repo.Load("006"), path);
            var doc = GrtLoadFile.Open(path);
            var copy = doc.CreateCopy(withAppendix: false);
            Assert.Null(copy.Path);
            Assert.Equal(System.IO.Path.Combine(dir, "308 Win (1).grtload"), copy.CopyPath);
            Assert.Equal(System.IO.Path.Combine(dir, "308 Win (2).grtload"), copy.CreateCopy(withAppendix: false).CopyPath);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [SampleFact]
    public void Copies_CountUp_PastFilesOnDisk_AndOpenCopies()
    {
        var dir = Directory.CreateTempSubdirectory("grtcopy-").FullName;
        try
        {
            var path = System.IO.Path.Combine(dir, "308 Win.grtload");
            File.Copy(Repo.Load("006"), path);
            File.WriteAllText(System.IO.Path.Combine(dir, "308 Win (1).grtload"), "");
            var doc = GrtLoadFile.Open(path);
            var open = new List<LoadDocument> { doc };
            for (var n = 2; n <= 4; n++)
            {
                var copy = doc.CreateCopy(withAppendix: n % 2 == 0, open);
                Assert.Equal($"308 Win ({n})", copy.Caption);
                Assert.Equal(System.IO.Path.Combine(dir, $"308 Win ({n}).grtload"), copy.CopyPath);
                open.Add(copy);
            }
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void UntitledCopies_CountUp_PastOpenUntitledCopies()
    {
        var untitled = LoadDocument.CreateEmpty();
        var open = new List<LoadDocument> { untitled };
        var first = untitled.CreateCopy(withAppendix: false, open);
        Assert.Null(first.CopyPath);
        open.Add(first);
        Assert.Equal("noname (2)", untitled.CreateCopy(withAppendix: false, open).Caption);
    }
}
