// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Xunit;

namespace Grt.Core.Tests;

public class NoteEditTests
{
    [Fact]
    public void NewTab_IsANoteTitledNote_WithEmptyText()
    {
        var tab = NoteEdit.NewTab();
        Assert.Equal("note", tab.Name.LocalName);
        var note = Assert.IsType<NoteTab>(LoadAppendix.Parse(tab));
        Assert.Equal("Note", note.Title);
        Assert.Equal("", note.Text);
        Assert.False(note.ShowInReport);
        Assert.False(note.ReportTemplate);
        Assert.Equal(["hasfocus", "showinreport", "reporttemplate", "title", "text"],
            tab.Attributes().Select(a => a.Name.LocalName));
    }

    [Fact]
    public void NewReportTab_IsAReportTemplateNote_WithTheText()
    {
        var tab = NoteEdit.NewReportTab("====== Report ======\n50% load");
        Assert.Equal("note", tab.Name.LocalName);
        var note = Assert.IsType<NoteTab>(LoadAppendix.Parse(tab));
        Assert.Equal("Custom-Report (replaces default report)", note.Title);
        Assert.Equal("====== Report ======\r\n50% load", note.Text);
        Assert.False(note.ShowInReport);
        Assert.True(note.ReportTemplate);
        Assert.Equal(["hasfocus", "showinreport", "reporttemplate", "title", "text"],
            tab.Attributes().Select(a => a.Name.LocalName));
    }

    [Fact]
    public void SetTitle_EscapesIt_AndKeepsTheRest()
    {
        var tab = new XElement("note", new XAttribute("index", "3"), new XAttribute("title", "Old"), new XAttribute("text", "a%20b"),
            new XAttribute("selstart", "4"));
        var edited = NoteEdit.SetTitle(tab, "Load 50% notes");
        Assert.Equal("Load%2050%25%20notes", edited.Attribute("title")!.Value);
        Assert.Equal("a%20b", edited.Attribute("text")!.Value);
        Assert.Equal("4", edited.Attribute("selstart")!.Value);
        Assert.Equal("Old", tab.Attribute("title")!.Value);   // input unchanged
    }

    [Fact]
    public void FileText_UsesCrlf_AsGrtSaves()
    {
        Assert.Equal("a\r\nb\r\nc\r\n", NoteEdit.FileText("a\nb\r\nc\r"));
    }
}
