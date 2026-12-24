// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Rectangle = Avalonia.Controls.Shapes.Rectangle;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.Tests;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;
using Avalonia.Media.Imaging;

namespace Grt.App.Tests;

public class SmokeTests
{
    /// <summary>Visual check against GRT: set GRT_CAPTURE_DIR to write the main window with the ladder sample
    /// at 1600×1000 as a PNG, then again with the charge strip reversed. Does nothing otherwise.</summary>
    [AvaloniaFact]
    public void Capture_MainWindow_WhenAsked()
    {
        var dir = Environment.GetEnvironmentVariable("GRT_CAPTURE_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        using var r = new Rig();
        r.W.Width = 1600;
        r.W.Height = 1000;
        Dispatcher.UIThread.RunJobs();
        r.W.CaptureRenderedFrame()!.Save(Path.Combine(dir, "grtmultiplatform-look.png"), PngBitmapEncoderOptions.Default);
        r.Vm.Selected!.LadderDescending = true;
        Dispatcher.UIThread.RunJobs();
        r.W.CaptureRenderedFrame()!.Save(Path.Combine(dir, "grtmultiplatform-look-reversed.png"), PngBitmapEncoderOptions.Default);
    }

    /// <summary>The three property panes say their own name over the labels; the Compact list,
    /// which holds values of all three, and the other windows' grids keep "Property".</summary>
    [SampleAvaloniaFact]
    public void PropertyPanes_NameThemselvesInTheirHeader()
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        string? Head(string grid) => r.W.GetVisualDescendants().OfType<PropertyGrid>().Single(g => g.Name == grid)
            .FindControl<TextBlock>("HeadingText")!.Text;
        Assert.Equal("Cartridge Properties", Head("LeftGrid"));
        Assert.Equal("Projectile Properties", Head("ProjectileGrid"));
        Assert.Equal("Propellant Properties", Head("PropellantGrid"));
        Assert.Equal("Property", Head("CompactGrid"));
        Assert.Equal("Property", new PropertyGrid().FindControl<TextBlock>("HeadingText")!.Text);
    }

    /// <summary>Visual check: with GRT_CAPTURE_DIR set, writes the main window with the ladder sample in
    /// imperial units, the property grid showing the powder mass as "46.50 gr".</summary>
    [AvaloniaFact]
    public void Capture_PropertyGridInGrains_WhenAsked()
    {
        var dir = Environment.GetEnvironmentVariable("GRT_CAPTURE_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        using var r = new Rig();
        r.Ws.SetUnits(UnitSet.Imperial);
        r.W.Width = 1600;
        r.W.Height = 1000;
        Dispatcher.UIThread.RunJobs();
        r.W.CaptureRenderedFrame()!.Save(Path.Combine(dir, "property-grid-gr.png"), PngBitmapEncoderOptions.Default);
    }

    /// <summary>Visual check of GRT's toolbar pictures: with GRT_CAPTURE_DIR set, writes the main window and the help
    /// window with the coloured set, then again after View → Mono icons.</summary>
    [AvaloniaFact]
    public void Capture_ToolbarIcons_WhenAsked()
    {
        var dir = Environment.GetEnvironmentVariable("GRT_CAPTURE_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        Help.Install(new FakeDialogs());
        using var r = new Rig();
        r.W.Width = 1200;
        r.W.Height = 700;
        try
        {
            foreach (var set in new[] { "coloured", "mono" })
            {
                if (set == "mono") r.Vm.ToggleMonoIconsCommand.Execute(null);
                Dispatcher.UIThread.RunJobs();
                r.W.CaptureRenderedFrame()!.Save(Path.Combine(dir, $"grtmultiplatform-icons-{set}.png"), PngBitmapEncoderOptions.Default);
                var help = Help.Open("doku:toolbar");
                Dispatcher.UIThread.RunJobs();
                help.CaptureRenderedFrame()!.Save(Path.Combine(dir, $"grtmultiplatform-icons-help-{set}.png"), PngBitmapEncoderOptions.Default);
            }
        }
        finally { IconSet.Mono = false; }
    }

    /// <summary>Visual check against GRT's tail assistant: with GRT_CAPTURE_DIR set, writes the window on the ladder
    /// sample (Boattail, inches) as a PNG.</summary>
    [AvaloniaFact]
    public void Capture_TailWindow_WhenAsked()
    {
        var dir = Environment.GetEnvironmentVariable("GRT_CAPTURE_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        using var r = new Rig();
        r.Ws.SetUnits(UnitSet.Imperial);
        Dispatcher.UIThread.RunJobs();
        var w = new TailWindow { DataContext = NewTailVm(r) };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        w.CaptureRenderedFrame()!.Save(Path.Combine(dir, "grtmultiplatform-tail.png"), PngBitmapEncoderOptions.Default);
    }

    /// <summary>Visual check against GRT's Aeff assistant: with GRT_CAPTURE_DIR set, writes the window on the ladder
    /// sample (inches, as GRT's screenshot) as a PNG.</summary>
    [AvaloniaFact]
    public void Capture_AeffWindow_WhenAsked()
    {
        var dir = Environment.GetEnvironmentVariable("GRT_CAPTURE_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        using var r = new Rig();
        r.Ws.SetUnits(UnitSet.Imperial);
        Dispatcher.UIThread.RunJobs();
        var w = new AeffWindow { DataContext = NewAeffVm(r) };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        w.CaptureRenderedFrame()!.Save(Path.Combine(dir, "grtmultiplatform-aeff.png"), PngBitmapEncoderOptions.Default);
    }

    [SampleAvaloniaFact]
    public void MainWindow_ShowsALoadWithFieldsResultsAndChart()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null);
        w.Show();
        ws.Open(Samples.Load(Samples.Ladder));
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while ((vm.Selected?.Summary.Count ?? 0) == 0 && DateTime.UtcNow < deadline)
            Dispatcher.UIThread.RunJobs();

        Assert.Equal(BuildInfo.WindowTitle + " - [" + Samples.Ladder + "]", w.Title);
        Assert.NotEmpty(vm.Selected!.Summary);
        var tabs = w.FindControl<TabControl>("Tabs")!;
        Assert.Equal(1, tabs.ItemCount);
        Assert.NotNull(w.GetVisualDescendant<ScottPlot.Avalonia.AvaPlot>());
        Assert.Contains(w.GetVisualDescendants<TextBox>(), t => t.Text == vm.Selected.Groups[0].Fields[1].Text);
        // As in GRT, the names are in the 🔍 rows; no name box is listed.
        var boxes = w.GetVisualDescendants<TextBox>().Where(t => t.DataContext is FieldViewModel).ToList();
        Assert.NotEmpty(boxes);
        Assert.DoesNotContain(boxes, t => ((FieldViewModel)t.DataContext!).Def is { Kind: Grt.App.Fields.FieldKind.Text } d
            && d.Name is not ("gUBCS" or "primer" or "brass" or "tuner"));   // Construction / Material is GRT's one text row; Primer, Brass and Tuner GMP's
        w.Close();
    }

    /// <summary>GRT's info line under the file path: hovering a property row shows its help, hovering elsewhere clears it.</summary>
    [SampleAvaloniaFact]
    public void HoveringAPropertyRow_ShowsItsHelpOnTheInfoLine()
    {
        using var r = new Rig();
        var info = r.W.GetVisualDescendants<TextBlock>().Single(t => t.Name == "InfoLine");
        var icon = r.W.GetVisualDescendants<Control>().Single(c => c.Name == "InfoIcon");
        var expert = r.W.GetVisualDescendants<Control>().Single(c => c.Name == "ExpertMark");
        Assert.True(string.IsNullOrEmpty(info.Text));
        Assert.False(icon.IsVisible);
        Assert.True(expert.IsVisible);   // GRT's expert-mode mark starts the line, message or not
        // GRT's white line goes unseen, so ours is in its own colour
        Assert.Equal(Color.Parse("#F2C94C"), Assert.IsAssignableFrom<ISolidColorBrush>(info.Foreground).Color);
        var label = r.W.GetVisualDescendants<TextBlock>()
            .First(t => t.Classes.Contains("label") && t.DataContext is FieldViewModel { Def.Name: "ps" });
        r.W.MouseMove(Center(label, r.W));
        Rest(info);
        Assert.StartsWith("The initial gas pressure (ps)", info.Text);
        Assert.True(icon.IsVisible);

        var results = r.W.GetVisualDescendants<Control>().Single(c => c.Name == "ResultsColumn");
        r.W.MouseMove(Center(results, r.W));
        Dispatcher.UIThread.RunJobs();
        Assert.True(string.IsNullOrEmpty(info.Text));
        Assert.False(icon.IsVisible);
    }

    /// <summary>A help too long for one line wraps instead of running off screen. (user): the info line is
    /// always two lines tall, so the panels under it never jump as the mouse goes from no help, to a one-line help, to a
    /// two-line help and back.</summary>
    [SampleAvaloniaFact]
    public void InfoLine_StaysTwoLinesTall_WhateverHelpIsUnderTheMouse()
    {
        using var r = new Rig();
        r.W.Width = 600;   // the long help no longer fits on one line
        var info = r.W.GetVisualDescendants<TextBlock>().Single(t => t.Name == "InfoLine");
        var bar = r.W.GetVisualDescendants<Control>().Single(c => c.Name == "InfoBar");
        Dispatcher.UIThread.RunJobs();
        var height = bar.Bounds.Height;
        var oneLine = r.W.GetVisualDescendants<TextBlock>().First(t => t.Classes.Contains("label")).Bounds.Height;
        Assert.True(height > oneLine * 1.5, $"{height} vs {oneLine}: room for two lines with no help shown");

        r.W.MouseMove(HoverPoint(r, "ps"));
        Rest(info);
        Assert.False(string.IsNullOrEmpty(info.Text));
        Assert.Equal(TextWrapping.Wrap, info.TextWrapping);
        Assert.True(info.Bounds.Height > oneLine * 1.5, $"{info.Bounds.Height} vs {oneLine}: the long help wraps");
        Assert.Equal(height, bar.Bounds.Height, 1);

        AvaloniaHeadlessPlatform.ForceRenderTimerTick();   // hit-testing reads the last rendered frame
        var shortRow = r.W.GetVisualDescendants<TextBlock>()
            .Where(t => t.Classes.Contains("label") && t.IsEffectivelyVisible && r.W.InputHitTest(TextStart(t, r.W)) == t
                && t.DataContext is FieldViewModel { Info: { Length: > 0 } })
            .MinBy(t => ((FieldViewModel)t.DataContext!).Info!.Length)!;
        r.W.MouseMove(TextStart(shortRow, r.W));
        Rest(info);
        Assert.Equal(((FieldViewModel)shortRow.DataContext!).Info, info.Text);
        Assert.Equal(height, bar.Bounds.Height, 1);

        var results = r.W.GetVisualDescendants<Control>().Single(c => c.Name == "ResultsColumn");
        r.W.MouseMove(results.TranslatePoint(new Point(10, results.Bounds.Height / 2), r.W)!.Value);   // no help there
        Dispatcher.UIThread.RunJobs();
        Assert.True(string.IsNullOrEmpty(info.Text));
        Assert.Equal(height, bar.Bounds.Height, 1);
    }

    /// <summary>View ▸ Inspector / Tooltips. On, a help waits until the mouse rests on its row, and
    /// going to another row clears it at once; off, the info line is gone, the panels move up into its room and no
    /// help shows however long the mouse rests.</summary>
    [SampleAvaloniaFact]
    public void Inspector_HelpWaitsForTheMouseToRest_AndOffGivesTheLinesRoomToThePanels()
    {
        using var r = new Rig();
        var info = r.W.GetVisualDescendants<TextBlock>().Single(t => t.Name == "InfoLine");
        var bar = r.W.GetVisualDescendants<Control>().Single(c => c.Name == "InfoBar");
        var panels = r.W.GetVisualDescendants<Control>().Single(c => c.Name == "PanelScroll");
        Dispatcher.UIThread.RunJobs();
        Assert.True(r.Vm.Inspector);
        Assert.True(bar.IsVisible);
        var top = panels.TranslatePoint(default, r.W)!.Value.Y;

        r.W.MouseMove(HoverPoint(r, "ps"));
        Dispatcher.UIThread.RunJobs();
        Assert.True(string.IsNullOrEmpty(info.Text), "no help while the mouse has not rested yet");
        Rest(info);
        Assert.StartsWith("The initial gas pressure (ps)", info.Text);
        r.W.MouseMove(HoverPoint(r, "ps") + new Point(1, 0));   // a nudge within the row keeps it
        Dispatcher.UIThread.RunJobs();
        Assert.StartsWith("The initial gas pressure (ps)", info.Text);

        r.W.MouseMove(HoverPoint(r, "oal"));   // another row: the old help goes at once, the new one waits
        Dispatcher.UIThread.RunJobs();
        Assert.True(string.IsNullOrEmpty(info.Text));
        Rest(info);
        Assert.False(string.IsNullOrEmpty(info.Text));
        Assert.DoesNotContain("initial gas pressure", info.Text);

        r.Vm.ToggleInspectorCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(bar.IsVisible);
        Assert.True(string.IsNullOrEmpty(info.Text));
        var upTop = panels.TranslatePoint(default, r.W)!.Value.Y;
        Assert.True(upTop < top - 20, $"{upTop} vs {top}: the panels take the line's room");
        r.W.MouseMove(HoverPoint(r, "ps"));
        Rest(info, TimeSpan.FromMilliseconds(DocumentView.InfoSettle.TotalMilliseconds * 2));
        Assert.True(string.IsNullOrEmpty(info.Text), "no help with the Inspector off");

        r.Vm.ToggleInspectorCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(bar.IsVisible);
        Assert.Equal(top, panels.TranslatePoint(default, r.W)!.Value.Y, 1);
    }

    /// <summary>Lets the mouse rest until the info line shows a help, or for at most <paramref name="max"/>.</summary>
    static void Rest(TextBlock info, TimeSpan? max = null)
    {
        var deadline = DateTime.UtcNow + (max ?? TimeSpan.FromSeconds(3));
        do { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
        while ((max != null || string.IsNullOrEmpty(info.Text)) && DateTime.UtcNow < deadline);
        Dispatcher.UIThread.RunJobs();
    }

    static TextBlock InfoLabel(Rig r, string name) => r.W.GetVisualDescendants<TextBlock>()
        .First(t => t.Classes.Contains("label") && t.IsEffectivelyVisible && t.DataContext is FieldViewModel f && f.Def.Name == name);

    /// <summary>A point on a row label's first letters once the label is scrolled into a narrow window (the
    /// panels scroll sideways; a narrow label is cut to "…", and a TextBlock is hit only where its text is drawn).</summary>
    static Point HoverPoint(Rig r, string name)
    {
        Dispatcher.UIThread.RunJobs();
        InfoLabel(r, name).BringIntoView();
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();   // hit-testing reads the last rendered frame
        return TextStart(InfoLabel(r, name), r.W);
    }

    static Point TextStart(TextBlock t, Visual to) => t.TranslatePoint(new Point(3, t.Bounds.Height / 2), to)!.Value;

    /// <summary>View > Show property fields > Results diagram off crashed GMP.</summary>
    [SampleAvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void HidingTheResults_DoesNotCrash(bool expert)
    {
        using var r = new Rig();
        r.Vm.ExpertMode = expert;
        Dispatcher.UIThread.RunJobs();
        r.Vm.TogglePanelCommand.Execute(Panels.Results);
        Dispatcher.UIThread.RunJobs();
        r.W.UpdateLayout();
        r.Doc.SetNumber("caliber", "oal", r.Original + 0.1, r.Doc.UnitOf("caliber", "oal") ?? "mm");
        var deadline = DateTime.UtcNow.AddSeconds(3);
        while (DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
        r.W.UpdateLayout();
        Assert.False(r.Vm.ShownPanels.HasFlag(Panels.Results));
    }

    /// <summary>Every mix of shown panels lays out, from all six down to none.</summary>
    [SampleAvaloniaFact]
    public void EveryPanelMix_LaysOut()
    {
        using var r = new Rig();
        for (var p = Panels.All; p >= Panels.None; p--)
        {
            r.Vm.ExpertPanels = p;
            Dispatcher.UIThread.RunJobs();
            r.W.UpdateLayout();
        }
        Assert.Equal(Panels.None, r.Vm.ShownPanels);
    }

    /// <summary>GRT shows the initial pressure (caliber ps) and bullet resistance red, as max. allowed pressure.</summary>
    [SampleAvaloniaTheory]
    [InlineData("ps")]
    [InlineData("gfriction")]
    public void InitialPressureAndBulletResistance_UseDangerColor(string name)
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        var label = r.W.GetVisualDescendants<TextBlock>()
            .First(t => t.Classes.Contains("label") && t.DataContext is FieldViewModel f && f.Def.Name == name);
        var box = r.W.GetVisualDescendants<TextBox>().First(t => t.DataContext is FieldViewModel f && f.Def.Name == name);
        Assert.Equal(ThemeTests.Brush("GrtDanger"), ((ISolidColorBrush)label.Foreground!).Color);
        Assert.Equal(ThemeTests.Brush("GrtDanger"), ((ISolidColorBrush)box.Foreground!).Color);
    }

    /// <summary>GRT greys the label of a value it works out (projectile path, Effective case volume, sectional
    /// density), not only the value. The gas leakage row opens an editor, so it stays white.</summary>
    [SampleAvaloniaFact]
    public void WorkedOutRows_GreyTheirLabel()
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        Color LabelOf(string key) => ((ISolidColorBrush)r.W.GetVisualDescendants<TextBlock>()
            .First(t => t.Classes.Contains("label") && t.DataContext is InfoRow i && i.Label == Strings.Get(key)).Foreground!).Color;
        foreach (var key in new[] { "Grid_ProjectilePath", "Grid_EffCaseVolume", "Grid_GuidedSeatingDepth", "Grid_SectionalDensity" })
            Assert.Equal(ThemeTests.Brush("GrtDerived"), LabelOf(key));
        Assert.NotEqual(ThemeTests.Brush("GrtDerived"), LabelOf("Grid_Leakage"));
    }

    /// <summary>GRT greys Effective cross-section's label; its value stays an ordinary input.</summary>
    [SampleAvaloniaFact]
    public void EffCrossSection_GreysItsLabelOnly()
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        var label = r.W.GetVisualDescendants<TextBlock>()
            .First(t => t.Classes.Contains("label") && t.DataContext is FieldViewModel f && f.Def.Name == "Aeff");
        var box = r.W.GetVisualDescendants<TextBox>().First(t => t.DataContext is FieldViewModel f && f.Def.Name == "Aeff");
        Assert.Equal(ThemeTests.Brush("GrtDerived"), ((ISolidColorBrush)label.Foreground!).Color);
        Assert.NotEqual(ThemeTests.Brush("GrtDerived"), ((ISolidColorBrush)box.Foreground!).Color);
        Assert.False(box.IsReadOnly);
    }

    /// <summary>Rows are as tight as GRT's, and a value's text still fits its row, not clipped.</summary>
    [SampleAvaloniaFact]
    public void PropertyRows_FitTheirTextAtGrtSpacing()
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        var box = r.W.GetVisualDescendants<TextBox>().First(t => t.DataContext is FieldViewModel f && f.Def.Name == "ps");
        var text = box.GetVisualDescendants<Avalonia.Controls.Presenters.TextPresenter>().Single();
        Assert.Equal(20, box.Bounds.Height);
        var top = text.TranslatePoint(new Point(0, 0), box)!.Value.Y;
        Assert.True(top >= 0 && top + text.Bounds.Height <= box.Bounds.Height, $"text {top}+{text.Bounds.Height} in {box.Bounds.Height}");
    }

    static Point Center(Visual v, Visual to) => v.TranslatePoint(new Point(v.Bounds.Width / 2, v.Bounds.Height / 2), to)!.Value;

    /// <summary>Many users never look in the menus, so the Ballistic calculator has a button in the plugin
    /// icon group too. Off without a load, as the menu item; on with one it opens the calculator.</summary>
    [SampleAvaloniaFact]
    public void Toolbar_BallisticButton_OpensTheCalculator()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        var dialogs = new FakeDialogs();
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), dialogs, a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null);
        w.Show();
        var button = w.Part<Button>("BallisticButton");
        Assert.False(button.IsEffectivelyEnabled);
        ws.Open(Samples.Load(Samples.Ladder));
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (vm.Selected == null && DateTime.UtcNow < deadline)
            Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        Assert.True(button.IsEffectivelyEnabled);
        Assert.Equal(Grt.App.Strings.Plain("Cmd_BallisticCalculator"), ToolTip.GetTip(button));
        button.Command!.Execute(button.CommandParameter);
        Assert.Single(dialogs.Ballistics);
        w.Close();
    }

    [AvaloniaFact]
    public void MainWindow_HasGrtIcon()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null);
        Assert.NotNull(w.Icon);
        Assert.True(Avalonia.Platform.AssetLoader.Exists(new Uri("avares://GRTMultiPlatform/Assets/GRTMultiPlatform.ico")));
    }

    /// <summary>On a short screen (a Linux PC, 1280×800) an open ladder covered the chart: the results column
    /// couldn't scroll, so the chart kept its 250 minimum by overlapping the rows above it.</summary>
    [SampleAvaloniaFact]
    public void TallWindow_ChartFillsTheRestOfTheColumn()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null) { Width = 1600, Height = 1000 };
        w.Show();
        ws.Open(Samples.Load(Samples.Ladder));
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while ((vm.Selected?.LadderRows.Count ?? 0) == 0 && DateTime.UtcNow < deadline)
            Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();

        var chart = w.GetVisualDescendant<ScottPlot.Avalonia.AvaPlot>()!;
        var bottom = chart.TranslatePoint(new Point(0, chart.Bounds.Height), w)!.Value.Y;
        Assert.True(bottom > w.Bounds.Height - 30, $"chart bottom {bottom} of {w.Bounds.Height}");
    }

    [SampleAvaloniaFact]
    public void ShortWindow_ResultsColumnScrolls_ChartStaysBelowTheLadder()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null) { Width = 1280, Height = 500 };
        w.Show();
        ws.Open(Samples.Load(Samples.Ladder));
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while ((vm.Selected?.LadderRows.Count ?? 0) == 0 && DateTime.UtcNow < deadline)
            Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();

        var ladder = w.GetVisualDescendants<ItemsControl>().Single(i => i.Name == "LadderStrip");
        var chart = w.GetVisualDescendant<ScottPlot.Avalonia.AvaPlot>()!;
        double Top(Avalonia.Visual v) => v.TranslatePoint(new Point(0, 0), w)!.Value.Y;
        Assert.True(Top(chart) >= Top(ladder) + ladder.Bounds.Height, $"chart {Top(chart)} vs ladder bottom {Top(ladder) + ladder.Bounds.Height}");
        Assert.True(chart.Bounds.Height >= 250, $"chart height {chart.Bounds.Height}");
    }

    /// <summary>On a short screen the column scrolls the chart under the pointer, and further wheel turns
    /// zoomed the chart out. The wheel scrolls the column only; the chart keeps its axes.</summary>
    [SampleAvaloniaFact]
    public void Wheel_OverTheChart_ScrollsTheColumn_NotTheChart()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null) { Width = 1280, Height = 500 };
        w.Show();
        ws.Open(Samples.Load(Samples.Ladder));
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while ((vm.Selected?.LadderRows.Count ?? 0) == 0 && DateTime.UtcNow < deadline)
            Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();

        var chart = w.GetVisualDescendant<ScottPlot.Avalonia.AvaPlot>()!;
        var column = Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<ScrollViewer>(chart)!;
        column.Offset = new Vector(0, column.Extent.Height - column.Viewport.Height - 40);
        Dispatcher.UIThread.RunJobs();
        var before = chart.Plot.Axes.GetLimits();
        var offset = column.Offset.Y;
        var topLeft = chart.TranslatePoint(new Point(0, 0), w)!.Value;
        var over = new Point(topLeft.X + chart.Bounds.Width / 2, Math.Min(topLeft.Y + 100, w.Height - 20));

        for (var i = 0; i < 3; i++) w.MouseWheel(over, new Vector(0, -1)); // the first reaches the column's end
        Dispatcher.UIThread.RunJobs();

        Assert.True(column.Offset.Y > offset, $"column offset {offset} -> {column.Offset.Y}");
        Assert.Equal(before, chart.Plot.Axes.GetLimits());
    }

    [SampleAvaloniaFact]
    public void Menu_HasGrtsSevenMenus_InOrder()
    {
        using var r = new Rig();
        var menu = r.W.FindControl<Menu>("MainMenu")!;
        Assert.Equal(
            new[] { "Menu_File", "Menu_Edit", "Menu_View", "Menu_LoadData", "Menu_Extras", "Menu_Plugins", "Menu_Help" }.Select(Strings.Get),
            menu.Items.OfType<MenuItem>().Select(m => m.Header as string));
    }

    [SampleAvaloniaFact]
    public void Menu_FileNew_RunsNewCommand()
    {
        using var r = new Rig();
        var file = r.W.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().First();
        var item = file.Items.OfType<MenuItem>().First(m => (string?)m.Header == Strings.Get("Cmd_New"));
        Assert.Same(r.Vm.NewCommand, item.Command);
    }

    [SampleAvaloniaFact]
    public void Menu_Plugins_ListsPluginItems()
    {
        using var r = new Rig();
        r.Vm.PluginItems.Add(new Grt.PluginHost.PluginItem("x", "p.x", "Chrono", "Import chrono", "", true, false, true));
        var plugins = r.W.Part<MenuItem>("PluginsMenu");
        plugins.Open();
        Dispatcher.UIThread.RunJobs();
        var item = Assert.IsType<MenuItem>(plugins.ContainerFromIndex(0));
        Assert.Equal("Chrono", item.Header);
        Assert.Same(r.Vm.InvokePluginCommand, item.Command);
        plugins.Close();
    }

    [SampleAvaloniaFact]
    public void KeyboardNew_OpensATab()
    {
        using var r = new Rig();
        r.W.KeyPress(Key.N, CommandKey(r.W), PhysicalKey.N, "n");
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (r.Vm.Tabs.Count < 2 && DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, r.Vm.Tabs.Count);
    }

    [SampleAvaloniaFact]
    public void PathLine_FollowsTheSelectedTab()
    {
        using var r = new Rig();
        TextBlock PathLine() => r.W.Documents.SelectedView!.GetVisualDescendants<TextBlock>().Single(t => t.Name == "PathLine");
        Assert.Equal(r.Doc.Path, PathLine().Text);
        r.Ws.Open(Samples.First);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (r.Vm.Tabs.Count < 2 && DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Samples.First, PathLine().Text);
    }

    [SampleAvaloniaFact]
    public void PathLine_HasTheSelectedTabsTextColour()   // GRT's flat tab field draws it in TextColor
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        var tab = DocumentTabs(r.W).Single(t => t.IsSelected);
        var path = r.W.GetVisualDescendants<TextBlock>().Single(t => t.Name == "PathLine");
        Assert.Equal(((Avalonia.Media.ISolidColorBrush)tab.Foreground!).Color,
                     ((Avalonia.Media.ISolidColorBrush)path.Foreground!).Color);
    }

    [SampleAvaloniaFact]
    public void SelectedTab_HasTheTabBorderOnTop()
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        var tab = DocumentTabs(r.W).Single(t => t.IsSelected);
        var root = tab.GetVisualDescendants<Border>().First(b => b.Name == "PART_LayoutRoot");
        Assert.Equal(2, root.BorderThickness.Top);
        Assert.Equal(ThemeTests.Brush("GrtTabBorder"), ((Avalonia.Media.ISolidColorBrush)root.BorderBrush!).Color);
    }

    [SampleAvaloniaFact]
    public void Body_HasThreeColumns_InGrtsOrder()
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        double Left(string name) => r.W.GetVisualDescendants<Control>().Single(c => c.Name == name).TranslatePoint(new Point(0, 0), r.W)!.Value.X;
        Assert.True(Left("LeftGrid") < Left("ProjectileGrid"));
        Assert.Equal(Left("ProjectileGrid"), Left("PropellantGrid"));
        Assert.True(Left("PropellantGrid") < Left("ResultsColumn"));
    }

    [SampleAvaloniaFact]
    public void MaxPressure_UsesDangerColor()
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        var box = r.W.GetVisualDescendants<TextBox>().Single(t => t.DataContext is FieldViewModel { Def.Name: "pMaxZul" });
        Assert.Equal(ThemeTests.Brush("GrtDanger"), ((Avalonia.Media.ISolidColorBrush)box.Foreground!).Color);
    }

    [SampleAvaloniaFact]
    public void MeasureMark_RedUntilTheTick_GreenAfter_TheCrossTakesItBack()   // Measure your own
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        var box = r.W.GetVisualDescendants<TextBox>().Single(t => t.DataContext is FieldViewModel { Def.Name: "casevol" });
        var tick = r.W.GetVisualDescendants<Button>().Single(b => b.Classes.Contains("tick") && b.DataContext == box.DataContext);
        var cross = r.W.GetVisualDescendants<Button>().Single(b => b.Classes.Contains("untick") && b.DataContext == box.DataContext);
        Assert.Contains("unverified", box.Classes);
        Assert.Equal(ThemeTests.Brush("GrtDanger"), ((Avalonia.Media.ISolidColorBrush)box.Foreground!).Color);
        Assert.True(tick.IsVisible);
        Assert.False(cross.IsVisible);
        Assert.False(tick.IsTabStop);
        tick.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("verified", box.Classes);
        Assert.DoesNotContain("unverified", box.Classes);
        Assert.False(tick.IsVisible);
        Assert.True(cross.IsVisible);
        cross.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("unverified", box.Classes);
        Assert.True(tick.IsVisible);
    }

    [SampleAvaloniaFact]
    public void Ruler_CommitsThePendingEdit_First()
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        var box = r.W.GetVisualDescendants<TextBox>().Single(t => t.DataContext is FieldViewModel { Def.Name: "oal" });
        box.Focus();
        box.Text = "70";   // typed, not committed (LostFocus binding)
        var ruler = r.W.GetVisualDescendants<Button>().Single(b => b.Classes.Contains("ruler") && b.DataContext is FieldViewModel { Def.Name: "oal" });
        ruler.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        var f = (FieldViewModel)box.DataContext!;
        Assert.Equal("in", f.UnitLabel);
        Assert.Equal(0.07, f.BaseValue!.Value, 6);   // 70 mm written before the switch
    }

    [SampleAvaloniaFact]
    public void SearchRow_RunsPickCommand_ForItsGroup()
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        var button = r.W.GetVisualDescendants<Button>().First(b => b.DataContext is SearchRow { Group.Def.Section: "projectile" });
        Assert.Same(r.Vm.Selected!.PickCommand, button.Command);
        Assert.Same(r.Vm.Selected.Groups[2], button.CommandParameter);
    }

    /// <summary>A 1366×768 laptop (work area 728 high): every column stays on screen at its minimum width.</summary>
    [SampleAvaloniaFact]
    public void SmallScreen_AllThreeColumnsFit()
    {
        using var r = new Rig();
        r.W.Width = 1366;
        r.W.Height = 728;
        Dispatcher.UIThread.RunJobs();
        foreach (var (name, min) in new[] { ("LeftGrid", 240.0), ("ProjectileGrid", 240.0), ("ResultsColumn", 420.0) })
        {
            var c = r.W.GetVisualDescendants<Control>().Single(x => x.Name == name);
            var left = c.TranslatePoint(new Point(0, 0), r.W)!.Value.X;
            Assert.True(c.Bounds.Width >= min, $"{name} width {c.Bounds.Width}");
            Assert.True(left + c.Bounds.Width <= 1366 + 0.5, $"{name} right edge {left + c.Bounds.Width}");
        }
    }

    /// <summary>The panels are outlined cards with 6 px gutters between them.</summary>
    [SampleAvaloniaFact]
    public void Panels_AreCardsWithGutters()
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        var cards = new[] { "LeftGrid", "DrawingPane", "ProjectileGrid", "PropellantGrid", "ResultsColumn" }
            .Select(n => r.W.GetVisualDescendants<Control>().Single(x => x.Name == n)).ToList();
        Assert.All(cards, c => Assert.Contains("pane", c.Classes));
        var left = (TemplatedControl)cards[0];
        Assert.Equal(new CornerRadius(4), left.CornerRadius);
        Assert.Equal(new Thickness(1), left.BorderThickness);
        double Right(Control c) => c.TranslatePoint(new Point(c.Bounds.Width, 0), r.W)!.Value.X;
        double Left(Control c) => c.TranslatePoint(new Point(0, 0), r.W)!.Value.X;
        Assert.Equal(6, Left(cards[2]) - Right(cards[0]), 1);
        Assert.Equal(6, Left(cards[4]) - Right(cards[2]), 1);
    }

    /// <summary>The document tabs only, not the Results view's own tab strip.</summary>
    static IEnumerable<TabItem> DocumentTabs(MainWindow w) => w.GetVisualDescendants<TabItem>().Where(t => t.Parent is TabControl { Name: "Tabs" });

    static T Named<T>(MainWindow w, string name) where T : Control => w.GetVisualDescendants<T>().Single(c => c.Name == name);

    /// <summary>A configured "Title &amp; Summary" replaces the built-in heading; its size marks and highlight show.</summary>
    [SampleAvaloniaFact]
    public void Results_ConfiguredHeading_ReplacesTheBuiltIn()
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        var heading = Named<SummaryHeadingView>(r.W, "SummaryHeading");
        Assert.False(heading.IsVisible);
        Assert.True(Named<TextBlock>(r.W, "ResultTitle").IsEffectivelyVisible);

        r.Vm.ResultsSummary = "!!===~~work.CaliberName~~===!!\r**L3**: //x//\r----";
        Dispatcher.UIThread.RunJobs();
        Assert.True(heading.IsEffectivelyVisible);
        Assert.False(Named<TextBlock>(r.W, "ResultTitle").IsEffectivelyVisible);
        var lines = heading.GetVisualDescendants<TextBlock>().ToList();
        var title = lines[0].Inlines!.OfType<Avalonia.Controls.Documents.Run>().Single();
        Assert.Equal(r.Doc.Get("caliber", "CaliberName"), title.Text);
        Assert.Equal(16, title.FontSize);
        Assert.Equal(ThemeTests.Brush("GrtAccent"), ((Avalonia.Media.ISolidColorBrush)title.Foreground!).Color);
        var runs = lines[1].Inlines!.OfType<Avalonia.Controls.Documents.Run>().ToList();
        Assert.Equal(Avalonia.Media.FontWeight.Bold, runs[0].FontWeight);
        Assert.Equal(Avalonia.Media.FontStyle.Italic, runs[2].FontStyle);
        Assert.Single(heading.GetVisualDescendants<Border>(), b => b.Name == "Rule");
    }

    [SampleAvaloniaFact]
    public void Results_ShowTitleAndColoredLabels()
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Strings.Get("Tab_Results"), Assert.IsType<TabItem>(Named<TabControl>(r.W, "ResultTabs").Items[0]).Header);
        Assert.Equal(r.Doc.Get("caliber", "CaliberName"), Named<TextBlock>(r.W, "ResultTitle").Text);
        var label = Named<ItemsControl>(r.W, "SummaryColumns").GetVisualDescendants<TextBlock>()
            .First(t => t.Text == Strings.Get("Result_MaxPressure") + ":");
        Assert.Equal(ThemeTests.Brush("GrtPressure"), ((Avalonia.Media.ISolidColorBrush)label.Foreground!).Color);
        var cells = ((SummaryList)label.Parent!).Children;
        var value = (TextBlock)cells[cells.IndexOf(label) + 1];
        Assert.Equal(ThemeTests.Brush("GrtPressure"), ((Avalonia.Media.ISolidColorBrush)value.Foreground!).Color);
    }

    /// <summary>GRT's ruler after a result value shows while the mouse is over its row and a click
    /// switches that quantity's unit (bar ↔ psi) for the lists and the big line; the other quantities keep theirs,
    /// and a row without a changeable unit (Burnt propellant) has no ruler.</summary>
    [SampleAvaloniaFact]
    public void Results_RulerShowsOnHover_AndClickingItTogglesThatQuantitysUnit()
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        var vm = r.Vm.Selected!;
        var pressure = r.Ws.Units.Result(Quantity.Pressure);
        var velocity = r.Ws.Units.Result(Quantity.Velocity);
        var next = UnitCatalog.Next(pressure);
        Assert.NotEqual(pressure, next);

        (SummaryList List, int Index) Row(string key)
        {
            var label = Named<ItemsControl>(r.W, "SummaryColumns").GetVisualDescendants<TextBlock>()
                .Single(t => t.Text == Strings.Get(key) + ":");
            var list = (SummaryList)label.Parent!;
            return (list, list.Children.IndexOf(label));
        }
        Control Ruler((SummaryList List, int Index) row) => row.List.Children[row.Index + 2];
        TextBlock Value((SummaryList List, int Index) row) => (TextBlock)row.List.Children[row.Index + 1];

        var pmax = Row("Result_MaxPressure");
        var burnt = Row("Result_Burnt");
        Assert.EndsWith(" " + pressure.Label, Value(pmax).Text);
        Assert.IsType<Button>(Ruler(pmax));
        Assert.False(Ruler(pmax).IsVisible);   // hidden until the mouse is over its row
        Assert.IsNotType<Button>(Ruler(burnt));   // percent: no unit to change

        // the mouse over the row's value: its ruler shows, no other row's
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();   // hit-testing reads the last rendered frame
        var value = Value(pmax);
        var at = value.TranslatePoint(new Point(4, value.Bounds.Height / 2), r.W)!.Value;
        r.W.MouseMove(at);
        Dispatcher.UIThread.RunJobs();
        Assert.True(Ruler(pmax).IsVisible);
        Assert.All(pmax.List.Children.OfType<Button>(), b => Assert.Equal(b == Ruler(pmax), b.IsVisible));

        // a click on the ruler: bar -> psi in the lists and in the big line; velocity stays
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        var ruler = Ruler(pmax);
        var hit = ruler.TranslatePoint(new Point(ruler.Bounds.Width / 2, ruler.Bounds.Height / 2), r.W)!.Value;
        r.W.MouseMove(hit);
        r.W.MouseDown(hit, MouseButton.Left);
        r.W.MouseUp(hit, MouseButton.Left);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!vm.Summary[0].Value.EndsWith(" " + next.Label) && DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(next, r.Ws.Units.Result(Quantity.Pressure));
        Assert.Equal(velocity, r.Ws.Units.Result(Quantity.Velocity));
        Assert.EndsWith(" " + next.Label, Value(Row("Result_MaxPressure")).Text);
        Assert.EndsWith(" " + next.Label, Value(Row("Result_MuzzlePressure")).Text);
        Assert.EndsWith(" " + velocity.Label, Value(Row("Result_MuzzleVelocity")).Text);
        Assert.EndsWith(" " + next.Label, vm.Headline[0].Value);
        Assert.EndsWith(" " + velocity.Label, vm.Headline[1].Value);

        // the mouse leaves the lists: no ruler shows
        var title = Named<TextBlock>(r.W, "ResultTitle");
        r.W.MouseMove(title.TranslatePoint(new Point(4, title.Bounds.Height / 2), r.W)!.Value);
        Dispatcher.UIThread.RunJobs();
        Assert.All(Row("Result_MaxPressure").List.Children.OfType<Button>(), b => Assert.False(b.IsVisible));
    }

    /// <summary>As in Gordon's, the whole value text and its ruler are one target: the mouse over the value gets the
    /// hand cursor, a click on the number or the unit changes that quantity's unit; a value without a changeable
    /// unit (Burnt propellant) stays plain.</summary>
    [SampleAvaloniaFact]
    public void Results_ClickingTheValueText_ChangesItsUnit_LikeTheRuler()
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        var vm = r.Vm.Selected!;
        var velocity = r.Ws.Units.Result(Quantity.Velocity);
        var pressure = r.Ws.Units.Result(Quantity.Pressure);
        var next = UnitCatalog.Next(velocity);
        Assert.NotEqual(velocity, next);

        TextBlock Value(string key)
        {
            var label = Named<ItemsControl>(r.W, "SummaryColumns").GetVisualDescendants<TextBlock>()
                .Single(t => t.Text == Strings.Get(key) + ":");
            var list = (SummaryList)label.Parent!;
            return (TextBlock)list.Children[list.Children.IndexOf(label) + 1];
        }
        Point At(TextBlock t, double x) => t.TranslatePoint(new Point(x, t.Bounds.Height / 2), r.W)!.Value;

        // a value without a changeable unit: no hand, a click changes nothing
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        var burnt = Value("Result_Burnt");
        r.W.MouseMove(At(burnt, 4));
        Dispatcher.UIThread.RunJobs();
        Assert.Null(((SummaryList)burnt.Parent!).Cursor);

        // the muzzle velocity's number: the hand cursor shows
        var mv = Value("Result_MuzzleVelocity");
        Assert.EndsWith(" " + velocity.Label, mv.Text);
        r.W.MouseMove(At(mv, 4));
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(((SummaryList)mv.Parent!).Cursor);

        // a click on the unit text (the value's right end, not the ruler): m/s -> ft/s; pressure stays
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        var unit = At(mv, mv.DesiredSize.Width - 3);
        r.W.MouseMove(unit);
        r.W.MouseDown(unit, MouseButton.Left);
        r.W.MouseUp(unit, MouseButton.Left);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!Value("Result_MuzzleVelocity").Text!.EndsWith(" " + next.Label) && DateTime.UtcNow < deadline)
            Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(next, r.Ws.Units.Result(Quantity.Velocity));
        Assert.Equal(pressure, r.Ws.Units.Result(Quantity.Pressure));
        Assert.EndsWith(" " + next.Label, Value("Result_MuzzleVelocity").Text);

        // a click on the number toggles it back
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        var number = At(Value("Result_MuzzleVelocity"), 4);
        r.W.MouseMove(number);
        r.W.MouseDown(number, MouseButton.Left);
        r.W.MouseUp(number, MouseButton.Left);
        deadline = DateTime.UtcNow.AddSeconds(10);
        while (!Value("Result_MuzzleVelocity").Text!.EndsWith(" " + velocity.Label) && DateTime.UtcNow < deadline)
            Dispatcher.UIThread.RunJobs();
        Assert.Equal(velocity, r.Ws.Units.Result(Quantity.Velocity));

        // a click on a value without a changeable unit changes nothing
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        var plain = At(Value("Result_Burnt"), 4);
        r.W.MouseMove(plain);
        r.W.MouseDown(plain, MouseButton.Left);
        r.W.MouseUp(plain, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(velocity, r.Ws.Units.Result(Quantity.Velocity));
        Assert.Equal(pressure, r.Ws.Units.Result(Quantity.Pressure));
        Assert.Same(vm, r.Vm.Selected);
    }

    [SampleAvaloniaFact]
    public void Results_CompareWithGrt_ValuesAreNotCutOff()
    {
        // The GRT column squeezed every value to "5…"
        using var r = new Rig(new Settings
        {
            Model = InteriorModel.Bnp1, CompareGrt = true,
            Bnp1Powder = d => new Bnp1Powder(Bnp1Base.Single, GrtLoad.Parse(d).P.Ba),
        });
        r.Vm.Bnp1Model = true;   // Every start is Gordon's; This tab only gives the tab Kolbe's with Compare
        r.Vm.CompareGrt = true;
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!r.Vm.Selected!.Summary.Any(x => x.Label.StartsWith("Gordon's ")) && DateTime.UtcNow < deadline)
            Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        var values = Named<ItemsControl>(r.W, "SummaryColumns").GetVisualDescendants<TextBlock>()
            .Where(t => t.Classes.Contains("value") && !string.IsNullOrEmpty(t.Text)).ToList();
        Assert.Contains(values, t => t.Text == r.Vm.Selected.Summary.First(x => x.Label.StartsWith("Gordon's ")).Value);
        foreach (var t in values)
        {
            var natural = new TextBlock { Text = t.Text, FontSize = t.FontSize, FontWeight = t.FontWeight, FontFamily = t.FontFamily };
            natural.Measure(Size.Infinity);
            Assert.True(t.Bounds.Width + 0.5 >= natural.DesiredSize.Width, $"{t.Text}: {t.Bounds.Width} < {natural.DesiredSize.Width}");
        }
    }

    [SampleAvaloniaFact]
    public void Warning_ShowsWhenPressureIsOverMax()
    {
        using var r = new Rig();
        r.Doc.SetNumber("caliber", "pMaxZul", 100, "bar");
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!r.Vm.Selected!.Messages.Contains(Strings.Get("Flag_PressureOverMax")) && DateTime.UtcNow < deadline)
            Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        Assert.True(Named<Control>(r.W, "WarningBlock").IsVisible);
        // GRT's hazard diamond, not the triangle
        Assert.True(Named<PressureMark>(r.W, "PressureHazard").IsEffectivelyVisible);
        Assert.False(Named<PressureMark>(r.W, "PressureWarn").IsVisible);
    }

    [SampleAvaloniaFact]
    public void InvalidLoad_ShowsWarning_NoSummary()
    {
        using var r = new Rig();
        r.Doc.SetNumber("propellant", "Ba", 0);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (r.Vm.Selected!.Summary.Count > 0 && DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(r.Vm.Selected.Summary);
        Assert.True(Named<Control>(r.W, "WarningBlock").IsVisible);
    }

    /// <summary>15 boxes on a laptop-width window: no box is squeezed below its own width (its triangle and
    /// charge cut off); the strip scrolls sideways instead.</summary>
    [SampleAvaloniaFact]
    public void LadderStrip_FifteenBoxes_NarrowWindow_NoBoxCut()
    {
        using var r = new Rig();
        r.W.Width = 1600;
        Dispatcher.UIThread.RunJobs();
        var strip = Named<ListBox>(r.W, "LadderStrip");
        var few = strip.GetVisualDescendants<Border>().Where(b => b.Classes.Contains("step")).ToList();
        var panel = strip.GetVisualDescendants<LadderPanel>().Single();
        Assert.True(panel.Bounds.Width >= strip.Bounds.Width - 20, $"{panel.Bounds.Width} of {strip.Bounds.Width}");   // few boxes still fill the strip
        Assert.True(few.Max(b => b.Bounds.Width) - few.Min(b => b.Bounds.Width) <= 1);   // equal widths, to the pixel

        r.W.Width = 1000;
        r.Doc.SetNumber("propellant", "laddercnt", 15, "");
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (r.Vm.Selected!.LadderRows.Count != 15 && DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        var boxes = Named<ItemsControl>(r.W, "LadderStrip").GetVisualDescendants<Border>().Where(b => b.Classes.Contains("step")).ToList();
        Assert.Equal(15, boxes.Count);
        var shown = boxes.Select(b => b.Bounds.Width).ToList();
        var natural = boxes.Select(b => { b.Measure(Size.Infinity); return b.DesiredSize.Width; }).ToList();   // unsqueezed
        Assert.All(shown.Zip(natural), w => Assert.True(w.First >= w.Second - 0.5, $"{w.First} < {w.Second}"));
    }

    /// <summary>The last ladder box ends inside the strip at any width (UniformGrid rounded every box
    /// up and pushed it past the edge), and the Results pane's scroll bar no longer slides over the right edge.</summary>
    [SampleAvaloniaFact]
    public void LadderStrip_LastBoxEndsInsideTheStrip()
    {
        using var r = new Rig();
        Assert.False(Named<ScrollViewer>(r.W, "ResultsPane").AllowAutoHide);
        foreach (var width in new[] { 1600.0, 1601, 1602, 1603, 1604, 1333, 1250 })
        {
            r.W.Width = width;
            Dispatcher.UIThread.RunJobs();
            var strip = Named<ListBox>(r.W, "LadderStrip");
            var boxes = strip.GetVisualDescendants<ListBoxItem>().ToList();
            Assert.True(boxes.Count > 1);
            var right = boxes.Max(b => b.TranslatePoint(new Point(b.Bounds.Width, 0), strip)!.Value.X);
            Assert.True(right <= strip.Bounds.Width + 0.01, $"window {width}: last box ends at {right}, strip is {strip.Bounds.Width}");
            Assert.True(right >= strip.Bounds.Width - 1, $"window {width}: boxes stop at {right} of {strip.Bounds.Width}");
        }
    }

    [SampleAvaloniaFact]
    public void LadderStrip_OneBoxPerStep_WarnAndLoadMarked()
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        var rows = r.Vm.Selected!.LadderRows;
        var boxes = Named<ItemsControl>(r.W, "LadderStrip").GetVisualDescendants<Border>().Where(b => b.Classes.Contains("step")).ToList();
        Assert.Equal(rows.Count, boxes.Count);
        Assert.Equal(rows.Count(x => x.IsLoad), boxes.Count(b => b.Classes.Contains("load")));
        Assert.Equal(rows.Count(x => x.Warn),   // GRT's pictures, not a red ⚠
            boxes.Count(b => b.GetVisualDescendants<PressureMark>().Any(m => m.IsVisible)));
        Assert.Equal(rows.Count(x => x.Hazard),
            boxes.Count(b => b.GetVisualDescendants<PressureMark>().Any(m => m.IsVisible && m.Hazard)));
    }

    [SampleAvaloniaFact]
    public void ResultLines_ReadAsGrts_LabelColonValue()
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        string Text(string name) => string.Concat(Named<ItemsControl>(r.W, name).GetVisualDescendants<TextBlock>()
            .SelectMany(t => t.Inlines!.OfType<Avalonia.Controls.Documents.Run>()).Select(x => x.Text));
        Assert.StartsWith("Projectile: ", Text("ResultLine1"));
        Assert.StartsWith("L3/CL: ", Text("ResultLine2"));
        Assert.DoesNotContain(" ,", Text("ResultLine2"));
    }

    /// <summary>The Pmax band labels read as plain notes: no backing box, small, light gray.</summary>
    [SampleAvaloniaFact]
    public void BandLabels_PlainSmallLightGray()
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        var lines = r.W.GetVisualDescendant<ChartView>()!.Plot.Plot.GetPlottables<ScottPlot.Plottables.HorizontalLine>().ToList();
        Assert.Equal(3, lines.Count);
        Assert.All(lines, h =>
        {
            Assert.Equal(0, h.LabelBackgroundColor.A);
            Assert.True(h.LabelFontSize <= 11, $"font {h.LabelFontSize}");
            Assert.False(h.LabelBold);
            Assert.Equal(ScottPlot.Color.FromHex("#C8C8C8"), h.LabelFontColor);
        });
    }

    [SampleAvaloniaFact]
    public void LadderStrip_ClickingABox_ShowsThatStep()
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        var vm = r.Vm.Selected!;
        var strip = Named<ListBox>(r.W, "LadderStrip");
        var before = vm.Summary;
        Assert.True(vm.SelectedLadderRow!.IsLoad);
        strip.SelectedIndex = vm.LadderRows.ToList().FindIndex(x => !x.IsLoad);
        Dispatcher.UIThread.RunJobs();
        Assert.False(vm.SelectedLadderRow!.IsLoad);
        Assert.NotEqual(before, vm.Summary);
    }

    /// <summary>GRT's ▤▲ button left of the strip flips it to highest charge first (▼); the load box moves left and the picked box stays picked.</summary>
    [SampleAvaloniaFact]
    public void LadderStrip_OrderButton_ReversesTheBoxes()
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        var button = Named<ToggleButton>(r.W, "LadderOrder");
        var strip = Named<ListBox>(r.W, "LadderStrip");
        bool LoadFirst() => strip.GetVisualDescendants<Border>().First(b => b.Classes.Contains("step")).Classes.Contains("load");
        Assert.True(button.IsVisible);
        Assert.Equal("▤ ▲", button.Content);
        Assert.False(LoadFirst());
        var picked = r.Vm.Selected!.LadderRows[1];
        strip.SelectedItem = picked;
        button.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True(r.Vm.Selected!.LadderDescending);
        Assert.Same(picked, strip.SelectedItem);
        Assert.Same(picked, r.Vm.Selected.SelectedLadderRow);
        Assert.Equal("▤ ▼", button.Content);
        Assert.True(LoadFirst());
        var stripLeft = strip.TranslatePoint(default, r.W)!.Value.X;
        var buttonRight = button.TranslatePoint(new Point(button.Bounds.Width, 0), r.W)!.Value.X;
        Assert.True(buttonRight <= stripLeft + 0.5, $"button right {buttonRight} strip left {stripLeft}");
    }

    /// <summary>On the blue selected box the load ratio was gray on blue; there it reads in the plain text color.</summary>
    [SampleAvaloniaFact]
    public void LadderStrip_SelectedBox_LoadRatioReadsOnBlue()
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        var item = Named<ListBox>(r.W, "LadderStrip").GetVisualDescendants<ListBoxItem>().Single(i => i.IsSelected);
        var ratio = item.GetVisualDescendants<TextBlock>().Single(t => t.Classes.Contains("ratio"));
        Assert.Equal(ThemeTests.Brush("GrtText"), ((Avalonia.Media.ISolidColorBrush)ratio.Foreground!).Color);
    }

    [SampleAvaloniaFact]
    public void Toolbar_PluginButtons_ShowTheirOwnIcon_ElseThePlug()
    {
        using var r = new Rig();
        var png = Path.Combine(Path.GetTempPath(), $"grt-icon-{Guid.NewGuid():N}.png");
        using (var bmp = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(16, 16))) bmp.Save(png, PngBitmapEncoderOptions.Default);
        try
        {
            var item = new Grt.PluginHost.PluginItem("x", "p.x", "Chrono", "Import chrono", "", true, false, true);
            r.Vm.PluginButtons.Add(new PluginButton(item, png));
            r.Vm.PluginButtons.Add(new PluginButton(item with { Tooltip = "Other" }, null));
            Dispatcher.UIThread.RunJobs();
            Button ByTip(string tip) => r.W.GetVisualDescendants<Button>().Single(b => (string?)ToolTip.GetTip(b) == tip);
            var own = ByTip("Import chrono");
            Assert.Contains(own.GetVisualDescendants<Image>(), i => i.IsVisible && i.Source != null);
            Assert.DoesNotContain(own.GetVisualDescendants<PathIcon>(), i => i.IsVisible);
            Assert.Contains(ByTip("Other").GetVisualDescendants<PathIcon>(), i => i.IsVisible);
            Assert.Same(item, own.CommandParameter);
        }
        finally { File.Delete(png); }
    }

    /// <summary>A plugin's own icon is as big as GRT's toolbar pictures and grows with the toolbar size.</summary>
    [SampleAvaloniaFact]
    public void Toolbar_PluginIcons_FollowTheToolbarSize()
    {
        using var r = new Rig();
        var png = Path.Combine(Path.GetTempPath(), $"grt-icon-{Guid.NewGuid():N}.png");
        using (var bmp = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(16, 16))) bmp.Save(png, PngBitmapEncoderOptions.Default);
        try
        {
            ViewLook.Current.Sizes = new ViewSizes(1, 1, 1.5);
            var item = new Grt.PluginHost.PluginItem("x", "p.x", "Chrono", "Import chrono", "", true, false, true);
            r.Vm.PluginButtons.Add(new PluginButton(item, png));
            Dispatcher.UIThread.RunJobs();
            r.W.UpdateLayout();
            var builtIn = r.W.GetVisualDescendants<ToolbarIcon>().First(i => i.IsVisible);
            var own = r.W.GetVisualDescendants<Button>().Single(b => (string?)ToolTip.GetTip(b) == "Import chrono")
                .GetVisualDescendants<Image>().Single(i => i.IsVisible);
            Assert.Equal(36, builtIn.Bounds.Width);
            Assert.Equal(builtIn.Bounds.Size, own.Bounds.Size);
        }
        finally
        {
            ViewLook.Current.Sizes = ViewSizes.Standard;
            File.Delete(png);
        }
    }

    [SampleAvaloniaFact]
    public void Chart_DrawsPmaxBands_AndMarkers()
    {
        using var r = new Rig();   // the ladder sample has pMaxZul ≈ 4400 bar
        Dispatcher.UIThread.RunJobs();
        var plot = r.W.GetVisualDescendant<ScottPlot.Avalonia.AvaPlot>()!.Plot;
        Assert.Equal(3, plot.GetPlottables().OfType<ScottPlot.Plottables.HorizontalLine>().Count());
        Assert.Equal(r.Vm.Selected!.Markers.Count, plot.GetPlottables().OfType<ScottPlot.Plottables.VerticalLine>().Count());
        Assert.NotEmpty(r.Vm.Selected.Markers);
    }

    /// <summary>A left click in the chart shows the next higher charge (after the highest, the lowest); a drag pans
    /// as before and keeps the selection.</summary>
    [SampleAvaloniaFact]
    public void Chart_ClickShowsTheNextCharge_DragDoesNot()
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        var vm = r.Vm.Selected!;
        var plot = r.W.GetVisualDescendant<ScottPlot.Avalonia.AvaPlot>()!;
        plot.BringIntoView();
        r.W.CaptureRenderedFrame();
        var at = plot.TranslatePoint(new Point(plot.Bounds.Width / 2, plot.Bounds.Height / 2), r.W)!.Value;
        Assert.True(vm.SelectedLadderRow!.IsLoad);   // the load is the highest charge here
        r.W.MouseDown(at, MouseButton.Left);
        r.W.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(vm.LadderRows[0], vm.SelectedLadderRow);
        r.W.MouseDown(at, MouseButton.Left);
        r.W.MouseMove(at + new Point(60, 0), RawInputModifiers.LeftMouseButton);
        r.W.MouseUp(at + new Point(60, 0), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(vm.LadderRows[0], vm.SelectedLadderRow);
        for (int i = 0; i < 2; i++) { r.W.MouseDown(at, MouseButton.Left); r.W.MouseUp(at, MouseButton.Left); }
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(vm.LadderRows[2], vm.SelectedLadderRow);
    }

    [SampleAvaloniaFact]
    public void AxisToggle_SwitchesToTime()
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        r.W.GetVisualDescendants<Avalonia.Controls.Primitives.ToggleButton>().Single(t => t.Name == "AxisToggle").IsChecked = true;
        Assert.Equal(ChartAxis.Time, r.Vm.Selected!.Axis);
    }

    /// <summary>View ▸ Expert mode off: GRT's compact arrangement, one input list beside the results, no drawing.</summary>
    [SampleAvaloniaFact]
    public void ViewExpertMode_Off_ShowsTheCompactList_BesideTheResults()
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        var view = r.W.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Menu_View"));
        var expert = view.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Cmd_ExpertMode"));
        Assert.Equal(MenuItemToggleType.CheckBox, expert.ToggleType);
        // GRT's order: Show Arrangement Selection Window at Startup, then Expert mode
        var items = view.Items.ToList();
        var atStart = Assert.IsType<MenuItem>(items[items.IndexOf(expert) - 1]);
        Assert.Equal(Strings.Get("Cmd_ArrangementAtStartup"), atStart.Header);
        Assert.Equal(MenuItemToggleType.CheckBox, atStart.ToggleType);
        Assert.True(atStart.IsChecked);
        Assert.True(expert.IsChecked);
        Control Named(string name) => r.W.GetVisualDescendants<Control>().Single(c => c.Name == name);
        Assert.False(Named("CompactGrid").IsVisible);

        expert.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(expert.IsChecked);
        Assert.True(Named("CompactGrid").IsVisible);
        foreach (var name in new[] { "LeftGrid", "ProjectileGrid", "PropellantGrid", "Drawing" })
            Assert.False(Named(name).IsEffectivelyVisible);
        Assert.True(Named("ResultsColumn").IsVisible);
        double Left(string name) => Named(name).TranslatePoint(new Point(0, 0), r.W)!.Value.X;
        Assert.True(Left("CompactGrid") < Left("ResultsColumn"));
    }

    /// <summary>A window narrower than the panels' smallest widths scrolls sideways, so the
    /// results on the right can still be reached; a wide window has no scrollbar and the panels fill it.</summary>
    [SampleAvaloniaFact]
    public void NarrowWindow_ScrollsThePanelsSideways_InsteadOfCuttingTheRightOff()
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        Control Named(string name) => r.W.GetVisualDescendants<Control>().Single(c => c.Name == name);
        var scroll = (ScrollViewer)Named("PanelScroll");
        Assert.True(scroll.Extent.Width <= scroll.Viewport.Width + 0.5, $"{scroll.Extent.Width} vs {scroll.Viewport.Width}");

        r.W.Width = 900;
        Dispatcher.UIThread.RunJobs();
        var results = Named("ResultsColumn");
        Assert.True(scroll.Extent.Width > scroll.Viewport.Width + 1, $"{scroll.Extent.Width} vs {scroll.Viewport.Width}");
        scroll.Offset = new Vector(scroll.Extent.Width, 0);
        Dispatcher.UIThread.RunJobs();
        var right = results.TranslatePoint(new Point(results.Bounds.Width, 0), r.W)!.Value.X;
        Assert.InRange(right, 0, 900);

        r.W.Width = 1600;
        Dispatcher.UIThread.RunJobs();
        Assert.True(scroll.Extent.Width <= scroll.Viewport.Width + 0.5, $"{scroll.Extent.Width} vs {scroll.Viewport.Width}");
    }

    /// <summary>In a narrow Results panel a long header part (the projectile's name) wraps
    /// instead of running under the propellant chart; the toolbar wraps instead of running off the window.</summary>
    [SampleAvaloniaFact]
    public void NarrowWindow_WrapsTheResultsHeaderAndTheToolbar()
    {
        using var r = new Rig();
        r.W.Width = 900;
        Dispatcher.UIThread.RunJobs();
        foreach (var name in new[] { "ResultLine1", "ResultLine2" })
        {
            var line = r.W.GetVisualDescendants<ItemsControl>().Single(c => c.Name == name);
            foreach (var part in line.GetVisualDescendants().OfType<TextBlock>())
            {
                // a TextBlock that doesn't wrap is cut at its box, so the text's own width tells
                var right = part.TranslatePoint(new Point(part.TextLayout.Width, 0), line)!.Value.X;
                Assert.True(right <= line.Bounds.Width + 0.5, $"{name}: a part ends at {right} of {line.Bounds.Width}");
            }
        }
        var toolbar = r.W.GetVisualDescendants<Panel>().Single(p => p.Classes.Contains("toolbar"));
        foreach (var button in toolbar.Children.Where(c => c.IsVisible))
            Assert.InRange(button.TranslatePoint(new Point(button.Bounds.Width, 0), r.W)!.Value.X, 0, 900);
    }

    /// <summary>A header part that ends on its slanted value keeps its last letter. Inter has no italic
    /// face, so the slant overhangs the text's advance; a part clipped at its box (a TextBlock's default) cut it.</summary>
    [SampleAvaloniaFact]
    public void ResultsHeaderParts_KeepTheSlantedValuesLastLetter()
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        var parts = new[] { "ResultLine1", "ResultLine2" }
            .SelectMany(name => r.W.GetVisualDescendants<ItemsControl>().Single(c => c.Name == name)
                .GetVisualDescendants().OfType<TextBlock>()).ToList();
        Assert.NotEmpty(parts);
        Assert.All(parts, part => Assert.False(part.ClipToBounds));
    }

    /// <summary>The main window's grids have the narrow value column, and the width it frees goes to the
    /// results and their diagram (60 % of the panels).</summary>
    [SampleAvaloniaFact]
    public void PropertyPanes_AreNarrow_AndTheResultsGetTheRoom()
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        Control Named(string name) => r.W.GetVisualDescendants<Control>().Single(c => c.Name == name);
        foreach (var name in new[] { "CompactGrid", "LeftGrid", "ProjectileGrid", "PropellantGrid" })
            Assert.True(((PropertyGrid)Named(name)).NarrowValues, name);
        double Width(string name) => Named(name).Bounds.Width;
        var panels = Width("LeftColumn") + Width("MiddleColumn") + Width("ResultsColumn");
        Assert.InRange(Width("ResultsColumn") / panels, 0.59, 0.61);
    }

    /// <summary>View ▸ Show property fields ▸ (GRT's order, after Expert mode): six check items, each showing or
    /// hiding one panel; the panels left take the room, splitters only between shown panels.</summary>
    [SampleAvaloniaFact]
    public void ViewShowPropertyFields_HidesAndShowsEachPanel()
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        var view = r.W.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Menu_View"));
        var expert = view.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Cmd_ExpertMode"));
        var items = view.Items.ToList();
        var fields = Assert.IsType<MenuItem>(items[items.IndexOf(expert) + 1]);
        Assert.Equal(Strings.Get("Menu_PropertyFields"), fields.Header);
        var sub = fields.Items.OfType<MenuItem>().ToList();
        Assert.Equal(new[] { "Panel_Caliber", "Panel_Projectile", "Panel_Propellant", "Panel_CartridgeDrawing",
                "Panel_ResultsDiagram", "Panel_Compact" }.Select(Strings.Get), sub.Select(m => (string?)m.Header));
        Assert.All(sub, m => Assert.Equal(MenuItemToggleType.CheckBox, m.ToggleType));
        Assert.Equal(new[] { true, true, true, true, true, false }, sub.Select(m => m.IsChecked));

        Control Named(string name) => r.W.GetVisualDescendants<Control>().Single(c => c.Name == name);
        double Width(string name) => Named(name).Bounds.Width;
        void Click(int i) { sub[i].Command!.Execute(sub[i].CommandParameter); Dispatcher.UIThread.RunJobs(); }
        int Splitters() => Named("PanelGrid").GetVisualChildren().OfType<GridSplitter>().Count(g => g.IsVisible);
        Assert.Equal(2, Splitters());

        var drawingHeight = Named("Drawing").Bounds.Height;
        Click(0);   // Caliber off: the drawing takes its column
        Assert.False(sub[0].IsChecked);
        Assert.False(Named("LeftGrid").IsEffectivelyVisible);
        Assert.True(Named("Drawing").IsEffectivelyVisible);
        Assert.True(Named("Drawing").Bounds.Height > drawingHeight * 1.5);

        Click(1); Click(2);   // projectile and propellant off: their column goes, two panels left
        Assert.False(Named("ProjectileGrid").IsEffectivelyVisible);
        Assert.Equal(1, Splitters());
        var resultsWidth = Width("ResultsColumn");
        Click(3);   // drawing off too: the results fill the window
        Assert.False(Named("Drawing").IsEffectivelyVisible);
        Assert.Equal(0, Splitters());
        Assert.True(Width("ResultsColumn") > resultsWidth * 1.2);

        Click(4);   // nothing left; results back on
        Assert.False(Named("ResultsColumn").IsEffectivelyVisible);
        Click(4); Click(0);
        Assert.True(Named("LeftGrid").IsEffectivelyVisible);
        Assert.True(Named("ResultsColumn").IsEffectivelyVisible);

        expert.Command!.Execute(null);   // compact keeps its own set: the compact list and the results
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new[] { false, false, false, false, true, true }, sub.Select(m => m.IsChecked));
        Assert.False(Named("LeftGrid").IsEffectivelyVisible);
        Click(3);   // the drawing beside the compact list
        double Left(string name) => Named(name).TranslatePoint(new Point(0, 0), r.W)!.Value.X;
        Assert.True(Named("Drawing").IsEffectivelyVisible);
        Assert.True(Left("CompactGrid") < Left("Drawing"));
        Assert.True(Left("Drawing") < Left("ResultsColumn"));
        Assert.Equal(2, Splitters());
    }

    [SampleAvaloniaFact]
    public void ViewDefaultUnits_IsARadio_ThatTicksAlone()   // GRT's Change all units to ▸ default
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        var view = r.W.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Menu_View"));
        MenuItem Item(string key) => view.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get(key));
        var def = Item("Units_Default");
        Assert.Equal(MenuItemToggleType.Radio, def.ToggleType);
        def.Command!.Execute(def.CommandParameter);
        Dispatcher.UIThread.RunJobs();
        Assert.True(def.IsChecked);
        Assert.False(Item("Units_Metric").IsChecked);
        Assert.False(Item("Units_Imperial").IsChecked);
        Item("Units_Metric").Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(def.IsChecked);
        Assert.True(Item("Units_Metric").IsChecked);
    }

    [SampleAvaloniaFact]
    public void ViewResultsDiagram_PlAndPtRadios_SwitchTheChart_AndFollowItsToggle()   // GRT's ViewDiagramMode
    {
        using var r = new Rig();
        Dispatcher.UIThread.RunJobs();
        var view = r.W.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Menu_View"));
        var sub = view.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Menu_ResultsDiagram"));
        var pl = sub.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Cmd_DiagramTravel"));
        var pt = sub.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Cmd_DiagramTime"));
        Assert.Equal(MenuItemToggleType.Radio, pl.ToggleType);
        Assert.Equal(MenuItemToggleType.Radio, pt.ToggleType);
        Assert.True(pl.IsChecked);
        Assert.False(pt.IsChecked);

        pt.Command!.Execute(pt.CommandParameter);
        Dispatcher.UIThread.RunJobs();
        var toggle = r.W.GetVisualDescendants<Avalonia.Controls.Primitives.ToggleButton>().Single(t => t.Name == "AxisToggle");
        Assert.Equal(ChartAxis.Time, r.Vm.Selected!.Axis);
        Assert.True(toggle.IsChecked);
        Assert.True(pt.IsChecked);
        Assert.False(pl.IsChecked);

        toggle.IsChecked = false;   // the chart's own button moves the menu's check mark
        Dispatcher.UIThread.RunJobs();
        Assert.True(pl.IsChecked);
        Assert.False(pt.IsChecked);
        Assert.Equal(0, r.Vm.LastOpen().DiagramMode);
    }

    [SampleAvaloniaFact]
    public void RifleButton_OpensTheGunDatabase()
    {
        using var r = new Rig();
        var rifles = r.W.GetVisualDescendants<Button>().Where(b => b.DataContext is SearchRow && b.IsVisible && b.Command is not null
            && b.Command == ((SearchRow)b.DataContext!).Gun).ToList();
        var rifle = Assert.Single(rifles);
        r.Dialogs.GunNoMatch.Enqueue(Grt.App.Services.GunNoMatchChoice.Select);   // the sample's gun isn't saved: the question comes first
        rifle.Command!.Execute(null);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (r.Dialogs.GunDbs.Count == 0 && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
        Assert.Single(r.Dialogs.GunDbs);
    }

    /// <summary>The realized ★ button of a field row; scrolls the row into view first.</summary>
    static Button Star(Rig r, string section, string name)
    {
        var f = r.Vm.Selected!.Groups.SelectMany(g => g.Fields).Single(x => x.Def.Section == section && x.Def.Name == name);
        Button? Find() => r.W.GetVisualDescendants<Button>().FirstOrDefault(b => b.DataContext == f && b.IsVisible && b.Command == f.Assist);
        var star = Find();
        if (star == null)
        {
            r.W.GetVisualDescendants<Control>().First(c => c.DataContext == f).BringIntoView();
            Dispatcher.UIThread.RunJobs();
            star = Find();
        }
        Assert.NotNull(star);
        return star!;
    }

    [SampleAvaloniaFact]
    public void InfoButtons_OnBulletResistanceAndMaterial_OpenGrtsInfoWindows()
    {
        using var r = new Rig();
        foreach (var name in new[] { "gfriction", "gUBCS" })
        {
            var f = r.Vm.Selected!.Groups.SelectMany(g => g.Fields).Single(x => x.Def.Section == "projectile" && x.Def.Name == name);
            Button? Find() => r.W.GetVisualDescendants<Button>().FirstOrDefault(b => b.DataContext == f && b.IsVisible && b.Command != null && b.Command == f.InfoWindow);
            if (Find() == null)
            {
                r.W.GetVisualDescendants<Control>().First(c => c.DataContext == f).BringIntoView();
                Dispatcher.UIThread.RunJobs();
            }
            var info = Find();
            Assert.NotNull(info);
            Assert.Equal(Strings.Get("Info_Tip"), ToolTip.GetTip(info!));
            info!.Command!.Execute(null);
        }
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new[] { "friction", "material" }, r.Dialogs.InfoWindows);
    }

    [SampleAvaloniaFact]
    public void PropertyNames_HaveNoToolTipRepeatingTheName()
    {
        using var r = new Rig();
        var labels = r.W.GetVisualDescendants<PropertyGrid>()
            .SelectMany(g => g.GetVisualDescendants<TextBlock>())
            .Where(t => t.Classes.Contains("label") && !string.IsNullOrEmpty(t.Text))
            .ToList();
        Assert.Contains(labels, t => t.Text == "Projectile length");
        Assert.All(labels, t => Assert.Null(ToolTip.GetTip(t)));
    }

    [SampleAvaloniaFact]
    public void BulletJump_ShowsGrtsUnlockButton_UntilUnlocked()
    {
        using var r = new Rig();
        var f = r.Vm.Selected!.Groups.SelectMany(g => g.Fields).Single(x => x.Def.Section == "gun" && x.Def.Name == "gjump");
        InfoWindowTests.MakeStraightWall(r.Vm.Selected.Document);   // The jump is for straight-wall cases only
        r.Vm.Selected.Document.Set("gun", "gjump", "0", "mm", "decimal");
        Dispatcher.UIThread.RunJobs();
        Assert.True(f.IsLocked);
        r.W.GetVisualDescendants<Control>().First(c => c.DataContext == f).BringIntoView();
        Dispatcher.UIThread.RunJobs();
        Button? Unlock() => r.W.GetVisualDescendants<Button>().FirstOrDefault(b => b.DataContext == f && b.IsEffectivelyVisible && b.Command == f.Unlock);
        TextBox? Box() => r.W.GetVisualDescendants<TextBox>().FirstOrDefault(b => b.DataContext == f && b.IsEffectivelyVisible);
        Assert.NotNull(Unlock());
        Assert.Null(Box());
        r.Dialogs.GjumpUnlock = true;
        Unlock()!.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new[] { "gjump" }, r.Dialogs.InfoWindows);
        Assert.Null(Unlock());
        Assert.NotNull(Box());
    }

    [SampleAvaloniaFact]
    public void StarButton_OpensThePowderMassAssistant()
    {
        using var r = new Rig();
        var star = Star(r, "propellant", "mc");
        star.Command!.Execute(null);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (r.Dialogs.PowderMasses.Count == 0 && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
        var vm = Assert.Single(r.Dialogs.PowderMasses);
        vm.MuzzleVelocity.TakeCurrentCommand.Execute(null);
        Assert.NotEqual("", vm.MuzzleVelocity.Text);
    }

    [SampleAvaloniaFact]
    public void PowderMassWindow_ApplyChangesMc_CancelDoesNot()
    {
        using var r = new Rig();
        var mc = r.Vm.Selected!.Groups.SelectMany(g => g.Fields).Single(f => f.Def.Section == "propellant" && f.Def.Name == "mc");
        double before = mc.BaseValue!.Value;

        var cancelVm = new PowderMassViewModel(mc, r.Doc, r.Ws.Settings, r.Ws.StateOf(r.Doc)?.Outcome);
        var w = new PowderMassWindow { DataContext = cancelVm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var calc = w.GetVisualDescendants<Button>().Single(b => b.Command == cancelVm.CalculateCommand);
        Assert.False(calc.IsEffectivelyEnabled);
        cancelVm.MuzzleVelocity.TakeCurrentCommand.Execute(null);   // reachable in any unit set
        Worker.Wait(cancelVm.CalculateCommand.ExecuteAsync(null));
        w.GetVisualDescendants<Button>().Single(b => b.IsCancel).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(before, mc.BaseValue!.Value);

        var applyVm = new PowderMassViewModel(mc, r.Doc, r.Ws.Settings, r.Ws.StateOf(r.Doc)?.Outcome);
        var w2 = new PowderMassWindow { DataContext = applyVm };
        w2.Show();
        applyVm.MuzzleVelocity.TakeCurrentCommand.Execute(null);   // reachable in any unit set
        Worker.Wait(applyVm.CalculateCommand.ExecuteAsync(null));
        Dispatcher.UIThread.RunJobs();
        w2.GetVisualDescendants<Button>().Single(b => b.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(applyVm.ChargeKg!.Value, mc.BaseValue!.Value, 15);
        var gen = r.Ws.StateOf(r.Doc)!.Generation;
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (r.Ws.StateOf(r.Doc)!.Generation == gen && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
        Assert.NotEqual(gen, r.Ws.StateOf(r.Doc)!.Generation);   // the load recomputed
    }

    [SampleAvaloniaTheory]
    [InlineData("propellant", "mc")]
    [InlineData("caliber", "ps")]
    public void StarButton_IsClickable_NotCoveredByTheLabel(string section, string name)
    {
        using var r = new Rig();
        var star = Star(r, section, name);
        star.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();   // hit-testing reads the last rendered frame
        var center = star.TranslatePoint(new Point(star.Bounds.Width / 2, star.Bounds.Height / 2), r.W)!.Value;
        var hit = r.W.InputHitTest(center) as Visual;
        Assert.NotNull(hit);
        Assert.Contains(star, hit!.GetSelfAndVisualAncestors());
    }

    [SampleAvaloniaFact]
    public void PowderMassWindow_TypedTargets_AreNotRewrittenByTheSlider()
    {
        using var r = new Rig();
        var mc = r.Vm.Selected!.Groups.SelectMany(g => g.Fields).Single(f => f.Def.Section == "propellant" && f.Def.Name == "mc");
        var vm = new PowderMassViewModel(mc, r.Doc, r.Ws.Settings, r.Ws.StateOf(r.Doc)?.Outcome);
        var w = new PowderMassWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        vm.MaxPressure.Text = "54244";
        vm.MuzzleVelocity.Text = "2950";
        vm.LoadRatio.Text = "200";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("54244", vm.MaxPressure.Text);
        Assert.Equal("2950", vm.MuzzleVelocity.Text);
        Assert.Equal("200", vm.LoadRatio.Text);
        w.Close();
    }

    [SampleAvaloniaFact]
    public void PowderMassWindow_PmaxButtons_DisabledWhileCalculating()
    {
        using var r = new Rig();
        var mc = r.Vm.Selected!.Groups.SelectMany(g => g.Fields).Single(f => f.Def.Section == "propellant" && f.Def.Name == "mc");
        var vm = new PowderMassViewModel(mc, r.Doc, r.Ws.Settings, r.Ws.StateOf(r.Doc)?.Outcome);
        var w = new PowderMassWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var pmax = w.GetVisualDescendants<Button>().Single(b => b.Command == vm.PmaxMinus15Command);
        vm.MuzzleVelocity.Text = "2950";
        var run = vm.CalculateCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(vm.CalculateCommand.IsRunning);
        Assert.False(pmax.IsEffectivelyEnabled);
        Worker.Wait(run);
        w.Close();
    }

    [SampleAvaloniaFact]
    public void PowderMassWindow_TargetBoxes_LineUp_AndLabelsFit()
    {
        using var r = new Rig();
        var mc = r.Vm.Selected!.Groups.SelectMany(g => g.Fields).Single(f => f.Def.Section == "propellant" && f.Def.Name == "mc");
        var vm = new PowderMassViewModel(mc, r.Doc, r.Ws.Settings, r.Ws.StateOf(r.Doc)?.Outcome);
        var w = new PowderMassWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var boxes = w.GetVisualDescendants<TextBox>().Where(t => t.DataContext is ChargeTargetRow).ToList();
        Assert.Equal(5, boxes.Count);
        var x = boxes.Select(b => b.TranslatePoint(new Point(0, 0), w)!.Value.X).ToList();
        var h = boxes.Select(b => b.Bounds.Height).ToList();
        Assert.True(x.Max() - x.Min() < 0.5, "box x: " + string.Join(", ", x));
        Assert.True(h.Max() - h.Min() < 0.5, "box height: " + string.Join(", ", h));
        var rows = boxes.Select(b => ((Control)b.Parent!).Bounds.Height).ToList();
        Assert.True(rows.Max() - rows.Min() < 0.5, "row height: " + string.Join(", ", rows));
        var slider = w.GetVisualDescendants<Slider>().Single(sl => sl.IsVisible);
        var natural = new Slider { Minimum = 0, Maximum = 150 };
        ((Panel)slider.Parent!).Children.Add(natural);
        natural.Measure(Size.Infinity);
        Assert.True(slider.Bounds.Height >= natural.DesiredSize.Height - 0.5, $"slider squeezed: {slider.Bounds.Height} < {natural.DesiredSize.Height}");
        ((Panel)slider.Parent!).Children.Remove(natural);
        foreach (var label in w.GetVisualDescendants<TextBlock>().Where(t => t.DataContext is ChargeTargetRow row && t.Text == row.Label))
        {
            label.Measure(Size.Infinity);
            Assert.True(label.DesiredSize.Width <= label.Bounds.Width + label.Margin.Left + label.Margin.Right + 0.5, $"'{label.Text}' needs {label.DesiredSize.Width}, has {label.Bounds.Width}");
        }
        w.Close();
    }

    [SampleAvaloniaFact]
    public void StarButton_OnInitialPressure_OpensTheInitialPressureAssistant()
    {
        using var r = new Rig();
        Star(r, "caliber", "ps").Command!.Execute(null);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (r.Dialogs.InitialPressures.Count == 0 && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
        var vm = Assert.Single(r.Dialogs.InitialPressures);
        var ps = r.Vm.Selected!.Groups.SelectMany(g => g.Fields).Single(f => f.Def.Section == "caliber" && f.Def.Name == "ps");
        Assert.Equal(ps.Units[Quantity.Pressure].FromBase(250.0039).ToString("0", CultureInfo.InvariantCulture), vm.BaseValueText);
        Assert.Empty(r.Dialogs.PowderMasses);
    }

    InitialPressureViewModel NewPsVm(Rig r)
    {
        FieldViewModel F(string s, string n) => r.Vm.Selected!.Groups.SelectMany(g => g.Fields).Single(f => f.Def.Section == s && f.Def.Name == n);
        return new InitialPressureViewModel(F("caliber", "ps"), F("projectile", "gpressure"), r.Doc);
    }

    PtViewModel NewPtVm(Rig r)
    {
        FieldViewModel F(string n) => r.Vm.Selected!.Groups.SelectMany(g => g.Fields).Single(f => f.Def.Section == "propellant" && f.Def.Name == n);
        return new PtViewModel(F("tcc"), F("tch"), r.Doc, r.Ws.Settings, LadderDriver.Compute(r.Doc.Snapshot(), r.Ws.Settings));
    }

    /// <summary>Visual check against GRT's Pt assistant: with GRT_CAPTURE_DIR set, writes the window (inches) as a PNG.</summary>
    [AvaloniaFact]
    public void Capture_PtWindow_WhenAsked()
    {
        var dir = Environment.GetEnvironmentVariable("GRT_CAPTURE_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        using var r = new Rig();
        r.Ws.SetUnits(UnitSet.Imperial);
        Dispatcher.UIThread.RunJobs();
        var vm = NewPtVm(r);
        vm.ColdVText = "2850"; vm.NormalVText = "2950"; vm.HotVText = "3040";
        vm.TccText = "-0.0312"; vm.TchText = "0.0455";
        var w = new PtWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        w.CaptureRenderedFrame()!.Save(Path.Combine(dir, "grtmultiplatform-pt.png"), PngBitmapEncoderOptions.Default);
    }

    [SampleAvaloniaFact]
    public void PtWindow_OkWritesTccTch_CancelDoesNot()
    {
        using var r = new Rig();
        double tcc0 = r.Doc.GetNumber("propellant", "tcc"), tch0 = r.Doc.GetNumber("propellant", "tch");

        var cancelVm = NewPtVm(r);
        var w = new PtWindow { DataContext = cancelVm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        cancelVm.TccText = "-0.025"; cancelVm.TchText = "0.04";
        Dispatcher.UIThread.RunJobs();
        w.GetVisualDescendants<Button>().Single(b => b.IsCancel).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((tcc0, tch0), (r.Doc.GetNumber("propellant", "tcc"), r.Doc.GetNumber("propellant", "tch")));

        var okVm = NewPtVm(r);
        var w2 = new PtWindow { DataContext = okVm };
        w2.Show();
        Dispatcher.UIThread.RunJobs();
        var ok = w2.GetVisualDescendants<Button>().Single(b => b.IsDefault);
        Assert.False(ok.IsEffectivelyEnabled);
        okVm.TccText = "-0.025"; okVm.TchText = "0.04";
        Dispatcher.UIThread.RunJobs();
        Assert.True(ok.IsEffectivelyEnabled);
        var gen = r.Ws.StateOf(r.Doc)!.Generation;
        ok.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(-0.025, r.Doc.GetNumber("propellant", "tcc"), 9);
        Assert.Equal(0.04, r.Doc.GetNumber("propellant", "tch"), 9);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (r.Ws.StateOf(r.Doc)!.Generation == gen && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
        Assert.NotEqual(gen, r.Ws.StateOf(r.Doc)!.Generation);   // the load recomputed
    }

    [SampleAvaloniaFact]
    public void PtWindow_HasTheFrameRowsAndRedBoxes()
    {
        using var r = new Rig();
        var vm = NewPtVm(r);
        var w = new PtWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var frame = w.GetVisualDescendants<Border>().First(b => b.Name == "Frame");
        Assert.Contains(frame.GetVisualDescendants<PathIcon>(), _ => true);
        Assert.Contains(w.GetVisualDescendants<TextBlock>(), t => t.Text == vm.NormalTempText);
        var calc = w.GetVisualDescendants<Button>().Single(b => b.Command == vm.CalculateCommand);
        Assert.False(calc.IsEffectivelyEnabled);
        var cold = w.GetVisualDescendants<TextBox>().First(t => t.Name == "ColdV");
        Assert.Contains("invalid", cold.Classes);
        vm.ColdVText = "800"; vm.NormalVText = "850"; vm.HotVText = "900";
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain("invalid", cold.Classes);
        Assert.True(calc.IsEffectivelyEnabled);
    }

    [SampleAvaloniaFact]
    public void StarButton_OnPt_OpensThePtAssistant()
    {
        using var r = new Rig();
        Star(r, "propellant", "pt").Command!.Execute(null);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (r.Dialogs.Pts.Count == 0 && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
        var vm = Assert.Single(r.Dialogs.Pts);
        Assert.Equal("21", vm.NormalTempText);
        Assert.Empty(r.Dialogs.Aeffs);
    }

    [SampleAvaloniaFact]
    public void StarButton_OnPcd_OpensThePcdAssistant_AndItsWindowApplies_PcdAndCaseVolume()
    {
        using var r = new Rig();
        Star(r, "propellant", "pcd").Command!.Execute(null);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (r.Dialogs.Pcds.Count == 0 && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
        var vm = Assert.Single(r.Dialogs.Pcds);
        var w = new PcdWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(10 * 3, w.GetVisualDescendants<TextBox>().Count());
        var ticks = w.GetVisualDescendants<CheckBox>().ToList();
        Assert.Equal(new bool?[] { true, false }, ticks.Select(b => b.IsChecked));   // Case volume off by default
        Assert.True(ticks[1].IsEnabled);   // the sample's Case volume isn't verified
        ticks[1].IsChecked = true;
        Assert.True(vm.ApplyCaseVolume);
        var apply = w.GetVisualDescendants<Button>().Single(b => b.IsDefault);
        Assert.False(apply.IsEffectivelyEnabled);
        var c = vm.Cases[0];
        (c.EmptyText, c.PowderFilledText, c.WaterFilledText) = ("1", "46", "53");
        Dispatcher.UIThread.RunJobs();
        Assert.True(apply.IsEffectivelyEnabled);
        apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(MeasureState.Verified, Measured.State(r.Doc, "propellant", "pcd"));
        Assert.Equal(MeasureState.Verified, Measured.State(r.Doc, "caliber", "casevol"));
        Assert.False(w.IsVisible);
    }

    [SampleAvaloniaFact]
    public void PcdWindow_VerifiedCaseVolume_ItsTickIsGreyedOut()
    {
        using var r = new Rig();
        r.Vm.Selected!.Groups.SelectMany(g => g.Fields).Single(f => f.Def.Section == "caliber" && f.Def.Name == "casevol")
            .ConfirmMeasureCommand.Execute(null);
        Star(r, "propellant", "pcd").Command!.Execute(null);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (r.Dialogs.Pcds.Count == 0 && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
        var vm = Assert.Single(r.Dialogs.Pcds);
        var w = new PcdWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var ticks = w.GetVisualDescendants<CheckBox>().ToList();
        Assert.Equal(new bool?[] { true, false }, ticks.Select(b => b.IsChecked));
        Assert.True(ticks[0].IsEffectivelyEnabled);
        Assert.False(ticks[1].IsEffectivelyEnabled);
        w.Close();
    }

    AeffViewModel NewAeffVm(Rig r)
    {
        FieldViewModel F(string n) => r.Vm.Selected!.Groups.SelectMany(g => g.Fields).Single(f => f.Def.Section == "caliber" && f.Def.Name == n);
        return new AeffViewModel(r.Doc, F("Aeff"), F("Dz"));
    }

    [SampleAvaloniaFact]
    public void AeffWindow_ApplyWritesAeffAndBore_CancelDoesNot()
    {
        using var r = new Rig();
        double aeff0 = r.Doc.GetNumber("caliber", "Aeff");

        var cancelVm = NewAeffVm(r);
        var w = new AeffWindow { DataContext = cancelVm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        cancelVm.ZText = "6.71"; cancelVm.FText = "6.5"; cancelVm.BText = "2.29"; cancelVm.NText = "6";
        Dispatcher.UIThread.RunJobs();
        w.GetVisualDescendants<Button>().Single(b => b.IsCancel).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(aeff0, r.Doc.GetNumber("caliber", "Aeff"));
        Assert.Equal("7.21", r.Doc.GetVar("caliberfile", "c_Z"));

        var applyVm = NewAeffVm(r);
        var w2 = new AeffWindow { DataContext = applyVm };
        w2.Show();
        Dispatcher.UIThread.RunJobs();
        var apply = w2.GetVisualDescendants<Button>().Single(b => b.IsDefault);
        applyVm.NText = "4.5";
        Dispatcher.UIThread.RunJobs();
        Assert.False(apply.IsEffectivelyEnabled);
        applyVm.ZText = "6.71"; applyVm.FText = "6.5"; applyVm.BText = "2.29"; applyVm.NText = "6";
        Dispatcher.UIThread.RunJobs();
        Assert.True(apply.IsEffectivelyEnabled);
        var gen = r.Ws.StateOf(r.Doc)!.Generation;
        apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(34.649, r.Doc.GetNumber("caliber", "Aeff"), 6);
        Assert.Equal("6.71", r.Doc.GetVar("caliberfile", "c_Z"));
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (r.Ws.StateOf(r.Doc)!.Generation == gen && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
        Assert.NotEqual(gen, r.Ws.StateOf(r.Doc)!.Generation);   // the load recomputed
    }

    [SampleAvaloniaFact]
    public void AeffWindow_HasTheFramePictureShapesAndRedBoxes()
    {
        using var r = new Rig();
        var vm = NewAeffVm(r);
        var w = new AeffWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var frame = w.GetVisualDescendants<Border>().First(b => b.Name == "Frame");
        Assert.Contains(frame.GetVisualDescendants<PathIcon>(), _ => true);
        var view = w.GetVisualDescendants<BoreShapeView>().Single();
        Assert.Equal(vm.Picture, view.Picture);   // a record, rebuilt on each get
        Assert.Equal(vm.Shapes, w.GetVisualDescendants<ComboBox>().Single().ItemsSource);
        Assert.Contains(w.GetVisualDescendants<TextBlock>(), t => t.Text == vm.SpecText);
        var z = w.GetVisualDescendants<TextBox>().First(t => t.Text == "7.21");
        Assert.DoesNotContain("invalid", z.Classes);
        vm.FText = "7.5";
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("invalid", z.Classes);
    }

    TailViewModel NewTailVm(Rig r)
    {
        FieldViewModel F(string n) => r.Vm.Selected!.Groups.SelectMany(g => g.Fields).Single(f => f.Def.Section == "projectile" && f.Def.Name == n);
        return new TailViewModel(F("gTailType"), F("gtailh"), F("gTailDiaA"), F("gTailDiaB"));
    }

    [SampleAvaloniaFact]
    public void InitialPressureWindow_ApplyWritesPsAndGpressure_CancelDoesNot()
    {
        using var r = new Rig();
        double ps0 = r.Doc.GetNumber("caliber", "ps"), gp0 = r.Doc.GetNumber("projectile", "gpressure");

        var cancelVm = NewPsVm(r);
        var w = new InitialPressureWindow { DataContext = cancelVm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var apply = w.GetVisualDescendants<Button>().Single(b => b.IsDefault);
        Assert.False(apply.IsEffectivelyEnabled);
        cancelVm.CaliberIndex = 1; cancelVm.ProjectileIndex = 0; cancelVm.PrimerIndex = 1;
        Dispatcher.UIThread.RunJobs();
        Assert.True(apply.IsEffectivelyEnabled);
        w.GetVisualDescendants<Button>().Single(b => b.IsCancel).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(ps0, r.Doc.GetNumber("caliber", "ps"));
        Assert.Equal(gp0, r.Doc.GetNumber("projectile", "gpressure"));

        var applyVm = NewPsVm(r);
        var w2 = new InitialPressureWindow { DataContext = applyVm };
        w2.Show();
        applyVm.CaliberIndex = 1; applyVm.ProjectileIndex = 0; applyVm.PrimerIndex = 1;
        Dispatcher.UIThread.RunJobs();
        var gen = r.Ws.StateOf(r.Doc)!.Generation;
        w2.GetVisualDescendants<Button>().Single(b => b.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        var expectedBar = applyVm.Unit == "bar" ? 360.0 : UnitSet.Imperial[Quantity.Pressure].ToBase(double.Parse(applyVm.ResultText, CultureInfo.InvariantCulture));
        Assert.Equal(expectedBar, r.Doc.GetNumber("caliber", "ps"), 3);
        Assert.Equal(expectedBar, r.Doc.GetNumber("projectile", "gpressure"), 3);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (r.Ws.StateOf(r.Doc)!.Generation == gen && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
        Assert.NotEqual(gen, r.Ws.StateOf(r.Doc)!.Generation);   // the load recomputed
    }

    [SampleAvaloniaFact]
    public void InitialPressureWindow_PicksDisabledUntilCaliber_BoxesLineUp_DescrBold()
    {
        using var r = new Rig();
        var vm = NewPsVm(r);
        var w = new InitialPressureWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var combos = w.GetVisualDescendants<ComboBox>().ToList();
        Assert.Equal(3, combos.Count);
        Assert.True(combos[0].IsEffectivelyEnabled);
        Assert.False(combos[1].IsEffectivelyEnabled);
        Assert.False(combos[2].IsEffectivelyEnabled);
        vm.CaliberIndex = 1;
        Dispatcher.UIThread.RunJobs();
        Assert.True(combos[1].IsEffectivelyEnabled);
        Assert.True(combos[2].IsEffectivelyEnabled);

        var boxes = w.GetVisualDescendants<TextBox>().Where(b => b.FindAncestorOfType<ComboBox>() == null).ToList();   // a 12 combo holds its own
        Assert.Equal(3, boxes.Count);   // projectile, primer, result
        var xs = boxes.Select(b => b.TranslatePoint(new Point(0, 0), w)!.Value.X).ToList();
        Assert.All(xs, x => Assert.Equal(xs[0], x, 1));

        var descr = w.GetVisualDescendants<TextBlock>().First(t => t.Inlines?.Count > 1);
        var bold = descr.Inlines!.OfType<Run>().Where(x => x.FontWeight == FontWeight.Bold).Select(x => x.Text).ToList();
        Assert.Contains("The initial pressure", bold);
        Assert.Contains("OBT tool", bold);
        // GRT: the description is in the normal text colour, not the yellow info colour
        Assert.False(descr.IsSet(TextBlock.ForegroundProperty));

        // GRT: everything sits in a frame headed "★ Assist - Initial pressure"
        var frame = w.GetVisualDescendants<Border>().First(b => b.Name == "Frame");
        Assert.True(frame.BorderThickness.Left > 0);
        Assert.Contains(descr, frame.GetVisualDescendants());
        Assert.Contains(frame.GetVisualDescendants<PathIcon>(), _ => true);
    }

    [SampleAvaloniaFact]
    public void InitialPressureWindow_LongestProjectileName_FitsTheClosedComboBox()
    {
        using var r = new Rig();
        var vm = NewPsVm(r);
        var w = new InitialPressureWindow { DataContext = vm };
        w.Show();
        vm.CaliberIndex = 1;   // Rifle
        vm.ProjectileIndex = vm.Projectiles.Count - 1;   // "Solid copper or brass with wide driving bands"
        Dispatcher.UIThread.RunJobs();
        var combo = w.GetVisualDescendants<ComboBox>().ElementAt(1);
        var shown = combo.GetVisualDescendants<TextBlock>().First(t => t.Text == vm.Projectiles[^1]);
        var probe = new TextBlock { Text = vm.Projectiles[^1], FontSize = combo.FontSize, FontFamily = combo.FontFamily };
        probe.Measure(Size.Infinity);
        Assert.True(probe.DesiredSize.Width <= shown.Bounds.Width,
            $"name needs {probe.DesiredSize.Width:F0}px, combo shows {shown.Bounds.Width:F0}px");
    }

    [SampleAvaloniaFact]
    public void StarButton_OnTailType_OpensTheTailAssistant()
    {
        using var r = new Rig();
        Star(r, "projectile", "gTailType").Command!.Execute(null);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (r.Dialogs.Tails.Count == 0 && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
        var vm = Assert.Single(r.Dialogs.Tails);
        Assert.Equal(TailCard.Boattail, vm.Card);
        var l = r.Vm.Selected!.Groups.SelectMany(g => g.Fields).Single(f => f.Def.Section == "projectile" && f.Def.Name == "gtailh");
        Assert.Equal(l.ShowBase(0.0062), vm.LText);
        Assert.Empty(r.Dialogs.InitialPressures);
    }

    [SampleAvaloniaFact]
    public void StarButton_OnAeff_OpensTheAeffAssistant()
    {
        using var r = new Rig();
        Star(r, "caliber", "Aeff").Command!.Execute(null);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (r.Dialogs.Aeffs.Count == 0 && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
        var vm = Assert.Single(r.Dialogs.Aeffs);
        Assert.Equal("7.21", vm.ZText);
        Assert.Empty(r.Dialogs.Tails);
    }

    static MenuItem AeffMenuItem(MainWindow w)
    {
        var extras = w.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Menu_Extras"));
        return extras.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Cmd_AeffCalculator"));
    }

    [SampleAvaloniaFact]
    public void Menu_ExtrasAeffCalculator_OpensTheAeffAssistant()
    {
        using var r = new Rig();
        var item = AeffMenuItem(r.W);
        Assert.True(item.IsEnabled);
        Assert.Same(r.Vm.Selected!.AeffCommand, item.Command);
        item.Command!.Execute(null);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (r.Dialogs.Aeffs.Count == 0 && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
        Assert.Single(r.Dialogs.Aeffs);
    }

    [AvaloniaFact]
    public void Menu_ExtrasAeffCalculator_IsDisabledWithNoLoad()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null);
        w.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Null(vm.Selected);
        Assert.False(AeffMenuItem(w).IsEnabled);
        w.Close();
    }

    [SampleAvaloniaFact]
    public void KeyboardCtrlShift3_OpensTheAeffAssistant()
    {
        using var r = new Rig();
        r.W.KeyPress(Key.D3, CommandKey(r.W) | ShiftOrAlt(r.W), PhysicalKey.Digit3, "#");
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (r.Dialogs.Aeffs.Count == 0 && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
        Assert.Single(r.Dialogs.Aeffs);
    }

    static MenuItem UnitConverterMenuItem(MainWindow w)
    {
        var extras = w.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Menu_Extras"));
        return extras.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Cmd_UnitConverter"));
    }

    /// <summary>GRT's Extras ▸ Unit converter, first in the menu, open with or without a load.</summary>
    [AvaloniaFact]
    public void Menu_ExtrasUnitConverter_OpensTheConverter_EvenWithNoLoad()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        var dialogs = new FakeDialogs();
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), dialogs, a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null);
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var extras = w.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Menu_Extras"));
        var item = UnitConverterMenuItem(w);
        Assert.Same(item, extras.Items.OfType<MenuItem>().ElementAt(6));   // after GRT's gun, three databases (Ctrl+F4..F7), Edit database… and Bring back changes…
        Assert.True(item.IsEnabled);
        // macOS: Cmd+F5 is VoiceOver and F-keys need Fn, so the Extras shortcuts are Cmd+Alt+letter there
        Assert.Equal(OperatingSystem.IsMacOS() ? "Alt+Cmd+U" : "Ctrl+F8", item.InputGesture?.ToString());
        item.Command!.Execute(null);
        Assert.Same(vm.UnitConverter, Assert.Single(dialogs.UnitConverters));
        w.Close();
    }

    [SampleAvaloniaFact]
    public void KeyboardCtrlF8_OpensTheUnitConverter()
    {
        using var r = new Rig();
        if (CommandKey(r.W) == RawInputModifiers.Meta) r.W.KeyPress(Key.U, RawInputModifiers.Meta | RawInputModifiers.Alt, PhysicalKey.U, "u");   // Cmd+Option+U on a Mac
        else r.W.KeyPress(Key.F8, RawInputModifiers.Control, PhysicalKey.F8, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(r.Vm.UnitConverter, Assert.Single(r.Dialogs.UnitConverters));
    }

    static MenuItem BurnRateChartMenuItem(MainWindow w)
    {
        var extras = w.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Menu_Extras"));
        return extras.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Cmd_BurnRateChart"));
    }

    /// <summary>GRT's Extras ▸ Propellant burn rate chart, Ctrl+Shift+1, right after the unit converter as in GRT's
    /// menu; open with or without a load.</summary>
    [AvaloniaFact]
    public void Menu_ExtrasDatabases_FirstThree_OpenOneWindowPerTable_EvenWithNoLoad()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        var dialogs = new FakeDialogs();
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), dialogs, a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null);
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var extras = w.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Menu_Extras"));
        var items = extras.Items.OfType<MenuItem>().Skip(1).Take(3).ToList();
        Assert.Equal(["Cartridge database", "Projectile database", "Propellant database"], items.Select(i => AltText.Plain(i.Header)));
        Assert.Equal(OperatingSystem.IsMacOS() ? ["Alt+Cmd+C", "Alt+Cmd+B", "Alt+Cmd+P"] : ["Ctrl+F5", "Ctrl+F6", "Ctrl+F7"],
            items.Select(i => i.InputGesture?.ToString()));
        foreach (var i in items) i.Command!.Execute(null);
        Assert.Equal(["caliber", "projectile", "propellant"], dialogs.DbWindows.Select(d => d.Table));
        w.Close();
    }

    [AvaloniaFact]
    public void Menu_ExtrasBurnRateChart_SecondItem_OpensEvenWithNoLoad()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        var dialogs = new FakeDialogs();
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), dialogs, a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null);
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var extras = w.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Menu_Extras"));
        var item = BurnRateChartMenuItem(w);
        Assert.Equal("Burn rate chart of powders", AltText.Plain(item.Header));
        Assert.Same(item, extras.Items.OfType<MenuItem>().ElementAt(7));
        Assert.True(item.IsEnabled);
        Assert.Equal("Shift+Ctrl+D1", item.InputGesture?.ToString().Replace("Cmd", "Ctrl"));
        item.Command!.Execute(null);
        Assert.Single(dialogs.BurnRateCharts);
        w.Close();
    }

    [SampleAvaloniaFact]
    public void KeyboardCtrlShift1_OpensTheBurnRateChart()
    {
        using var r = new Rig();
        r.W.KeyPress(Key.D1, CommandKey(r.W) | RawInputModifiers.Shift, PhysicalKey.Digit1, "!");
        Dispatcher.UIThread.RunJobs();
        Assert.Single(r.Dialogs.BurnRateCharts);
    }

    static MenuItem ShotGroupsMenuItem(MainWindow w)
    {
        var extras = w.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Menu_Extras"));
        return extras.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Cmd_ShotGroups"));
    }

    /// <summary>GRT's Extras ▸ Calculate shot groups, Ctrl+Shift+5, before OBT; open with or without a load.</summary>
    [AvaloniaFact]
    public void Menu_ExtrasShotGroups_OpensEvenWithNoLoad()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        var dialogs = new FakeDialogs();
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), dialogs, a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null);
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var extras = w.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Menu_Extras"));
        var item = ShotGroupsMenuItem(w);
        Assert.Equal("Calculate shot groups", AltText.Plain(item.Header));
        var items = extras.Items.OfType<MenuItem>().ToList();
        Assert.Equal(items.IndexOf(ObtMenuItem(w)) - 1, items.IndexOf(item));
        Assert.True(item.IsEnabled);
        Assert.Equal((OperatingSystem.IsMacOS() ? "Alt" : "Shift") + "+Ctrl+D5", item.InputGesture?.ToString().Replace("Cmd", "Ctrl"));
        item.Command!.Execute(null);
        Assert.False(Assert.Single(dialogs.ShotGroups).Imperial);
        w.Close();
    }

    [SampleAvaloniaFact]
    public void KeyboardCtrlShift5_OpensShotGroups()
    {
        using var r = new Rig();
        r.W.KeyPress(Key.D5, CommandKey(r.W) | ShiftOrAlt(r.W), PhysicalKey.Digit5, "%");
        Dispatcher.UIThread.RunJobs();
        Assert.Single(r.Dialogs.ShotGroups);
    }

    static MenuItem ObtMenuItem(MainWindow w)
    {
        var extras = w.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Menu_Extras"));
        return extras.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Cmd_Obt"));
    }

    /// <summary>GRT's Extras ▸ Optimal Barrel Time (OBT), Ctrl+Shift+6, on the selected load.</summary>
    [SampleAvaloniaFact]
    public void Menu_ExtrasObt_OpensOnTheSelectedLoad()
    {
        using var r = new Rig();
        var item = ObtMenuItem(r.W);
        Assert.True(item.IsEnabled);
        Assert.Equal("Shift+Ctrl+D6", item.InputGesture?.ToString().Replace("Cmd", "Ctrl"));
        item.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("x.grtload", Assert.Single(r.Dialogs.Obts).FileName);
    }

    [AvaloniaFact]
    public void Menu_ExtrasObt_IsDisabledWithNoLoad()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null);
        w.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.False(ObtMenuItem(w).IsEnabled);
        w.Close();
    }

    [SampleAvaloniaFact]
    public void KeyboardCtrlShift6_OpensObt()
    {
        using var r = new Rig();
        r.W.KeyPress(Key.D6, CommandKey(r.W) | RawInputModifiers.Shift, PhysicalKey.Digit6, "^");
        Dispatcher.UIThread.RunJobs();
        Assert.Single(r.Dialogs.Obts);
    }

    /// <summary>Extras ▸ Powder Calibration… (from Gordon's Specialist GRT), under the Ballistic calculator.
    /// It works on load files, so it is on with no load open.</summary>
    [AvaloniaFact]
    public void ExtrasMenu_HasPowderCalibration()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        var dialogs = new FakeDialogs();
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), dialogs, a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null);
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var extras = w.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Menu_Extras"));
        var items = extras.Items.OfType<MenuItem>().ToList();
        var ballistic = items.FindIndex(m => (string?)m.Header == Strings.Get("Cmd_BallisticCalculator"));
        var item = items[ballistic + 1];
        Assert.Equal("Powder Calibration…", AltText.Plain(item.Header));
        Assert.True(item.IsEnabled);
        item.Command!.Execute(null);
        Assert.Single(dialogs.PowderCalibrations);
        w.Close();
    }

    [AvaloniaFact]
    public void Toolbar_PowderCalibrationButton_OpensTheWindow()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        var dialogs = new FakeDialogs();
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), dialogs, a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null);
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var button = w.Part<Button>("PowderCalibrationButton");
        var ballistic = w.Part<Button>("BallisticButton");
        var bar = (Panel)button.Parent!;
        Assert.Equal(bar.Children.IndexOf(ballistic) + 1, bar.Children.IndexOf(button));
        Assert.True(button.IsEffectivelyEnabled);
        Assert.Equal(Grt.App.Strings.Plain("Cmd_PowderCalibration"), ToolTip.GetTip(button));
        button.Command!.Execute(button.CommandParameter);
        Assert.Single(dialogs.PowderCalibrations);
        w.Close();
    }

    /// <summary>The BNP1 model menu item is easy to miss, so the toolbar has it too; it is the Model button, naming the model in
    /// use; the first on the bar.</summary>
    [AvaloniaFact]
    public void Toolbar_ModelButton_FollowsTheModel()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null);
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var button = w.Part<Button>("ModelButton");
        var bar = (Panel)button.Parent!;
        Assert.Equal(0, bar.Children.IndexOf(button));
        Assert.Equal(Grt.App.Strings.Get("Model_TipGordons"), ToolTip.GetTip(button));
        Assert.Equal(Grt.App.Strings.Get("Model_ButtonGordons"), button.Content);
        vm.Bnp1Model = true;
        Assert.Equal(Grt.App.Strings.Get("Model_ButtonKolbe"), button.Content);
        vm.Bnp1Model = false;
        Assert.Equal(Grt.App.Strings.Get("Model_ButtonGordons"), button.Content);
        w.Close();
    }

    /// <summary>The toolbar button follows Bnp1Startup.ToolbarShown; no menu has the model's items.</summary>
    [AvaloniaFact]
    public void Bnp1Switches_FollowShown()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null);
        w.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Bnp1Startup.ToolbarShown, w.Part<Button>("ModelButton").IsVisible);
        var names = new[] { Grt.App.Strings.Get("Cmd_Bnp1Model"), Grt.App.Strings.Get("Cmd_CompareGrt") };
        Assert.DoesNotContain(w.GetLogicalDescendants().OfType<MenuItem>(), m => names.Contains(m.Header as string));
        w.Close();
    }

    static MenuItem BallisticMenuItem(MainWindow w)
    {
        var extras = w.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Menu_Extras"));
        return extras.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Cmd_BallisticCalculator"));
    }

    /// <summary>Extras ▸ Ballistic calculator (ours), Ctrl+Shift+8, on the selected load.</summary>
    [SampleAvaloniaFact]
    public void Menu_ExtrasBallisticCalculator_OpensOnTheSelectedLoad()
    {
        using var r = new Rig();
        var item = BallisticMenuItem(r.W);
        Assert.True(item.IsEnabled);
        Assert.Equal("Shift+Ctrl+D8", item.InputGesture?.ToString().Replace("Cmd", "Ctrl"));
        item.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("x.grtload", Assert.Single(r.Dialogs.Ballistics).FileName);
    }

    [AvaloniaFact]
    public void Menu_ExtrasBallisticCalculator_IsDisabledWithNoLoad()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null);
        w.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.False(BallisticMenuItem(w).IsEnabled);
        w.Close();
    }

    [SampleAvaloniaFact]
    public void KeyboardCtrlShift8_OpensTheBallisticCalculator()
    {
        using var r = new Rig();
        r.W.KeyPress(Key.D8, CommandKey(r.W) | RawInputModifiers.Shift, PhysicalKey.Digit8, "*");
        Dispatcher.UIThread.RunJobs();
        Assert.Single(r.Dialogs.Ballistics);
    }

    /// <summary>GRT's Extras ▸ Cartridge Designer, Ctrl+Shift+7: with no load it opens a new caliber.</summary>
    [AvaloniaFact]
    public void Menu_ExtrasCartridgeDesigner_OpensEvenWithNoLoad()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        var dialogs = new FakeDialogs();
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), dialogs, a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null);
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var item = w.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Menu_Extras"))
            .Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Cmd_CartridgeDesigner"));
        Assert.True(item.IsEnabled);
        Assert.Equal("Shift+Ctrl+D7", item.InputGesture?.ToString().Replace("Cmd", "Ctrl"));
        item.Command!.Execute(null);
        Assert.Equal(CaliberDesignMode.File, Assert.Single(dialogs.CartridgeDesigners).Vm.Mode);
        w.Close();
    }

    [SampleAvaloniaFact]
    public void KeyboardCtrlShift7_OpensTheLoadsCaliberInTheDesigner()
    {
        using var r = new Rig();
        r.W.KeyPress(Key.D7, CommandKey(r.W) | RawInputModifiers.Shift, PhysicalKey.Digit7, "&");
        Dispatcher.UIThread.RunJobs();
        var (key, vm) = Assert.Single(r.Dialogs.CartridgeDesigners);
        Assert.Same(r.Vm.Selected, key);
    }

    static MenuItem BlackPowderMenuItem(MainWindow w)
    {
        var extras = w.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Menu_Extras"));
        return extras.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Cmd_BlackPowder"));
    }

    /// <summary>GRT's Extras ▸ Black Powder Calculator, Ctrl+Shift+4, right after the Aeff calculator as in GRT's menu;
    /// open with or without a load.</summary>
    [AvaloniaFact]
    public void Menu_ExtrasBlackPowder_AfterAeff_OpensEvenWithNoLoad()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        var dialogs = new FakeDialogs();
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), dialogs, a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null);
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var extras = w.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Menu_Extras"))
            .Items.OfType<MenuItem>().ToList();
        var item = BlackPowderMenuItem(w);
        Assert.Equal("Black Powder Calculator", AltText.Plain(item.Header));
        var aeff = extras.Single(m => (string?)m.Header == Strings.Get("Cmd_AeffCalculator"));
        Assert.Equal(extras.IndexOf(aeff) + 1, extras.IndexOf(item));
        Assert.True(item.IsEnabled);
        Assert.Equal((OperatingSystem.IsMacOS() ? "Alt" : "Shift") + "+Ctrl+D4", item.InputGesture?.ToString().Replace("Cmd", "Ctrl"));
        item.Command!.Execute(null);
        Assert.Same(vm.BlackPowder, Assert.Single(dialogs.BlackPowders));
        w.Close();
    }

    [SampleAvaloniaFact]
    public void KeyboardCtrlShift4_OpensTheBlackPowderCalculator()
    {
        using var r = new Rig();
        r.W.KeyPress(Key.D4, CommandKey(r.W) | ShiftOrAlt(r.W), PhysicalKey.Digit4, "$");
        Dispatcher.UIThread.RunJobs();
        Assert.Same(r.Vm.BlackPowder, Assert.Single(r.Dialogs.BlackPowders));
    }

    static MenuItem LeakageMenuItem(MainWindow w)
    {
        var data = w.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Menu_LoadData"));
        return data.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Cmd_GasLeakageEdit"));
    }

    /// <summary>GRT's Load Data menu: the three pickers, Show caliber datasheet, Show cartridge drawing and Show
    /// simulation report; the drawing and the report are no longer under View.</summary>
    [SampleAvaloniaFact]
    public void Menu_LoadData_HasTheDrawingAndTheReport_AsGrt()
    {
        using var r = new Rig();
        MenuItem Top(string key) => r.W.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get(key));
        var data = Top("Menu_LoadData").Items.OfType<MenuItem>().Select(m => (string?)m.Header).ToList();
        Assert.Equal(new[] { "Cmd_PickCaliber", "Cmd_PickProjectile", "Cmd_PickPropellant", "Cmd_ShowDatasheet", "Cmd_CartridgeDrawing",
            "Cmd_Report", "Cmd_ReportDesigner", "Cmd_GasLeakageEdit" }.Select(Strings.Get), data);   // the designer is GMP's own
        var view = Top("Menu_View").Items.OfType<MenuItem>().Select(m => (string?)m.Header).ToList();
        Assert.DoesNotContain(Strings.Get("Cmd_CartridgeDrawing"), view);
        Assert.DoesNotContain(Strings.Get("Cmd_Report"), view);
    }

    [SampleAvaloniaFact]
    public void Menu_LoadDataGasLeakageEdit_OpensTheEditor()
    {
        using var r = new Rig();
        var item = LeakageMenuItem(r.W);
        Assert.True(item.IsEnabled);
        Assert.Same(r.Vm.Selected!.LeakageCommand, item.Command);
        item.Command!.Execute(null);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (r.Dialogs.Leakages.Count == 0 && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
        Assert.Single(r.Dialogs.Leakages);
    }

    [AvaloniaFact]
    public void Menu_LoadDataGasLeakageEdit_IsDisabledWithNoLoad()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null);
        w.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Null(vm.Selected);
        Assert.False(LeakageMenuItem(w).IsEnabled);
        w.Close();
    }

    [SampleAvaloniaFact]
    public void EditButton_OnTheLeakageRow_OpensTheEditor()   // GRT's pencil Edit.. (was a ★)
    {
        using var r = new Rig();
        var row = r.Vm.Selected!.LeftRows.OfType<InfoRow>().Single(x => x.Label == Strings.Get("Grid_Leakage"));
        Button? Find() => r.W.GetVisualDescendants<Button>().FirstOrDefault(b => b.DataContext == row && b.IsVisible && b.Command == row.Edit);
        var star = Find();
        if (star == null)
        {
            r.W.GetVisualDescendants<Control>().First(c => c.DataContext == row).BringIntoView();
            Dispatcher.UIThread.RunJobs();
            star = Find();
        }
        Assert.NotNull(star);
        star!.Command!.Execute(null);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (r.Dialogs.Leakages.Count == 0 && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
        var editor = Assert.Single(r.Dialogs.Leakages);
        Assert.Empty(editor.Items);   // the ladder sample has no leakage
        Assert.True(editor.IsNotesPage);
    }

    [SampleAvaloniaFact]
    public void TailWindow_ApplyFlatbaseZeroesTail_CancelDoesNot()
    {
        using var r = new Rig();
        string[] names = ["gTailType", "gtailh", "gTailDiaA", "gTailDiaB"];
        double[] before = names.Select(n => r.Doc.GetNumber("projectile", n)).ToArray();

        var cancelVm = NewTailVm(r);
        var w = new TailWindow { DataContext = cancelVm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        cancelVm.CardIndex = 1; cancelVm.LText = "1"; cancelVm.AText = "3"; cancelVm.BText = "2";
        Dispatcher.UIThread.RunJobs();
        w.GetVisualDescendants<Button>().Single(b => b.IsCancel).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(before, names.Select(n => r.Doc.GetNumber("projectile", n)).ToArray());

        var applyVm = NewTailVm(r);
        var w2 = new TailWindow { DataContext = applyVm };
        w2.Show();
        Dispatcher.UIThread.RunJobs();
        w2.GetVisualDescendants<ListBox>().Single(x => x.Name == "Cards").SelectedIndex = 0;   // click Flatbase
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(TailCard.Flatbase, applyVm.Card);
        var gen = r.Ws.StateOf(r.Doc)!.Generation;
        w2.GetVisualDescendants<Button>().Single(b => b.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([0.0, 0.0, 0.0, 0.0], names.Select(n => r.Doc.GetNumber("projectile", n)).ToArray());
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (r.Ws.StateOf(r.Doc)!.Generation == gen && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
        Assert.NotEqual(gen, r.Ws.StateOf(r.Doc)!.Generation);   // the load recomputed
    }

    [SampleAvaloniaFact]
    public void TailWindow_CtrlClickOnTheSelectedCard_KeepsIt()
    {
        using var r = new Rig();
        var vm = NewTailVm(r);
        var w = new TailWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var cards = w.GetVisualDescendants<ListBox>().Single(x => x.Name == "Cards");
        var items = cards.GetVisualDescendants<ListBoxItem>().ToList();
        void CtrlClick(ListBoxItem i)
        {
            var p = i.TranslatePoint(new Point(i.Bounds.Width / 2, i.Bounds.Height / 2), w)!.Value;
            w.MouseDown(p, MouseButton.Left, RawInputModifiers.Control);
            w.MouseUp(p, MouseButton.Left, RawInputModifiers.Control);
            Dispatcher.UIThread.RunJobs();
        }

        CtrlClick(items[3]);   // the selected Boattail: no deselect, no jump to Flatbase
        Assert.Equal(TailCard.Boattail, vm.Card);
        Assert.Equal(3, cards.SelectedIndex);

        CtrlClick(items[1]);   // another card: picks it, as a plain click does
        Assert.Equal(TailCard.Hollowbase, vm.Card);
        Assert.Equal(1, cards.SelectedIndex);
    }

    [SampleAvaloniaFact]
    public void TailTypeRow_ShowsGrtsDropdown_AndItsFoldBesideTheStar()
    {
        using var r = new Rig();
        var star = Star(r, "projectile", "gTailType");
        var f = (FieldViewModel)star.DataContext!;
        var row = star.FindAncestorOfType<Grid>()!;   // the row's grid (the star sits in a v:OnDemand)
        var combo = row.GetVisualDescendants<ComboBox>().Single();
        Assert.True(combo.IsEffectivelyVisible);
        Assert.Equal("Boattail", combo.SelectedItem);
        Assert.DoesNotContain(row.GetVisualDescendants<TextBox>(), t => t.IsEffectivelyVisible);

        // the fold glyph and the star sit side by side, both clickable
        var fold = row.GetVisualDescendants<Button>().Single(b => b.Command == f.ToggleCommand);
        Assert.True(fold.IsEffectivelyVisible);
        double starLeft = star.TranslatePoint(default, row)!.Value.X, foldRight = fold.TranslatePoint(new Point(fold.Bounds.Width, 0), row)!.Value.X;
        Assert.True(starLeft >= foldRight, $"star at {starLeft}, fold ends at {foldRight}");
    }

    [SampleAvaloniaFact]
    public void TailWindow_IsAFixedDialog_WithGrtsButtonsAndBoxes()
    {
        using var r = new Rig();
        var w = new TailWindow { DataContext = NewTailVm(r) };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.False(w.CanResize);
        var apply = w.GetVisualDescendants<Button>().Single(b => AltText.Plain(b.Content) == "Apply");
        Assert.True(apply.Bounds.Width >= 140, $"Apply is {apply.Bounds.Width} wide");
        Assert.Equal(Colors.White, ((ISolidColorBrush)apply.Background!).Color);
        var box = w.GetVisualDescendants<TextBox>().First(t => t.IsEffectivelyVisible);
        Assert.Equal(Color.Parse("#3D485A"), ((ISolidColorBrush)box.Background!).Color);
        w.Close();
    }

    [SampleAvaloniaFact]
    public void TailWindow_CardsFrameBoxes()
    {
        using var r = new Rig();
        var vm = NewTailVm(r);
        var w = new TailWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();

        // four cards, the load's (Boattail) selected and outlined in blue, its name above the cards
        var cards = w.GetVisualDescendants<ListBox>().Single(x => x.Name == "Cards");
        var items = cards.GetVisualDescendants<ListBoxItem>().ToList();
        Assert.Equal(4, items.Count);
        Assert.Equal(3, cards.SelectedIndex);
        Rectangle Outline(ListBoxItem i) => i.GetVisualDescendants<Rectangle>().Single(x => x.Classes.Contains("outline"));
        var accent = (ISolidColorBrush)w.FindResource("GrtAccent")!;
        Assert.Equal(accent.Color, ((ISolidColorBrush)Outline(items[3]).Stroke!).Color);
        Assert.NotEqual(accent.Color, ((ISolidColorBrush)Outline(items[0]).Stroke!).Color);
        Assert.Contains(w.GetVisualDescendants<TextBlock>(), t => t.Text == "Boattail" && t.IsEffectivelyVisible);

        // three boxes in one row; the semi-spherical card hides B, Flatbase hides all
        TextBox[] Shown() => w.GetVisualDescendants<TextBox>().Where(t => t.IsEffectivelyVisible).ToArray();
        var boxes = Shown();
        Assert.Equal(3, boxes.Length);
        var ys = boxes.Select(b => b.TranslatePoint(new Point(0, 0), w)!.Value.Y).ToList();
        Assert.All(ys, y => Assert.Equal(ys[0], y, 1));
        vm.CardIndex = 2;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, Shown().Length);
        vm.CardIndex = 0;
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(Shown());

        // an invalid box is marked, and Apply is disabled
        vm.CardIndex = 3;
        vm.LText = "";
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(Shown(), t => t.Classes.Contains("invalid"));
        Assert.False(w.GetVisualDescendants<Button>().Single(b => b.IsDefault).IsEffectivelyEnabled);

        // GRT's frame: ★ header, description in the normal text colour, wrapping inside the frame
        var frame = w.GetVisualDescendants<Border>().First(b => b.Name == "Frame");
        var descr = w.GetVisualDescendants<TextBlock>().Single(t => t.Name == "Descr");
        Assert.True(frame.BorderThickness.Left > 0);
        Assert.Contains(descr, frame.GetVisualDescendants());
        Assert.Contains(frame.GetVisualDescendants<PathIcon>(), _ => true);
        Assert.False(descr.IsSet(TextBlock.ForegroundProperty));
        Assert.Equal(TextWrapping.Wrap, descr.TextWrapping);
        Assert.True(descr.Bounds.Width <= frame.Bounds.Width);
    }

    /// <summary>Clicks the middle of a field's box, as a user would.</summary>
    static TextBox ClickField(Window w, string name, double at = 0.5)
    {
        var box = w.GetVisualDescendants<TextBox>().First(t => t.DataContext is FieldViewModel f && f.Def.Name == name && t.IsVisible);
        box.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        var p = box.TranslatePoint(new Point(box.Bounds.Width * at, box.Bounds.Height / 2), w)!.Value;
        w.MouseDown(p, MouseButton.Left);
        w.MouseUp(p, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        return box;
    }

    static bool AllSelected(TextBox box) =>
        box.Text is { Length: > 0 } t && Math.Min(box.SelectionStart, box.SelectionEnd) == 0 && Math.Max(box.SelectionStart, box.SelectionEnd) == t.Length;

    [SampleAvaloniaFact]
    public void NumberBox_FirstClickSelectsTheValue_NextClickPlacesTheCursor()
    {
        using var r = new Rig();
        var box = ClickField(r.W, "oal");
        Assert.True(box.IsFocused);
        Assert.True(AllSelected(box), $"{box.SelectionStart}..{box.SelectionEnd} of '{box.Text}'");

        ClickField(r.W, "oal", at: 0.9);   // away from the first click, so it isn't a double click
        Assert.Equal(box.SelectionStart, box.SelectionEnd);
    }

    [SampleAvaloniaFact]
    public void NumberBox_TabbingInSelectsTheValue()
    {
        using var r = new Rig();
        var box = r.W.GetVisualDescendants<TextBox>().First(t => t.DataContext is FieldViewModel { Def.Name: "oal" });
        box.Focus(NavigationMethod.Tab);
        Dispatcher.UIThread.RunJobs();
        Assert.True(AllSelected(box));
    }

    static object? Focused(Window w) => w.FocusManager?.GetFocusedElement();

    [SampleAvaloniaFact]
    public void NumberBox_TabSkipsTheRuler()
    {
        using var r = new Rig();
        var box = ClickField(r.W, "oal");
        r.W.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
        Dispatcher.UIThread.RunJobs();
        Assert.IsType<TextBox>(Focused(r.W));
        Assert.NotSame(box, Focused(r.W));
    }

    [SampleAvaloniaFact]
    public void Ruler_MouseClickStillChangesTheUnit()
    {
        using var r = new Rig();
        var ruler = r.W.GetVisualDescendants<Button>().Single(b => b.Classes.Contains("ruler") && b.DataContext is FieldViewModel { Def.Name: "oal" });
        var before = ((FieldViewModel)ruler.DataContext!).UnitLabel;
        ruler.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        var p = ruler.TranslatePoint(new Point(ruler.Bounds.Width / 2, ruler.Bounds.Height / 2), r.W)!.Value;
        r.W.MouseDown(p, MouseButton.Left);
        r.W.MouseUp(p, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.NotEqual(before, ((FieldViewModel)ruler.DataContext!).UnitLabel);
    }

    /// <summary>Enter commits a field and leaves it; Enter again opens the same field again, selected, as in
    /// GRT.</summary>
    [SampleAvaloniaFact]
    public void Field_EnterAgainReopensTheSameField()
    {
        using var r = new Rig();
        var box = ClickField(r.W, "oal");
        r.W.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();
        Assert.NotSame(box, Focused(r.W));
        r.W.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(box, Focused(r.W));
        Assert.True(AllSelected(box));
    }

    /// <summary>Enter again opens the field committed last, not an earlier one.</summary>
    [SampleAvaloniaFact]
    public void Field_EnterAgainReopensTheLastField()
    {
        using var r = new Rig();
        var box = ClickField(r.W, "oal");
        r.W.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();
        var other = ClickField(r.W, "mc");
        r.W.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();
        r.W.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(other, Focused(r.W));
    }

    [SampleAvaloniaFact]
    public void Assist_WhenItCloses_FocusGoesToItsOwnNumberBox()
    {
        using var r = new Rig();
        var star = Star(r, "propellant", "mc");
        star.Focus(NavigationMethod.Tab);
        r.W.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(r.Dialogs.PowderMasses);
        var box = Assert.IsType<TextBox>(Focused(r.W));
        Assert.Equal("mc", ((FieldViewModel)box.DataContext!).Def.Name);
        Assert.True(AllSelected(box));
    }

    [SampleAvaloniaFact]
    public void Assist_WithoutABox_FocusGoesToTheNextNumberBox()
    {
        using var r = new Rig();
        var star = Star(r, "projectile", "gTailType");
        star.Focus(NavigationMethod.Tab);
        r.W.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(r.Dialogs.Tails);
        var box = Assert.IsType<TextBox>(Focused(r.W));
        Assert.Equal(Grt.App.Fields.FieldKind.Number, ((FieldViewModel)box.DataContext!).Def.Kind);
    }

    /// <summary>A ★ after the grid's last number box wraps to its first one, as Tab does, so the focus does not fall back
    /// to the menu.</summary>
    [SampleAvaloniaFact]
    public void Assist_AfterTheLastNumberBox_FocusWrapsToTheFirst()
    {
        using var r = new Rig();
        var grid = r.W.GetVisualDescendants<PropertyGrid>().First(g => NumberBoxes(g).Count > 1);
        var boxes = NumberBoxes(grid);
        grid.FocusNextNumberBox(boxes[^1]);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(boxes[0], Focused(r.W));
    }

    static List<TextBox> NumberBoxes(PropertyGrid g) => g.GetVisualDescendants<TextBox>().Where(b =>
        b is { IsEffectivelyVisible: true, DataContext: FieldViewModel { Def.Kind: Grt.App.Fields.FieldKind.Number or Grt.App.Fields.FieldKind.Integer } }
        && b.FindAncestorOfType<ComboBox>() == null).ToList();

    /// <summary>The Edit window of a user bullet shows its notes, and typed notes are saved.</summary>
    [SampleAvaloniaFact]
    public void EntryEditor_NotesBoxEditsTheNotes()
    {
        var e = DbEntry.Blank("projectile").With("descr", "from GRT");
        var vm = new EntryEditorViewModel("projectile", e, () => UnitSet.Metric, "t");
        var w = new EntryEditorWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var box = w.GetVisualDescendants<TextBox>().Single(t => t.Name == "NotesBox");
        Assert.True(box.IsEffectivelyVisible);
        Assert.Equal("from GRT", box.Text);
        box.Text = "mine";
        Assert.Equal("mine", vm.Result().Get("descr"));
        w.Close();
    }

    [SampleAvaloniaFact]
    public void TextBox_ForANameKeepsTheCursorWhereClicked()
    {
        var e = DbEntry.Blank("projectile").With("pname", "Shown In Editor");
        var w = new EntryEditorWindow { DataContext = new EntryEditorViewModel("projectile", e, () => UnitSet.Metric, "t") };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var box = ClickField(w, "pname");
        Assert.True(box.IsFocused);
        Assert.False(AllSelected(box));
        w.Close();
    }

    [SampleAvaloniaFact]
    public void Menu_Help_Documentation_And_Syntax()
    {
        using var r = new Rig();
        Help.Install(r.Dialogs);
        try
        {
            var help = r.W.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Last();
            MenuItem Item(string key) => help.Items.OfType<MenuItem>().First(m => (string?)m.Header == Strings.Get(key));
            Item("Cmd_Documentation").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Equal("doku:start", ((HelpViewModel)Help.Window!.DataContext!).CurrentId);
            Item("Cmd_DokuSyntax").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Equal("syntax", ((HelpViewModel)Help.Window!.DataContext!).CurrentId);
            Assert.Equal(Strings.Get("Cmd_About"), help.Items.OfType<MenuItem>().Last().Header);
        }
        finally { Help.Window?.Close(); }
    }

    /// <summary>Help ▸ a tester's tribute to Gordon stands just above Gordon's memorial site and opens the tribute page.</summary>
    [SampleAvaloniaFact]
    public void Menu_Help_CharlieTribute_AboveMemorial_OpensTheTribute()
    {
        using var r = new Rig();
        Help.Install(r.Dialogs);
        try
        {
            var help = r.W.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Last();
            var items = help.Items.OfType<MenuItem>().ToList();
            var at = items.FindIndex(m => (string?)m.Header == Strings.Get("Cmd_CharlieTribute"));
            Assert.True(at >= 0);
            Assert.Equal(Strings.Get("Cmd_GordonMemorial"), items[at + 1].Header);
            items[at].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            var vm = (HelpViewModel)Help.Window!.DataContext!;
            Assert.Equal(HelpViewModel.TributeId, vm.CurrentId);
            Assert.Equal("Tribute to Gordon\u2019s Legacy", vm.Title);
        }
        finally { Help.Window?.Close(); }
    }

    [SampleAvaloniaFact]
    public void ClosingTheMainWindow_ClosesHelp()
    {
        using var r = new Rig();
        Help.Install(r.Dialogs);
        try
        {
            var h = Help.Open(HelpViewModel.StartId);
            r.W.Close();
            Assert.False(h.IsVisible);
            Assert.Null(Help.Window);
        }
        finally { Help.Window?.Close(); }
    }

    [SampleAvaloniaFact]
    public void F1_InAField_OpensStart()
    {
        using var r = new Rig();
        Help.Install(r.Dialogs);
        try
        {
            r.Oal.Focus();
            r.W.KeyPress(Key.F1, RawInputModifiers.None, PhysicalKey.F1, null);
            Assert.Equal("doku:start", ((HelpViewModel)Help.Window!.DataContext!).CurrentId);
        }
        finally { Help.Window?.Close(); }
    }

    /// <summary>GRT's main toolbar: ours keeps Refresh after Save As and adds the units toggle, then
    /// the Ballistic calculator and Powder Calibration in coloured pictures like GRT's.</summary>
    [SampleAvaloniaFact]
    public void Toolbar_HasGrtsButtons_InGrtsOrder()
    {
        using var r = new Rig();
        var icons = r.W.GetVisualDescendants<WrapPanel>().First(p => p.Classes.Contains("toolbar"))
            .GetVisualDescendants<ToolbarIcon>().Select(i => i.Icon).ToList();
        Assert.Equal([
            "document_empty", "folder_page", "folder_win", "disk", "disk_go", "refresh",
            "file_pdf", "cartridge_drawing", "textdoc_dia",
            "gun_stg", "caliber_db", "projectile_db", "propellant_db",
            "converter", "table_heatmap", "laufprofil", "cannon", "target_holes", "obt", "chart_propellant", "cartridge_draft",
            "ballistic", "powder_calibration",
        ], icons);
        Assert.All(icons, i => Assert.Contains(i, ToolbarIcon.Names));
    }

    static Button ToolbarButton(MainWindow w, string icon) =>
        w.GetVisualDescendants<Button>().Single(b => b.GetVisualDescendants<ToolbarIcon>().Any(i => i.Icon == icon));

    [SampleAvaloniaFact]
    public void ToolbarButtons_RunTheMenusCommands()
    {
        using var r = new Rig();
        Assert.Same(r.Vm.OpenCaliberDbCommand, ToolbarButton(r.W, "caliber_db").Command);
        Assert.Same(r.Vm.OpenProjectileDbCommand, ToolbarButton(r.W, "projectile_db").Command);
        Assert.Same(r.Vm.OpenPropellantDbCommand, ToolbarButton(r.W, "propellant_db").Command);
        Assert.Same(r.Vm.OpenUnitConverterCommand, ToolbarButton(r.W, "converter").Command);
        Assert.Same(r.Vm.OpenBurnRateChartCommand, ToolbarButton(r.W, "table_heatmap").Command);
        Assert.Same(r.Vm.Selected!.AeffCommand, ToolbarButton(r.W, "laufprofil").Command);
        Assert.Same(r.Vm.OpenBlackPowderCommand, ToolbarButton(r.W, "cannon").Command);
        Assert.Same(r.Vm.OpenShotGroupsCommand, ToolbarButton(r.W, "target_holes").Command);
        Assert.Same(r.Vm.OpenObtCommand, ToolbarButton(r.W, "obt").Command);
        Assert.Same(r.Vm.OpenPowderSearchCommand, ToolbarButton(r.W, "chart_propellant").Command);
        Assert.Same(r.Vm.OpenCartridgeDesignerCommand, ToolbarButton(r.W, "cartridge_draft").Command);
        Assert.Same(r.Vm.OpenGunDbCommand, ToolbarButton(r.W, "gun_stg").Command);

        ToolbarButton(r.W, "cartridge_drawing").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.NotNull(r.W.CartridgeDrawing);
        r.W.CartridgeDrawing!.Close();
    }

    /// <summary>Every gesture the main window reacts to is unique (Avalonia adds the toolbar hot keys to KeyBindings).</summary>
    [SampleAvaloniaFact]
    public void MainWindow_Gestures_DoNotClash()
    {
        using var r = new Rig();
        var gestures = r.W.KeyBindings.Select(k => k.Gesture!.ToString()).ToList();
        Assert.Contains(r.W.GetVisualDescendants<Button>().First(b => b.HotKey != null).HotKey!.ToString(), gestures);
        Assert.Equal(gestures.Count, gestures.Distinct().Count());
    }

    /// <summary>Change window is Cmd+` on macOS (where Cmd+W means close), GRT's Ctrl+W elsewhere.</summary>
    [SampleAvaloniaFact]
    public void ChangeWindow_IsCmdBacktick_OnMac_CtrlW_Elsewhere()
    {
        using var r = new Rig();
        var change = Assert.Single(r.W.KeyBindings, k => k.Command == r.Vm.ChangeWindowCommand).Gesture!;
        if (OperatingSystem.IsMacOS())
            Assert.Equal(new KeyGesture(Key.OemTilde, KeyModifiers.Meta), change);
        else
            Assert.Equal(new KeyGesture(Key.W, KeyModifiers.Control), change);
    }

    [SampleAvaloniaTheory]
    [InlineData(Key.K, PhysicalKey.K, "caliber")]
    [InlineData(Key.G, PhysicalKey.G, "projectile")]
    [InlineData(Key.P, PhysicalKey.P, "propellant")]
    public void CtrlShiftKGP_PickFromTheDatabase(Key key, PhysicalKey physical, string table)
    {
        using var r = new Rig();
        r.W.KeyPress(key, CommandKey(r.W) | RawInputModifiers.Shift, physical, key.ToString());
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (r.Dialogs.LastPicker == null && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
        Assert.Equal(table, r.Dialogs.LastPicker!.Table);
    }

    [SampleAvaloniaFact]
    public void CtrlShiftC_ShowsTheCartridgeDrawing()
    {
        using var r = new Rig();
        r.W.KeyPress(Key.C, CommandKey(r.W) | RawInputModifiers.Shift, PhysicalKey.C, "C");
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(r.W.CartridgeDrawing);
        r.W.CartridgeDrawing!.Close();
    }

    [SampleAvaloniaFact]
    public void CtrlShiftS_SavesAs_AndCtrlR_Refreshes()
    {
        using var r = new Rig();
        r.W.KeyPress(Key.S, CommandKey(r.W) | RawInputModifiers.Shift, PhysicalKey.S, "S");
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (r.Dialogs.SuggestedNames.Count == 0 && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
        Assert.Single(r.Dialogs.SuggestedNames);
        Assert.Contains(r.W.KeyBindings, k => k.Gesture!.Key == Key.R && k.Command == r.Vm.RefreshCommand);
        Assert.Contains(r.W.GetVisualDescendants<Button>(), b => b.HotKey?.Key == Key.F5 && b.Command == r.Vm.RefreshCommand);
    }

    [SampleAvaloniaFact]
    public void CtrlF4_OpensTheGunDatabase_FromExtras()
    {
        using var r = new Rig();
        var extras = r.W.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Menu_Extras"));
        var item = extras.Items.OfType<MenuItem>().First();
        Assert.Equal(Strings.Get("Cmd_GunDb"), item.Header);
        Assert.Same(r.Vm.OpenGunDbCommand, item.Command);
        if (CommandKey(r.W) == RawInputModifiers.Meta) r.W.KeyPress(Key.G, RawInputModifiers.Meta | RawInputModifiers.Alt, PhysicalKey.G, "g");   // Cmd+Option+G on a Mac
        else r.W.KeyPress(Key.F4, RawInputModifiers.Control, PhysicalKey.F4, null);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (r.Dialogs.GunDbs.Count + r.Dialogs.GunNoMatchCanSelect.Count == 0 && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
        Assert.NotEqual(0, r.Dialogs.GunDbs.Count + r.Dialogs.GunNoMatchCanSelect.Count);
    }

    [SampleAvaloniaFact]
    public void CtrlQ_Quits()
    {
        using var r = new Rig();
        var file = r.W.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().First();
        Assert.Equal(Strings.Get("Cmd_Exit"), file.Items.OfType<MenuItem>().Last().Header);
        Assert.Equal("_Quit", Strings.Get("Cmd_Exit"));
        var closed = false;
        r.W.Closed += (_, _) => closed = true;
        r.W.KeyPress(Key.Q, CommandKey(r.W), PhysicalKey.Q, "q");
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!closed && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
        Assert.True(closed);
    }

    sealed class Rig : IDisposable
    {
        public readonly Workspace Ws;
        public readonly ReloadingDb Db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        public readonly FakeDialogs Dialogs = new();
        public readonly string Dir = Directory.CreateTempSubdirectory("grtsmoke-").FullName;
        public readonly MainWindowViewModel Vm;
        public readonly MainWindow W;
        public readonly TextBox Oal;
        public readonly LoadDocument Doc;
        public readonly double Original;

        public Rig(Settings? settings = null)
        {
            Ws = new(settings ?? new Settings(), TimeSpan.FromMilliseconds(20));
            var path = Path.Combine(Dir, "x.grtload");
            File.Copy(Samples.Load(Samples.Ladder), path);
            Vm = new MainWindowViewModel(Ws, Db, TestUserDb.Unused(), Dialogs, a => Dispatcher.UIThread.Post(a));
            W = new MainWindow(Vm, host: null);
            W.Show();
            Doc = Ws.Open(path);
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while ((Vm.Selected?.Summary.Count ?? 0) == 0 && DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
            Original = Doc.GetNumber("caliber", "oal");
            var text = Vm.Selected!.Groups[0].Fields.Single(f => f.Def.Name == "oal").Text;
            Oal = W.GetVisualDescendants<TextBox>().First(t => t.Text == text);
        }

        public void Type(string text)
        {
            Oal.Focus();
            Oal.SelectAll();
            W.KeyTextInput(text);
        }

        public void Dispose() { W.Close(); Vm.Dispose(); Ws.Dispose(); Db.Dispose(); Directory.Delete(Dir, true); }
    }

    /// <summary>The modifier of the Save button's gesture: Cmd on macOS, Ctrl elsewhere.</summary>
    /// <summary>Aeff, Black powder and Shot groups: Ctrl+Shift+3/4/5, but Cmd+Option on a Mac (Cmd+Shift+3/4/5 are the OS screenshot keys).</summary>
    static RawInputModifiers ShiftOrAlt(MainWindow w) =>
        CommandKey(w) == RawInputModifiers.Meta ? RawInputModifiers.Alt : RawInputModifiers.Shift;

    static RawInputModifiers CommandKey(MainWindow w) =>
        w.GetVisualDescendants<Button>().First(b => b.HotKey?.Key == Key.S).HotKey!.KeyModifiers.HasFlag(KeyModifiers.Meta)
            ? RawInputModifiers.Meta : RawInputModifiers.Control;

    /// <summary>GRT's chart has no legend (it took two rows under ours on the Windows PC) and writes its band and
    /// marker labels as plain text, not in colored boxes.</summary>
    [SampleAvaloniaFact]
    public void Chart_NoLegend_PlainLabels()
    {
        using var r = new Rig();
        var plot = r.W.GetVisualDescendants<ChartView>().Single().Plot.Plot;
        Assert.True(plot.GetPlottables().OfType<ScottPlot.Plottables.Scatter>().Count() > 2);   // the ladder is drawn
        Assert.False(plot.Legend.IsVisible);
        Assert.Empty(plot.Axes.GetPanels().OfType<ScottPlot.Panels.LegendPanel>());
        var lines = plot.GetPlottables().OfType<ScottPlot.Plottables.AxisLine>().ToList();
        Assert.Contains(lines, l => l is ScottPlot.Plottables.HorizontalLine);
        Assert.Contains(lines, l => l is ScottPlot.Plottables.VerticalLine);
        Assert.All(lines.OfType<ScottPlot.Plottables.VerticalLine>(), l => Assert.Equal(0, l.LabelBackgroundColor.A));
        // band labels: no box (BandLabels_PlainSmallLightGray), clear of the line, never struck through
        Assert.All(lines.OfType<ScottPlot.Plottables.HorizontalLine>(), l => Assert.NotEqual(0, l.LabelOffsetY));
    }

    /// <summary>The DB picker's maker rows open on a click and on the keyboard, in the real window.</summary>
    [SampleAvaloniaFact]
    public void DbPicker_MakerOpensOnClickAndKeys()
    {
        var items = new[] { new DbItem(1, "Hodgdon", "H4350", "", ""), new DbItem(2, "Hodgdon", "H4831", "", ""),
            new DbItem(3, "Vihtavuori", "N550", "", "") };
        var vm = new DbPickerViewModel(_ => items, "Pick");
        var w = new DbWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();

        var first = w.FindControl<ListBox>("List")!.GetVisualDescendants<ListBoxItem>().First();   // not a tab of the TabStrip
        var p = first.TranslatePoint(new Point(30, first.Bounds.Height / 2), w)!.Value;
        w.MouseDown(p, MouseButton.Left);
        w.MouseUp(p, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(4, vm.Rows.Count);   // Hodgdon open: its two items show
        Assert.False(vm.CanChoose);

        // the maker's row keeps the keyboard focus though the list was rebuilt
        Assert.Same(vm.SelectedRow, (w.FocusManager?.GetFocusedElement() as ListBoxItem)?.DataContext);
        w.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, vm.Rows.Count);
        Assert.Same(vm.SelectedRow, (w.FocusManager?.GetFocusedElement() as ListBoxItem)?.DataContext);
        w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(4, vm.Rows.Count);
        Assert.True(w.IsVisible);   // Enter on a maker opens it; it doesn't close the window
        w.Close();
    }

    [AvaloniaFact]
    public void CaliberPicker_ShowsGrtsColumns_AndTheDatasheetButtonOpensItsSheet()
    {
        static DbItem Cal(long id, string name, string pdf) => new(id, "CIP", name, "", name, Info: CaliberInfo.From(c => c switch
        {
            "cipname" => name, "standard" => "CIP", "ciptype" => "1 rimless", "ciporigin" => "US", "ciprevdate" => "2002-05-15",
            "cippdf" => pdf, _ => "",
        }));
        var vm = new DbPickerViewModel(_ => [Cal(1, "6 mm PPC", "https://example.org/ppc.pdf"), Cal(2, "6 x 45", ""),
                Cal(3, ".20 GT", ".22 GT DS.pdf")],
            TestUserDb.Unused(), "caliber", "Pick");
        var opened = new List<string>();
        var w = new DbWindow { DataContext = vm, OpenDatasheet = i => { opened.Add(i.Pdf); return Task.CompletedTask; } };
        w.Show();
        Dispatcher.UIThread.RunJobs();

        var texts = w.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        Assert.True(new[] { "Datasheet", "Name", "Origin", "Type", "Origin", "Date", "Changed", "rimless", "2002-05-15" }
            .All(texts.Contains), string.Join(",", texts));
        // Not the scroll bar's arrows (the list scrolls sideways when its columns don't fit)
        var buttons = w.FindControl<ListBox>("List")!.GetVisualDescendants().OfType<Button>()
            .Where(b => b.IsEffectivelyVisible && b.FindAncestorOfType<ScrollBar>() == null).ToList();
        Assert.Equal(2, buttons.Count);   // the link and the local file name; none for the empty one
        foreach (var pdf in buttons) pdf.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([".22 GT DS.pdf", "https://example.org/ppc.pdf"], opened.Order());
        Assert.True(w.IsVisible);
        w.Close();
    }

    [AvaloniaFact]
    public void MainWindow_OpensAt1600x1000()
    {
        var w = new MainWindow();
        Assert.Equal(1600, w.Width);
        Assert.Equal(1000, w.Height);
    }

    [Fact]
    public void FitToScreen_ShrinksOnlyWhatDoesNotFit()
    {
        Assert.Equal(new Size(1600, 1000), MainWindow.FitToScreen(new Size(1600, 1000), new Size(2560, 1400)));
        Assert.Equal(new Size(1366, 728), MainWindow.FitToScreen(new Size(1600, 1000), new Size(1366, 768)));
    }

    [SampleAvaloniaFact]
    public void KeyboardSave_CommitsThePendingFieldEdit()
    {
        using var r = new Rig();
        r.Type("99");
        Assert.Equal(r.Original, r.Doc.GetNumber("caliber", "oal"));   // not committed yet: LostFocus trigger
        r.W.KeyPress(Key.S, CommandKey(r.W), PhysicalKey.S, "s");
        Assert.NotEqual(r.Original, r.Doc.GetNumber("caliber", "oal"));
        Assert.Contains("99", File.ReadAllText(Path.Combine(r.Dir, "x.grtload")));
    }

    [SampleAvaloniaFact]
    public void Enter_CommitsTheField()
    {
        using var r = new Rig();
        r.Type("99");
        r.W.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Assert.NotEqual(r.Original, r.Doc.GetNumber("caliber", "oal"));
    }

    /// <summary>With the cursor in a field and nothing typed there, Ctrl/Cmd+Z undoes the load's last
    /// change, again and again; the field box no longer swallows it.</summary>
    [SampleAvaloniaFact]
    public void UndoKey_InAFieldWithNothingTyped_UndoesTheLoadStepByStep()
    {
        using var r = new Rig();
        r.Type("99");
        r.W.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        r.Type("98");
        r.W.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        var second = r.Doc.GetNumber("caliber", "oal");
        r.Oal.Focus();

        r.W.KeyPress(Key.Z, CommandKey(r.W), PhysicalKey.Z, "z");
        Dispatcher.UIThread.RunJobs();
        var first = r.Doc.GetNumber("caliber", "oal");
        Assert.NotEqual(second, first);
        Assert.NotEqual(r.Original, first);

        r.W.KeyPress(Key.Z, CommandKey(r.W), PhysicalKey.Z, "z");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(r.Original, r.Doc.GetNumber("caliber", "oal"));

        r.W.KeyPress(Key.Z, CommandKey(r.W) | RawInputModifiers.Shift, PhysicalKey.Z, "Z");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(first, r.Doc.GetNumber("caliber", "oal"));
    }

    /// <summary>While a value is still being typed, Ctrl/Cmd+Z stays the box's own: it takes back the typing and
    /// leaves the load alone.</summary>
    [SampleAvaloniaFact]
    public void UndoKey_WhileTyping_UndoesOnlyTheTyping()
    {
        using var r = new Rig();
        r.Type("99");
        r.W.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        var committed = r.Doc.GetNumber("caliber", "oal");
        r.Type("98");
        r.W.KeyPress(Key.Z, CommandKey(r.W), PhysicalKey.Z, "z");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(committed, r.Doc.GetNumber("caliber", "oal"));
        Assert.DoesNotContain("98", r.Oal.Text);
    }

    /// <summary>A text box that is not a load field, as a note or name box is, added to the window.</summary>
    static TextBox NoteBox(Rig r)
    {
        var box = new TextBox { DataContext = "note", Width = 200 };
        DockPanel.SetDock(box, Dock.Top);
        ((Panel)r.W.Content!).Children.Insert(0, box);
        Dispatcher.UIThread.RunJobs();
        return box;
    }

    /// <summary>Redo in a note box is the box's own, like its undo: the typing comes back and the load's undone step
    /// stays undone.</summary>
    [SampleAvaloniaFact]
    public void RedoKey_InANoteBox_RedoesTheTypingNotTheLoad()
    {
        using var r = new Rig();
        r.Type("99");
        r.W.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        r.Oal.Focus();
        r.W.KeyPress(Key.Z, CommandKey(r.W), PhysicalKey.Z, "z");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(r.Original, r.Doc.GetNumber("caliber", "oal"));
        Assert.True(r.Vm.RedoCommand.CanExecute(null));

        var note = NoteBox(r);
        note.Focus();
        note.Text = "";
        r.W.KeyTextInput("abc");
        r.W.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, "z");   // the box's own undo (headless: Ctrl)
        Assert.NotEqual("abc", note.Text);
        r.W.KeyPress(Key.Y, RawInputModifiers.Control, PhysicalKey.Y, "y");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("abc", note.Text);
        Assert.Equal(r.Original, r.Doc.GetNumber("caliber", "oal"));
    }

    /// <summary>Outside a text box Ctrl+Y still redoes the load's last undone step.</summary>
    [SampleAvaloniaFact]
    public void RedoKey_OutsideATextBox_RedoesTheLoad()
    {
        using var r = new Rig();
        r.Type("99");
        r.W.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        var changed = r.Doc.GetNumber("caliber", "oal");
        r.Vm.UndoCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        r.W.FocusManager!.Focus(null);
        r.W.KeyPress(Key.Y, RawInputModifiers.Control, PhysicalKey.Y, "y");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(changed, r.Doc.GetNumber("caliber", "oal"));
    }

    /// <summary>On macOS Option+O / Option+S type "ø" / "ß" in a text box, so there the keys stay the box's; elsewhere
    /// (and outside a text box) Alt+O still opens a project.</summary>
    [SampleAvaloniaFact]
    public void ProjectAltKeys_InATextBox_StayTheBoxsOnMacOS()
    {
        using var r = new Rig();
        var note = NoteBox(r);
        note.Focus();
        var asked = r.Dialogs.StartFolders.Count;
        bool? handled = null;
        r.W.AddHandler(InputElement.KeyDownEvent, (_, e) => handled = e.Handled, RoutingStrategies.Bubble, handledEventsToo: true);
        foreach (var (key, mods) in new[] { (Key.O, RawInputModifiers.Alt), (Key.S, RawInputModifiers.Alt), (Key.S, RawInputModifiers.Alt | RawInputModifiers.Shift) })
        {
            r.W.KeyPress(key, mods, key == Key.O ? PhysicalKey.O : PhysicalKey.S, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(!OperatingSystem.IsMacOS(), handled);
        }
        Assert.Equal(OperatingSystem.IsMacOS() ? asked : asked + 3, r.Dialogs.StartFolders.Count);

        r.W.FocusManager!.Focus(null);
        r.W.KeyPress(Key.O, RawInputModifiers.Alt, PhysicalKey.O, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(OperatingSystem.IsMacOS() ? asked + 1 : asked + 4, r.Dialogs.StartFolders.Count);
    }

    /// <summary>Refresh with a value still being typed: it asks, then the box shows the saved value.</summary>
    [SampleAvaloniaFact]
    public void RefreshKey_WhileTyping_AsksThenShowsTheSavedValue()
    {
        using var r = new Rig();
        var dialogs = (FakeDialogs)typeof(MainWindowViewModel)
            .GetField("_dialogs", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(r.Vm)!;
        dialogs.Confirms.Enqueue(true);
        r.Type("99");
        r.W.KeyPress(Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (r.Doc.Changed && DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        Assert.Single(dialogs.Asked);
        Assert.Equal(r.Original, r.Doc.GetNumber("caliber", "oal"));
        Assert.DoesNotContain("99", r.Oal.Text);
    }

    [SampleAvaloniaFact]
    public void Close_CommitsThePendingEditSoItPrompts()
    {
        using var r = new Rig();
        var dialogs = (FakeDialogs)typeof(MainWindowViewModel)
            .GetField("_dialogs", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(r.Vm)!;
        r.Type("99");
        r.W.Close();
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (dialogs.Asked.Count == 0 && DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
        Assert.Single(dialogs.Asked);
    }

    /// <summary>File names can be long: the tabs must stay one compact row (GRT trims the caption),
    /// not wrap into full-width rows that push the document down.</summary>
    [SampleAvaloniaFact]
    public void LongFileNames_KeepTheTabsOneCompactRow()
    {
        using var r = new Rig();
        foreach (var n in new[] { "6.5 CM Hybrid 130 ELD-M VV N550 39.5 to 45.5 gr 2.800 COAL 6 Step Ladder (Chrono vs Sim)",
                                  "6.5 CM Hybrid 130 ELD-M VV N550 39.5 to 45.5 gr 2.800 COAL 10 Step Ladder (Chrono vs Sim)" })
        {
            var path = Path.Combine(r.Dir, n + ".grtload");
            File.Copy(Samples.Load(Samples.Ladder), path);
            r.Ws.Open(path);
        }
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (r.Vm.Tabs.Count < 3 && DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();

        var headers = DocumentTabs(r.W).ToList();
        Assert.Equal(3, headers.Count);
        Assert.Single(headers.Select(h => h.Bounds.Y).Distinct());
        Assert.All(headers, h => Assert.InRange(h.Bounds.Height, 1, 36));
        Assert.All(headers, h => Assert.InRange(h.Bounds.Width, 1, 350));   // 340 at 13 px text
    }

    /// <summary>Switching tabs while a field still has focus must keep the typed
    /// value in the document it was typed into, and must not write it into the other one.</summary>
    [SampleAvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void TabSwitch_WhileTyping_KeepsTheEditInItsOwnDocument(bool byClick)
    {
        using var r = new Rig();
        var a = r.Vm.Selected!;
        var bPath = Path.Combine(r.Dir, "y.grtload");
        File.Copy(Samples.Load(Samples.Ladder), bPath);
        var bDoc = r.Ws.Open(bPath);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (r.Vm.Selected?.Document != bDoc && DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
        var b = r.Vm.Selected!;
        r.Vm.Selected = a;
        Dispatcher.UIThread.RunJobs();

        var oal = r.W.GetVisualDescendants<TextBox>().First(t => t.DataContext is FieldViewModel { Def.Name: "oal" });
        oal.Focus();
        oal.SelectAll();
        r.W.KeyTextInput("99");
        if (byClick)
        {
            var header = DocumentTabs(r.W).Single(t => t.DataContext == b);
            var p = header.TranslatePoint(new Point(12, header.Bounds.Height / 2), r.W)!.Value; // on the caption, left of its X
            r.W.MouseDown(p, MouseButton.Left);
            r.W.MouseUp(p, MouseButton.Left);
        }
        else r.Vm.Selected = b;
        Dispatcher.UIThread.RunJobs();
        r.W.FocusManager?.Focus(null);
        Dispatcher.UIThread.RunJobs();

        Assert.Same(b, r.Vm.Selected);
        Assert.Equal(99, r.Doc.GetNumber("caliber", "oal"), 3);
        Assert.Equal(r.Original, bDoc.GetNumber("caliber", "oal"));
    }

    [AvaloniaFact]
    public void EntryEditorWindow_ShowsTheEntrysFields()
    {
        var e = DbEntry.Blank("projectile").With("pname", "Shown In Editor");
        var w = new EntryEditorWindow { DataContext = new EntryEditorViewModel("projectile", e, () => UnitSet.Metric, "t") };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(w.GetVisualDescendants<TextBox>(), t => t.Text == "Shown In Editor");
        w.Close();
    }

    [SampleAvaloniaFact]
    public void SearchRow_HasAddToDbMenu()
    {
        using var r = new Rig();
        var button = r.W.GetVisualDescendants<Button>().First(b => b.DataContext is SearchRow);
        var item = Assert.IsType<MenuItem>(Assert.Single(button.ContextMenu!.Items));
        Assert.Equal(Strings.Get("Cmd_AddToDb"), item.Header);
    }

    [SampleAvaloniaFact]
    public void SearchRow_MenuRunsAddToDb_ThroughItsBinding()
    {
        using var r = new Rig();
        var pick = r.W.GetVisualDescendants<Button>().First(b => b.DataContext is SearchRow { Group.Def.Section: "caliber" });
        pick.RaiseEvent(new ContextRequestedEventArgs());
        Dispatcher.UIThread.RunJobs();
        var item = (MenuItem)pick.ContextMenu!.Items.Single()!;
        Assert.Same(r.Vm.Selected!.AddToDbCommand, item.Command);
        Assert.Same(((SearchRow)pick.DataContext!).Group, item.CommandParameter);
        Assert.Same(r.Vm.Selected.PickCommand, pick.Command);
        pick.ContextMenu.Close();
    }

    [SampleAvaloniaFact]
    public void SearchRow_ContextRequested_OpensMenu()
    {
        using var r = new Rig();
        var pick = r.W.GetVisualDescendants<Button>().First(b => b.DataContext is SearchRow { Group.Def.Section: "caliber" });
        pick.RaiseEvent(new ContextRequestedEventArgs());
        Dispatcher.UIThread.RunJobs();
        Assert.True(pick.ContextMenu!.IsOpen);
        pick.ContextMenu.Close();
    }

    [SampleAvaloniaFact]
    public void GunEditorWindow_ShowsNameGridsAndDescription_NoMenuOnItsSearchRow()
    {
        var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        var load = ws.Open(Samples.First);
        var e = new GunEditorViewModel(GunEditMode.Import,
            DbEntry.Blank("gun").With("name", "Range Gun").With("descr", "my note").With("data", GunData.FromLoad(load, "Range Gun")),
            load, ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db")), TestUserDb.Unused(), new FakeDialogs(), () => ws.Units);
        var w = new GunEditorWindow { DataContext = e };
        w.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.Contains(w.GetVisualDescendants<TextBox>(), t => t.Text == "Range Gun");
        Assert.Contains(w.GetVisualDescendants<TextBox>(), t => t.Text == "my note");
        Assert.Equal(2, w.GetVisualDescendants<PropertyGrid>().Count());
        var pick = w.GetVisualDescendants<Button>().First(b => b.DataContext is SearchRow);
        pick.RaiseEvent(new ContextRequestedEventArgs());
        Dispatcher.UIThread.RunJobs();
        Assert.False(pick.ContextMenu!.IsOpen);
        w.Close();
    }
    [SampleAvaloniaFact]
    public void GunDbWindow_ListsGuns_WithMenusAndKeys()
    {
        using var u = new TempUserDb();
        var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        var load = ws.Open(Samples.First);
        u.Db.Add("gun", DbEntry.Blank("gun").With("name", "Shown Gun").With("data", GunData.FromLoad(load, "Shown Gun")));
        var vm = new GunDbViewModel(load, ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db")), u.Db, new FakeDialogs(), () => ws.Units);
        var w = new GunDbWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.Contains(w.GetVisualDescendants<TextBlock>(), t => t.Text == "Shown Gun");
        Assert.Contains(w.GetVisualDescendants<TextBlock>(), t => t.Text == "2026-10-09");
        Assert.Contains(w.KeyBindings, k => k.Command == vm.NewCommand);
        Assert.Contains(w.KeyBindings, k => k.Command == vm.CopyCommand);
        Assert.Contains(w.KeyBindings, k => k.Command == vm.EditCommand);
        Assert.Contains(w.KeyBindings, k => k.Command == vm.ImportCommand);
        Assert.Contains(w.KeyBindings, k => k.Command == vm.ExportCommand);
        var list = w.GetVisualDescendants<ListBox>().Single();
        Assert.Equal(5, list.ContextMenu!.Items.Count);
        var apply = w.GetVisualDescendants<Button>().Single(b => Equals(b.Content, Strings.Get("GunDb_Apply")));
        Assert.False(apply.IsEnabled);
        vm.Selected = vm.Rows[0];
        Dispatcher.UIThread.RunJobs();
        Assert.True(apply.IsEnabled);
        Assert.True(apply.IsVisible);
        Assert.False(w.FindControl<Button>("CloseButton")!.IsVisible);
        w.Close();
    }

    /// <summary>With no load open the Gun database opens on its own, with GRT's File menu (New, New
    /// with a copy, Save changes, Edit, Import, Export, Close), an Edit menu, the right-click menu and Close only.</summary>
    [SampleAvaloniaFact]
    public void GunDbWindow_WithoutALoad_HasFileAndEditMenus_AndCloseOnly()
    {
        using var u = new TempUserDb();
        var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        var vm = new GunDbViewModel(null, ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db")), u.Db, new FakeDialogs(), () => ws.Units);
        var w = new GunDbWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();

        var menus = w.GetVisualDescendants<Menu>().Single().Items.OfType<MenuItem>().ToList();
        Assert.Equal([Strings.Get("GunDb_File"), Strings.Get("Menu_Edit")], menus.Select(m => (string?)m.Header));
        Assert.Equal(
            new[] { "GunDb_New", "GunDb_Copy", "GunDb_Save", "GunDb_Edit", "GunDb_Import", "GunDb_Export", "GunDb_Close" }.Select(Strings.Get),
            menus[0].Items.OfType<MenuItem>().Select(m => (string?)m.Header));
        Assert.Contains(menus[1].Items.OfType<MenuItem>(), m => m.Command == vm.DeleteCommand);
        Assert.Contains(w.KeyBindings, k => k.Command == vm.SaveCommand && k.Gesture!.Key == Key.S);
        Assert.Equal(5, w.GetVisualDescendants<ListBox>().Single().ContextMenu!.Items.Count);
        Assert.True(w.FindControl<Button>("CloseButton")!.IsVisible);
        Assert.False(w.FindControl<Button>("ApplyButton")!.IsVisible);
        Assert.False(w.FindControl<Button>("CancelButton")!.IsVisible);
        w.Close();
    }
}

static class VisualExt
{
    public static IEnumerable<T> GetVisualDescendants<T>(this Avalonia.Visual v) =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(v).OfType<T>();
    public static T? GetVisualDescendant<T>(this Avalonia.Visual v) where T : class => v.GetVisualDescendants<T>().FirstOrDefault();
}
