// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Runtime.CompilerServices;
using Avalonia.Headless.XUnit;
using Xunit;
using Xunit.v3;

// AvaloniaFact/AvaloniaTheory that skip without the private files (see PrivateFiles). Avalonia's attributes
// are sealed, so these name Avalonia's discoverers, which run the test on the headless UI thread.

[XunitTestCaseDiscoverer(typeof(AvaloniaFactDiscoverer))]
public sealed class SampleAvaloniaFactAttribute : FactAttribute
{
    public SampleAvaloniaFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber) { if (PrivateFiles.SamplesMissing is { } r) Skip = r; }
}

[XunitTestCaseDiscoverer(typeof(AvaloniaTheoryDiscoverer))]
public sealed class SampleAvaloniaTheoryAttribute : TheoryAttribute
{
    public SampleAvaloniaTheoryAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber) { if (PrivateFiles.SamplesMissing is { } r) Skip = r; }
}

[XunitTestCaseDiscoverer(typeof(AvaloniaFactDiscoverer))]
public sealed class DokuAvaloniaFactAttribute : FactAttribute
{
    public DokuAvaloniaFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber) { if (PrivateFiles.DokuMissing is { } r) Skip = r; }
}

[XunitTestCaseDiscoverer(typeof(AvaloniaTheoryDiscoverer))]
public sealed class DokuAvaloniaTheoryAttribute : TheoryAttribute
{
    public DokuAvaloniaTheoryAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber) { if (PrivateFiles.DokuMissing is { } r) Skip = r; }
}
