// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The panels' smallest widths grow with View ▸ Size of text, a row's choice
/// and flag carry its tip and name like its text box, and the rows' glyph buttons grow with the text.</summary>
[Collection("IconSet")]   // ViewLook.Current and the application's resources are app-wide
public sealed class PanelTextSizeTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));

    public void Dispose()
    {
        ViewLook.Current.Sizes = ViewSizes.Standard;
        ViewLook.Current.Light = false;
        _ws.Dispose();
        _db.Dispose();
    }

    async Task<(Window Win, MainWindowViewModel Main, DocumentViewModel Doc)> Shown()
    {
        var vm = new MainWindowViewModel(_ws, _db, TestUserDb.Unused(), new FakeDialogs(), a => a());
        await vm.NewCommand.ExecuteAsync(null);
        var win = new Window { Width = 1600, Height = 1000, DataContext = vm, Content = new DocumentView { DataContext = vm.Selected } };
        win.Show();
        Dispatcher.UIThread.RunJobs();
        return (win, vm, vm.Selected!);
    }

    static FieldViewModel Field(DocumentViewModel vm, string section, string name) =>
        vm.Groups.SelectMany(g => g.Fields).Single(f => f.Def.Section == section && f.Def.Name == name);

    static (double Property, double Results) MinWidths(Window win)
    {
        var grid = win.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "PanelGrid");
        var results = grid.ColumnDefinitions[Grid.GetColumn(grid.Children.Single(c => c.Name == "ResultsColumn"))];
        var property = grid.ColumnDefinitions.Where(c => c.Width.IsStar && c != results).Select(c => c.MinWidth).Distinct();
        return (Assert.Single(property), results.MinWidth);
    }

    [AvaloniaFact]
    public async Task PanelMinWidths_GrowWithTheTextSize_AndFollowAChange()
    {
        var (win, _, _) = await Shown();
        try
        {
            Assert.Equal((240, 420), MinWidths(win));
            ViewLook.Current.Sizes = new ViewSizes(2, 1, 1);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal((480, 840), MinWidths(win));
            ViewLook.Current.Sizes = new ViewSizes(1.5, 1, 1);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal((360, 630), MinWidths(win));
        }
        finally { win.Close(); }
    }

    [AvaloniaFact]
    public async Task PanelMinWidths_MadeWhileTheTextIsLarge_AreLarge()
    {
        ViewLook.Current.Sizes = new ViewSizes(2, 1, 1);
        var (win, _, _) = await Shown();
        try { Assert.Equal((480, 840), MinWidths(win)); }
        finally { win.Close(); }
    }

    [AvaloniaFact]
    public async Task ChoiceAndFlag_CarryTheRowsTipAndName_LikeTheBox()
    {
        var (win, _, doc) = await Shown();
        try
        {
            var tail = Field(doc, "projectile", "gTailType");
            Assert.True(tail.IsChoice && tail.HasChildren);
            var combo = win.GetVisualDescendants().OfType<ComboBox>().Single(c => c.DataContext == tail);
            Assert.Equal(tail.Label, AutomationProperties.GetName(combo));
            Assert.Null(ToolTip.GetTip(combo));
            tail.Check = () => "a load's error";
            tail.Recheck();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("a load's error", ToolTip.GetTip(combo));
            var expand = win.GetVisualDescendants().OfType<Button>().Single(b => b.DataContext == tail && b.Command == tail.ToggleCommand);
            Assert.Equal(tail.Label, AutomationProperties.GetName(expand));

            var mp = Field(doc, "projectile", "mp");
            var box = win.GetVisualDescendants().OfType<TextBox>().Single(t => t.DataContext == mp);
            Assert.Equal(mp.Label, AutomationProperties.GetName(box));
        }
        finally { win.Close(); }
    }

    /// <summary>The one flag (shotshell) stays in the document, off the panels (GridRows), so its row is shown alone.</summary>
    [AvaloniaFact]
    public async Task Flag_CarriesTheRowsTipAndName()
    {
        var (win, _, doc) = await Shown();
        try
        {
            var shotshell = Field(doc, "caliber", "shotshell");
            Assert.True(shotshell.IsFlag);
            win.Content = new PropertyGrid { DataContext = doc, Rows = new object[] { shotshell } };
            Dispatcher.UIThread.RunJobs();
            var flag = win.GetVisualDescendants().OfType<CheckBox>().Single(c => c.DataContext == shotshell);
            Assert.Equal(shotshell.Label, AutomationProperties.GetName(flag));
            Assert.Null(ToolTip.GetTip(flag));
            shotshell.Check = () => "x";
            shotshell.Recheck();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("x", ToolTip.GetTip(flag));
        }
        finally { win.Close(); }
    }

    [AvaloniaFact]
    public async Task RowGlyphButtons_AndTheirLabelsRoom_GrowWithTheText()
    {
        ViewLook.Current.Sizes = new ViewSizes(1.5, 1, 1);
        var (win, _, doc) = await Shown();
        try
        {
            var mp = Field(doc, "projectile", "mp");
            Assert.True(mp.HasRuler);
            var ruler = win.GetVisualDescendants().OfType<Button>().Single(b => b.DataContext == mp && b.Classes.Contains("ruler"));
            Assert.Equal(24, ruler.Width);
            Assert.Equal(19.5, ruler.GetVisualDescendants().OfType<PathIcon>().Single().Width);
            var mc = Field(doc, "propellant", "mc");
            Assert.True(mc.HasAssist);
            var star = win.GetVisualDescendants().OfType<Button>().Single(b => b.DataContext == mc && b.Classes.Contains("star") && b.IsVisible);
            Assert.Equal(30, star.Width);
            Assert.Equal(18, star.GetVisualDescendants().OfType<PathIcon>().Single().Width);
            var label = win.GetVisualDescendants().OfType<TextBlock>().Single(t => t.DataContext == mc && t.Classes.Contains("label"));
            Assert.Equal(30, label.Margin.Left);   // the room for the ★, 20 at 100 %
        }
        finally { win.Close(); }
    }
}
