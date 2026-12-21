// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Xunit;
using Avalonia.Media.Imaging;

namespace Grt.App.Tests;

/// <summary>Extras ▸ Propellant burn rate chart's window, driven through its buttons; pixels read from the rendered
/// frame.</summary>
[Collection("IconSet")]   // drawn in the app-wide ViewLook colours
public class BurnRateChartWindowTests
{
    static string RealDbPath => Path.Combine(Samples.Root, "GordonsReloadingTool.db");

    sealed class Fx : IDisposable
    {
        public readonly FakeDialogs Dialogs = new();
        public readonly BurnRateChartViewModel Vm;
        public readonly BurnRateChartWindow W;

        public Fx(BurnRateChartViewModel vm)
        {
            Vm = vm;
            W = new BurnRateChartWindow { DataContext = Vm };
            W.Show();
            Dispatcher.UIThread.RunJobs();
        }

        /// <summary>The table by maker, unless the prefs say otherwise.</summary>
        public Fx(IReadOnlyList<BurnRatePropellant>? props = null, BurnRatePrefs? prefs = null)
        {
            Vm = new BurnRateChartViewModel(props ?? BurnRateChartViewModelTests.Props, prefs ?? new BurnRatePrefs { HideNote = true, ByMaker = true }, Dialogs);
            W = new BurnRateChartWindow { DataContext = Vm };
            W.Show();
            Dispatcher.UIThread.RunJobs();
        }

        public T Get<T>(string name) where T : Control => W.FindControl<T>(name)!;

        public void Click(string button)
        {
            var b = Get<Button>(button);
            Assert.True(b.IsEffectivelyEnabled);
            b.Command!.Execute(b.CommandParameter);
            Dispatcher.UIThread.RunJobs();
        }

        /// <summary>The colour at a point of the window (device-independent pixels), read from the rendered frame.</summary>
        public Color Pixel(Point p)
        {
            using var frame = W.CaptureRenderedFrame()!;
            double scale = frame.PixelSize.Width / W.Bounds.Width;
            var buf = new byte[4];
            var handle = System.Runtime.InteropServices.GCHandle.Alloc(buf, System.Runtime.InteropServices.GCHandleType.Pinned);
            try { frame.CopyPixels(new PixelRect((int)(p.X * scale), (int)(p.Y * scale), 1, 1), handle.AddrOfPinnedObject(), 4, 4); }
            finally { handle.Free(); }
            return frame.Format == Avalonia.Platform.PixelFormat.Bgra8888
                ? Color.FromRgb(buf[2], buf[1], buf[0]) : Color.FromRgb(buf[0], buf[1], buf[2]);
        }

        public void Dispose()
        {
            if (W.IsVisible) W.Close();
        }
    }

    [AvaloniaFact]
    public void TheOpeningNote_Failing_IsShownOverTheWindow_NotACrash()
    {
        var dialogs = new FakeDialogs { NoteFails = new InvalidOperationException("no dialog") };
        var vm = new BurnRateChartViewModel(BurnRateChartViewModelTests.Props, new BurnRatePrefs { HideNote = false }, dialogs);
        var w = new BurnRateChartWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var prompt = Assert.IsType<PromptWindow>(Assert.Single(w.OwnedWindows));
        prompt.Close();
        Dispatcher.UIThread.RunJobs();
        w.Close();
    }

    [AvaloniaFact]
    public void Opens_TitleButtonsHeaderAndRows()
    {
        using var fx = new Fx();
        Assert.Equal("Burn rate chart of powders - Press F1 for help!", fx.W.Title);
        Assert.Equal("Brisance & progressivity (combined)", ((TextBlock)fx.Get<Button>("CombinedButton").Content!).Text);
        Assert.Equal("Ordered by progressivity", ((TextBlock)fx.Get<Button>("ProgressivityButton").Content!).Text);
        Assert.Equal("Ordered by brisance", ((TextBlock)fx.Get<Button>("BrisanceButton").Content!).Text);
        Assert.Contains("on", fx.Get<Button>("CombinedButton").Classes);
        Assert.DoesNotContain("on", fx.Get<Button>("BrisanceButton").Classes);

        var header = fx.Get<BurnRateChartView>("Header");
        var rows = fx.Get<BurnRateChartView>("Rows");
        Assert.Same(fx.Vm.Table, header.Table);
        Assert.Same(fx.Vm.Table, rows.Table);
        Assert.True(header.IsHeader);
        Assert.Equal(header.RowHeight, header.Bounds.Height, 3);
        Assert.Equal(3 * rows.RowHeight, rows.Bounds.Height, 3);
        Assert.True(rows.RowHeight > 20);
    }

    [AvaloniaFact]
    public void SortButtons_ReorderTheRows_AndLightUp()
    {
        using var fx = new Fx();
        var rows = fx.Get<BurnRateChartView>("Rows");
        fx.Click("ProgressivityButton");
        Assert.Equal("Bp", rows.Table!.Header);
        Assert.Equal("H1", rows.Table.Rows[0].Cells.Single(c => c != null)!.Name);
        Assert.Contains("on", fx.Get<Button>("ProgressivityButton").Classes);
        Assert.DoesNotContain("on", fx.Get<Button>("CombinedButton").Classes);

        fx.Click("BrisanceButton");
        Assert.Equal(["H1", "A1", "N1"], rows.Table!.Rows.Select(r => r.Cells.Single(c => c != null)!.Name));
        fx.Click("CombinedButton");
        Assert.Equal(["A1", "N1", "H1"], rows.Table!.Rows.Select(r => r.Cells.Single(c => c != null)!.Name));
    }

    /// <summary>The value column carries the row's shade: the top row fast (red), the last of an even count slow
    /// (green); maker cells the listbox's alternating backgrounds.</summary>
    [SampleAvaloniaFact]
    public void Shading_OnTheValueColumn()
    {
        var props = Enumerable.Range(0, 4).Select(i => new BurnRatePropellant("M", $"P{i}", "", 1 - i * 0.1, 1 - i * 0.1, 1 - i * 0.1)).ToList();
        using var fx = new Fx(props);
        var rows = fx.Get<BurnRateChartView>("Rows");
        Point At(int row, double x) => rows.TranslatePoint(new Point(x, (row + 0.5) * rows.RowHeight), fx.W)!.Value;
        Assert.Equal(Color.Parse(DefaultDark.Hex("color_burnchart_fast")), fx.Pixel(At(0, 3)));
        Assert.Equal(Color.Parse(DefaultDark.Hex("color_burnchart_slow")), fx.Pixel(At(3, 3)));
        Assert.Equal(Color.Parse(DefaultDark.Hex("color_listbox_bg")), fx.Pixel(At(0, rows.ValueWidth + 3)));
        Assert.Equal(Color.Parse(DefaultDark.Hex("color_listbox_bg_alt")), fx.Pixel(At(1, rows.ValueWidth + 3)));
    }

    /// <summary>GRT's equal maker columns while every name fits in one.</summary>
    [AvaloniaFact]
    public void ShortNames_KeepGrtsEqualColumns()
    {
        using var fx = new Fx();
        var rows = fx.Get<BurnRateChartView>("Rows");
        var widths = rows.ColumnWidths(rows.Bounds.Width);
        Assert.Equal(3, widths.Length);
        Assert.All(widths, w => Assert.Equal(widths[0], w, 3));
        Assert.Equal(rows.Bounds.Width, rows.ValueWidth + widths.Sum(), 1);
    }

    /// <summary>A maker column is as wide as its longest name or "[lot]", so none is cut; when the
    /// columns need more than the window, the rows scroll sideways, the header follows them and the value column
    /// stays at the left.</summary>
    [AvaloniaFact]
    public void LongNames_GetTheirWidth_AndTheRowsScrollWithTheHeader()
    {
        var props = Enumerable.Range(0, 8).Select(i => new BurnRatePropellant($"Maker number {i} with a long name",
            $"Powder {i} (approx. values)", $"[2020-12-2{i}]", 1 - i * 0.05, 1 - i * 0.05, 1 - i * 0.05)).ToList();
        using var fx = new Fx(props);
        fx.W.Width = 800;
        Dispatcher.UIThread.RunJobs();
        var rows = fx.Get<BurnRateChartView>("Rows");
        var header = fx.Get<BurnRateChartView>("Header");
        var scroll = fx.Get<ScrollViewer>("RowsScroll");
        var needs = rows.Needs();
        var widths = rows.ColumnWidths(rows.Bounds.Width);
        Assert.All(Enumerable.Range(0, needs.Length), c => Assert.True(widths[c] >= needs[c] - 0.01, $"column {c}: {widths[c]} < {needs[c]}"));
        Assert.True(rows.Bounds.Width >= rows.NaturalWidth - 0.5, $"{rows.Bounds.Width} vs {rows.NaturalWidth}");
        Assert.True(scroll.Extent.Width > scroll.Viewport.Width + 1, $"{scroll.Extent.Width} vs {scroll.Viewport.Width}");
        Assert.Equal(rows.Bounds.Width, header.Bounds.Width, 1);
        // the header ends where the rows' viewport does, not over their vertical scroll bar
        var headerScroll = fx.Get<ScrollViewer>("HeaderScroll");
        Assert.Equal(scroll.Viewport.Width, headerScroll.Viewport.Width, 1);

        scroll.Offset = new Vector(scroll.Extent.Width, 0);
        Dispatcher.UIThread.RunJobs();
        Assert.True(scroll.Offset.X > 0);
        Assert.Equal(scroll.Offset.X, headerScroll.Offset.X, 1);
        Assert.Equal(scroll.Offset.X, rows.ValueOffset, 1);
        Assert.Equal(scroll.Offset.X, header.ValueOffset, 1);
    }

    /// <summary>GRT's note on opening, unless ticked away.</summary>
    [AvaloniaFact]
    public void Opening_ShowsTheNote_UnlessHidden()
    {
        using (var fx = new Fx(prefs: new BurnRatePrefs())) Assert.Single(fx.Dialogs.Notes);
        using (var fx = new Fx(prefs: new BurnRatePrefs { HideNote = true })) Assert.Empty(fx.Dialogs.Notes);
    }

    // ---- The ranked list

    static BurnRateChartViewModel ListVm(int count, Func<(PowderName, string)?>? load = null, BurnRatePrefs? prefs = null) =>
        new(Enumerable.Range(1, count).Select(i => new PowderRow(new BurnRatePropellant(i % 2 == 0 ? "Even" : "Odd", $"P{i}", "",
            1 - i * 0.001, 1 - i * 0.001, 1 - i * 0.001), false, _ => "")).ToList(), prefs ?? new BurnRatePrefs { HideNote = true }, new FakeDialogs(), load);

    static void ClickOn(Window w, Control c)
    {
        var at = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), w)!.Value;
        w.MouseDown(at, Avalonia.Input.MouseButton.Left);
        w.MouseUp(at, Avalonia.Input.MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Opens_AsTheRankedList_AndSwitchesToTheTable()
    {
        var prefs = new BurnRatePrefs { HideNote = true };
        using var fx = new Fx(ListVm(5, prefs: prefs));
        var list = fx.Get<RadioButton>("ListButton");
        var table = fx.Get<RadioButton>("ByMakerButton");
        Assert.True(fx.Get<DockPanel>("ListPanel").IsVisible);
        Assert.False(fx.Get<DockPanel>("TablePanel").IsVisible);
        Assert.Equal((true, false), (list.IsChecked, table.IsChecked));

        ClickOn(fx.W, list);   // already on: stays on
        Assert.Equal((true, false), (list.IsChecked, table.IsChecked));

        ClickOn(fx.W, table);
        Assert.Equal((false, true), (list.IsChecked, table.IsChecked));
        Assert.False(fx.Get<DockPanel>("ListPanel").IsVisible);
        Assert.True(fx.Get<DockPanel>("TablePanel").IsVisible);
        Assert.True(prefs.ByMaker);

        ClickOn(fx.W, list);
        Assert.Equal((true, false), (list.IsChecked, table.IsChecked));
        Assert.True(fx.Get<DockPanel>("ListPanel").IsVisible);
        Assert.False(prefs.ByMaker);
    }

    [AvaloniaFact]
    public void TheLoadsPowder_IsSelected_InTheMiddle_WithItsNeighbours()
    {
        using var fx = new Fx(ListVm(200, () => (new PowderName("Even", "P100"), "")));
        var list = fx.Get<ListBox>("List");
        void InTheMiddle()
        {
            var row = list.ContainerFromItem(fx.Vm.Selected!)!;
            var y = row.TranslatePoint(new Point(0, row.Bounds.Height / 2), list)!.Value.Y;
            Assert.InRange(y, list.Bounds.Height / 2 - row.Bounds.Height, list.Bounds.Height / 2 + row.Bounds.Height);
        }
        Assert.Equal("P100", fx.Vm.Selected!.Name);
        InTheMiddle();

        fx.Vm.Search = "P7";
        Dispatcher.UIThread.RunJobs();
        Assert.Null(fx.Vm.Selected);
        ClickOn(fx.W, fx.Get<Button>("LoadButton"));
        Assert.Equal("", fx.Vm.Search);
        InTheMiddle();
    }

    [AvaloniaFact]
    public void TypingASearch_LeavesTheMatches_OrSaysThereAreNone()
    {
        using var fx = new Fx(ListVm(50));
        Assert.False(fx.Get<Button>("LoadButton").IsVisible);
        fx.Get<TextBox>("SearchBox").Text = "odd p4";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["P41", "P43", "P45", "P47", "P49"], fx.Vm.Listed.Select(l => l.Name));
        Assert.Equal(5, fx.Get<ListBox>("List").ItemCount);
        Assert.False(fx.Get<TextBlock>("EmptyText").IsVisible);
        fx.Get<TextBox>("SearchBox").Text = "nothing";
        Dispatcher.UIThread.RunJobs();
        Assert.True(fx.Get<TextBlock>("EmptyText").IsVisible);
    }

    /// <summary>The value carries the table's shade and the dot stands where the powder is between slowest and fastest; a
    /// search changes neither.</summary>
    [AvaloniaFact]
    public void Lines_AreShadedFastToSlow_AndPlacedOnTheScale()
    {
        var vm = new BurnRateChartViewModel([new("M", "Fast", "", 1, 1, 1), new("M", "Mid", "", 0.5, 0.5, 0.5), new("N", "Next", "", 0.3, 0.3, 0.3),
            new("N", "Slow", "", 0.25, 0.25, 0.25)], new BurnRatePrefs { HideNote = true }, new FakeDialogs());
        using var fx = new Fx(vm);
        T Cell<T>(int i) where T : Control => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(fx.Get<ListBox>("List").ContainerFromIndex(i)!).OfType<T>().Single();
        Color Shade(int i) => fx.Pixel(Cell<BurnRateValue>(i).TranslatePoint(new Point(2, 4), fx.W)!.Value);
        Color Strip(int i, double position)
        {
            var c = Cell<BurnRatePosition>(i);
            return fx.Pixel(c.TranslatePoint(new Point(BurnRatePosition.At(position, c.Bounds.Width), Math.Round(c.Bounds.Height / 2) - 2), fx.W)!.Value);
        }
        Assert.Equal(Color.Parse(PresetHex("color_burnchart_fast")), Shade(0));
        Assert.Equal(Color.Parse(PresetHex("color_burnchart_slow")), Shade(3));
        var empty = Strip(0, 0.5);
        Assert.NotEqual(empty, Strip(0, 1));
        Assert.NotEqual(empty, Strip(1, 0.5));   // half the value of the fastest, twice that of the slowest
        Assert.NotEqual(empty, Strip(3, 0));
        Assert.Equal(empty, Strip(3, 0.5));

        vm.Selected = vm.Listed[1];
        Dispatcher.UIThread.RunJobs();
        Assert.NotEqual(empty, Strip(3, 0.5));   // the selected powder's line runs through all of them

        vm.Search = "slow";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Color.Parse(PresetHex("color_burnchart_slow")), Shade(0));
        Assert.NotEqual(empty, Strip(0, 0));
    }

    /// <summary>The smallest window still shows the values and the differences; only the lot and the strip go.</summary>
    [AvaloniaFact]
    public void NarrowWindow_LeavesOutTheLot_KeepsTheValues()
    {
        using var fx = new Fx(ListVm(50));
        var lot = fx.Get<Grid>("ListHeader").Children.OfType<TextBlock>().Single(t => t.Classes.Contains("lot"));
        var against = fx.Get<TextBlock>("AgainstHeader");
        var strip = fx.Get<DockPanel>("PositionHeader");
        Assert.True(lot.IsVisible && strip.IsVisible);
        fx.W.Width = 850;
        Dispatcher.UIThread.RunJobs();
        Assert.False(lot.IsVisible);
        Assert.InRange(strip.Bounds.Width, 100, 200);
        fx.W.Width = fx.W.MinWidth;
        Dispatcher.UIThread.RunJobs();
        Assert.False(lot.IsVisible || strip.IsVisible);
        Assert.True(against.TranslatePoint(new Point(against.Bounds.Width, 0), fx.W)!.Value.X < fx.Get<ListBox>("List").Bounds.Width - 18);
        fx.W.Width = 1240;
        Dispatcher.UIThread.RunJobs();
        Assert.True(lot.IsVisible && strip.IsVisible);
    }

    static string PresetHex(string key) => ViewLook.Current.Colours.Hex(key);

    [AvaloniaFact]
    public void ComingBackToTheWindow_FollowsTheLoad()
    {
        (PowderName, string)? load = (new PowderName("Even", "P4"), "");
        var vm = ListVm(10, () => load);
        using var fx = new Fx(vm);
        Assert.Equal("P4", vm.Selected!.Name);
        load = (new PowderName("Odd", "P7"), "");
        vm.RefreshLoad();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("P7", vm.Selected!.Name);
        Assert.Equal("P7", vm.Listed.Single(l => l.IsInLoad).Name);
    }

    /// <summary>With GRT_CAPTURE_DIR set, writes the chart on the real DB (against GRT's burnratiochart.png), sorted
    /// by progressivity as that screenshot is.</summary>
    [AvaloniaFact]
    public void Capture_BurnRateChart_WhenAsked()
    {
        var dir = Environment.GetEnvironmentVariable("GRT_CAPTURE_DIR");
        if (string.IsNullOrEmpty(dir) || !File.Exists(RealDbPath) || !Grt.DbCodec.GrtKey.HasGrtPassphrase) return;
        using var db = ReloadingDb.Open(RealDbPath);
        var powders = PowderSearch.Load(db, TestUserDb.Unused());
        foreach (var (width, light) in new[] { (1240, false), (850, false), (740, false), (1240, true) })
        {
            ViewLook.Current.Colours = light ? PresetColours.Default : PresetColours.DefaultDark;
            using var list = new Fx(new BurnRateChartViewModel(powders, new BurnRatePrefs { HideNote = true }, new FakeDialogs(),
                () => (new PowderName("Hodgdon", "H4350"), "")));
            if (light) list.W.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light;
            list.W.Width = width;
            list.W.Height = 900;
            Dispatcher.UIThread.RunJobs();
            list.Vm.GoToLoadCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            list.W.CaptureRenderedFrame()!.Save(Path.Combine(dir, $"grtmultiplatform-burnrate-list-{width}{(light ? "-light" : "")}.png"), PngBitmapEncoderOptions.Default);
        }
        ViewLook.Current.Colours = PresetColours.DefaultDark;
        using var fx = new Fx(BurnRateChart.Load(db, TestUserDb.Unused()));
        fx.W.Width = 1240;
        fx.W.Height = 1300;
        Dispatcher.UIThread.RunJobs();
        fx.Click("ProgressivityButton");
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        fx.W.CaptureRenderedFrame()!.Save(Path.Combine(dir, "grtmultiplatform-burnrate.png"), PngBitmapEncoderOptions.Default);
    }

    public static TheoryData<string> Languages() =>
        new(Directory.GetFiles(TranslationsDir, "gmp.*.locale").Order(StringComparer.Ordinal).Select(f => Path.GetFileName(f)!));

    static readonly string TranslationsDir = Path.Combine(Samples.Root, "src", "Grt.App", "Translations");

    /// <summary>In the narrowest window every language keeps the toolbar inside it and the search box usable.</summary>
    [AvaloniaTheory, MemberData(nameof(Languages))]
    public void EveryLanguage_TheToolbarFitsTheNarrowestWindow(string file)
    {
        var before = Strings.Translation;
        try
        {
            var english = Strings.English();
            var have = LocaleFile.Load(Path.Combine(TranslationsDir, file)).Texts();
            Strings.Translation = GuiTranslation.Build(english, english.Keys.Where(k => have.ContainsKey(GmpTexts.Id(k))).ToDictionary(k => k, k => have[GmpTexts.Id(k)]));
            using var fx = new Fx(new BurnRateChartViewModel(BurnRateChartViewModelTests.Props.Select(p => new PowderRow(p, false, _ => "")).ToList(),
                new BurnRatePrefs { HideNote = true }, new FakeDialogs(), () => (new PowderName("Hodgdon", "H1"), "")));
            fx.W.Width = fx.W.MinWidth;
            Dispatcher.UIThread.RunJobs();
            fx.W.UpdateLayout();
            var box = fx.Get<TextBox>("SearchBox");
            Assert.True(box.Bounds.Width >= 120, $"{file}: the search box is {box.Bounds.Width:0} wide");
            foreach (var name in new[] { "ListButton", "ByMakerButton", "SearchBox", "MakerButton", "ListedLabel", "LoadButton" })
            {
                var c = fx.Get<Control>(name);
                var x = c.TranslatePoint(default, fx.W)!.Value.X;
                Assert.True(c.Bounds.Width > 0 && x >= 0 && x + c.Bounds.Width <= fx.W.Bounds.Width + 0.5, $"{file}: {name} is cut off");
            }
            if (Environment.GetEnvironmentVariable("GRT_CAPTURE_DIR") is { Length: > 0 } dir)
            {
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                fx.W.CaptureRenderedFrame()!.Save(Path.Combine(dir, $"burnrate-{file}.png"), PngBitmapEncoderOptions.Default);
            }
        }
        finally { Strings.Translation = before; }
    }
}
