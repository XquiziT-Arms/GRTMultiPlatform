// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>In BNP1 mode the results' powder chart (top right) drew GRT's powder model, and BNP1 Ba showed
/// GRT's 1/(s·at) (N170 0.37069137) instead of the book's 0.378 per bar.</summary>
public sealed class KolbePowderChartTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grt-test-").FullName;

    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    /// <summary>Vihtavuori N170 with GRT's own model values (z1/z2 give GRT's chart its three dots).</summary>
    static LoadDocument N170()
    {
        var doc = LoadDocument.CreateEmpty();
        foreach (var (n, v) in new[]
                 {
                     ("mname", "Vihtavuori"), ("pname", "N170"), ("Ba", "0.43"), ("a0", "0.4"), ("a1", "0"),
                     ("z1", "0.5"), ("z2", "0.8"), ("tcc", "0"), ("tch", "0"), ("Qex", "3800"),
                 })
            doc.Set("propellant", n, v);
        return doc;
    }

    Bnp1PowderViewModel Panel(LoadDocument doc)
    {
        var store = Bnp1PowderStore.Load(Path.Combine(_dir, "bnp1-powders.json"));
        return new Bnp1PowderViewModel(doc, () => store) { IsVisible = true };
    }

    /// <summary>N170's starting vivacity (fitted to Vihtavuori's load data), per 100 bar.</summary>
    static double N170Vivacity => double.Parse(Bnp1Book.Rows("bnp1-vihtavuori-fit.csv").Single(f => f[1] == "N170")[2],
        System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void Bnp1Ba_ShowsTheStartingValuePerBar()
    {
        Assert.Equal(N170Vivacity / 100, Bnp1Book.ToBookBa(Bnp1Book.Get(new PowderName("Vihtavuori", "N170"))!.Ba), 12);
        var panel = Panel(N170());
        panel.Refresh();
        Assert.Equal((N170Vivacity / 100).ToString("G10", System.Globalization.CultureInfo.InvariantCulture), panel.BaText);   // per bar, not GRT's per at
    }

    [Fact]
    public void Bnp1Ba_TypedPerBar_IsStoredPerAt()
    {
        var doc = N170();
        var panel = Panel(doc);
        panel.Refresh();
        panel.BaText = "0.4";
        Assert.False(panel.IsInvalid);
        Assert.Equal("0.4", panel.BaText);
        Assert.Equal(0.4 * 0.980665, panel.ChartBa!.Value, 12);
    }

    static (Window, PropellantChartView) Show(LoadDocument doc, Bnp1PowderViewModel? bnp1)
    {
        var view = new PropellantChartView { Document = doc, Bnp1 = bnp1 };
        var win = new Window { Width = 400, Height = 400, Content = view };
        win.Show();
        Dispatcher.UIThread.RunJobs();
        win.CaptureRenderedFrame();
        return (win, view);
    }

    static void Redraw(Window win)
    {
        Dispatcher.UIThread.RunJobs();
        win.CaptureRenderedFrame();
    }

    /// <summary>The Ba·Φ the curve starts at (z = 0), read back from the picture.</summary>
    static double StartValue(PropellantPicture p) => (p.Plot.Y + p.Plot.H - p.Curve[0].Points[0].Y) / p.YPerBa;

    [AvaloniaFact]
    public void ResultsChart_DrawsBnp1Model_InBnp1Mode()
    {
        var doc = N170();
        var panel = Panel(doc);
        panel.Refresh();
        var (win, view) = Show(doc, panel);
        var p = view.Picture!;
        Assert.False(p.Empty);
        Assert.Empty(p.Markers);                          // BNP1's one fixed form: no z1/z2 dots
        Assert.Single(p.Curve);
        Assert.Equal(N170Vivacity / 100 * Bnp1Model.FormFunction(0), StartValue(p), 6);   // the starting Ba per bar, not GRT's 0.43
        Assert.Contains(p.Labels, l => l.Text == Strings.Get("PropChart_Bnp1Model"));

        panel.BaText = "0.5";                            // an edit redraws
        Redraw(win);
        Assert.Equal(0.5, StartValue(view.Picture!), 6);

        panel.IsVisible = false;                         // GRT mode: GRT's model again
        Redraw(win);
        Assert.Equal(3, view.Picture!.Markers.Count);
        Assert.Equal(0.43, StartValue(view.Picture!), 6);
        win.Close();
    }

    [AvaloniaFact]
    public void ResultsChart_WithoutBnp1_DrawsGrtModel()
    {
        var (win, view) = Show(N170(), null);
        Assert.Equal(3, view.Picture!.Markers.Count);
        win.Close();
    }
}
