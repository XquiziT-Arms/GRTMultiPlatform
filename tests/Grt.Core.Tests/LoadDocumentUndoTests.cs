// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Xunit;

namespace Grt.Core.Tests;

public class LoadDocumentUndoTests
{
    static LoadDocument Doc() => new(XDocument.Parse(
        "<GordonsReloadingTool><InnerBallistikInput><title />" +
        "<config name=\"CurveFocusIdx\" value=\"0\" unit=\"\" type=\"integer\" descr=\"\" />" +
        "<caliber><input name=\"oal\" value=\"70\" unit=\"mm\" type=\"decimal\" descr=\"\" /></caliber>" +
        "<caliberfile><var name=\"c_Z\" value=\"7.8\" /></caliberfile><gun />" +
        "</InnerBallistikInput></GordonsReloadingTool>"));

    static string Names(LoadDocument d) =>
        string.Join(",", d.Xml.Root!.Element("InnerBallistikInput")!.Elements().Select(e => e.Name.LocalName));

    [Fact]
    public void New_HasNothingToUndoOrRedo()
    {
        var d = Doc();
        Assert.False(d.CanUndo);
        Assert.False(d.CanRedo);
        d.Undo();
        d.Redo();
        Assert.False(d.Changed);
    }

    [Fact]
    public void Set_Undo_Redo()
    {
        var d = Doc();
        d.SetNumber("caliber", "oal", 71, "mm");
        Assert.True(d.CanUndo);
        d.Undo();
        Assert.Equal(70, d.GetNumber("caliber", "oal"));
        Assert.False(d.CanUndo);
        Assert.True(d.CanRedo);
        d.Redo();
        Assert.Equal(71, d.GetNumber("caliber", "oal"));
        Assert.True(d.CanUndo);
        Assert.False(d.CanRedo);
    }

    [Fact]
    public void SameValue_RecordsNothing()
    {
        var d = Doc();
        d.Set("caliber", "oal", "70");
        Assert.False(d.CanUndo);
    }

    [Fact]
    public void Undo_RemovesAnAddedInput()
    {
        var d = Doc();
        d.Set("gun", "GunName", "G");
        d.Undo();
        Assert.Null(d.Get("gun", "GunName"));
    }

    [Fact]
    public void Undo_SetVarAndReplaceSection()
    {
        var d = Doc();
        d.SetVar("caliberfile", "c_Z", "7.9");
        d.ReplaceSection(new XElement("caliberfile", new XElement("var", new XAttribute("name", "c_F"), new XAttribute("value", "7.6"))));
        d.Undo();
        Assert.Equal("7.9", d.GetVar("caliberfile", "c_Z"));
        Assert.Null(d.GetVar("caliberfile", "c_F"));
        d.Undo();
        Assert.Equal("7.8", d.GetVar("caliberfile", "c_Z"));
    }

    [Fact]
    public void NestedSteps_AreOneStep_EmptyStepIsNone()
    {
        var d = Doc();
        using (d.UndoStep()) { }
        Assert.False(d.CanUndo);
        using (d.UndoStep())
        {
            d.SetNumber("caliber", "oal", 71);
            using (d.UndoStep()) d.Set("gun", "GunName", "G");
            d.SetVar("caliberfile", "c_Z", "8");
        }
        d.Undo();
        Assert.False(d.CanUndo);
        Assert.Equal(70, d.GetNumber("caliber", "oal"));
        Assert.Null(d.Get("gun", "GunName"));
        Assert.Equal("7.8", d.GetVar("caliberfile", "c_Z"));
    }

    [Fact]
    public void NewEdit_AfterUndo_ClearsRedo()
    {
        var d = Doc();
        d.SetNumber("caliber", "oal", 71);
        d.Undo();
        d.SetNumber("caliber", "oal", 72);
        Assert.False(d.CanRedo);
    }

    [Fact]
    public void Limit_KeepsNewest100()
    {
        var d = Doc();
        for (int i = 1; i <= 101; i++) d.SetNumber("caliber", "oal", 70 + i);
        for (int i = 0; i < 100; i++) d.Undo();
        Assert.False(d.CanUndo);
        Assert.Equal(71, d.GetNumber("caliber", "oal"));
        for (int i = 0; i < 100; i++) d.Redo();
        Assert.Equal(171, d.GetNumber("caliber", "oal"));
        for (int i = 0; i < 100; i++) d.Undo();
        Assert.False(d.CanUndo);
    }

    [Fact]
    public void Locked_CannotUndoOrRedo()
    {
        var d = Doc();
        d.SetNumber("caliber", "oal", 71);
        d.Locked = true;
        Assert.False(d.CanUndo);
        d.Undo();
        Assert.Equal(71, d.GetNumber("caliber", "oal"));
        d.Locked = false;
        d.Undo();
        d.Locked = true;
        Assert.False(d.CanRedo);
        d.Redo();
        Assert.Equal(70, d.GetNumber("caliber", "oal"));
    }

    [Fact]
    public void Undo_KeepsConfigViewStateAndElementOrder()
    {
        var d = Doc();
        var order = Names(d);
        d.SetNumber("caliber", "oal", 71);
        d.CurveFocusIdx = 3;
        d.Undo();
        Assert.Equal(3, d.CurveFocusIdx);
        Assert.Equal(order, Names(d));
    }

    [Fact]
    public void Undo_KeepsAConfigAddedAfterTheCapture()
    {
        var d = new LoadDocument(XDocument.Parse(
            "<GordonsReloadingTool><InnerBallistikInput><caliber /></InnerBallistikInput></GordonsReloadingTool>"));
        d.Set("caliber", "oal", "71");
        d.CurveFocusIdx = 2;
        d.Undo();
        Assert.Equal(2, d.CurveFocusIdx);
        Assert.Null(d.Get("caliber", "oal"));
    }

    [Fact]
    public void Undo_AfterSave_IsChanged()
    {
        var dir = Directory.CreateTempSubdirectory("grtundo-").FullName;
        try
        {
            var d = Doc();
            d.SetNumber("caliber", "oal", 71);
            GrtLoadFile.Save(d, Path.Combine(dir, "a.grtload"));
            Assert.False(d.Changed);
            d.Undo();
            Assert.True(d.Changed);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void UndoBackToTheSavedValues_IsNotChanged_RedoIsAgain()
    {
        var d = Doc();
        d.SetNumber("caliber", "oal", 71);
        Assert.True(d.Changed);
        d.Undo();
        Assert.False(d.Changed);   // the tab's name no longer red
        d.Redo();
        Assert.True(d.Changed);
        using (d.UndoStep())
        {
            d.SetNumber("caliber", "oal", 72);
            d.SetVar("caliberfile", "c_Z", "8");
        }
        d.Undo();
        d.Undo();
        Assert.False(d.Changed);

        var dir = Directory.CreateTempSubdirectory("grtundo-").FullName;
        try
        {
            d.SetNumber("caliber", "oal", 73);
            GrtLoadFile.Save(d, Path.Combine(dir, "a.grtload"));
            d.SetNumber("caliber", "oal", 74);
            d.Undo();
            Assert.False(d.Changed);   // back at the saved step
            d.Undo();
            Assert.True(d.Changed);    // the step before the save
            d.Redo();
            Assert.False(d.Changed);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Undo_RaisesValueChangedOnce_WholeLoad_OutsideTheLock()
    {
        var d = Doc();
        d.SetNumber("caliber", "oal", 71);
        var seen = new List<(string, string)>();
        bool readable = false;
        d.ValueChanged += (_, s, n) =>
        {
            seen.Add((s, n));
            readable = Task.Run(() => d.Get("caliber", "oal")).Wait(TimeSpan.FromSeconds(5));   // another thread: needs the lock free
        };
        d.Undo();
        Assert.Equal([("", "")], seen);
        Assert.True(readable);
    }

    [SampleFact]
    public void UndoRedo_KeepTheFilesWhitespace()
    {
        var d = GrtLoadFile.Open(Repo.Load("000 30-06"));
        static string Text(LoadDocument d) => d.Xml.ToString(SaveOptions.DisableFormatting);
        var before = Text(d);
        d.SetNumber("caliber", "oal", 71);
        var after = Text(d);
        d.Undo();
        Assert.Equal(before, Text(d));
        d.Redo();
        Assert.Equal(after, Text(d));
    }

    [Fact]
    public void Undo_KeepsTheAppendixAsItIsNow()
    {
        var d = Doc();
        d.SetNumber("caliber", "oal", 71);
        d.ReplaceSection(new XElement("appendix", new XElement("picture", "p")));
        d.Undo();
        d.Undo();
        Assert.Equal(70, d.GetNumber("caliber", "oal"));
        Assert.Equal("p", (string?)d.Xml.Root!.Element("InnerBallistikInput")!.Element("appendix")?.Element("picture"));
        Assert.Equal(expected: "title,config,caliber,caliberfile,gun,appendix", actual: Names(d));
    }
}
