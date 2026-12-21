// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Grt.App.Fields;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The load grid's fixed label colours keep Gordon's look and say what they
/// mean to screen readers only (GMP's help, Input fields): the label's HelpText, and the input's after its tip.</summary>
[Collection("IconSet")]   // the application's resources are app-wide
public sealed class ToneHelpTests
{
    static FieldDef Def(string section, string name) =>
        FieldCatalog.Groups.SelectMany(g => g.Fields).Single(f => f.Section == section && f.Name == name);

    static FieldViewModel Field(LoadDocument doc, string section, string name) => new(doc, Def(section, name), () => UnitSet.Metric);

    [SampleFact]
    public void EachToneHasItsText_AMutedRowSaysItDoesNotApply()
    {
        var doc = GrtLoadFile.Open(Samples.First);
        Assert.Equal(Strings.Get("Field_Tone_Danger"), Field(doc, "caliber", "pMaxZul").ToneHelp);
        Assert.Equal(Strings.Get("Field_Tone_Danger"), Field(doc, "projectile", "gfriction").ToneHelp);
        Assert.Equal(Strings.Get("Field_Tone_Good"), Field(doc, "caliber", "sebert").ToneHelp);
        Assert.Equal(Strings.Get("Field_Tone_Good"), Field(doc, "propellant", "pt").ToneHelp);
        Assert.Equal(Strings.Get("Field_Tone_Dim"), Field(doc, "caliber", "Aeff").ToneHelp);
        var plain = Field(doc, "caliber", "casevol");
        Assert.Null(plain.ToneHelp);
        Assert.Equal(plain.Tip, plain.HelpText);   // a plain row: its tip alone, as before

        var muted = Field(doc, "projectile", "gpressure");
        var raised = new List<string?>();
        muted.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        muted.IsMuted = true;
        muted.UnavailableTip = Strings.Get("Field_Bnp1NotUsed");
        Assert.Equal(Strings.Get("Field_Tone_Muted"), muted.ToneHelp);
        Assert.Equal(Strings.Get("Field_Bnp1NotUsed") + "\n\n" + Strings.Get("Field_Tone_Muted"), muted.HelpText);
        Assert.Contains(nameof(FieldViewModel.ToneHelp), raised);
        Assert.True(raised.Count(n => n == nameof(FieldViewModel.HelpText)) >= 2);   // after IsMuted and after the tip
    }

    [Fact]
    public void AWorkedOutRowSaysSo_ARowWithAnEditorDoesNot()
    {
        Assert.Equal(Strings.Get("Field_Tone_Derived"), new InfoRow("Load density", () => ("90", "%")).ToneHelp);
        Assert.Null(new InfoRow("Gas leaks", () => ("Edit..", "")) { Edit = new CommunityToolkit.Mvvm.Input.RelayCommand(() => { }) }.ToneHelp);
    }

    /// <summary>The red label and box keep their colour and their hover tip; the texts are only on the automation side.</summary>
    [SampleAvaloniaFact]
    public void TheGridGivesTheTextToTheLabelAndTheBox()
    {
        var doc = GrtLoadFile.Open(Samples.First);
        var f = Field(doc, "caliber", "pMaxZul");
        var info = new InfoRow("Load density", () => ("90", "%"));
        var grid = new PropertyGrid { Rows = new object[] { f, info } };
        var window = new Window { Width = 600, Height = 300, Content = grid };
        window.Show();
        try
        {
            var labels = grid.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("label")).ToList();
            var label = labels.Single(t => t.Text == f.Label);
            Assert.Equal(Strings.Get("Field_Tone_Danger"), AutomationProperties.GetHelpText(label));
            Assert.Equal(Strings.Get("Field_Tone_Derived"), AutomationProperties.GetHelpText(labels.Single(t => t.Text == "Load density")));
            var box = grid.GetVisualDescendants().OfType<TextBox>().Single(b => b.IsEffectivelyVisible && b.DataContext == f);
            Assert.Equal(f.HelpText, AutomationProperties.GetHelpText(box));
            Assert.Equal(f.Tip, ToolTip.GetTip(box));   // the hover tip is the tip alone, as before
        }
        finally { window.Close(); }
    }
}
