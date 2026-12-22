// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;
using Avalonia.Media.Imaging;

namespace Grt.App.Tests;

/// <summary>Extras ▸ Ballistic calculator's window on sample load 006, driven through the controls.</summary>
public class BallisticWindowTests
{
    static readonly Settings S = new();

    sealed class Fx : IDisposable
    {
        public readonly Workspace Ws = new(S, TimeSpan.FromMilliseconds(20));
        public readonly BallisticViewModel Vm;
        public readonly BallisticWindow W;

        public Fx()
        {
            var doc = Ws.Open(Samples.Load(Samples.Ladder));
            Ws.SetUnits(UnitSet.Metric);
            Vm = new BallisticViewModel(doc, Ws.Units, S, null, new BallisticPrefs(), new FakeDialogs());
            W = new BallisticWindow { DataContext = Vm };
            W.Show();
            Dispatcher.UIThread.RunJobs();
        }

        public T Get<T>(string name) where T : Control => W.FindControl<T>(name)!;

        public void Type(string box, string text)
        {
            var tb = Get<TextBox>(box);
            tb.Focus();
            tb.SelectAll();
            W.KeyTextInput(text);
            Dispatcher.UIThread.RunJobs();
        }

        public int RowCount => Get<ItemsControl>("RowList").ItemCount;

        public void Dispose()
        {
            if (W.IsVisible) W.Close();
            Ws.Dispose();
        }
    }

    /// <summary>With GRT_CAPTURE_DIR set, writes the window as a PNG.</summary>
    [AvaloniaFact]
    public void Capture_BallisticWindow_WhenAsked()
    {
        var dir = Environment.GetEnvironmentVariable("GRT_CAPTURE_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        using var fx = new Fx();
        fx.Type("RangeMaxBox", "2000");
        fx.W.CaptureRenderedFrame()!.Save(Path.Combine(dir, "grtmultiplatform-ballistic.png"), PngBitmapEncoderOptions.Default);
    }

    [SampleAvaloniaFact]
    public void Opens_Prefilled_WithATable()
    {
        using var fx = new Fx();
        Assert.Equal("Ballistic calculator", fx.W.Title);
        Assert.Equal("0.349", fx.Get<TextBox>("G7Box").Text);
        Assert.True(fx.Get<RadioButton>("G7Radio").IsChecked);
        Assert.Same(fx.Vm.Sources[0], fx.Get<ComboBox>("SourceBox").SelectedItem);
        Assert.Equal(10, fx.RowCount);
        Assert.Contains("Sg", fx.Get<TextBlock>("SummaryText").Text);
        Assert.False(fx.Get<TextBlock>("MessageText").IsVisible);
        Assert.True(fx.Get<Button>("CopyButton").IsEffectivelyEnabled);
        Assert.False(fx.Get<TextBox>("LatitudeBox").IsEffectivelyEnabled);   // Coriolis off
    }

    [SampleAvaloniaFact]
    public void ALongTable_BuildsOnlyTheRowsInView()   // 900 rows took ~0.6 s per keystroke when every row was built
    {
        using var fx = new Fx();
        fx.Type("RangeStepBox", "1");
        fx.Type("RangeMaxBox", "999");
        fx.W.UpdateLayout();
        var panel = fx.Get<ItemsControl>("RowList").ItemsPanelRoot!;
        Assert.True(fx.RowCount > 800, $"rows {fx.RowCount}");
        Assert.True(panel.Children.Count < 100, $"{panel.Children.Count} row controls for {fx.RowCount} rows");
    }

    [SampleAvaloniaFact]
    public void TypingABadValue_RedBoxEmptyTableMessage_ThenBack()
    {
        using var fx = new Fx();
        fx.Type("ZeroBox", "abc");
        Assert.Contains("invalid", fx.Get<TextBox>("ZeroBox").Classes);
        Assert.Equal(0, fx.RowCount);
        Assert.True(fx.Get<TextBlock>("MessageText").IsVisible);
        Assert.False(fx.Get<Button>("ExportButton").IsEffectivelyEnabled);
        fx.Type("ZeroBox", "200");
        Assert.DoesNotContain("invalid", fx.Get<TextBox>("ZeroBox").Classes);
        Assert.Equal(10, fx.RowCount);
    }

    [SampleAvaloniaFact]
    public void TypingRangesAndVelocity_UpdatesLive()
    {
        using var fx = new Fx();
        fx.Type("RangeStepBox", "50");
        Assert.Equal(19, fx.RowCount);
        fx.Type("VelocityBox", "750");
        Assert.Same(fx.Vm.Sources[^1], fx.Get<ComboBox>("SourceBox").SelectedItem);   // Custom
        fx.Get<RadioButton>("G1Radio").IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.False(fx.Vm.UseG7);
        fx.Get<CheckBox>("CoriolisBox").IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True(fx.Get<TextBox>("LatitudeBox").IsEffectivelyEnabled);
    }

    /// <summary>First look on Windows: unit labels cut off ("inH", "mp"), the table's last four columns behind a
    /// scrollbar, and Latitude/Azimuth below the bottom of the middle column.</summary>
    [SampleAvaloniaFact]
    public void Layout_UnitsTableAndCorrectionsFitTheWindow()
    {
        using var fx = new Fx();
        fx.W.Width = 1480; fx.W.Height = 860;
        Dispatcher.UIThread.RunJobs();
        foreach (var box in new[] { "PressureBox", "WindSpeedBox", "SightHeightBox", "VelocityBox" })
        {
            var tb = fx.Get<TextBox>(box);
            var grid = (Grid)tb.Parent!;
            // the unit and its ruler: a button since a click switches the box's unit
            var unit = grid.Children.OfType<Button>().Single(t => Grid.GetRow(t) == Grid.GetRow(tb) && Grid.GetColumn(t) == 2);
            var text = unit.GetVisualDescendants().OfType<TextBlock>().First().Text;
            var sv = grid.FindAncestorOfType<ScrollViewer>()!;
            // The scrollbar draws over the content's right edge, so the unit must end clear of it.
            var textWidth = unit.DesiredSize.Width - unit.Margin.Left - unit.Margin.Right;
            var right = unit.TranslatePoint(new Point(textWidth, 0), sv)!.Value.X;
            Assert.True(unit.Bounds.Width >= textWidth - 0.5, $"{box} unit '{text}' squeezed to {unit.Bounds.Width}");
            Assert.True(right <= sv.Bounds.Width - 14, $"{box} unit '{text}' ends at {right}, under the scrollbar of {sv.Bounds.Width}");
        }
        var table = fx.Get<ScrollViewer>("TableScroll");
        Assert.True(table.Extent.Width <= table.Viewport.Width + 0.5, $"table {table.Extent.Width} > {table.Viewport.Width}");
        foreach (var box in new[] { "LatitudeBox", "AzimuthBox" })
        {
            var tb = fx.Get<TextBox>(box);
            var sv = tb.FindAncestorOfType<ScrollViewer>()!;
            var bottom = tb.TranslatePoint(new Point(0, tb.Bounds.Height), sv)!.Value.Y;
            Assert.True(bottom <= sv.Viewport.Height + 0.5, $"{box} ends at {bottom}, view is {sv.Viewport.Height}");
        }
        Assert.All(new[] { "InputsLeft", "InputsMiddle" }, n => Assert.False(fx.Get<ScrollViewer>(n).AllowAutoHide));
        Assert.Equal(1480, new BallisticWindow().Width);
    }

    /// <summary>A tester and Hackstock | Stefan: every box with a unit has it as a button with GRT's ruler;
    /// a mouse click on it switches that box only, and Tab still goes from box to box past it.</summary>
    [SampleAvaloniaFact]
    public void UnitButton_ClickSwitchesThatBoxOnly()
    {
        using var fx = new Fx();
        foreach (var name in new[] { "Velocity", "Weight", "Diameter", "Length", "Twist", "PowderTemp", "SightHeight", "Zero",
                     "RangeStart", "RangeStep", "RangeMax", "Temperature", "Pressure", "Altitude", "WindSpeed" })
        {
            var button = fx.Get<Button>(name + "Unit");
            Assert.NotNull(button.Command);
            Assert.False(button.IsTabStop);
        }
        var length = fx.Get<Button>("LengthUnit");
        var at = length.TranslatePoint(new Point(length.Bounds.Width / 2, length.Bounds.Height / 2), fx.W)!.Value;
        fx.W.MouseDown(at, MouseButton.Left);
        fx.W.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(("in", "mm", "m"), (fx.Vm.Length.Unit, fx.Vm.Diameter.Unit, fx.Vm.Zero.Unit));
    }

    /// <summary>badger.106: the Columns button lists every column but Range; an unticked one goes from the
    /// header and the rows, and the next column moves up into its place.</summary>
    [SampleAvaloniaFact]
    public void ColumnsButton_UntickedColumn_GoesFromHeaderAndRows()
    {
        using var fx = new Fx();
        Assert.NotNull(fx.Get<Button>("ColumnsButton").Flyout);
        var header = fx.Get<Grid>("TableHeader");
        TextBlock Cell(Grid g, int col) => g.Children.OfType<TextBlock>().Single(t => Grid.GetColumn(t) == col);
        var row = fx.Get<ItemsControl>("RowList").GetVisualDescendants().OfType<Grid>().First(g => g.Classes.Contains("table"));
        double dropLeft = Cell(header, 1).Bounds.X, elevLeft = Cell(header, 2).Bounds.X;
        Assert.True(Cell(header, 1).IsVisible && Cell(row, 1).IsVisible);

        fx.Vm.Columns[1].IsShown = false;
        Dispatcher.UIThread.RunJobs();
        Assert.False(Cell(header, 1).IsVisible);
        Assert.False(Cell(row, 1).IsVisible);
        Assert.Equal(0, header.ColumnDefinitions[1].ActualWidth);
        Assert.Equal(0, row.ColumnDefinitions[1].ActualWidth);
        Assert.Equal(dropLeft, Cell(header, 2).Bounds.X, 0.5);   // Elev. (mil) moved up to where Drop was
        Assert.True(Cell(header, 2).Bounds.X < elevLeft);
    }

    /// <summary>The Mach column sat at the far right under the rows' scrollbar, partly hidden, and a wider window
    /// only widened the gap between Time and Mach. Mach now sits next to Time, its
    /// text clear of the scrollbar, at any window width.</summary>
    [SampleAvaloniaFact]
    public void Table_MachColumn_SitsNextToTime_ClearOfTheScrollbar_AtAnyWidth()
    {
        using var fx = new Fx();
        fx.Type("RangeMaxBox", "2000");   // subsonic rows: "0.95 subsonic" is the widest Mach text
        foreach (var width in new[] { 1480.0, 2200.0 })
        {
            fx.W.Width = width; fx.W.Height = 860;
            Dispatcher.UIThread.RunJobs();
            fx.W.UpdateLayout();
            var rows = fx.Get<ItemsControl>("RowList");
            var sv = rows.FindAncestorOfType<ScrollViewer>()!;
            var grids = rows.ItemsPanelRoot!.Children.Select(c => c.GetVisualDescendants().OfType<Grid>().First()).ToList();
            Assert.Contains(grids, g => g.Classes.Contains("subsonic"));
            foreach (var g in grids)
            {
                var cells = g.Children.OfType<TextBlock>().ToList();
                foreach (var c in cells)
                    Assert.True(c.Bounds.Width >= c.DesiredSize.Width - c.Margin.Left - c.Margin.Right - 0.5,
                        $"column {Grid.GetColumn(c)} '{c.Text}' squeezed to {c.Bounds.Width}");
                var time = cells.Single(t => Grid.GetColumn(t) == 9);
                var mach = cells.Single(t => Grid.GetColumn(t) == 10);
                var textWidth = mach.DesiredSize.Width - mach.Margin.Left - mach.Margin.Right;
                Assert.True(mach.Bounds.Width >= textWidth - 0.5, $"Mach '{mach.Text}' squeezed to {mach.Bounds.Width}");
                // where the text itself starts and ends (Bounds are inside the margins; Time is right-aligned, Mach left-aligned)
                var machLeft = mach.TranslatePoint(new Point(0, 0), sv)!.Value.X;
                var machRight = machLeft + textWidth;
                Assert.True(machRight <= sv.Bounds.Width - 14, $"Mach '{mach.Text}' ends at {machRight}, under the scrollbar of {sv.Bounds.Width} (window {width})");
                var timeRight = time.TranslatePoint(new Point(time.Bounds.Width, 0), sv)!.Value.X;
                Assert.True(machLeft - timeRight <= 20, $"gap of {machLeft - timeRight} between Time and Mach (window {width})");
            }
            var header = fx.Get<ScrollViewer>("TableScroll").GetVisualDescendants().OfType<Grid>().First(g => g.Classes.Contains("table"));
            var headMach = header.Children.OfType<TextBlock>().Single(t => Grid.GetColumn(t) == 10);
            var rowMach = grids[0].Children.OfType<TextBlock>().Single(t => Grid.GetColumn(t) == 10);
            Assert.Equal(headMach.TranslatePoint(new Point(0, 0), fx.W)!.Value.X,
                rowMach.TranslatePoint(new Point(0, 0), fx.W)!.Value.X, 0.5);   // header over its column
        }
    }

    /// <summary>Our own big window, not one of GRT's fixed dialogs: it resizes and (on Windows) keeps its
    /// minimize and maximize buttons, so DialogFrame.CloseOnly must not be used on it.</summary>
    [SampleAvaloniaFact]
    public void Window_Resizes_LikeANormalWindow()
    {
        using var fx = new Fx();
        Assert.True(fx.W.CanResize);
        Assert.Equal(WindowDecorations.Full, fx.W.WindowDecorations);
    }

    /// <summary>Modeless, owned by the main window; a second open brings the same window back.</summary>
    [SampleAvaloniaFact]
    public void Dialogs_OneOwnedWindow_ASecondOpenBringsItBack()
    {
        using var ws = new Workspace(S, TimeSpan.FromMilliseconds(20));
        var doc = ws.Open(Samples.Load(Samples.Ladder));
        var main = new Window();
        main.Show();
        var dialogs = new Grt.App.Services.Dialogs(() => main);
        int made = 0;
        BallisticViewModel Make() { made++; return new BallisticViewModel(doc, ws.Units, S, null, new BallisticPrefs(), new FakeDialogs()); }
        dialogs.ShowBallistic(Make);
        Dispatcher.UIThread.RunJobs();
        var w = Assert.Single(main.OwnedWindows.OfType<BallisticWindow>());
        Assert.True(main.IsEnabled);
        Assert.NotNull(((BallisticViewModel)w.DataContext!).CopyText);

        dialogs.ShowBallistic(Make);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(w, Assert.Single(main.OwnedWindows.OfType<BallisticWindow>()));
        Assert.Equal(1, made);

        w.Close();
        dialogs.ShowBallistic(Make);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, made);
        main.Close();
    }
}
