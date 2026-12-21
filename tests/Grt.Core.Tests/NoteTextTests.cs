// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using TestSupport;
using Xunit;

namespace Grt.Core.Tests;

public class NoteTextTests
{
    const int Note = 1;   // file order in AppendixFixture

    static LoadDocument Doc() => AppendixFixture.Doc(Repo.Load("006"));
    static XElement Tab(LoadDocument d, int position) => LoadAppendix.Element(d, position)!;
    static string Text(LoadDocument d) => LoadAppendix.Read(d).OfType<NoteTab>().Single().Text;

    [SampleFact]
    public void Writes_TheText_AndKeepsTheRestOfTheTab()
    {
        var d = Doc();
        var before = Tab(d, Note);
        d.SetNoteText(Note, "new text");
        Assert.Equal("new text", Text(d));
        var after = Tab(d, Note);
        after.SetAttributeValue("text", before.Attribute("text")!.Value);
        Assert.True(XNode.DeepEquals(before, after));
    }

    [SampleFact]
    public void SpecialCharacters_RoundTrip()
    {
        const string s = "50% & <b>\"q\"</b> Hülse\r\nline 2\n~~file.Caption~~";
        var d = Doc();
        d.SetNoteText(Note, s);
        Assert.Equal(Uri.EscapeDataString(s), Tab(d, Note).Attribute("text")!.Value);
        Assert.Equal(s, Text(d));
        var path = Path.Combine(Path.GetTempPath(), "grt-notetext-" + Guid.NewGuid().ToString("N") + ".grtload");
        try
        {
            GrtLoadFile.Save(d, path);
            Assert.Equal(s, Text(GrtLoadFile.Open(path)));
        }
        finally { File.Delete(path); }
    }

    [SampleFact]
    public void IsOneUndoStep()
    {
        var d = Doc();
        var old = Text(d);
        d.SetNoteText(Note, "x");
        Assert.True(d.Changed);
        d.Undo();
        Assert.Equal(old, Text(d));
        Assert.False(d.CanUndo);
    }

    [SampleFact]
    public void SameText_WritesNothing()
    {
        var d = Doc();
        d.SetNoteText(Note, Text(d));
        Assert.False(d.CanUndo);
        Assert.False(d.Changed);
    }

    [SampleFact]
    public void Locked_Throws()
    {
        var d = Doc();
        d.Locked = true;
        Assert.Throws<InvalidOperationException>(() => d.SetNoteText(Note, "x"));
    }
}
