// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Grt.Engine;

namespace Grt.Core;

/// <summary>The burn rate chart's three sorts, as GRT's buttons push them (SortMode 0, 1, 2).</summary>
public enum BurnRateSort { Combined, Progressivity, Brisance }

/// <summary>One propellant of the chart with its GRT factors: brisance Br, progressivity Bp and the combined Brp.</summary>
public sealed record BurnRatePropellant(string Maker, string Name, string LotId, double Br, double Bp, double Brp)
{
    public double Value(BurnRateSort sort) => sort switch
    {
        BurnRateSort.Progressivity => Bp,
        BurnRateSort.Brisance => Br,
        _ => Brp,
    };
}

/// <summary>A filled cell: the propellant's name (bold in the chart) over "[lot]".</summary>
public sealed record BurnRateCell(string Name, string Lot);

/// <summary>One row: the left column's value (four decimals) and one cell per maker column, null when empty.</summary>
public sealed record BurnRateRow(string Value, IReadOnlyList<BurnRateCell?> Cells);

/// <summary>The chart: the left column's header ("Brp", "Bp" or "Br"), the maker columns and the rows, highest first.</summary>
public sealed record BurnRateTable(string Header, IReadOnlyList<string> Makers, IReadOnlyList<BurnRateRow> Rows);

/// <summary>GRT's Extras ▸ Propellant burn rate chart (BurnRateChartWin / InnerBallistikBurnRateChart): every
/// propellant of the DB in one table, a column per maker, sorted by one of GRT's factors
/// (InnerBallistikPropellant.Factor*), rows shaded fast (red) → mid (yellow) → slow (green).</summary>
public static class BurnRateChart
{
    /// <summary>The columns read from the DB and the user's file.</summary>
    static readonly string[] Columns = ["mname", "pname", "lotid", "Br", "Bp", "Brp", "Ba", "Qex", "k", "a0", "z1"];

    /// <summary>GRT's phiProg: (1 + a0·z)^0.3571, 1 when a0 = 0.</summary>
    public static double Phi(double a0, double z) => a0 == 0 ? 1 : Math.Pow(1 + a0 * z, 0.3571);

    /// <summary>GRT's FactorBrisance: Round(sqrt(2(k−1)·(Qex·Ba)²) / 10000, 4), Qex in kJ/kg.</summary>
    public static double Brisance(double k, double qex, double ba) =>
        Round(Math.Sqrt(2 * (k - 1) * Math.Pow(qex * ba, 2)) / 10000);

    /// <summary>GRT's FactorProgressivity: Round(sqrt(2(k−1)·(Qex·Ba·φ(z1))²) / 10000, 4).</summary>
    public static double Progressivity(double k, double qex, double ba, double a0, double z1) =>
        Round(Math.Sqrt(2 * (k - 1) * Math.Pow(qex * ba * Phi(a0, z1), 2)) / 10000);

    /// <summary>GRT's FactorBrisanceProgressivity: the quadratic mean Round(sqrt((Br² + Bp²)/2), 4).</summary>
    public static double Combined(double br, double bp) => Round(Math.Sqrt((br * br + bp * bp) / 2));

    static double Round(double v) => double.IsFinite(v) ? Math.Round(v, 4, MidpointRounding.AwayFromZero) : 0;

    /// <summary>A propellant from a DB row or user entry; null when it is hidden. The stored Br/Bp/Brp are used as GRT
    /// does; a blank one (a user entry GRT never saved) comes from the formulas.</summary>
    public static BurnRatePropellant? FromColumns(Func<string, string?> get)
    {
        if (string.Equals((get("mode") ?? "").Trim(), "hidden", StringComparison.OrdinalIgnoreCase)) return null;
        string Text(string c) => (get(c) ?? "").Trim();
        double Num(string c) =>
            double.TryParse(Text(c), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : GrtLoad.Val(Text(c));
        double Stored(string c, Func<double> formula) => Text(c).Length > 0 ? Num(c) : formula();

        var br = Stored("Br", () => Brisance(Num("k"), Num("Qex"), Num("Ba")));
        var bp = Stored("Bp", () => Progressivity(Num("k"), Num("Qex"), Num("Ba"), Num("a0"), Num("z1")));
        return new(Text("mname"), Text("pname"), Text("lotid"), br, bp, Stored("Brp", () => Combined(br, bp)));
    }

    /// <summary>The chart's propellants: GRT's DB (id order), then the user's own (file order); hidden ones left out.
    /// A user file that can't be read adds nothing.</summary>
    public static IReadOnlyList<BurnRatePropellant> Load(ReloadingDb db, UserDb? user)
    {
        var list = db.PropellantRows(Columns)
            .Select(r => FromColumns(c => r.TryGetValue(c, out var v) ? v : null))
            .OfType<BurnRatePropellant>().ToList();
        if (user != null && user.Error("propellant") == null)
            list.AddRange(user.Entries("propellant").Select(e => FromColumns(e.Get)).OfType<BurnRatePropellant>());
        return list;
    }

    /// <summary>One column per maker, makers differing only in case together (the first spelling), Z → A ignoring
    /// case as GRT's screenshot has them (its order comes from a Dictionary; the exact rule is unknown).</summary>
    public static IReadOnlyList<string> Makers(IEnumerable<BurnRatePropellant> propellants) =>
        propellants.Select(p => p.Maker).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(m => m, StringComparer.OrdinalIgnoreCase).ToList();

    public static string Header(BurnRateSort sort) => sort switch
    {
        BurnRateSort.Progressivity => "Bp",
        BurnRateSort.Brisance => "Br",
        _ => "Brp",
    };

    /// <summary>GRT's ChartUpdate: the propellants by the sort's factor, highest first (equal ones in the given
    /// order). A propellant joins the previous row when its maker differs from the previous propellant's and its
    /// value is the same to three decimals (and its cell there is free); otherwise it starts a row, which shows its
    /// value to four decimals.</summary>
    public static BurnRateTable Build(IReadOnlyList<BurnRatePropellant> propellants, BurnRateSort sort)
    {
        var makers = Makers(propellants);
        var column = makers.Select((m, i) => (m, i)).ToDictionary(x => x.m, x => x.i, StringComparer.OrdinalIgnoreCase);
        var rows = new List<(string Value, BurnRateCell?[] Cells)>();
        int prevColumn = -1;
        string? prevValue = null;
        foreach (var p in propellants.OrderByDescending(p => p.Value(sort)))
        {
            var value = p.Value(sort);
            var three = value.ToString("0.000", CultureInfo.InvariantCulture);
            int col = column[p.Maker];
            var cell = new BurnRateCell(p.Name, $"[{p.LotId}]");
            if (rows.Count > 0 && col != prevColumn && three == prevValue && rows[^1].Cells[col] == null)
                rows[^1].Cells[col] = cell;
            else
            {
                var cells = new BurnRateCell?[makers.Count];
                cells[col] = cell;
                rows.Add((value.ToString("0.0000", CultureInfo.InvariantCulture), cells));
            }
            prevColumn = col;
            prevValue = three;
        }
        return new(Header(sort), makers, rows.Select(r => new BurnRateRow(r.Value, r.Cells)).ToList());
    }

    /// <summary>GRT's row colors (#rrggbb): the row count rounded up to even, the first half blended fast → mid, the
    /// second half mid → slow, so the top row is fast and the last of an even count slow.</summary>
    public static IReadOnlyList<string> Shades(int rows, string fast, string mid, string slow)
    {
        int half = (rows + rows % 2) / 2;
        var list = new List<string>(rows);
        for (int i = 0; i < rows; i++)
        {
            double t(int j) => half > 1 ? (double)j / (half - 1) : i < half ? 0 : 1;
            list.Add(i < half ? Blend(fast, mid, t(i)) : Blend(mid, slow, t(i - half)));
        }
        return list;
    }

    static string Blend(string a, string b, double t)
    {
        int Channel(string hex, int at) => int.Parse(hex.AsSpan(1 + at * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        int Mix(int at) => (int)Math.Round(Channel(a, at) + (Channel(b, at) - Channel(a, at)) * t, MidpointRounding.AwayFromZero);
        return $"#{Mix(0):x2}{Mix(1):x2}{Mix(2):x2}";
    }
}
