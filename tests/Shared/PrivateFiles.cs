// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

#if XUNIT_V3
using System.Runtime.CompilerServices;
#endif
using Xunit;

/// <summary>Files some tests need that are not in the public repo: the sample loads and reference data
/// (ref, chrono, traces), the powder fit's job list and results, and GRT's handbook (doku, git-ignored). Without them those tests skip.</summary>
public static class PrivateFiles
{
    static readonly string? Root = FindRoot();

    static string? FindRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "Grt.sln"))) return d.FullName;
        return null;
    }

    static bool Has(params string[] dirs) =>
        Root != null && dirs.All(d => Directory.Exists(Path.Combine(Root, d)));

    public static readonly string? SamplesMissing =
        Has("validation/loads", "validation/ref", "validation/chrono") ? null : "needs the private sample files (validation/loads, ref, chrono)";

    public static readonly string? TracesMissing =
        Has("validation/traces") ? null : "needs the private pressure trace files (validation/traces)";

    public static readonly string? FitsMissing =
        Has("tools/bnp1-fit") ? null : "needs the private powder fit files (tools/bnp1-fit)";

    public static readonly string? DokuMissing =
        Has("doku/en") ? null : "needs GRT's handbook (doku/en, not in the repo)";
}

public sealed class SampleFactAttribute : FactAttribute
{
#if XUNIT_V3
    public SampleFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber) { if (PrivateFiles.SamplesMissing is { } r) Skip = r; }
#else
    public SampleFactAttribute() { if (PrivateFiles.SamplesMissing is { } r) Skip = r; }
#endif
}

public sealed class SampleTheoryAttribute : TheoryAttribute
{
#if XUNIT_V3
    public SampleTheoryAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber) { if (PrivateFiles.SamplesMissing is { } r) Skip = r; }
#else
    public SampleTheoryAttribute() { if (PrivateFiles.SamplesMissing is { } r) Skip = r; }
#endif
}

public sealed class FitFactAttribute : FactAttribute
{
#if XUNIT_V3
    public FitFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber) { if (PrivateFiles.FitsMissing is { } r) Skip = r; }
#else
    public FitFactAttribute() { if (PrivateFiles.FitsMissing is { } r) Skip = r; }
#endif
}

public sealed class TraceFactAttribute : FactAttribute
{
#if XUNIT_V3
    public TraceFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber) { if (PrivateFiles.TracesMissing is { } r) Skip = r; }
#else
    public TraceFactAttribute() { if (PrivateFiles.TracesMissing is { } r) Skip = r; }
#endif
}

public sealed class DokuFactAttribute : FactAttribute
{
#if XUNIT_V3
    public DokuFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber) { if (PrivateFiles.DokuMissing is { } r) Skip = r; }
#else
    public DokuFactAttribute() { if (PrivateFiles.DokuMissing is { } r) Skip = r; }
#endif
}

public sealed class DokuTheoryAttribute : TheoryAttribute
{
#if XUNIT_V3
    public DokuTheoryAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber) { if (PrivateFiles.DokuMissing is { } r) Skip = r; }
#else
    public DokuTheoryAttribute() { if (PrivateFiles.DokuMissing is { } r) Skip = r; }
#endif
}
