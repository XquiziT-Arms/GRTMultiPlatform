// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

public class InitialPressureAssistTests
{
    [Fact]
    public void Projectiles_AreGrtsTables()
    {
        Assert.Equal(
            [new("Jacketed Bullet", 150), new("Lead Bullet", 80), new("Lead Bullet (soft)", 50)],
            InitialPressureAssist.Projectiles(CaliberKind.Pistol));
        Assert.Equal(
            [new("Jacketed Bullet", 250), new("Lead Bullet (soft)", 80), new("Lead Bullet (standard to brittle)", 150),
             new("Copper/-Brass (Solid) or thick-wall", 450), new("Copper/-Brass (Solid) with thin driving bands", 150),
             new("Copper/-Brass (Solid) with wide driving bands", 200)],
            InitialPressureAssist.Projectiles(CaliberKind.Rifle));
        Assert.Equal(
            [new ProjectileType("Shot/Slug with cup/wads", 20), new("Full-Bore-Slug", 60)],
            InitialPressureAssist.Projectiles(CaliberKind.Shotgun));
    }

    [Theory]
    [InlineData(CaliberKind.Pistol, false, 0)]
    [InlineData(CaliberKind.Rifle, false, 0)]
    [InlineData(CaliberKind.Shotgun, false, 0)]
    [InlineData(CaliberKind.Pistol, true, 50)]
    [InlineData(CaliberKind.Rifle, true, 110)]
    [InlineData(CaliberKind.Shotgun, true, 20)]
    public void PrimerBar_IsGrts(CaliberKind kind, bool magnum, double bar) =>
        Assert.Equal(bar, InitialPressureAssist.PrimerBar(kind, magnum));

    [Theory]
    [InlineData(250.0, "1 rimless", 250)]
    [InlineData(0.0, "1 rimless", 250)]
    [InlineData(0.0, "4 belted", 80)]
    [InlineData(0.0, "7 rimmed", 80)]
    [InlineData(-5.0, "4", 80)]
    [InlineData(0.0, "", 0)]
    [InlineData(0.0, null, 0)]
    public void BaseValueBar_IsGpressureElseGrtsDefault(double gpressure, string? ciptype, double bar) =>
        Assert.Equal(bar, InitialPressureAssist.BaseValueBar(gpressure, ciptype));
}
