// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Core.Report;
using Xunit;
using Avalonia.Media.Imaging;

namespace Grt.App.Tests;

/// <summary>The one help window (Help ▸ Documentation, F1).</summary>
public sealed class HelpWindowTests : IDisposable
{
    public HelpWindowTests() => Help.Install(new FakeDialogs());
    public void Dispose() => Help.Window?.Close();

    static HelpViewModel Vm(Window w) => Assert.IsType<HelpViewModel>(w.DataContext);

    /// <summary>The test page with a 1200 px wide picture (HelpFixture in this project; the shipped pages have none).</summary>
    const string PicturePage = "test:pictures";

    [AvaloniaFact]
    public void Open_ShowsThePage()
    {
        var w = Help.Open("doku:toolbar");
        Assert.True(w.IsVisible);
        Assert.Equal("doku:toolbar", Vm(w).CurrentId);
        Assert.Equal("Toolbar and menus", w.Title);
    }

    /// <summary>One credit line under every page.</summary>
    [AvaloniaFact]
    public void Footer_ShowsTheCredit()
    {
        var w = Help.Open("doku:start");
        var credit = w.FindControl<TextBlock>("Credit")!;
        Assert.True(credit.IsEffectivelyVisible);
        Assert.Equal("GRTMultiPlatform © 2026 XquiziT Arms", credit.Text);
    }

    [AvaloniaFact]
    public void Open_Again_ReusesTheWindow_WithHistory()
    {
        var w = Help.Open("doku:start");
        Assert.Same(w, Help.Open("doku:dbcaliber"));
        Assert.Equal("doku:dbcaliber", Vm(w).CurrentId);
        Assert.True(Vm(w).CanGoBack);
    }

    [AvaloniaFact]
    public void Open_Minimized_RestoresIt()
    {
        var w = Help.Open("doku:start");
        w.WindowState = WindowState.Minimized;
        Help.Open("doku:toolbar");
        Assert.Equal(WindowState.Normal, w.WindowState);
    }

    [AvaloniaFact]
    public void Open_AfterClose_OpensANewWindow()
    {
        var first = Help.Open("doku:start");
        first.Close();
        Assert.Null(Help.Window);
        var second = Help.Open("doku:start");
        Assert.NotSame(first, second);
        Assert.True(second.IsVisible);
    }

    [AvaloniaFact]
    public void LongParagraphs_WrapToTheWindow()
    {
        var w = Help.Open("doku:start");
        w.UpdateLayout();
        var scroller = w.FindControl<ScrollViewer>("Scroller")!;
        Assert.All(w.Page.GetVisualDescendants().OfType<TextBlock>(),
            t => Assert.True(t.TranslatePoint(new Avalonia.Point(t.Bounds.Width, 0), scroller)!.Value.X <= scroller.Viewport.Width + 0.5,
                $"\"{t.Text}\" ends past the window"));
    }

    [AvaloniaFact]
    public void ToolbarLabels_AreNotClipped()
    {
        var w = Help.Open("doku:start");
        w.UpdateLayout();
        AssertToolbarLabelsFit(w);
    }

    /// <summary>Every text button's label outside the page (the page's links may wrap) gets the width it asks for.</summary>
    internal static void AssertToolbarLabelsFit(Window w)
    {
        var labels = w.GetVisualDescendants().OfType<Button>()
            .Where(b => !b.GetVisualAncestors().OfType<DokuPageView>().Any())
            .SelectMany(b => b.GetVisualDescendants().OfType<TextBlock>().Select(t => (b, t))).ToList();
        Assert.NotEmpty(labels);
        Assert.All(labels, x =>
        {
            // an AccessText shows "_Copy page" as "Copy page": measure what is drawn
            var shown = x.t is Avalonia.Controls.Primitives.AccessText && x.t.Text is { } t0 && t0.IndexOf('_') is var u and >= 0 ? t0.Remove(u, 1) : x.t.Text;
            var free = new TextBlock { Text = shown, FontFamily = x.t.FontFamily, FontSize = x.t.FontSize, FontWeight = x.t.FontWeight };
            free.Measure(Size.Infinity);
            Assert.True(x.b.Bounds.Width + 0.5 >= free.DesiredSize.Width + x.b.Padding.Left + x.b.Padding.Right,
                $"\"{x.t.Text}\" is clipped by its {x.b.Bounds.Width:0} px button");
        });
    }

    [AvaloniaFact]
    public void Page_ShowsItsPictures()
    {
        var w = Help.Open(PicturePage);
        Assert.NotEmpty(w.FindControl<DokuPageView>("Page")!.GetVisualDescendants().OfType<Image>());   // not the toolbar's
    }

    /// <summary>The pictures follow the window's width once it stops changing, and the scroll position stays
    /// (they kept the opening width, cut off with no horizontal scroll).</summary>
    [AvaloniaFact]
    public void Pictures_FollowTheWindowWidth_ScrollKept()
    {
        var w = Help.Open(PicturePage);
        w.Width = 1400;
        w.Height = 600;
        var scroller = w.FindControl<ScrollViewer>("Scroller")!;
        void Settle()
        {
            w.UpdateLayout();
            using var stopped = new CancellationTokenSource(400);   // the window has stopped changing width
            Dispatcher.UIThread.MainLoop(stopped.Token);            // runs the resize timer; no await
            w.UpdateLayout();
        }
        double Widest() => w.FindControl<DokuPageView>("Page")!.GetVisualDescendants().OfType<Image>().Max(i => i.Width);
        Settle();
        Assert.True(Widest() > 500 - 32, "the page needs a picture wider than the narrow window");
        scroller.Offset = new Vector(0, 40);
        w.Width = 500;
        Settle();
        Assert.True(Widest() <= scroller.Viewport.Width - 32 + 0.5, $"{Widest()} > {scroller.Viewport.Width - 32}");
        Assert.Equal(40, scroller.Offset.Y);
    }

    [AvaloniaFact]
    public void HasNoEditButton()
    {
        var w = Help.Open("doku:start");
        Assert.DoesNotContain(w.GetVisualDescendants().OfType<Button>(),
            b => (b.Content as string) is { } s && (s == Strings.Get("Report_Edit") || s == Strings.Get("Report_SavePdf")));
    }

    [AvaloniaFact]
    public void Pictures_MissingOrUnsafe_AreSkipped()
    {
        Assert.Null(HelpImages.Create(new DokuImage("doku:dokulogo.png", null, null, null, DokuAlign.None, ""), 800));
        Assert.Null(HelpImages.Create(new DokuImage("en:..:..:x.png", null, null, null, DokuAlign.None, ""), 800));
    }

    [AvaloniaFact]
    public void Picture_PercentOfThePage()
    {
        var c = HelpImages.Create(new DokuImage("en:media:test-wide.png", null, null, 50, DokuAlign.None, ""), 800);
        Assert.NotNull(c);
        Assert.Equal(400, c!.Width);
    }

    static UserEntry Blank(string table) => DbEntry.Blank(table);

    [AvaloniaTheory]
    [InlineData("caliber", "doku:dbcaliber")]
    [InlineData("projectile", "doku:dbprojectile")]
    [InlineData("propellant", "doku:dbpropellant")]
    public void Topic_DbPicker_ByTable(string table, string page)
    {
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        var w = new DbWindow { DataContext = new DbPickerViewModel(db, TestUserDb.Unused(), table) };
        Assert.Equal(page, Help.Topic(w));
    }

    [AvaloniaTheory]
    [InlineData("caliber", "doku:inputfields-caliber")]
    [InlineData("projectile", "doku:inputfields-projectile")]
    [InlineData("propellant", "doku:inputfields-propellant")]
    public void Topic_EntryEditor_ByTable(string table, string page)
    {
        var w = new EntryEditorWindow { DataContext = new EntryEditorViewModel(table, Blank(table), () => UnitSet.Metric, "t") };
        Assert.Equal(page, Help.Topic(w));
    }

    [AvaloniaFact]
    public void Topic_Assistants_Report_AndOthers()
    {
        Assert.Equal("doku:assist-aeffcalculator", Help.Topic(new AeffWindow()));
        Assert.Equal("doku:assist-powdertempcoeff", Help.Topic(new PtWindow()));
        Assert.Equal("doku:assist-powdermass", Help.Topic(new PowderMassWindow()));
        Assert.Equal("doku:assist-initialpressure", Help.Topic(new InitialPressureWindow()));
        Assert.Equal("doku:assist-projectile-tail", Help.Topic(new TailWindow()));
        Assert.Equal("doku:report", Help.Topic(new ReportWindow()));
        Assert.Equal("doku:unitcalculator", Help.Topic(new UnitConverterWindow()));
        Assert.Equal("doku:burnratechart", Help.Topic(new BurnRateChartWindow()));
        Assert.Equal("doku:bpcalculator", Help.Topic(new BlackPowderWindow()));
        Assert.Equal("doku:obtconcept", Help.Topic(new ObtWindow()));
        Assert.Equal("doku:shotgroup", Help.Topic(new ShotGroupWindow()));
        Assert.Equal("doku:shotgroup", Help.Topic(new ShotNoteEditWindow()));
        Assert.Equal("doku:cartridgedesigner", Help.Topic(new CartridgeDesignerWindow()));
        Assert.Equal("doku:ballisticcalculator", Help.Topic(new BcTruingWindow()));
        Assert.Equal("doku:start", Help.Topic(new GunDbWindow()));
        Assert.Equal("doku:start", Help.Topic(new Window()));
    }

    [AvaloniaFact]
    public void F1_OpensTheWindowsPage()
    {
        var w = new AeffWindow();
        w.Show();
        w.KeyPress(Key.F1, RawInputModifiers.None, PhysicalKey.F1, null);
        Assert.Equal("doku:assist-aeffcalculator", Vm(Help.Window!).CurrentId);
        w.Close();
    }

    [AvaloniaFact]
    public void F1_InTheHelpWindow_DoesNothing()
    {
        var h = Help.Open("doku:toolbar");
        h.KeyPress(Key.F1, RawInputModifiers.None, PhysicalKey.F1, null);
        Assert.Equal("doku:toolbar", Vm(h).CurrentId);
        Assert.False(Vm(h).CanGoBack);
    }

    /// <summary>The manual's text can be selected and copied, and Copy page copies the whole page.</summary>
    [AvaloniaFact]
    public void PageText_IsSelectable_AndCopyPage_CopiesThePage()
    {
        var w = Help.Open("doku:formalism");
        Dispatcher.UIThread.RunJobs();
        var page = w.FindControl<DokuPageView>("Page")!;
        Assert.Contains(page.GetVisualDescendants().OfType<SelectableTextBlock>(), t => t.Inlines?.Text?.Contains("Noble-Abel covolume") == true);
        string? copied = null;
        Vm(w).CopyText = t => { copied = t; return Task.CompletedTask; };
        w.FindControl<Button>("CopyPageButton")!.Command!.Execute(null);
        Assert.NotNull(copied);
        Assert.Contains("Classical Internal Ballistics", copied);
        Assert.Contains("\n\n", copied);
        Assert.DoesNotContain("P-Max", copied);
        Assert.DoesNotContain("p-max", copied);
    }

    /// <summary>Lists copy one item per line, tables one row per line.</summary>
    [Fact]
    public void PageText_ListsAndTables()
    {
        var text = HelpViewModel.PageText(DokuParser.Parse("====== Title ======\n\nSome text.\n\n  * one\n  * two\n\n^ A ^ B ^\n| 1 | 2 |\n"));
        Assert.Equal("Title\n\nSome text.\n\n- one\n- two\n\nA | B\n1 | 2", text);
    }

    /// <summary>Visual check: with GRT_CAPTURE_DIR set, writes the help window on a few handbook pages as PNGs.</summary>
    [AvaloniaFact]
    public void Capture_HelpWindow_WhenAsked()
    {
        var dir = Environment.GetEnvironmentVariable("GRT_CAPTURE_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        foreach (var id in new[] { "doku:start", "doku:toolbar", "doku:dbpropellant", "doku:assist-powdermass", "faq:faq", HelpViewModel.SyntaxId })
        {
            var w = Help.Open(id);
            Dispatcher.UIThread.RunJobs();
            w.CaptureRenderedFrame()!.Save(Path.Combine(dir, $"grtmultiplatform-help-{id.Replace(':', '-')}.png"), PngBitmapEncoderOptions.Default);
        }
    }
}
