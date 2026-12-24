// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Engine;

namespace Grt.Core;

public enum CaliberKind { Pistol, Rifle, Shotgun }

/// <summary>One line of GRT's kTextProjectile&lt;Caliber&gt; list: name and initial pressure in bar.</summary>
public sealed record ProjectileType(string Name, double Bar);

/// <summary>GRT's "Assist - Initial Pressure" numbers (AssistPsWin).</summary>
public static class InitialPressureAssist
{
    static readonly ProjectileType[] Pistol =
        [new("Jacketed Bullet", 150), new("Lead Bullet", 80), new("Lead Bullet (soft)", 50)];

    static readonly ProjectileType[] Rifle =
        [new("Jacketed Bullet", 250), new("Lead Bullet (soft)", 80), new("Lead Bullet (standard to brittle)", 150),
         new("Copper/-Brass (Solid) or thick-wall", 450), new("Copper/-Brass (Solid) with thin driving bands", 150),
         new("Copper/-Brass (Solid) with wide driving bands", 200)];

    static readonly ProjectileType[] Shotgun = [new("Shot/Slug with cup/wads", 20), new("Full-Bore-Slug", 60)];

    /// <summary>GRT's projectile list for the caliber kind, in GRT's order.</summary>
    public static IReadOnlyList<ProjectileType> Projectiles(CaliberKind kind) => kind switch
    {
        CaliberKind.Pistol => Pistol,
        CaliberKind.Rifle => Rifle,
        _ => Shotgun,
    };

    /// <summary>GRT's primer value: Standard 0; Magnum 110 (rifle) / 50 (pistol) / 20 (shotgun).</summary>
    public static double PrimerBar(CaliberKind kind, bool magnum) =>
        !magnum ? 0 : kind switch { CaliberKind.Rifle => 110, CaliberKind.Pistol => 50, _ => 20 };

    /// <summary>The initial pressure a bullet pick sets (GRT's SetValuesFromProjectile): the bullet's gpressure, and for
    /// one of exactly 0 80 bar when Val(ciptype) is 4 or 7, else 250 (no ciptype included).</summary>
    public static double PickedBar(double gpressureBar, string? ciptype) =>
        gpressureBar != 0 ? gpressureBar : GrtLoad.Val(ciptype ?? "") is 4 or 7 ? 80 : 250;

    /// <summary>The projectile's gpressure, or GRT's GetDefaultInitialPressure when gpressure &lt;= 0:
    /// 0 with no ciptype, 80 bar for Val(ciptype) 4 or 7, else 250.</summary>
    public static double BaseValueBar(double gpressureBar, string? ciptype)
    {
        if (gpressureBar > 0) return gpressureBar;
        if (string.IsNullOrWhiteSpace(ciptype)) return 0;
        return GrtLoad.Val(ciptype) is 4 or 7 ? 80 : 250;
    }
}
