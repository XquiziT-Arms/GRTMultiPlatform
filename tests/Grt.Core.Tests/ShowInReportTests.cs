// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using TestSupport;
using Xunit;

namespace Grt.Core.Tests;

public class ShowInReportTests
{
    const int Note = 1, Measurement = 3;   // file order in AppendixFixture

    static LoadDocument Doc() => AppendixFixture.Doc(Repo.Load("006"));
    static XElement Tab(LoadDocument d, int position) => LoadAppendix.Element(d, position)!;

    [SampleFact]
    public void Writes_TheAttribute_AndKeepsTheRestOfTheTab()
    {
        var d = Doc();
        var before = Tab(d, Measurement);
        d.SetShowInReport(Measurement, true);
        var after = Tab(d, Measurement);
        Assert.Equal("true", (string?)after.Attribute("showinreport"));
        after.SetAttributeValue("showinreport", "false");
        Assert.True(XNode.DeepEquals(before, after));
        Assert.True(LoadAppendix.Read(d).Single(t => t is MeasurementTab).ShowInReport);
    }

    [SampleFact]
    public void Off_WritesFalse()
    {
        var d = Doc();
        d.SetShowInReport(Note, false);
        Assert.Equal("false", (string?)Tab(d, Note).Attribute("showinreport"));
        Assert.False(LoadAppendix.Read(d).Single(t => t is NoteTab).ShowInReport);
    }

    [SampleFact]
    public void IsOneUndoStep()
    {
        var d = Doc();
        d.SetShowInReport(Note, false);
        Assert.True(d.Changed);
        d.Undo();
        Assert.Equal("true", (string?)Tab(d, Note).Attribute("showinreport"));
        Assert.False(d.CanUndo);
    }

    [SampleFact]
    public void SameValue_WritesNothing()
    {
        var d = Doc();
        d.SetShowInReport(Note, true);
        Assert.False(d.CanUndo);
        Assert.False(d.Changed);
    }

    [SampleFact]
    public void Locked_Throws()
    {
        var d = Doc();
        d.Locked = true;
        Assert.Throws<InvalidOperationException>(() => d.SetShowInReport(Note, false));
    }
}
