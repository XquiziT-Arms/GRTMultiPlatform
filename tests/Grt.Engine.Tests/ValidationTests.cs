// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text;
using Xunit;

namespace Grt.Engine.Tests;

/// <summary>Runs every validation/loads file through the port and compares with GRT's output.
/// Writes validation/engine-report.txt with the relative error of each value.</summary>
public class ValidationTests
{
    readonly ITestOutputHelper _out;
    public ValidationTests(ITestOutputHelper output) => _out = output;

    static readonly (string Key, Func<Result, double> Get)[] Values =
    {
        ("MaxPressure", r => r.MaxPressure),
        ("MuzzleVelocity", r => r.MuzzleVelocity),
        ("MuzzlePressure", r => r.MuzzlePressure),
        ("MuzzleEnergy", r => r.MuzzleEnergy),
        ("MuzzleTime", r => r.MuzzleTime),
        ("Efficiency", r => r.Efficiency),
        ("Erot", r => r.Erot),
        ("MuzzleEfriction", r => r.MuzzleEfriction),
        ("Ekin", r => r.Ekin),
        ("Eprop", r => r.Eprop),
        ("BurnoutPressure", r => r.BurnoutPressure),
        ("Pmax10Time", r => r.Pmax10Time),
        ("OptimalBarrelTime", r => r.OptimalBarrelTime),
        ("BulletLeadTime10Pmax", r => r.BulletLeadTime10Pmax),
        ("IPSCFaktor", r => r.IPSCFaktor),
        ("MIPFaktor", r => r.MIPFaktor),
        ("MuzzleRPM", r => r.MuzzleRPM),
        ("RecoilImpulse", r => r.RecoilImpulse),
        ("RecoilEnergy", r => r.RecoilEnergy),
        ("RecoilForce", r => r.RecoilForce),
        ("PointIdxPmax", r => r.PointIdxPmax),
        ("PointIdxBurnout", r => r.PointIdxBurnout),
        ("PointIdxZ1", r => r.PointIdxZ1),
        ("PointIdxZ2", r => r.PointIdxZ2),
        ("PointIdxBurnedEnergy95", r => r.PointIdxBurnedEnergy95),
        ("z", r => r.z),
    };

    /// <summary>Settings of the GRT install the references were captured on (half nodes on).</summary>
    static readonly Settings GrtSettings = new() { HalfNodes = true };

    /// <summary>Allowed error: 1e-9 relative, or half a unit in the last digit GRT displayed
    /// (recoil values come back rounded to a few decimals).</summary>
    static double Tolerance(string shown, double want)
    {
        var num = shown.Trim().Split(' ')[0];
        int dot = num.IndexOf('.');
        int decimals = dot < 0 || num.Contains('e', StringComparison.OrdinalIgnoreCase) ? 0 : num.Length - dot - 1;
        return Math.Max(1e-9 * Math.Abs(want), 0.5 * Math.Pow(10, -decimals) * (1 + 1e-9));
    }

    static double Rel(double a, double b) => a == b ? 0 : Math.Abs(a - b) / Math.Max(Math.Abs(a), Math.Abs(b));

    [SampleFact]
    public void MatchesGrtOutput()
    {
        var sb = new StringBuilder();
        double worst = 0;
        string worstAt = "";
        var failures = new List<string>();
        foreach (var re in Reference.All())
        {
            var r = Solver.Run(re.LoadPath, GrtSettings);
            if (r.Points.Count != re.Points.Count) failures.Add($"{re.Name}: {r.Points.Count} points, GRT {re.Points.Count}");
            var node = re.Summary.GetValueOrDefault("OptimalBarrelTimeNode");
            if (node != null && node != r.OptimalBarrelTimeNode) failures.Add($"{re.Name}: node {r.OptimalBarrelTimeNode}, GRT {node}");
            sb.AppendLine($"== {re.Name}  points {r.Points.Count}/{re.Points.Count}  node {r.OptimalBarrelTimeNode}/{re.Summary.GetValueOrDefault("OptimalBarrelTimeNode")}");
            foreach (var (flag, got) in new[] { ("invalidData", r.invalidData), ("invalidPressure", r.invalidPressure),
                                                ("invalidPropellant", r.invalidPropellant), ("BurnoutInBarrel", r.BurnoutInBarrel) })
                if (re.Summary.TryGetValue(flag, out var f) && f != (got ? "true" : "false"))
                    failures.Add($"{re.Name}: {flag} {got}, GRT {f}");
            foreach (var (key, get) in Values)
            {
                // GRT leaves a value blank when it has none (the node times of an invalid load)
                if (!re.Summary.TryGetValue(key, out var s) || s.Trim().Length == 0) continue;
                // GRT shows "invalid" for a point index it never found; the port keeps -1
                double want = s == "invalid" ? -1 : Reference.Num(s), got = get(r), e = Rel(got, want);
                sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"  {key,-24}{want,24:R}{got,24:R}  {e:E2}"));
                if (!(Math.Abs(got - want) <= (s == "invalid" ? 0 : Tolerance(s, want))))
                    failures.Add(string.Create(CultureInfo.InvariantCulture, $"{re.Name}: {key} {got:R}, GRT {s}"));
            }
            // curve: worst relative error per channel over the common points
            int n = Math.Min(r.Points.Count, re.Points.Count);
            var chans = new (string K, Func<ResultPoint, double> G)[]
                { ("x", p => p.xp * 1000), ("p", p => p.pressure), ("v", p => p.velocity), ("z", p => p.z), ("t", p => p.time) };
            foreach (var (k, g) in chans)
            {
                double m = 0; int at = -1;
                for (int i = 0; i < n; i++)
                {
                    double e = Rel(g(r.Points[i]), Reference.Num(re.Points[i][k]));
                    if (e > m) { m = e; at = i; }
                }
                sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"  curve {k,-18} max rel {m:E2} at {at}"));
                if (m > 1e-9) failures.Add(string.Create(CultureInfo.InvariantCulture, $"{re.Name}: curve {k} rel {m:E2} at {at}"));
                if (k != "t" && m > worst) { worst = m; worstAt = $"{re.Name} {k}@{at}"; }
            }
        }
        sb.Insert(0, $"worst curve error {worst:E2} ({worstAt})\n");
        File.WriteAllText(Path.Combine(Reference.RepoRoot, "validation", "engine-report.txt"), sb.ToString());
        _out.WriteLine(sb.ToString());
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    /// <summary>The gas leaving the muzzle (GRT's "Gas outflow velocity", compute_Recoil's va = sqrt(v0² + vm²))
    /// is faster than the projectile.</summary>
    [SampleFact]
    public void OutflowVelocity_IsAboveMuzzleVelocity()
    {
        foreach (var re in Reference.All())
        {
            var r = Solver.Run(re.LoadPath, GrtSettings);
            if (r.invalidData || r.invalidPressure || r.invalidPropellant) continue;
            Assert.True(r.OutflowVelocity > r.MuzzleVelocity, $"{re.Name}: {r.OutflowVelocity} <= {r.MuzzleVelocity}");
        }
    }
}
