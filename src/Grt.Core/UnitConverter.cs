// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text.RegularExpressions;

namespace Grt.Core;

/// <summary>GRT's Extras ▸ Unit converter (UnitConvWin): its nine unit groups in menu
/// order and its conversion. Numbers go through GRT's own expressions from its shared converter
/// (tools/re/convtable.py), so results match GRT to the last of its 14 decimals. Two GRT bugs are not copied:
/// mm³ → water multiplies by 1000 (here it divides), and eight mass pairs GRT has no row for (it showed the input
/// unchanged) convert through water at the grain H2O case volume's density (<see cref="UnitCatalog.GrainH2OPerCm3"/>).</summary>
public static class UnitConverter
{
    public const string Degree = "°";
    public const string Dms = "°'\"";
    public const int MinDecimals = 1, MaxDecimals = 14;

    const string H2O = "H2O";
    // GRT's fconsts
    const double GrainPerGram = 15.432358353, WaterGramPerCm3 = 0.997991, InchMm = 25.4, Inch2Mm2 = 645.16,
        Mm2Inch2 = 0.0015500031, Inch3Cm3 = 16.387064, Inch3Mm3 = 16387.064, M3Inch3 = 61023.74409,
        BarPsi = 14.503773773022, MsFts = 3.2808398950131, JFtlb = 0.73756214927727;
    const double GrainH2OPerCm3 = UnitCatalog.GrainH2OPerCm3;

    /// <summary>GRT's GetUnitFamily groups, in its From menu order: pressure, length, area, volume, mass (with the
    /// water units), temperature, velocity, energy, angle.</summary>
    public static IReadOnlyList<IReadOnlyList<string>> Families { get; } =
    [
        ["bar", "psi"],
        ["mm", "cm", "m", "in"],
        ["mm²", "cm²", "m²", "in²"],
        ["mm³", "cm³", "m³", "in³"],
        ["g", "kg", "grain", "grain H2O", "g H2O", "cm³ H2O", "in³ H2O"],
        ["°C", "°F"],
        ["m/s", "ft/s"],
        ["J", "ft-lb"],
        [Degree, Dms],
    ];

    /// <summary>The group <paramref name="unit"/> is in, or null.</summary>
    public static IReadOnlyList<string>? FamilyOf(string? unit) => Families.FirstOrDefault(f => f.Contains(unit ?? ""));

    /// <summary>The menu caption: GRT's, with grain shown as "gr" like every other grain in the app.</summary>
    public static string Label(string unit) => unit switch
    {
        "grain" => "gr",
        "grain H2O" => "gr H2O",
        Degree => "° (degree decimal)",
        Dms => "°'\" (degree h°m's\")",
        _ => unit,
    };

    /// <summary>The To unit for <paramref name="from"/>: <paramref name="to"/> while it is another unit of the same
    /// group, else the group's first other unit (GRT's To list only offers the From unit's group).</summary>
    public static string PickTo(string from, string to)
    {
        var family = FamilyOf(from) ?? throw new ArgumentException("unknown unit " + from, nameof(from));
        return to != from && family.Contains(to) ? to : family.First(u => u != from);
    }

    static readonly Dictionary<(string, string), Func<double, double>> Rows = BuildRows();

    static Dictionary<(string, string), Func<double, double>> BuildRows()
    {
        var rows = new Dictionary<(string, string), Func<double, double>>();
        void Add(string froms, string tos, Func<double, double> f)
        {
            foreach (var a in froms.Split('|'))
                foreach (var b in tos.Split('|'))
                    rows[(a, b)] = f;
        }
        Add("bar", "psi", x => x * BarPsi);
        Add("psi", "bar", x => x / BarPsi);

        Add("mm", "cm", x => x / 10.0);
        Add("mm", "m", x => x / 1000.0);
        Add("mm", "in", x => x / InchMm);
        Add("cm", "mm", x => x * 10.0);
        Add("cm", "m", x => x / 100.0);
        Add("cm", "in", x => x * 10.0 / InchMm);
        Add("m", "in", x => x * 1000.0 / InchMm);
        Add("m", "mm", x => x * 1000.0);
        Add("m", "cm", x => x * 100.0);
        Add("in", "mm", x => x * InchMm);
        Add("in", "cm", x => x * InchMm / 10.0);
        Add("in", "m", x => x * InchMm / 1000.0);

        Add("mm²", "cm²", x => x / 100.0);
        Add("mm²", "m²", x => x / 1000000.0);
        Add("mm²", "in²", x => x * Mm2Inch2);
        Add("cm²", "mm²", x => x * 100.0);
        Add("cm²", "m²", x => x / 10000.0);
        Add("cm²", "in²", x => x * 100.0 * Mm2Inch2);
        Add("m²", "mm²", x => x * 1000000.0);
        Add("m²", "cm²", x => x * 10000.0);
        Add("m²", "in²", x => x * 1000000.0 * Mm2Inch2);
        Add("in²", "mm²", x => x * Inch2Mm2);
        Add("in²", "cm²", x => x * Inch2Mm2 / 100.0);
        Add("in²", "m²", x => x * Inch2Mm2 / 1000000.0);

        Add("mm³", "cm³|cm³ H2O", x => x / 1000.0);
        Add("mm³", "m³", x => x / 1000000000.0);
        Add("mm³", "in³", x => x / Inch3Mm3);
        // GRT: (x * 1000) * …, a bug; 1000 mm³ is 1 cm³
        Add("mm³", "grain H2O", x => x / 1000.0 * GrainH2OPerCm3);
        Add("mm³", "g H2O", x => x / 1000.0 * WaterGramPerCm3);
        Add("cm³|cm³ H2O", "mm³", x => x * 1000.0);
        Add("cm³|cm³ H2O", "m³", x => x / 1000000.0);
        Add("cm³|cm³ H2O", "in³|in³ H2O", x => x / Inch3Cm3);
        Add("cm³|cm³ H2O", "grain H2O", x => x * GrainH2OPerCm3);
        Add("cm³|cm³ H2O", "g H2O", x => x * WaterGramPerCm3);
        Add("cm³|cm³ H2O", "kg H2O", x => x * WaterGramPerCm3 / 1000.0);
        Add("m³", "mm³", x => x * 1000000000.0);
        Add("m³", "cm³|cm³ H2O", x => x * 1000000.0);
        Add("m³", "in³|in³ H2O", x => x * M3Inch3);
        Add("m³", "grain H2O", x => x * 1000000.0 * GrainH2OPerCm3);
        Add("m³", "g H2O", x => x * 1000000.0 * WaterGramPerCm3);
        Add("m³", "kg H2O", x => x * 1000.0 * WaterGramPerCm3);
        Add("in³|in³ H2O", "mm³", x => x * Inch3Mm3);
        Add("in³|in³ H2O", "cm³|cm³ H2O", x => x * Inch3Cm3);
        Add("in³|in³ H2O", "m³", x => x / M3Inch3);
        Add("in³|in³ H2O", "grain H2O", x => x * Inch3Cm3 * GrainH2OPerCm3);
        Add("in³|in³ H2O", "g H2O", x => x * Inch3Cm3 * WaterGramPerCm3);
        Add("in³|in³ H2O", "kg H2O", x => x * Inch3Cm3 * WaterGramPerCm3 / 1000.0);

        Add("g H2O", "kg", x => x / 1000.0);
        Add("g H2O", "grain|grain H2O", x => x * GrainPerGram);
        Add("g H2O", "cm³|cm³ H2O", x => x / WaterGramPerCm3);
        Add("g H2O", "m³", x => x / WaterGramPerCm3 / 1000000.0);
        Add("g", "kg", x => x / 1000.0);
        Add("g", "grain|grain H2O", x => x * GrainPerGram);
        Add("kg", "g", x => x * 1000.0);
        Add("kg", "grain", x => x * 1000.0 * GrainPerGram);
        Add("grain", "g", x => x / GrainPerGram);
        Add("grain", "kg", x => x / GrainPerGram / 1000.0);
        Add("grain", "cm³ H2O", x => x / GrainH2OPerCm3);
        Add("grain", "in³ H2O", x => x / GrainH2OPerCm3 / Inch3Cm3);
        Add("grain H2O", "g|g H2O", x => x / GrainPerGram);
        Add("grain H2O", "cm³|cm³ H2O", x => x / GrainH2OPerCm3);
        Add("grain H2O", "in³|in³ H2O", x => x / GrainH2OPerCm3 / Inch3Cm3);
        Add("grain H2O", "m³", x => x / GrainH2OPerCm3 / 1000000.0);

        Add("°C", "°F", x => x * 1.8 + 32.0);
        Add("°F", "°C", x => (x - 32.0) / 1.8);
        Add("m/s", "ft/s", x => x * MsFts);
        Add("ft/s", "m/s", x => x / MsFts);
        Add("J", "ft-lb", x => x * JFtlb);
        Add("ft-lb", "J", x => x / JFtlb);
        return rows;
    }

    /// <summary>One unit of water mass in grains, for the pairs GRT has no row for (cm³ at the grain H2O case
    /// volume's density); null when <paramref name="unit"/> is not a water unit.</summary>
    static double? WaterGrains(string unit) => unit switch
    {
        "grain H2O" => 1,
        "g H2O" => GrainPerGram,
        "kg H2O" => 1000.0 * GrainPerGram,
        "cm³ H2O" => GrainH2OPerCm3,
        "in³ H2O" => Inch3Cm3 * GrainH2OPerCm3,
        _ => null,
    };

    static string? SecondWord(string unit) => unit.Split(' ') is { Length: > 1 } w ? w[1] : null;

    /// <summary><paramref name="x"/> in <paramref name="from"/> as <paramref name="to"/>. A pair with no row of its
    /// own goes through GRT's H2O rule: a plain unit against a water unit is taken as water (g → cm³ H2O is
    /// g H2O → cm³ H2O). A pair with no conversion gives <paramref name="x"/> back, as GRT.</summary>
    public static double Convert(double x, string from, string to)
    {
        if (from == to) return x;
        // the volume → water rows (mm³ → grain H2O) are not mass pairs; GRT's window never offers them
        if (Rows.TryGetValue((from, to), out var row)) return row(x);
        if (SecondWord(from) == H2O && SecondWord(to) == null) to += " " + H2O;
        else if (SecondWord(to) == H2O && SecondWord(from) == null) from += " " + H2O;
        if (from == to) return x;
        if (Rows.TryGetValue((from, to), out row)) return row(x);
        if (WaterGrains(from) is { } a && WaterGrains(to) is { } b) return x * a / b;
        return x;
    }

    /// <summary>What GRT's ConvertValue puts in the other box for <paramref name="text"/>: the number with exactly
    /// <paramref name="decimals"/> places (1..14), junk counting as 0. Decimal degrees ↔ D°M'S" go through the
    /// angle helpers; any other angle pair copies the text.</summary>
    public static string Convert(string text, string from, string to, int decimals)
    {
        decimals = Math.Clamp(decimals, MinDecimals, MaxDecimals);
        if (from == Degree && to == Dms) return ToDms(Val(text), decimals);
        if (from == Dms && to == Degree) return Format(FromDms(text), decimals);
        if (from is Degree or Dms && to is Degree or Dms) return text;
        return Format(Convert(Val(text), from, to), decimals);
    }

    static readonly Regex Number = new(@"^[+-]?(\d+\.?\d*|\.\d+)([eE][+-]?\d+)?", RegexOptions.CultureInvariant);

    /// <summary>GRT's locale-tolerant Val: ',' counts as '.', the leading number is read and the rest ignored, junk is 0.</summary>
    public static double Val(string? text)
    {
        var m = Number.Match((text ?? "").Trim().Replace(',', '.'));
        return m.Success && double.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)
            && double.IsFinite(v) ? v : 0;
    }

    /// <summary>GRT's Format(r, "-#.000…"): <paramref name="decimals"/> places, zero-padded, '.' as the point, halves
    /// rounded away from zero; a value that rounds to zero has no minus sign.</summary>
    public static string Format(double v, int decimals)
    {
        decimals = Math.Clamp(decimals, MinDecimals, MaxDecimals);
        var s = Math.Round(v, decimals, MidpointRounding.AwayFromZero).ToString("F" + decimals, CultureInfo.InvariantCulture);
        return s.StartsWith('-') && s.Skip(1).All(c => c is '0' or '.') ? s[1..] : s;
    }

    /// <summary>Decimal degrees as D°M'S", the seconds rounded to <paramref name="decimals"/> places with trailing
    /// zeros dropped (GRT's format is not known in detail).</summary>
    public static string ToDms(double degrees, int decimals)
    {
        var sign = degrees < 0 ? "-" : "";
        double total = Math.Round(Math.Abs(degrees) * 3600, Math.Clamp(decimals, MinDecimals, MaxDecimals));
        double d = Math.Floor(total / 3600), m = Math.Floor((total - d * 3600) / 60);
        double s = Math.Round(total - d * 3600 - m * 60, decimals);
        if (d == 0 && m == 0 && s == 0) sign = "";
        var fmt = "0." + new string('#', decimals);
        return $"{sign}{d.ToString("0", CultureInfo.InvariantCulture)}°{m.ToString("0", CultureInfo.InvariantCulture)}'{s.ToString(fmt, CultureInfo.InvariantCulture)}\"";
    }

    static readonly Regex DmsPart = new(@"\d+(?:[.,]\d+)?|[.,]\d+", RegexOptions.CultureInvariant);

    /// <summary>D°M'S" as decimal degrees: up to three numbers with any marks between them, a leading '-' for
    /// negative; nothing readable is 0.</summary>
    public static double FromDms(string? text)
    {
        var t = (text ?? "").Trim();
        var parts = DmsPart.Matches(t).Take(3).Select(p => Val(p.Value)).ToList();
        double v = 0, scale = 1;
        foreach (var p in parts)
        {
            v += p / scale;
            scale *= 60;
        }
        return t.StartsWith('-') ? -v : v;
    }
}

/// <summary>The unit converter's last state, kept in the session (GRT's UnitConvSrcUnit / UnitConvDstUnit /
/// UnitConvSrcValue / UnitConvDstValue / UnitConvMaxDecimals prefs). The defaults are Gordon's cfg pair
/// (1 grain → g) at 5 decimals; GRT's own first-run values are not known.</summary>
public sealed record UnitConverterState(string From, string To, string FromValue, string ToValue, int Decimals)
{
    public static readonly UnitConverterState Default = new("grain", "g", "1", "0.06480", 5);

    /// <summary>Usable as it is: an unknown From unit gives the defaults; To is a unit of From's group other than
    /// From; Decimals 1..14; missing values are empty.</summary>
    public UnitConverterState Checked()
    {
        if (UnitConverter.FamilyOf(From) == null) return Default;
        return this with
        {
            To = UnitConverter.PickTo(From, To ?? ""),
            Decimals = Math.Clamp(Decimals, UnitConverter.MinDecimals, UnitConverter.MaxDecimals),
            FromValue = FromValue ?? "",
            ToValue = ToValue ?? "",
        };
    }
}
