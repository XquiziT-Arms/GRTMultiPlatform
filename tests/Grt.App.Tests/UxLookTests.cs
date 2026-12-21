// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The assistants' slate input boxes stay readable with the light preset, and the
/// fixed-width dialogs grow with View ▸ Text size, and a screen reader names the icon-only toolbar buttons.</summary>
[Collection("IconSet")]   // ViewLook.Current and the application's resources are app-wide
public sealed class UxLookTests : IDisposable
{
    public void Dispose()
    {
        ViewLook.Current.Sizes = ViewSizes.Standard;
        ViewLook.Current.Light = false;
    }

    public static TheoryData<string> SlateWindows => new()
    {
        nameof(AeffWindow), nameof(BallisticWindow), nameof(BlackPowderWindow), nameof(ObtWindow), nameof(PtWindow),
        nameof(TailWindow), nameof(UnitConverterWindow),
    };

    static Window Make(string name) => (Window)Activator.CreateInstance(typeof(AeffWindow).Assembly.GetType("Grt.App.Views." + name)!)!;

    static readonly Color Slate = Color.Parse("#3D485A");

    [AvaloniaTheory]
    [MemberData(nameof(SlateWindows))]
    public void SlateInputs_HaveWhiteText_InTheLightPreset(string name)
    {
        ViewLook.Current.Light = true;
        var w = Make(name);
        w.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var boxes = w.GetVisualDescendants().OfType<TextBox>()
                .Where(b => b.Background is ISolidColorBrush { Color: var c } && c == Slate).ToList();
            Assert.NotEmpty(boxes);
            foreach (var box in boxes)
            {
                box.Focus();
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(Colors.White, Assert.IsAssignableFrom<ISolidColorBrush>(box.Foreground).Color);
                Assert.Equal(Colors.White, Assert.IsAssignableFrom<ISolidColorBrush>(box.CaretBrush).Color);
            }
        }
        finally { w.Close(); }
    }

    public static TheoryData<string, double> FixedWidthDialogs => new()
    {
        { nameof(AboutWindow), 620 }, { nameof(AeffWindow), 820 }, { nameof(ArrangementWindow), 1000 },
        { nameof(BlackPowderWindow), 633 }, { nameof(ChronoVsSimWindow), 820 }, { nameof(FindReplaceWindow), 460 },
        { nameof(LadderStepsWindow), 460 }, { nameof(ObtWindow), 720 }, { nameof(PowderMassWindow), 620 },
        { nameof(PtWindow), 620 }, { nameof(TailWindow), 900 }, { nameof(UnitConverterWindow), 480 },
        { nameof(PowderSynthesisWindow), 799 }, { nameof(UbcsWindow), 1180 },
    };

    [AvaloniaTheory]
    [MemberData(nameof(FixedWidthDialogs))]
    public void FixedWidthDialogs_GrowWithTheTextSize(string name, double width)
    {
        var w = Make(name);
        Assert.Equal(width, w.Width);
        ViewLook.Current.Sizes = new ViewSizes(1.5, 1, 1);
        Assert.Equal(width * 1.5, w.Width);
    }

    public static TheoryData<string, double, double, double> ResizableWindows => new()
    {
        { nameof(BurnRateChartWindow), 1240, 900, 740 }, { nameof(ShotGroupWindow), 1280, 860, 700 },
        { nameof(HelpWindow), 980, 900, 300 }, { nameof(TranslateWindow), 1100, 720, 700 },
        { nameof(TranslateSearchWindow), 830, 560, 560 }, { nameof(PrintPreviewWindow), 1018, 747, 400 },
        { nameof(PageEditWindow), 820, 720, 300 }, { nameof(NotePreviewWindow), 700, 600, 300 },
        { nameof(ShotNoteEditWindow), 620, 400, 360 }, { nameof(CartridgeDrawingWindow), 600, 800, 200 },
        { nameof(ReportWindow), 980, 760, 300 }, { nameof(CartridgeDesignerWindow), 1280, 860, 700 },
        { nameof(PowderSynthesisWindow), 799, 726, 799 }, { nameof(AppearanceWindow), 560, 600, 420 },
        { nameof(LeakageWindow), 900, 640, 640 },
    };

    /// <summary>Resizable windows open, and keep their minimum, at the View ▸ Text size, as the
    /// fixed-width dialogs do.</summary>
    [AvaloniaTheory]
    [MemberData(nameof(ResizableWindows))]
    public void ResizableWindows_GrowWithTheTextSize(string name, double width, double height, double minWidth)
    {
        var w = Make(name);
        Assert.Equal((width, height, minWidth), (w.Width, w.Height, w.MinWidth));
        ViewLook.Current.Sizes = new ViewSizes(1.5, 1, 1);
        Assert.Equal((width * 1.5, height * 1.5, minWidth * 1.5), (w.Width, w.Height, w.MinWidth));
    }

    /// <summary>The main window's first-run size follows the text size once, still fitted to the screen.</summary>
    [AvaloniaFact]
    public void MainWindow_FirstRunSize_FollowsTheTextSize()
    {
        var standard = new MainWindow();
        ViewLook.Current.Sizes = new ViewSizes(1.25, 1, 1);
        var larger = new MainWindow();
        var screen = larger.Screens.ScreenFromWindow(larger) ?? larger.Screens.Primary;
        var want = new Avalonia.Size(1600 * 1.25, 1000 * 1.25);
        if (screen != null) want = MainWindow.FitToScreen(want, screen.WorkingArea.Size.ToSize(screen.Scaling));
        Assert.Equal((want.Width, want.Height), (larger.Width, larger.Height));
        Assert.True(larger.Width >= standard.Width && larger.Height >= standard.Height);
    }

    /// <summary>An icon-only toolbar button is named by its tooltip (a screen reader said only "button"); a text
    /// toolbar button keeps its label.</summary>
    [AvaloniaFact]
    public void IconToolbarButtons_AreNamedByTheirTooltip()
    {
        var icon = new Button { Content = new Border() };
        ToolTip.SetTip(icon, "Open");
        var toggle = new ToggleButton { Content = new Border() };
        ToolTip.SetTip(toggle, "Mono icons");
        var text = new Button { Content = "Print" };
        ToolTip.SetTip(text, "Print the report");
        var textBar = new StackPanel { Children = { text } };
        textBar.Classes.AddRange(["toolbar", "text"]);
        var bar = new WrapPanel { Children = { icon, toggle } };
        bar.Classes.Add("toolbar");
        var w = new Window { Content = new StackPanel { Children = { bar, textBar } } };
        w.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Open", AutomationProperties.GetName(icon));
            Assert.Equal("Mono icons", AutomationProperties.GetName(toggle));
            Assert.True(string.IsNullOrEmpty(AutomationProperties.GetName(text)));   // the peer reads "Print"
        }
        finally { w.Close(); }
    }
}
