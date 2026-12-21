// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Engine;

namespace Grt.Core;

/// <summary>A drag handle on the calibration chart: its name and where it sits (x = z, y = Ba·Φ).</summary>
public sealed record CalibrationHandle(string Name, double X, double Y);

/// <summary>The calibration chart's drag handles as GRT: Ba at z = 0, z1 on the
/// progressive curve, z2 on the degressive one. Each drag returns a new model with the limits applied.</summary>
public static class PowderCalibrationHandles
{
    const double Gap = 0.05, A0Step = 0.0005, A0Min = -0.9, A0Max = 99;

    public static PowderModel DragBa(PowderModel m, double ba) => m.With("Ba", Math.Clamp(ba, 0.1, 20));

    /// <summary>Moves z1 (kept at least 0.05 below z2 and at most 0.94). With <paramref name="targetY"/> (a plain
    /// drag) a0 steps by 0.0005 until Ba·Φprog(z1) crosses the target, within −0.9..99; without it (Shift-drag) only
    /// z1 moves.</summary>
    public static PowderModel DragZ1(PowderModel m, double z, double? targetY)
    {
        var z1 = Math.Clamp(z, 0.1, Math.Min(0.94, m.Get("z2") - Gap));
        m = m.With("z1", z1);
        if (targetY is not { } target) return m;
        var ba = m.Get("Ba");
        var start = m.Get("a0");
        double Y(double a0) => ba * new Propellant { a0 = a0 }.PhiProg(z1);
        var dir = Y(start) < target ? 1 : -1;
        var a = start;
        for (int k = 1; Y(a) * dir < target * dir; k++)
        {
            var next = start + dir * k * A0Step;
            if (next <= A0Min || next >= A0Max) { a = dir > 0 ? A0Max : A0Min; break; }
            a = next;
        }
        return m.With("a0", a);
    }

    /// <summary>Moves z2, kept at least 0.05 above z1 and at most 0.999.</summary>
    public static PowderModel DragZ2(PowderModel m, double z) => m.With("z2", Math.Clamp(z, m.Get("z1") + Gap, 0.999));

    public static IReadOnlyList<CalibrationHandle> Points(PowderModel m)
    {
        var p = new Propellant { Ba = m.Get("Ba"), a0 = m.Get("a0"), a1 = m.Get("a1"), z1 = m.Get("z1"), z2 = m.Get("z2") };
        p.AutoCompute_zb();
        return [new("Ba", 0, p.Ba * p.PhiProg(0)), new("z1", p.z1, p.Ba * p.PhiProg(p.z1)), new("z2", p.z2, p.Ba * p.PhiDeg(p.z2))];
    }
}
