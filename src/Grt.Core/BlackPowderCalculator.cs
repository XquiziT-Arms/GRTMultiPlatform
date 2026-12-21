// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core;

/// <summary>The formula choice: Muzzle loader (the default) or Black Powder Cartridge.</summary>
public enum BlackPowderFormula { MuzzleLoader, Cartridge }

/// <summary>The bullet type choice, in the order shown.</summary>
public enum BlackPowderBullet { RoundBall, RoundNose, Minie }

/// <summary>Kolbe's model for the calculator: muzzle velocity ft/s, peak chamber pressure psi, and the run (time,
/// travel, velocity, chamber pressure in SI) for the graphs window.</summary>
public readonly record struct KolbeResult(double Fps, double Psi, IReadOnlyList<Grt.Engine.BlackPowderPoint> Trace);

/// <summary>One powder of the calculator: its factor P (ft/s) and its average kernel diameter in inches for Kolbe's
/// model (book Table 10.5 by grade: Fg 0.066, FFg 0.047, FFFg 0.033).</summary>
public sealed record BlackPowder(string Name, double P, double KernelIn);

/// <summary>Extras ▸ Black Powder Calculator: Don Miller's muzzle velocity estimate for black powder, in six forms
/// (muzzle loader or cartridge, by bullet type). Inputs: barrel length in inches, bullet and charge in grains; the
/// velocity in ft/s.</summary>
public static class BlackPowderCalculator
{
    /// <summary>Feet per meter, the divisor from ft/s to m/s.</summary>
    public const double FeetPerMetre = 3.2808398950131;

    /// <summary>The powders by grade. P comes from Don Miller's formula as given by Geoffrey Kolbe, "Classical
    /// Internal Ballistics: For the Digital Age" (Pisces Press, 2025), eq. 9.71: v = K·l^¼·√(C/(m + C/2)) ft/s with K = 1050 (Fg), 1150 (FFg) and
    /// 1250 (FFFg). Each P (whole ft/s) is the least-squares fit that makes the muzzle loader round ball form equal
    /// eq. 9.71 on .440-.570 lead balls with 40-120 gr charges in 24 and 32 in barrels (within ±0.5%): P = 1.3934·K.
    /// </summary>
    public static IReadOnlyList<BlackPowder> Powders { get; } =
    [
        new("Goex Fg", 1463, 0.066), new("Goex FFg", 1602, 0.047), new("Goex FFFg", 1742, 0.033),
    ];

    public static BlackPowder? Find(string? name) => Powders.FirstOrDefault(p => p.Name == name);

    /// <summary>Powders earlier versions listed, by the powder of the same grade that is listed now.</summary>
    static readonly IReadOnlyDictionary<string, string> Replaced = new Dictionary<string, string>
    {
        ["Swiss 1.5 Fg"] = "Goex FFg", ["Swiss FFFg"] = "Goex FFFg", ["Wano PP"] = "Goex FFg", ["Wano PPP"] = "Goex FFFg",
    };

    /// <summary>The powder a saved session names, or the one of its grade if that powder is no longer listed.</summary>
    public static BlackPowder? ForSession(string? name) =>
        Find(name) ?? (name != null && Replaced.TryGetValue(name, out var now) ? Find(now) : null);

    /// <summary>The estimate: v in ft/s, null (no result) unless P, barrel, bullet and charge are above zero and a
    /// bullet type is set. r = charge / bullet.</summary>
    public static double? Velocity(BlackPowderFormula formula, double p, double barrelIn, double bulletGr,
        BlackPowderBullet? bullet, double chargeGr)
    {
        if (!(p > 0 && barrelIn > 0 && bulletGr > 0 && chargeGr > 0) || bullet is not { } type) return null;
        double r = chargeGr / bulletGr, l = barrelIn;
        double v;
        if (formula == BlackPowderFormula.MuzzleLoader)
        {
            v = type switch
            {
                BlackPowderBullet.RoundNose => 0.811738 * p * Math.Pow(l, 0.24189) * Math.Pow(r / (1 + 0.3 * r), 0.51),
                BlackPowderBullet.Minie => 0.805552 * p * Math.Pow(l, 0.25622) * Math.Pow(r / (1 + 0.3 * r), 0.51),
                _ => 0.744579 * p * Math.Pow(l, 0.24227) * Math.Pow(r / (1 + 0.5 * r), 0.51),
            };
        }
        else
        {
            double q = Math.Pow(r, 0.51);
            v = type switch
            {
                BlackPowderBullet.RoundNose => p * Math.Pow(l, 0.25861) * q * (1 - 0.3 * q),
                BlackPowderBullet.Minie => p * Math.Pow(l, 0.26205) * q * (1 - 0.3 * q),
                _ => p * Math.Pow(l, 0.24446) * q * (1 - 0.4 * q),
            };
        }
        return double.IsFinite(v) ? v : null;
    }

    /// <summary>Kolbe's numerical model (Grt.Engine.BlackPowderModel, book §10.7) in the calculator's units: bore and
    /// barrel in inches, bullet and charge in grains. Muzzle velocity ft/s, peak chamber pressure psi and the run for
    /// the graphs (SI, about <see cref="TracePoints"/> steps, ignition and muzzle kept); null while an input is
    /// missing or the bullet does not leave the barrel. Formula and bullet type do not enter it.</summary>
    public static KolbeResult? Kolbe(BlackPowder? powder, double boreIn, double barrelIn, double bulletGr,
        double chargeGr)
    {
        const double inch = 0.0254, grain = 0.45359237 / 7000;
        if (powder == null) return null;
        var trace = new List<Grt.Engine.BlackPowderPoint>();
        var shot = Grt.Engine.BlackPowderModel.Run(chargeGr * grain, bulletGr * grain, boreIn * inch, barrelIn * inch,
            powder.KernelIn * inch, trace: trace);
        return shot == null ? null : new KolbeResult(shot.MuzzleVelocity / Grt.Engine.Units.Foot, shot.MaxPressure / Grt.Engine.Units.Psi, Thin(trace));
    }

    /// <summary>The most steps a Kolbe run keeps for its graphs: plenty for a smooth line, little to draw.</summary>
    public const int TracePoints = 1000;

    /// <summary>Every n-th step so about TracePoints remain, the first and last always, and the peak pressure's step
    /// so the graph reaches the peak the result shows.</summary>
    static IReadOnlyList<Grt.Engine.BlackPowderPoint> Thin(List<Grt.Engine.BlackPowderPoint> all)
    {
        if (all.Count <= TracePoints) return all;
        int every = (all.Count - 2) / (TracePoints - 2) + 1, peak = 0;
        for (int i = 1; i < all.Count; i++) if (all[i].Pressure > all[peak].Pressure) peak = i;
        var kept = new List<Grt.Engine.BlackPowderPoint>(TracePoints + 1);
        for (int i = 0; i < all.Count - 1; i++)
            if (i % every == 0 || i == peak) kept.Add(all[i]);
        kept.Add(all[^1]);
        return kept;
    }

    /// <summary>The result "m/s (ft/s)": both whole numbers, halves away from zero.</summary>
    public static (int Mps, int Fps) Rounded(double fps) =>
        ((int)Math.Round(fps / FeetPerMetre, MidpointRounding.AwayFromZero), (int)Math.Round(fps, MidpointRounding.AwayFromZero));
}

/// <summary>The black powder calculator's inputs, kept in the session. The formula and bullet type are the enum names
/// and the powder its table name, so the session does not depend on the language. Empty / 0 is "not set", the
/// defaults. BoreDiameter (in) is for Kolbe's model.</summary>
public sealed record BlackPowderState(string Formula, string Powder, string BulletType, double BarrelLength,
    double BulletWeight, double PowderCharge, double BoreDiameter = 0)
{
    public static readonly BlackPowderState Default = new(nameof(BlackPowderFormula.MuzzleLoader), "", "", 0, 0, 0);

    public BlackPowderFormula FormulaValue => Key<BlackPowderFormula>(Formula) ?? BlackPowderFormula.MuzzleLoader;

    public BlackPowderBullet? BulletValue => Key<BlackPowderBullet>(BulletType);

    /// <summary>The member of that name exactly (no numbers, no other case).</summary>
    static T? Key<T>(string? name) where T : struct, Enum =>
        Enum.GetValues<T>().Select(v => (T?)v).FirstOrDefault(v => v.ToString() == name);

    /// <summary>Usable as it is: an unknown formula is Muzzle loader, a powder that is no longer listed is the one
    /// of its grade, an unknown powder or bullet type is not set, a number that is not finite or below zero is 0.</summary>
    public BlackPowderState Checked() => new(
        FormulaValue.ToString(),
        BlackPowderCalculator.ForSession(Powder)?.Name ?? "",
        BulletValue?.ToString() ?? "",
        Num(BarrelLength), Num(BulletWeight), Num(PowderCharge), Num(BoreDiameter));

    static double Num(double v) => double.IsFinite(v) && v > 0 ? v : 0;
}
