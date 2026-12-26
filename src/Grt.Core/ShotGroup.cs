// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text.RegularExpressions;

namespace Grt.Core;

/// <summary>A shot on the picture (GRT's &lt;point&gt;): X and Y normalized to the picture size (0..1). The point of
/// aim is a point with PointOfAim set; flyers are left out of the group analysis. Score is GRT's popup text ("" = no
/// scoring, "0" = miss, "1".."10", "10X").</summary>
public sealed record ShotPoint(double X, double Y)
{
    public bool Flyer { get; init; }
    public string Score { get; init; } = "";
    public string ForeColor { get; init; } = ShotGroup.DefaultColor;
    public bool PointOfAim { get; init; }
    public string Caption { get; init; } = "";
}

/// <summary>A note box on the picture (GRT's &lt;note&gt;): position and size normalized to the picture; Text may hold
/// ~~Group.…~~ pragmas.</summary>
public sealed record ShotNote(double X, double Y, double W, double H)
{
    public int Border { get; init; } = 1;
    public string BorderColor { get; init; } = "#ffffff";
    public string ForeColor { get; init; } = "#ffffff";
    public string BackColor { get; init; } = ShotGroup.NoteColor;
    public string Text { get; init; } = "";
    public double TextSize { get; init; } = 12;
    public string TextFont { get; init; } = "System";
    public double Alpha { get; init; } = 0.8;
}

/// <summary>A shot group (GRT's &lt;group&gt;): its shots, notes and what is drawn. Defaults as GRT's sample.</summary>
public sealed record ShotGroup(string Name)
{
    /// <summary>The dark preset's color_shotgroup_group_default, _poa_default, _group_flyer, _es, _sd1, _oscillation,
    /// _note_bg and _bg.</summary>
    public const string DefaultColor = "#5fd068", PoaColor = "#ff7ad9", FlyerColor = "#ff6b66", EsColor = "#ffd23f",
        SdColor = "#cfd5dc", OscillationColor = "#7fd6f5", NoteColor = "#2f5fb3", FieldColor = "#20252c";

    public string Color { get; init; } = DefaultColor;
    public string ForeColor { get; init; } = "#000000";
    public bool Expanded { get; init; } = true;
    public bool ExpandedNotes { get; init; }
    public bool ExpandedOptions { get; init; }
    public bool ShowInReport { get; init; } = true;
    public bool ShowPoa { get; init; } = true;
    public bool ShowSd1 { get; init; } = true;
    public bool ShowSd2 { get; init; }
    public bool ShowSd3 { get; init; }
    public bool ShowEs { get; init; } = true;
    public bool ShowStatsText { get; init; } = true;
    public bool ShowOscillationTendency { get; init; }
    public bool ShowFlyerTendency { get; init; }
    public bool ShowSizeRect { get; init; } = true;
    public bool ShowPointCaption { get; init; } = true;
    /// <summary>Top-left of the stats box, normalized to the picture.</summary>
    public double StatsTextLeft { get; init; } = 0.6;
    public double StatsTextTop { get; init; } = 0.1;
    public IReadOnlyList<ShotPoint> Points { get; init; } = [];
    public IReadOnlyList<ShotNote> Notes { get; init; } = [];
    /// <summary>The group's own scale; null = the sheet's.</summary>
    public ShotReference? Reference { get; init; }

    /// <summary>The point of aim, if one is set (GRT keeps one per group).</summary>
    public ShotPoint? Poa => Points.FirstOrDefault(p => p.PointOfAim);

    /// <summary>The shots that count: neither flyer nor point of aim.</summary>
    public IEnumerable<ShotPoint> Hits => Points.Where(p => !p.Flyer && !p.PointOfAim);
}

/// <summary>A scale on the picture: two points normalized to the picture (0..1) and the real distance between them.</summary>
public sealed record ShotReference(double X1, double Y1, double X2, double Y2, double DistanceMm)
{
    /// <summary>A distance or two different points; false for a blank one.</summary>
    public bool IsSet => DistanceMm > 0 || X1 != X2 || Y1 != Y2;

    /// <summary>A distance and a span: it gives a scale.</summary>
    public bool IsComplete => DistanceMm > 0 && (X1 != X2 || Y1 != Y2);

    /// <summary>Pixel2Millimeter's scale: the distance over the points' span in picture pixels; 0 without a picture, a
    /// distance or a span.</summary>
    public double MmPerPixel(ShotGroupPicture? p)
    {
        if (p is null || DistanceMm <= 0) return 0;
        var span = Math.Sqrt(Math.Pow((X2 - X1) * p.Width, 2) + Math.Pow((Y2 - Y1) * p.Height, 2));
        return span > 0 ? DistanceMm / span : 0;
    }
}

/// <summary>The picture (GRT's &lt;picture&gt;): the original file's bytes, its name, type and size in pixels.</summary>
public sealed record ShotGroupPicture(string Name, string Type, int Width, int Height, byte[] Data);

/// <summary>One shot group sheet (GRT's &lt;shotgroup&gt;, one tab): the picture, its scale and the groups. Distances
/// are metric as in the file: RefDistanceMm is the real distance between the two reference points, ShootDistanceM
/// the distance to the target.</summary>
public sealed record ShotGroupSheet(string Title)
{
    public bool HasFocus { get; init; } = true;
    public double Zoom { get; init; } = 1;
    public double ScrollX { get; init; }
    public double ScrollY { get; init; }
    public double Ref1X { get; init; }
    public double Ref1Y { get; init; }
    public double Ref2X { get; init; }
    public double Ref2Y { get; init; }
    public double RefDistanceMm { get; init; }
    public double ShootDistanceM { get; init; } = 100;
    /// <summary>Point diameter on the picture in mm (help: the projectile diameter).</summary>
    public double PointSize { get; init; } = 6.5;
    public double StatisticSize { get; init; } = 1;
    public double DarkenImageAlpha { get; init; }
    public bool ShowQuickHelp { get; init; } = true;
    public ShotGroupPicture? Picture { get; init; }
    public IReadOnlyList<ShotGroup> Groups { get; init; } = [];

    /// <summary>The sheet's reference (GRT's refPoint*/refDistance): the first group's, and the scale of a group without
    /// its own.</summary>
    public ShotReference Reference => new(Ref1X, Ref1Y, Ref2X, Ref2Y, RefDistanceMm);

    /// <summary>The reference a group measures with: its own, else (none, or a blank one) the sheet's.</summary>
    public ShotReference ReferenceOf(ShotGroup? g) => g?.Reference is { IsSet: true } r ? r : Reference;

    /// <summary>The group has no scale of its own: none, a blank one or the same as the sheet's.</summary>
    public bool SharesReference(ShotGroup g) => ReferenceOf(g) == Reference;

    /// <summary>The sheet's reference becomes r, for the group at index and every group sharing it; groups with a
    /// scale of their own keep it.</summary>
    public ShotGroupSheet WithSharedReference(int index, ShotReference r) => WithSheetReference(r) with
    {
        Groups = Groups.Select((g, i) => i == index || SharesReference(g) ? g with { Reference = r } : g).ToList(),
    };

    public double MmPerPixel => Reference.MmPerPixel(Picture);

    public double MmPerPixelOf(ShotGroup? g) => ReferenceOf(g).MmPerPixel(Picture);

    /// <summary>The group at index gets r; the first group's is also the sheet's. Without that group, only the sheet's.</summary>
    public ShotGroupSheet WithReference(int index, ShotReference r)
    {
        var s = index <= 0 || index >= Groups.Count ? WithSheetReference(r) : this;
        return index >= 0 && index < Groups.Count
            ? s with { Groups = Groups.Select((g, i) => i == index ? g with { Reference = r } : g).ToList() }
            : s;
    }

    ShotGroupSheet WithSheetReference(ShotReference r) =>
        this with { Ref1X = r.X1, Ref1Y = r.Y1, Ref2X = r.X2, Ref2Y = r.Y2, RefDistanceMm = r.DistanceMm };
}

/// <summary>GRT's Millimeter2MIL / MIL2MOA: mil = mm / distance in m; true MOA = mil × 3.4377467707849.</summary>
public static class ShotGroupUnits
{
    public const double MoaPerMil = 3.4377467707849;

    public static double Mil(double mm, double distanceM) => distanceM > 0 ? mm / distanceM : 0;

    public static double Moa(double mm, double distanceM) => Mil(mm, distanceM) * MoaPerMil;

    public static string MilText(double mm, double distanceM) =>
        Mil(mm, distanceM).ToString("0.000", CultureInfo.InvariantCulture) + " MIL";

    public static string MoaText(double mm, double distanceM) =>
        Moa(mm, distanceM).ToString("0.000", CultureInfo.InvariantCulture) + " MOA";
}

/// <summary>GRT's ComputeScore: every point whose score is ≥ 1 adds it to the total and 10 to the maximum; "10X" also
/// counts an X.</summary>
public sealed record ShotGroupScore(int Total, int Max, int X)
{
    public bool Any => Max > 0;

    public static ShotGroupScore Of(ShotGroup g)
    {
        int total = 0, max = 0, x = 0;
        foreach (var p in g.Points)
        {
            var v = Val(p.Score);
            if (v < 1) continue;
            total += v;
            max += 10;
            if (p.Score == "10X") x++;
        }
        return new(total, max, x);
    }

    /// <summary>Xojo's Val: the leading number, 0 when none.</summary>
    static int Val(string s)
    {
        var m = Regex.Match(s.Trim(), @"^\d+");
        return m.Success && int.TryParse(m.Value, CultureInfo.InvariantCulture, out var v) ? v : 0;
    }
}

/// <summary>Render_Points_Analyse for one group; positions in picture pixels, sizes in
/// pixels and in mm (0 without a reference distance). Flyers and the point of aim are left out.</summary>
public sealed record ShotGroupStats(
    IReadOnlyList<(double X, double Y)> Hits, double CenterX, double CenterY, double MmPerPixel,
    double SdPx, double EsPx, int EsA, int EsB, double MinPx, double MeanPx, double WidthPx, double HeightPx,
    double MinX, double MinY, double MeanRadiusPx, (double X, double Y)? PoaPx)
{
    public int Count => Hits.Count;
    public double SdMm => SdPx * MmPerPixel;
    public double EsMm => EsPx * MmPerPixel;
    public double MinMm => MinPx * MmPerPixel;
    public double MeanMm => MeanPx * MmPerPixel;
    public double WidthMm => WidthPx * MmPerPixel;
    public double HeightMm => HeightPx * MmPerPixel;
    public double? PoaHorizontalMm => PoaPx is { } p ? Math.Abs(p.X - CenterX) * MmPerPixel : null;
    public double? PoaVerticalMm => PoaPx is { } p ? Math.Abs(p.Y - CenterY) * MmPerPixel : null;

    /// <summary>The group's statistics, or null when the sheet has no picture or the group no hit.</summary>
    public static ShotGroupStats? Of(ShotGroupSheet sheet, ShotGroup g)
    {
        if (sheet.Picture is not { } pic) return null;
        var hits = g.Hits.Select(p => (X: p.X * pic.Width, Y: p.Y * pic.Height)).ToList();
        if (hits.Count == 0) return null;
        var n = hits.Count;

        // weighted center: start at the mean, pull towards each hit by (1 − d/dmax)/2 (FIR)
        double cx = hits.Average(h => h.X), cy = hits.Average(h => h.Y);
        var d = hits.Select(h => Dist(h, (cx, cy))).ToList();
        var dmax = d.Max();
        if (dmax > 0)
            for (var i = 0; i < n; i++)
            {
                var w = (1 - d[i] / dmax) / 2;
                cx = w * hits[i].X + (1 - w) * cx;
                cy = w * hits[i].Y + (1 - w) * cy;
            }

        var r = hits.Select(h => Dist(h, (cx, cy))).ToList();
        var rMean = r.Average();
        var sd = n > 1 ? Math.Sqrt(r.Sum(x => (x - rMean) * (x - rMean)) / (n - 1)) : 0;

        double es = 0, min = double.MaxValue, sum = 0;
        int a = 0, b = 0, pairs = 0;
        for (var i = 0; i < n; i++)
            for (var j = i + 1; j < n; j++)
            {
                var dij = Dist(hits[i], hits[j]);
                if (dij > es) (es, a, b) = (dij, i, j);
                min = Math.Min(min, dij);
                sum += dij;
                pairs++;
            }
        if (pairs == 0) min = 0;

        double minX = hits.Min(h => h.X), minY = hits.Min(h => h.Y);
        var poa = g.Poa is { } q ? (q.X * pic.Width, q.Y * pic.Height) : ((double, double)?)null;
        return new(hits, cx, cy, sheet.MmPerPixelOf(g), sd, es, a, b, min, pairs > 0 ? sum / pairs : 0,
            hits.Max(h => h.X) - minX, hits.Max(h => h.Y) - minY, minX, minY, rMean, poa);
    }

    static double Dist((double X, double Y) a, (double X, double Y) b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));

    /// <summary>The note pragmas PragmaValue knows.</summary>
    public static readonly IReadOnlyList<string> PragmaNames =
    [
        "~~Group.Name~~", "~~Group.Distance~~", "~~Group.ES~~", "~~Group.ESMOA~~", "~~Group.ESMIL~~",
        "~~Group.SD~~", "~~Group.SDMOA~~", "~~Group.SDMIL~~", "~~Group.Minimum~~", "~~Group.MinimumMOA~~",
        "~~Group.MinimumMIL~~", "~~Group.Mean~~", "~~Group.MeanMOA~~", "~~Group.MeanMIL~~", "~~Group.Width~~",
        "~~Group.Height~~",
    ];

    /// <summary>A note's text with its ~~Group.…~~ pragmas replaced (unknown ones kept); values "-" without
    /// statistics. Lengths in mm and the distance in m, or inches and yards when imperial.</summary>
    public static string Pragmas(string text, ShotGroupSheet sheet, ShotGroup g, ShotGroupStats? st, bool imperial = false)
    {
        var dist = sheet.ShootDistanceM;
        string Len(double mm) => imperial
            ? (mm / 25.4).ToString("0.000", CultureInfo.InvariantCulture) + " in"
            : mm.ToString("0.00", CultureInfo.InvariantCulture) + " mm";
        string Value(string key, Func<ShotGroupStats, double> mm) => (key.EndsWith("MOA"), key.EndsWith("MIL")) switch
        {
            _ when st is null => "-",
            (true, _) => ShotGroupUnits.MoaText(mm(st), dist),
            (_, true) => ShotGroupUnits.MilText(mm(st), dist),
            _ => Len(mm(st)),
        };
        return Regex.Replace(text, @"~~Group\.(\w+)~~", m =>
        {
            var key = m.Groups[1].Value;
            var stem = key.EndsWith("MOA") || key.EndsWith("MIL") ? key[..^3] : key;
            Func<ShotGroupStats, double>? mm = stem switch
            {
                "ES" => s => s.EsMm,
                "SD" => s => s.SdMm,
                "Minimum" => s => s.MinMm,
                "Mean" => s => s.MeanMm,
                "Width" when key == stem => s => s.WidthMm,
                "Height" when key == stem => s => s.HeightMm,
                _ => null,
            };
            return key switch
            {
                "Name" => g.Name,
                "Distance" => imperial
                    ? (dist / Grt.Engine.Units.Yard).ToString("0.#", CultureInfo.InvariantCulture) + " yd"
                    : dist.ToString("0.#", CultureInfo.InvariantCulture) + " m",
                _ when mm is not null => Value(key, mm),
                _ => m.Value,
            };
        });
    }
}
