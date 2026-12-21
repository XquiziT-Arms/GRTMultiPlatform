// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using Grt.App.Views;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Core.Report;
using Grt.Engine;

namespace Grt.App;

/// <summary><c>GRTMultiPlatform --selftest [--db path] [--userdb dir] [file.grtload]</c>: computes the load (a new empty one when no file is
/// given) and opens the DB (when there is one) without starting the UI, so a published build can be checked over SSH or in a container. Exit 0 ok, 1 failed, 2 usage.</summary>
internal static class SelfTest
{
    public const string Flag = "--selftest";

    /// <summary>True when <see cref="Flag"/> is anywhere in args; rest is args without it.</summary>
    public static bool TryGetArgs(string[] args, out string[] rest)
    {
        int i = Array.IndexOf(args, Flag);
        rest = i < 0 ? args : [.. args[..i], .. args[(i + 1)..]];
        return i >= 0;
    }

    /// <summary>GRTMultiPlatform.exe is a GUI exe on Windows, so it gets no console. When output isn't redirected,
    /// attach to the parent's (cmd/PowerShell) console so the report is visible there.</summary>
    public static void AttachParentConsole()
    {
        if (OperatingSystem.IsWindows() && !Console.IsOutputRedirected) AttachConsole(-1);
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    static extern bool AttachConsole(int processId);

    public static int Run(string[] args, string baseDir, TextWriter output,
        Func<IReadOnlyList<DokuBlock>, int>? pdfPages = null)
    {
        var a = AppArgs.Parse(args, baseDir);
        UserDb.UsePortable(AppArgs.DataDir(baseDir));
        output.WriteLine($"GRTMultiPlatform {BuildInfo.Text} selftest");
        if (a.Files.Count > 1)
        {
            output.WriteLine("usage: GRTMultiPlatform --selftest [--db path] [--userdb dir] [file.grtload]");
            return 2;
        }
        try
        {
            // No file: the new empty load the app opens on its first start. It only has to compute, so an engine
            // verdict of "invalid" (nothing entered yet) is not a failure for it.
            bool empty = a.Files.Count == 0;
            var doc = empty ? LoadDocument.CreateNew() : GrtLoadFile.Open(a.Files[0]);
            if (empty) output.WriteLine("load: new empty load");
            var outcome = LadderDriver.Compute(doc.Snapshot(), new Settings());
            var r = outcome.Main;
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"pmax {r.MaxPressure:F2} bar"));
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"v0 {r.MuzzleVelocity:F1} m/s"));
            bool ok = empty || !(r.invalidData || r.invalidPressure || r.invalidPropellant);
            if (!ok) output.WriteLine("error: the engine marked the result invalid");
            var dbPath = a.DatabasePath();
            using var db = ReloadingDb.Open(dbPath);
            if (db.Available)
                output.WriteLine($"db ok: {db.SearchPropellants("", int.MaxValue).Count} propellants");
            // no database beside the app (an older zip without the Database folder): none yet is reported, not a
            // failure. A --db that is missing, or a DB that can't be read, still fails.
            else if (!a.DbGiven && dbPath == a.DbPath && !File.Exists(dbPath))
                output.WriteLine($"db: none yet (keep the Database folder that comes with the app next to it, or copy the {AppArgs.DbFileName} of Gordon's Reloading Tool to {AppArgs.DataDir(baseDir)})");
            else
            {
                output.WriteLine($"error: {db.Reason}");
                ok = false;
            }
            // The user's own entries: an unreadable file is reported, not a failure (GRT may be writing it).
            var user = new UserDb(a.UserFolder);
            output.WriteLine("userdb: " + string.Join(", ", UserDb.Tables.Select(t =>
                user.Error(t) is { } err ? $"{t} unreadable ({err})" : $"{t} {user.Entries(t).Count}")));
            // GRT's report pages next to the exe: reported, not a failure (a dev build may run without them).
            try
            {
                var pages = new ReportPages(Path.Combine(baseDir, "doku"), "en");
                if (pages.Read("report:default-full") is { } page)
                {
                    var blocks = DokuParser.Parse(new ReportValues(doc, outcome, UnitSet.Metric).Expand(page));
                    output.WriteLine($"report ok: default-full {blocks.Count} blocks");
                    // The PDF in memory, without pictures (they need a live load window).
                    if (pdfPages != null) output.WriteLine($"pdf ok: {pdfPages(blocks)} pages");
                }
                else output.WriteLine("report: no pages");
            }
            catch (Exception e) { output.WriteLine($"report: failed ({e.GetType().Name}: {e.Message})"); }
            output.WriteLine(ok ? "selftest ok" : "selftest FAILED");
            return ok ? 0 : 1;
        }
        catch (Exception e)
        {
            output.WriteLine($"error: {e.GetType().Name}: {e.Message}");
            output.WriteLine("selftest FAILED");
            return 1;
        }
    }

    /// <summary>The PDF page count for --selftest: Avalonia started headless (works over SSH, no display).
    /// Uses Program's shared options (fonts, logging) so it can't drift from the real app.</summary>
    public static int HeadlessPdfPages(IReadOnlyList<DokuBlock> blocks)
    {
        Program.ApplyCommonOptions(AppBuilder.Configure<App>().UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }))
            .SetupWithoutStarting();
        using var ms = new MemoryStream();
        var t = ReportPdf.WriteAsync(ms, blocks, ReportPageSetup.For(true, DateTime.Now));
        while (!t.IsCompleted) Dispatcher.UIThread.RunJobs();
        return t.GetAwaiter().GetResult();
    }
}
