// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Sample 000 is the GRT reference load with pmax 3970.1515740794812 bar.</summary>
public class SelfTestTests(ITestOutputHelper output)
{
    const string Sample = "000 30-06_168_hhpbt_imr4166_3.330_oal_2x2_1";
    static readonly string NoDb = Path.Combine(Path.GetTempPath(), "no-such-grt.db");
    static string RealDbPath => Path.Combine(Samples.Root, "GordonsReloadingTool.db");

    static (int Code, string Text) Run(params string[] args)
    {
        var w = new StringWriter();
        int code = SelfTest.Run(args, Path.GetTempPath(), w);
        return (code, w.ToString());
    }

    [SampleFact]
    public void Computes_TheReferenceLoad_ButFailsWithoutDb()
    {
        var (code, text) = Run("--db", NoDb, Samples.Load(Sample));
        Assert.Contains($"GRTMultiPlatform {BuildInfo.Text} selftest", text);
        Assert.Contains("pmax 3970.15 bar", text);
        Assert.Contains("Database not found", text);
        Assert.Equal(1, code);
    }

    [SampleFact]
    public void NoDbInTheAppFolderYet_IsANote_NotAFailure()
    {
        // no Database folder beside the app (an older zip): a note, not a failure
        var dir = Directory.CreateTempSubdirectory("grtapp-selftest-").FullName;
        try
        {
            var w = new StringWriter();
            int code = SelfTest.Run(["--userdb", Path.Combine(dir, "user"), Samples.Load(Sample)], dir, w);
            Assert.Contains("db: none yet (keep the Database folder that comes with the app next to it, or copy the GordonsReloadingTool.db of Gordon's Reloading Tool to", w.ToString());
            Assert.Contains("selftest ok", w.ToString());
            Assert.Equal(0, code);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [SampleFact]
    public void ImportedDatabase_InTheUserFolder_IsUsed()
    {
        var dir = Directory.CreateTempSubdirectory("grtapp-selftest-").FullName;
        try
        {
            var plain = Path.Combine(dir, "user", "Database");
            Directory.CreateDirectory(plain);
            UserDb.WriteFile("propellant", [UserEntry.FromValues([("id", "1"), ("mname", "A"), ("pname", "B"), ("lotid", "")])],
                Path.Combine(plain, "propellant.xml"));
            var w = new StringWriter();
            int code = SelfTest.Run(["--userdb", Path.Combine(dir, "user"), Samples.Load(Sample)], dir, w);
            Assert.Contains("db ok: 1 propellants", w.ToString());
            Assert.Equal(0, code);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Theory]
    [InlineData(new[] { "--selftest", "a.grtload" }, new[] { "a.grtload" })]
    [InlineData(new[] { "--db", "x.db", "--selftest", "a.grtload" }, new[] { "--db", "x.db", "a.grtload" })]
    [InlineData(new[] { "a.grtload", "--selftest" }, new[] { "a.grtload" })]
    public void TryGetArgs_FindsTheFlagAnywhere(string[] args, string[] rest)
    {
        Assert.True(SelfTest.TryGetArgs(args, out var got));
        Assert.Equal(rest, got);
    }

    [Fact]
    public void TryGetArgs_NoFlag_IsFalse() => Assert.False(SelfTest.TryGetArgs(["a.grtload"], out _));

    [Fact]
    public void WithRealDb_Passes()
    {
        if (!File.Exists(RealDbPath) || !Grt.DbCodec.GrtKey.HasGrtPassphrase) { output.WriteLine($"skipped: {RealDbPath} not present"); return; }
        var (code, text) = Run("--db", RealDbPath, Samples.Load(Sample));
        Assert.Matches(@"db ok: [1-9]\d* propellants", text);
        Assert.Contains("selftest ok", text);
        Assert.Equal(0, code);
    }

    [Fact]
    public void NoFile_ComputesANewEmptyLoad_AndPasses()   // install.sh runs it so: no load file ships
    {
        var dir = Directory.CreateTempSubdirectory("grtapp-selftest-").FullName;
        try
        {
            var w = new StringWriter();
            int code = SelfTest.Run([], dir, w);
            Assert.Contains("load: new empty load", w.ToString());
            Assert.Contains("pmax", w.ToString());
            Assert.Contains("selftest ok", w.ToString());
            Assert.Equal(0, code);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void TwoFiles_PrintUsage()
    {
        var (code, text) = Run("--db", NoDb, "a.grtload", "b.grtload");
        Assert.Contains("usage: GRTMultiPlatform --selftest", text);
        Assert.Equal(2, code);
    }

    [Fact]
    public void MissingFile_IsError()
    {
        var (code, text) = Run("--db", NoDb, Path.Combine(Path.GetTempPath(), "no-such.grtload"));
        Assert.Contains("error:", text);
        Assert.DoesNotContain("selftest ok", text);
        Assert.Equal(1, code);
    }

    [SampleFact]
    public void Selftest_ReportsUserDb_UnreadableIsAWarningOnly()
    {
        using var u = new TempUserDb();
        u.Db.Add("projectile", DbEntry.Blank("projectile").With("pname", "One"));
        File.WriteAllText(u.Db.PathOf("propellant"), "garbage");
        var output = new StringWriter();
        SelfTest.Run(["--userdb", u.Dir, Samples.First], AppContext.BaseDirectory, output);
        Assert.Contains("userdb: caliber 0, projectile 1, propellant unreadable", output.ToString());
        Assert.Contains(", gun 0", output.ToString());
    }

    [SampleFact]
    public void Selftest_ReportsTheReportPages()
    {
        var w = new StringWriter();
        SelfTest.Run(["--db", NoDb, Samples.Load(Sample)], AppContext.BaseDirectory, w);
        Assert.Matches(@"report ok: default-full \d+ blocks", w.ToString());
    }

    [SampleFact]
    public void Selftest_WithoutPages_IsNotAFailure()
    {
        var (_, text) = Run("--db", NoDb, Samples.Load(Sample));
        Assert.Contains("report: no pages", text);
    }

    [SampleAvaloniaFact]
    public void Selftest_WritesTheReportAsPdf()
    {
        var output = new StringWriter();
        SelfTest.Run(["--db", NoDb, Samples.First], AppContext.BaseDirectory, output, blocks =>
        {
            using var ms = new MemoryStream();
            var t = Views.ReportPdf.WriteAsync(ms, blocks, Views.ReportPageSetup.For(true, DateTime.Now));
            while (!t.IsCompleted) Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            return t.GetAwaiter().GetResult();
        });
        Assert.Matches(@"pdf ok: \d+ pages", output.ToString());
    }

    [SampleFact]
    public void Selftest_WithoutRenderer_HasNoPdfLine()
    {
        var output = new StringWriter();
        SelfTest.Run(["--db", NoDb, Samples.First], AppContext.BaseDirectory, output);
        Assert.DoesNotContain("pdf", output.ToString());
    }
}
