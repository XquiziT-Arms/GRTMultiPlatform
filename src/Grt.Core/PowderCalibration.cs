// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Grt.Engine;

namespace Grt.Core;

/// <summary>A powder by maker and name (the load's mname/pname), trimmed and compared ignoring case.</summary>
public sealed record PowderName
{
    public PowderName(string maker, string name) { Maker = maker.Trim(); Name = name.Trim(); }

    public string Maker { get; }
    public string Name { get; }

    public bool Equals(PowderName? other) => other is not null
        && string.Equals(Maker, other.Maker, StringComparison.OrdinalIgnoreCase)
        && string.Equals(Name, other.Name, StringComparison.OrdinalIgnoreCase);

    public override int GetHashCode() => HashCode.Combine(
        StringComparer.OrdinalIgnoreCase.GetHashCode(Maker), StringComparer.OrdinalIgnoreCase.GetHashCode(Name));

    public override string ToString() => $"{Maker} {Name}".Trim();
}

/// <summary>The powder being calibrated: a detached copy of a load's &lt;propellant&gt; section. Values are numbers as
/// stored in the file (Ba, a0, z1, z2 have no unit).</summary>
public sealed record PowderModel(XElement Propellant)
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Inputs that stay the target load's own when the model is put in: GRT's MenuFileSaveInAll keeps the
    /// charge and ladder; GMP also keeps the pictures and its own propellant fields (primer, brass).</summary>
    static readonly string[] Kept = ["mc", "laddercnt", "laddermc", "laddersteps", "imageUuid", "imageDetailUuid", .. GmpFields.In("propellant").Where(n => n != "pn")];   // pn belongs to the powder, so it goes with the model

    public PowderName Key => new(Text("mname"), Text("pname"));

    public double Get(string name) => name == "pn" && GrtLoad.Val(Text(name)) <= 0 ? 1 : GrtLoad.Val(Text(name));   // pn: none = 1

    /// <summary>A copy with <paramref name="name"/> set to <paramref name="value"/>.</summary>
    public PowderModel With(string name, double value)
    {
        var copy = new XElement(Propellant);
        if (Input(copy, name) is { } input) input.SetAttributeValue("value", value.ToString("R", Inv));
        else copy.Add(new XElement("input", new XAttribute("name", name), new XAttribute("value", value.ToString("R", Inv)),
            new XAttribute("unit", ""), new XAttribute("type", "decimal"), new XAttribute("descr", "")));
        return new(copy);
    }

    public static PowderModel From(XDocument load) =>
        new(new XElement(Section(load) ?? throw new InvalidDataException("The load has no propellant.")));

    /// <summary>A copy of <paramref name="load"/> with the model's propellant, keeping the load's charge, ladder and
    /// pictures, and with <paramref name="keepTemperature"/> its powder temperature (pt) too: the offsets run each
    /// file at the temperature it was measured at.</summary>
    public XDocument ApplyTo(XDocument load, bool keepTemperature = false)
    {
        var copy = new XDocument(load);
        var own = Section(copy) ?? throw new InvalidDataException("The load has no propellant.");
        var merged = new XElement(Propellant);
        foreach (var name in keepTemperature ? [.. Kept, "pt"] : Kept)
        {
            Input(merged, name)?.Remove();
            if (Input(own, name) is { } keep) merged.Add(new XElement(keep));
        }
        // the ladder's custom steps: GRT saves them as a <laddersteps> element inside <propellant>, so they
        // stay the target's like laddercnt and laddermc; none in the target means "Automatically"
        merged.Elements().Where(e => IsLadderSteps(e.Name.LocalName)).Remove();
        merged.Add(own.Elements().Where(e => IsLadderSteps(e.Name.LocalName)).Select(e => new XElement(e)));
        own.ReplaceWith(merged);
        return copy;
    }

    /// <summary>The input's value as written ("" when missing).</summary>
    public string Text(string name) => (string?)Input(Propellant, name)?.Attribute("value") is { } v ? Uri.UnescapeDataString(v) : "";

    static bool IsLadderSteps(string name) => name.Equals("laddersteps", StringComparison.OrdinalIgnoreCase);

    static XElement? Section(XDocument load) => load.Descendants("propellant").FirstOrDefault();

    static XElement? Input(XElement section, string name) => section.Elements("input")
        .FirstOrDefault(e => string.Equals((string?)e.Attribute("name"), name, StringComparison.OrdinalIgnoreCase));
}

/// <summary>A measured charge: mass in kg, average of the included velocities in m/s, and of the included pressures
/// above 0 in bar (null when none was measured). <see cref="Off"/>: unticked in the offsets list, so it
/// is still run and shown but left out of the stats and the fit.</summary>
public sealed record CalibrationCharge(string Name, double ChargeKg, double VelocityMs, double? PressureBar)
{
    public bool Off { get; init; }
}

/// <summary>A load file read for calibration: its XML, powder and usable measured charges. <see cref="Duplicates"/>:
/// charges left out because an earlier tab of the file has the same charge (trace charges copied
/// into a chronograph tab with the trace tab kept counted twice).</summary>
public sealed record CalibrationFile(string Path, XDocument Load, PowderName Powder, IReadOnlyList<CalibrationCharge> Charges)
{
    public int Duplicates { get; init; }
}

/// <summary>One charge against the model. Deviations are 1 − measured ÷ predicted (GRT); predicted values are null when
/// the run failed. PercentOfMax is the predicted pressure as a percent of the caliber's maximum; BurnPercent the powder
/// burnt at the muzzle, as the results pane shows it.</summary>
public sealed record CalibrationRow(string File, string Charge, double ChargeKg, double MeasuredMs, double? PredictedMs,
    double? VmaxDev, double? MeasuredBar, double? PredictedBar, double? PmaxDev, double? PercentOfMax, double? BurnPercent,
    double? LoadRatio = null)
{
    public bool Failed => PredictedMs is null;

    /// <summary>The file's full path and the charge's place in its file's charges: which charge the row is.</summary>
    public string Path { get; init; } = "";
    public int ChargeIndex { get; init; }

    /// <summary>Unticked: shown, but left out of the stats and the fit's score.</summary>
    public bool Off { get; init; }
}

/// <summary>Count, average, sample SD (0 under 2 values) and ES (max − min) of a list of deviations.</summary>
public sealed record DevStats(int Count, double Average, double Sd, double Es)
{
    public static DevStats? Of(IReadOnlyList<double> v)
    {
        if (v.Count == 0) return null;
        var avg = v.Average();
        var sd = v.Count < 2 ? 0 : Math.Sqrt(v.Sum(x => (x - avg) * (x - avg)) / (v.Count - 1));
        return new(v.Count, avg, sd, v.Max() - v.Min());
    }
}

/// <summary>The rows in file and charge order, with stats over the ticked rows that ran (Pmax only over measured
/// pressure).</summary>
public sealed record CalibrationResult(IReadOnlyList<CalibrationRow> Rows, DevStats? Vmax, DevStats? Pmax)
{
    /// <summary>The rows with their stats; unticked rows are left out of them.</summary>
    public static CalibrationResult Of(IReadOnlyList<CalibrationRow> rows) => new(rows,
        DevStats.Of(rows.Where(r => !r.Off).Select(r => r.VmaxDev).OfType<double>().ToList()),
        DevStats.Of(rows.Where(r => !r.Off).Select(r => r.PmaxDev).OfType<double>().ToList()));
}

/// <summary>Gordon's Specialist "Powder-Model Analysis &amp; Calibration": every
/// measured charge of every file run with the model powder, and the offsets from what was measured.</summary>
public static class PowderCalibration
{
    /// <summary>Reads a load file. Throws InvalidDataException for a file that can't be read or has no usable charge.</summary>
    public static CalibrationFile Read(string path)
    {
        XDocument xml;
        try
        {
            xml = GrtLoadFile.Open(path).Xml;
        }
        catch (Exception e) when (e is XmlException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            throw new InvalidDataException($"{System.IO.Path.GetFileName(path)}: can't be read ({e.Message}).", e);
        }
        return Of(path, xml);
    }

    /// <summary>The calibration file for an already read load.</summary>
    public static CalibrationFile Of(string path, XDocument load)
    {
        var name = System.IO.Path.GetFileName(path);
        if (load.Descendants("propellant").FirstOrDefault() is null)
            throw new InvalidDataException($"{name}: the load has no propellant.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        int duplicates = 0;
        var charges = new List<CalibrationCharge>();
        foreach (var c in load.Descendants("appendix").Elements()
            .Select(LoadAppendix.Parse).OfType<MeasurementTab>().OrderBy(t => t.Index).SelectMany(t => t.Charges))
        {
            if (Usable(c) is not { } usable) continue;
            if (!seen.Add(SameChargeKey(c))) { duplicates++; continue; }
            charges.Add(usable);
        }
        if (charges.Count == 0) throw new InvalidDataException($"{name}: no measured charge with a mass and a velocity.");
        return new(path, load, PowderModel.From(load).Key, charges) { Duplicates = duplicates };
    }

    // The same charge measured once: the mass and every shot's velocity in use, pressure and exclusion, in order. Names,
    // notes and how the charge is shown don't count, so a copy into another tab matches.
    static string SameChargeKey(Charge c) =>
        string.Join(";", c.Shots.Select(s =>
                FormattableString.Invariant($"{c.Velocity(s):R}/{s.PressureBar:R}/{(s.Excluded ? 1 : 0)}"))
            .Prepend(c.MassKg.ToString("R", CultureInfo.InvariantCulture)));

    // A charge with a mass and at least one included velocity (as Chrono vs Sim).
    static CalibrationCharge? Usable(Charge c)
    {
        if (!(c.MassKg > 0) || ChargeStats.For(c, null) is not { } stats) return null;
        if (!c.Shots.Any(s => !s.Excluded && c.Velocity(s) is > 0)) return null;
        var p = c.Shots.Where(s => !s.Excluded && s.PressureBar > 0).Select(s => s.PressureBar).ToList();
        return new(c.Name, c.MassKg, stats.Velocity.Avg, p.Count > 0 ? p.Average() : null);
    }

    /// <summary>The file with each charge's velocity worked back to the muzzle from a chronograph
    /// <paramref name="distanceM"/> m away, as OBT Auto Fit does (<see cref="ObtTool.MuzzleVelocity(double, double, double, double)"/>
    /// with the load's own G1 BC, else its G7). The file as it is when the distance is not above 0 or the load has
    /// neither BC (Kolbe's fit compared chronograph speeds with muzzle speeds).</summary>
    public static CalibrationFile AtMuzzle(CalibrationFile f, double? distanceM)
    {
        if (distanceM is not (> 0 and var d) || !HasBc(f.Load)) return f;
        var (g1, g7) = Bcs(f.Load);
        return f with { Charges = [.. f.Charges.Select(c => c with { VelocityMs = ObtTool.MuzzleVelocity(c.VelocityMs, d, g1, g7)!.Value })] };
    }

    /// <summary>The load has a bullet BC (G1 or G7) that <see cref="AtMuzzle"/> can work chronograph speeds back with.</summary>
    public static bool HasBc(XDocument load)
    {
        var (g1, g7) = Bcs(load);
        return ObtTool.MuzzleVelocity(1, 1, g1, g7) is not null;
    }

    // read from a copy: LoadDocument watches the XML it is given
    static (double G1, double G7) Bcs(XDocument load)
    {
        var doc = new LoadDocument(new XDocument(load));
        return (doc.GetNumber("projectile", "g1bc"), doc.GetNumber("projectile", "g7bc"));
    }

    public static CalibrationResult Compute(PowderModel model, IEnumerable<CalibrationFile> files, Settings settings,
        CancellationToken ct = default) => Run(model, files, settings, ct);

    /// <summary>The same offsets in BNP1 mode, every charge run with <paramref name="powder"/> (its base and Ba) in place
    /// of the store's.</summary>
    public static CalibrationResult Compute(PowderModel model, IEnumerable<CalibrationFile> files, Settings settings,
        Bnp1Powder powder, CancellationToken ct = default) =>
        Run(model, files, settings with { Model = InteriorModel.Bnp1, Bnp1Powder = _ => powder }, ct);

    public const string WarnCaseNotFull = "Warn_CaseNotFull", WarnPressureFar = "Warn_PressureFar", WarnNotAllBurnt = "Warn_NotAllBurnt";
    // 40 and 60 kpsi in bar (275.8 and 413.7 MPa).
    const double BnpPressureLowBar = 2758, BnpPressureHighBar = 4137;

    /// <summary>The data rules for one row (BNP1's, shown in both models), as Strings.resx keys (the app shows the
    /// text): case not full (load ratio below 0.9), predicted peak pressure outside 40-60 kpsi, powder not all burnt at
    /// the muzzle. Warnings only; a row the model could not run has none.</summary>
    public static IReadOnlyList<string> DataRuleWarnings(CalibrationRow row, double loadRatio)
    {
        var w = new List<string>();
        if (row.Failed) return w;
        if (loadRatio < 0.9) w.Add(WarnCaseNotFull);
        if (row.PredictedBar is { } p && (p < BnpPressureLowBar || p > BnpPressureHighBar)) w.Add(WarnPressureFar);
        if (row.BurnPercent is { } b && b < 99.9) w.Add(WarnNotAllBurnt);
        return w;
    }

    /// <summary>The grain density (pc, kg/m³) of smokeless powders; the fit's bound is wider (500-2500) for black powder.</summary>
    public const double SmokelessPcLow = 1500, SmokelessPcHigh = 1700;
    // black powder's heat of explosion is about 2700-3100 kJ/kg, smokeless powders' from about 3500
    const double BlackPowderQexBelow = 3300;
    static readonly string[] BlackPowderWords = ["black", "pyrodex", "schwarz"];

    /// <summary>A guess, as no field says so: black powder or a substitute when Qex is under 3300 kJ/kg or the maker or
    /// name says "black", "Pyrodex" or "Schwarz". Only the pc check uses it.</summary>
    public static bool LooksLikeBlackPowder(PowderModel m) =>
        m.Get("Qex") is > 0 and < BlackPowderQexBelow
        || BlackPowderWords.Any(w => m.Key.ToString().Contains(w, StringComparison.OrdinalIgnoreCase));

    /// <summary>pc is outside smokeless powders' 1500-1700 kg/m³ and the powder does not look like black powder. A
    /// warning only; the value stays.</summary>
    public static bool PcOutsideSmokeless(PowderModel m) =>
        m.Get("pc") is var pc && pc > 0 && (pc < SmokelessPcLow || pc > SmokelessPcHigh) && !LooksLikeBlackPowder(m);

    /// <summary>Some row the fit uses (ticked) has a measured pressure.</summary>
    public static bool HasPressure(CalibrationResult r) => r.Rows.Any(x => !x.Off && x.MeasuredBar is not null);

    static CalibrationResult Run(PowderModel model, IEnumerable<CalibrationFile> files, Settings settings, CancellationToken ct)
    {
        var rows = new List<CalibrationRow>();
        foreach (var f in files)
        {
            var load = model.ApplyTo(f.Load, keepTemperature: true);
            var pMax = GrtLoad.Parse(load).W.pMaxZul;
            var file = System.IO.Path.GetFileName(f.Path);
            for (int i = 0; i < f.Charges.Count; i++)
            {
                var c = f.Charges[i];
                ct.ThrowIfCancellationRequested();
                var r = LadderDriver.RunAt(load, settings, c.ChargeKg);
                bool ok = !(r.invalidData || r.invalidPressure || r.invalidPropellant) && r.MuzzleVelocity > 0;
                rows.Add(ok
                    ? new(file, c.Name, c.ChargeKg, c.VelocityMs, r.MuzzleVelocity, 1 - c.VelocityMs / r.MuzzleVelocity,
                        c.PressureBar, r.MaxPressure, c.PressureBar is { } mb && r.MaxPressure > 0 ? 1 - mb / r.MaxPressure : null,
                        pMax > 0 ? 100 * r.MaxPressure / pMax : null, 100 * r.z, r.LoadRatio)
                    : new(file, c.Name, c.ChargeKg, c.VelocityMs, null, null, c.PressureBar, null, null, null, null));
                rows[^1] = rows[^1] with { Path = f.Path, ChargeIndex = i, Off = c.Off };
            }
        }
        return CalibrationResult.Of(rows);
    }
}
