// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text.Json.Nodes;
using Grt.Engine;

namespace Grt.PluginHost;

/// <summary>An engine Result as GRT's Get_TabResults summary and Get_Chunk points: same keys, same
/// order, same number formats and units.</summary>
public static class ResultFormat
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    static string G(double v) => v.ToString("G17", Inv);
    static string D(double v) => v.ToString("0.###############", Inv);
    static string F(double v, int digits) => v.ToString("F" + digits.ToString(Inv), Inv);
    static string I(int v) => v.ToString(Inv);
    /// <summary>A point index; GRT writes "invalid" for one it never found (-1).</summary>
    static string Idx(int v) => v < 0 ? "invalid" : I(v);
    /// <summary>GRT leaves the barrel times blank for invalid data (captures 034, 081, 097).</summary>
    static string Ms(Result r, double v) => r.invalidData ? "" : D(v) + " ms";

    /// <summary>GRT's English type texts, as its JSON result writes them.</summary>
    static readonly string[] LeakTypes = ["Cylinder gap", "Round Hole", "Square hole", "Slot"];

    public static JsonObject Summary(Result r)
    {
        var s = Values(r);
        if (r.Leakage.Count > 0) s["Leakage"] = new JsonArray(r.Leakage.Select(Leak).ToArray());
        return s;
    }

    /// <summary>One leak as GRT's InnerBallistikLeakage.JSONValue: texts URL-encoded,
    /// lengths in mm with two decimals.</summary>
    static JsonNode Leak(Leak l) => new JsonObject
    {
        ["type"] = Uri.EscapeDataString(l.Type + " " + (l.Type is >= 0 and < 4 ? LeakTypes[l.Type] : "")),
        ["name"] = Uri.EscapeDataString(l.Name),
        ["descr"] = Uri.EscapeDataString(l.Descr),
        ["position"] = F(l.Position * 1000, 2) + " mm",
        ["width"] = F(l.Width * 1000, 2) + " mm",
        ["height"] = F(l.Height * 1000, 2) + " mm",
    };

    static JsonObject Values(Result r) => new()
    {
        ["BurnoutInBarrel"] = Wire.Bool(r.BurnoutInBarrel),
        ["BurnoutPressure"] = I(r.BurnoutPressure) + " bar",
        ["Eair"] = F(r.Eair, 0) + " J",
        ["Efficiency"] = D(r.Efficiency),
        ["Efriction"] = F(r.Efriction, 0) + " J",
        ["EfrictionI"] = F(r.EfrictionI, 0) + " J",
        ["EfrictionU"] = F(r.EfrictionU, 0) + " J",
        ["Ekin"] = F(r.Ekin, 0) + " J",
        ["Emax"] = G(r.Emax) + " J",
        ["Eprop"] = F(r.Eprop, 0) + " J",
        ["Erot"] = G(r.Erot) + " J",
        ["gjumpTime"] = D(r.gjumpTime) + " ms",
        ["invalidData"] = Wire.Bool(r.invalidData),
        ["invalidPressure"] = Wire.Bool(r.invalidPressure),
        ["invalidPropellant"] = Wire.Bool(r.invalidPropellant),
        ["MaxPressure"] = G(r.MaxPressure) + " bar",
        ["MaxVelocity"] = G(r.MaxVelocity) + " m/s",
        ["IPSCFaktor"] = G(r.IPSCFaktor),
        ["MIPFaktor"] = G(r.MIPFaktor),
        ["MuzzleEfriction"] = G(r.MuzzleEfriction) + " J",
        ["MuzzleEnergy"] = G(r.MuzzleEnergy) + " J",
        ["MuzzlePressure"] = G(r.MuzzlePressure) + " bar",
        ["MuzzleRPM"] = G(r.MuzzleRPM) + " 1/min",
        ["MuzzleTime"] = D(r.MuzzleTime) + " ms",
        ["MuzzleVelocity"] = G(r.MuzzleVelocity) + " m/s",
        ["BulletLeadTime10Pmax"] = Ms(r, r.MuzzleTime - r.Pmax10Time),
        ["OptimalBarrelTime"] = Ms(r, r.OptimalBarrelTime),
        ["OptimalBarrelTimeNode"] = r.OptimalBarrelTimeNode,
        ["RecoilImpulseProjectile"] = F(r.RecoilImpulseProjectile, 2) + " Ns",
        ["RecoilImpulsePropellant"] = F(r.RecoilImpulsePropellant, 2) + " Ns",
        ["RecoilImpulse"] = F(r.RecoilImpulse, 2) + " Ns",
        ["RecoilEnergy"] = F(r.RecoilEnergy, 2) + " J",
        ["RecoilVelocity"] = F(r.RecoilVelocity, 2) + " m/s",
        ["RecoilAcceleration"] = F(r.RecoilAcceleration, 2) + " m/s²",
        ["RecoilForce"] = F(r.RecoilForce, 3) + " kN",
        ["Pmax10Pressure"] = G(r.Pmax10Pressure) + " bar",
        ["Pmax10Time"] = D(r.Pmax10Time) + " ms",
        ["PointIdxBurnedEnergy95"] = Idx(r.PointIdxBurnedEnergy95),
        ["PointIdxBurnout"] = Idx(r.PointIdxBurnout),
        ["PointIdxPmax"] = Idx(r.PointIdxPmax),
        ["PointIdxZ1"] = Idx(r.PointIdxZ1),
        ["PointIdxZ2"] = Idx(r.PointIdxZ2),
        ["PropellantChargeOverFill"] = Wire.Bool(false),   // R7: the engine has no over-fill flag
        ["PropellantChargeTooSmall"] = Wire.Bool(r.PropellantChargeTooSmall),
        ["PropellantChargeTooHigh"] = Wire.Bool(r.PropellantChargeTooHigh),
        ["ThruPressureMax"] = Wire.Bool(r.ThruPressureMax),
        ["Vmax"] = G(r.Vmax) + " m/s",
        ["z"] = D(r.z),
    };

    public static JsonObject Point(ResultPoint p) => new()
    {
        ["x"] = G(p.xp * 1000),
        ["z"] = D(p.z),
        ["p"] = G(p.pressure),
        ["v"] = D(p.velocity),
        ["e"] = D(p.energy),
        ["t"] = D(p.time),
    };
}
