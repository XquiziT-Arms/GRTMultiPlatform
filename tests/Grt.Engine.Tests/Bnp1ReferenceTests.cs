// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Runtime.CompilerServices;
using System.Text.Json;
using Xunit;

namespace Grt.Engine.Tests;

/// <summary>
/// BNP1 mode: checks against p-max.uk results, loaded from bnp1-reference.json (copied to the test output).
/// The file is a JSON array; each entry has this shape (all fields required):
/// <code>
/// {
///   "loadFile": "name.grtload",   // a file in validation/loads
///   "base": "single",             // "single" or "double"
///   "ba": 0.0,                    // Ba in GRT's units (as Propellant.Ba)
///   "muzzleMs": 0.0,              // expected muzzle speed, m/s
///   "peakBar": 0.0,               // expected peak breech pressure, bar
///   "source": "p-max.uk",
///   "open": "why it does not match yet",  // optional
///   "boreMm": 7.8232              // optional: bore area π/4·d² instead of the load's Aeff (P-Max uses the
///                                 // groove diameter, .308 for a .308 Win)
/// }
/// </code>
/// Each case must land within 1 % on speed and 3 % on peak pressure. A case with "open" set is a known gap: it
/// must run and stay within 7 % on speed and 12 % on peak, and the gap is printed. Drop "open" once it matches.
/// With no strict cases the theory shows one skipped row, "no strict p-max.uk cases yet".
/// </summary>
public sealed class Bnp1ReferenceTests
{
    public sealed record Case(string LoadFile, string Base, double Ba, double MuzzleMs, double PeakBar, string Source, string? Open = null, double BoreMm = 0);

    readonly ITestOutputHelper _out;
    public Bnp1ReferenceTests(ITestOutputHelper output) => _out = output;

    static List<Case> Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "bnp1-reference.json");
        var opt = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        return JsonSerializer.Deserialize<List<Case>>(File.ReadAllText(path), opt) ?? new();
    }

    static IEnumerable<object[]> Rows(bool open)
    {
        var some = Load().Where(c => (c.Open != null) == open).ToList();
        if (some.Count == 0) yield return new object[] { "", "", 0.0, 0.0, 0.0, "", 0.0 };
        foreach (var c in some) yield return new object[] { c.LoadFile, c.Base, c.Ba, c.MuzzleMs, c.PeakBar, c.Source, c.BoreMm };
    }
    public static IEnumerable<object[]> Cases() => Rows(open: false);
    public static IEnumerable<object[]> OpenCases() => Rows(open: true);

    public sealed class ReferenceTheoryAttribute : TheoryAttribute
    {
        public ReferenceTheoryAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
            : base(sourceFilePath, sourceLineNumber) { if (PrivateFiles.SamplesMissing is { } r) Skip = r; else if (!Load().Any(c => c.Open == null)) Skip = "no strict p-max.uk cases yet"; }
    }

    public sealed class OpenReferenceTheoryAttribute : TheoryAttribute
    {
        public OpenReferenceTheoryAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
            : base(sourceFilePath, sourceLineNumber) { if (PrivateFiles.SamplesMissing is { } r) Skip = r; else if (!Load().Any(c => c.Open != null)) Skip = "no open p-max.uk cases"; }
    }

    Result Run(string loadFile, string baseName, double ba, double muzzleMs, double peakBar, string source, double boreMm)
    {
        var (w, p) = GrtLoad.Read(Path.Combine(Reference.RepoRoot, "validation", "loads", loadFile));
        if (boreMm > 0) w.Aeff = Math.PI / 4 * Math.Pow(boreMm / 1000, 2);
        var b = baseName.Equals("double", StringComparison.OrdinalIgnoreCase) ? Bnp1Base.Double : Bnp1Base.Single;
        var s = new Bnp1Solver(w, p, new Bnp1Powder(b, ba), Bnp1Options.PMax);   // P-Max's own law: n = 1, full ratio
        s.ComputeMain();
        var r = s.R;
        Assert.False(r.invalidData || r.invalidPressure, $"{loadFile} ({source}): no result");
        _out.WriteLine($"{loadFile}: speed {r.MuzzleVelocity:F1} m/s vs {muzzleMs} ({Math.Round((r.MuzzleVelocity / muzzleMs - 1) * 100, 1) + 0.0:+0.0;-0.0} %), " +
                       $"peak {r.MaxPressure:F0} bar vs {peakBar} ({Math.Round((r.MaxPressure / peakBar - 1) * 100, 1) + 0.0:+0.0;-0.0} %)");
        return r;
    }

    [ReferenceTheory, MemberData(nameof(Cases))]
    public void MatchesPmaxUk(string loadFile, string baseName, double ba, double muzzleMs, double peakBar, string source, double boreMm)
    {
        var r = Run(loadFile, baseName, ba, muzzleMs, peakBar, source, boreMm);
        Assert.InRange(r.MuzzleVelocity, muzzleMs * 0.99, muzzleMs * 1.01);
        Assert.InRange(r.MaxPressure, peakBar * 0.97, peakBar * 1.03);
    }

    /// <summary>Known gaps: they must run and stay near P-Max, so a model change that widens the gap shows.</summary>
    [OpenReferenceTheory, MemberData(nameof(OpenCases))]
    public void OpenCase_StaysNearPmaxUk(string loadFile, string baseName, double ba, double muzzleMs, double peakBar, string source, double boreMm)
    {
        var r = Run(loadFile, baseName, ba, muzzleMs, peakBar, source, boreMm);
        Assert.InRange(r.MuzzleVelocity, muzzleMs * 0.93, muzzleMs * 1.07);
        Assert.InRange(r.MaxPressure, peakBar * 0.88, peakBar * 1.12);
    }
}
