// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Grt.App.ViewModels;
using Grt.Core;

namespace Grt.App.Views;

/// <summary>Powder Calibration's offsets (Gordon's Specialist window): the Vmax and Pmax summary (count, average, sd,
/// es), then each measured charge with its deviations (1 − measured ÷ predicted) as bars over ±25 %. A charge the
/// model could not run is marked failed; one with no measured pressure has no Pmax bar. Each charge has a small check
/// box: unticked, it is drawn muted and left out of the stats and the fit.</summary>
public sealed class PowderCalibrationOffsetsView : Control
{
    public static readonly StyledProperty<CalibrationResult?> ResultProperty =
        AvaloniaProperty.Register<PowderCalibrationOffsetsView, CalibrationResult?>(nameof(Result));

    public static readonly StyledProperty<UnitSet?> UnitsProperty =
        AvaloniaProperty.Register<PowderCalibrationOffsetsView, UnitSet?>(nameof(Units));

    static PowderCalibrationOffsetsView()
    {
        AffectsMeasure<PowderCalibrationOffsetsView>(ResultProperty);
        AffectsMeasure<PowderCalibrationOffsetsView>(UnitsProperty);
        AffectsRender<PowderCalibrationOffsetsView>(UnitsProperty);
    }

    public CalibrationResult? Result { get => GetValue(ResultProperty); set => SetValue(ResultProperty, value); }

    /// <summary>The app's units for velocity and pressure; metric when null.</summary>
    public UnitSet? Units { get => GetValue(UnitsProperty); set => SetValue(UnitsProperty, value); }

    const double Range = 0.25;

    // the line, row, padding and text sizes at 100 % text, following View ▸ Text size like the window around it
    static double F => ViewLook.Current.Sizes.Gui;
    // 11 px text (was 12), lines and rows closer to match
    static double Line => 16 * F;
    static double RowH => 52 * F;
    static double Pad => 6 * F;
    internal static double Size => 11 * F;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ViewLook.Current.PropertyChanged += OnLook;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ViewLook.Current.PropertyChanged -= OnLook;
    }

    void OnLook(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewLook.Sizes)) { InvalidateMeasure(); InvalidateVisual(); }
    }

    /// <summary>As wide as its widest line (a long file name cut the deviations off at the pane's edge);
    /// the pane scrolls sideways when that is wider than it. A wider pane stretches the view and its bars.</summary>
    protected override Size MeasureOverride(Size available)
    {
        var rows = Result?.Rows.Count ?? 0;
        var w = Math.Max(280 * F, NaturalWidth());
        if (!double.IsInfinity(available.Width)) w = Math.Max(w, available.Width);
        return new Size(w, Pad + 4 * Line + Pad + rows * RowH + Pad);
    }

    /// <summary>The width the rows' text needs: each row's title with its deviations, and its detail line.</summary>
    internal double NaturalWidth()
    {
        if (Result is not { } r) return 0;
        var units = Units ?? UnitSet.Metric;
        double widest = 0;
        foreach (var row in r.Rows)
            foreach (var line in Lines(row, units))
                widest = Math.Max(widest, Format(line, false).WidthIncludingTrailingWhitespace);
        return TextX + widest + Pad;
    }

    /// <summary>A row's text lines as Render draws them: the title (with the deviations, or the failure), then the
    /// detail line unless the row failed.</summary>
    static IEnumerable<string> Lines(CalibrationRow row, UnitSet units)
    {
        var head = Head(row, units);
        if (row.Failed)
        {
            yield return head + " — " + Strings.Get("Calibration_Failed");
            yield break;
        }
        var pm = row.PmaxDev is { } pd ? Pct(pd) : Strings.Get("Calibration_NoPressure");
        yield return $"{head}   v {Pct(row.VmaxDev)}   p {pm}";
        yield return Detail(row, CultureInfo.CurrentCulture, units);
    }

    IBrush Res(string key, IBrush fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var v) && v is IBrush b ? b : fallback;

    public override void Render(DrawingContext ctx)
    {
        var text = Res("GrtText", Brushes.White);
        var muted = Res("GrtDerived", Brushes.Gray);
        var bad = Res("GrtDanger", Brushes.IndianRed);
        var vel = Res("GrtVelocity", Brushes.SlateBlue);
        var pres = Res("GrtPressure", Brushes.LightCoral);
        double w = Bounds.Width, y = Pad;
        // hit-testable everywhere: an unticked box is only an outline, and a click on its middle must still reach it
        ctx.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        if (Result is not { } r)
        {
            Text(ctx, "—", Pad, y, muted);
            return;
        }
        Text(ctx, Strings.Get("Calibration_Offsets"), Pad, y, text, bold: true);
        y += Line;
        Cols(ctx, y, muted, "", "n", "avg", "sd", "es");
        y += Line;
        Cols(ctx, y, vel, ["Vmax", .. Stats(r.Vmax)]);
        y += Line;
        Cols(ctx, y, pres, ["Pmax", .. Stats(r.Pmax)]);
        y += Line + Pad;

        var tx = TextX;
        var barX = tx + 10;
        var barW = Math.Max(40, w - barX - Pad);
        var mid = barX + barW / 2;
        var axis = new Pen(muted, 1);
        var accent = Res("GrtAccent", Brushes.DodgerBlue);
        for (int i = 0; i < r.Rows.Count; i++, y += RowH)
        {
            var row = r.Rows[i];
            CheckBox(ctx, BoxRect(i), !row.Off, accent, muted);
            // an unticked charge stays listed, in the muted color: it is not in the stats or the fit
            var main = row.Off ? muted : text;
            var lines = Lines(row, Units ?? UnitSet.Metric).ToList();
            if (row.Failed)
            {
                Text(ctx, lines[0], tx, y, row.Off ? muted : bad);
                continue;
            }
            Text(ctx, lines[0], tx, y, main);
            Text(ctx, lines[1], tx, y + Line, muted);
            var by = y + 2 * Line + 2;
            ctx.DrawLine(axis, new Point(mid, by - 1), new Point(mid, by + 15));
            Bar(ctx, row.VmaxDev, mid, barW, by, row.Off ? muted : vel);
            Bar(ctx, row.PmaxDev, mid, barW, by + 7, row.Off ? muted : pres);
        }
    }

    /// <summary>A row's check box was clicked: the row and whether it is now on.</summary>
    public event Action<CalibrationRow, bool>? ChargeToggled;

    // the rows' small check box left of the text (a tester asked for a smaller box than the file list's)
    static double Box => 11 * F;
    static double TextX => Pad + Box + 5 * F;
    static double RowsTop => Pad + 4 * Line + Pad;

    /// <summary>Row <paramref name="i"/>'s check box, beside its first line.</summary>
    internal static Rect BoxRect(int i) => new(Pad, RowsTop + i * RowH + (Line - Box) / 2, Box, Box);

    /// <summary>The row whose check box (or the strip left of the text, so a near miss still counts) is at
    /// <paramref name="p"/>; -1 for none.</summary>
    internal int RowAt(Point p)
    {
        if (Result is not { } r || p.X < 0 || p.X >= TextX) return -1;
        for (int i = 0; i < r.Rows.Count; i++)
            if (BoxRect(i).Inflate(3 * F).Contains(p)) return i;
        return -1;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || RowAt(e.GetPosition(this)) is not (>= 0 and var i)) return;
        var row = Result!.Rows[i];
        e.Handled = true;
        ChargeToggled?.Invoke(row, row.Off);
    }

    static void CheckBox(DrawingContext ctx, Rect box, bool on, IBrush accent, IBrush border)
    {
        if (!on)
        {
            ctx.DrawRectangle(null, new Pen(border, 1), box.Deflate(0.5), 2, 2);
            return;
        }
        ctx.DrawRectangle(accent, null, box, 2, 2);
        var tick = new Pen(Brushes.White, Math.Max(1.5, box.Width / 7), lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        ctx.DrawLine(tick, new Point(box.X + box.Width * 0.22, box.Y + box.Height * 0.52), new Point(box.X + box.Width * 0.42, box.Y + box.Height * 0.72));
        ctx.DrawLine(tick, new Point(box.X + box.Width * 0.42, box.Y + box.Height * 0.72), new Point(box.X + box.Width * 0.78, box.Y + box.Height * 0.3));
    }

    /// <summary>A row's title: the file, the charge's name and its measured charge mass in the charge unit, as the
    /// Measurements table shows it: "Payson ladder · 45.4 · 45.40 gr".</summary>
    internal static string Head(CalibrationRow row, UnitSet? units = null) =>
        $"{System.IO.Path.GetFileNameWithoutExtension(row.File)} · {row.Charge} · {ResultView.Charge(row.ChargeKg, units ?? UnitSet.Metric)}";

    /// <summary>A row's second line: measured → predicted velocity and pressure, the predicted pressure as a
    /// percent of the caliber's maximum, and the powder burnt at the muzzle.</summary>
    internal static string Detail(CalibrationRow row, CultureInfo c, UnitSet? units = null)
    {
        units ??= UnitSet.Metric;
        UnitDef v = units.Result(Quantity.Velocity), p = units.Result(Quantity.Pressure);
        string N(double? x, UnitDef? u = null) => x is { } d ? (u?.FromBase(d) ?? d).ToString("0", c) : "—";
        return string.Format(c, Strings.Get("Calibration_RowDetail"), N(row.MeasuredMs, v), N(row.PredictedMs, v), v.Label,
            N(row.MeasuredBar, p), N(row.PredictedBar, p), p.Label, N(row.PercentOfMax), N(row.BurnPercent));
    }

    static string[] Stats(DevStats? s) => s == null ? ["0", "—", "—", "—"] :
        [s.Count.ToString(CultureInfo.CurrentCulture), Pct(s.Average), Pct(s.Sd), Pct(s.Es)];

    /// <summary>The summary's columns at fixed places: label, n, avg, sd, es.</summary>
    static void Cols(DrawingContext ctx, double y, IBrush brush, params string[] cells)
    {
        double[] x = [Pad, Pad + 44 * F, Pad + 80 * F, Pad + 140 * F, Pad + 200 * F];
        for (int i = 0; i < cells.Length && i < x.Length; i++) Text(ctx, cells[i], x[i], y, brush);
    }

    static string Pct(double? v) => v is { } d ? d.ToString("+0.0%;-0.0%;0.0%", CultureInfo.CurrentCulture) : "—";

    /// <summary>A bar from the middle, clipped at ±25 %; past that the end is drawn square-on as a marker.</summary>
    static void Bar(DrawingContext ctx, double? dev, double mid, double barW, double y, IBrush brush)
    {
        if (dev is not { } d || !double.IsFinite(d)) return;
        var len = Math.Clamp(d / Range, -1, 1) * barW / 2;
        var rect = len >= 0 ? new Rect(mid, y, len, 6) : new Rect(mid + len, y, -len, 6);
        ctx.FillRectangle(brush, rect);
        if (Math.Abs(d) > Range) ctx.FillRectangle(brush, new Rect(len >= 0 ? rect.Right - 3 : rect.X, y - 2, 3, 10));
    }

    static FormattedText Format(string s, bool bold, IBrush? brush = null) =>
        new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default, FontStyle.Normal, bold ? FontWeight.Bold : FontWeight.Normal), Size, brush ?? Brushes.Black);

    static void Text(DrawingContext ctx, string s, double x, double y, IBrush brush, bool bold = false) =>
        ctx.DrawText(Format(s, bold, brush), new Point(x, y));
}
