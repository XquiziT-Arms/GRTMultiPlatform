// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>On a crash every changed load is written to a recovery copy; the user's own file is never touched.</summary>
public sealed class CrashRecoveryTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("grt-crash-").FullName;
    string Folder => Path.Combine(_tmp, "session", "Recovered");

    public void Dispose() => Directory.Delete(_tmp, recursive: true);

    LoadDocument Saved(string name, bool change)
    {
        var doc = LoadDocument.CreateNew();
        GrtLoadFile.Save(doc, Path.Combine(_tmp, name + ".grtload"));
        if (change) doc.Set("caliber", "name", "changed " + name);
        return doc;
    }

    static LoadDocument Untitled()
    {
        var doc = LoadDocument.CreateNew();
        doc.Set("caliber", "name", "x");
        return doc;
    }

    [Fact]
    public void SavedLoad_WrittenNextToIt_OriginalUntouched()
    {
        var doc = Saved("Load A", change: true);
        var original = File.ReadAllBytes(doc.Path!);
        var written = CrashRecovery.Save([doc], Folder);
        var copy = Path.Combine(_tmp, "Load A.recovered.grtload");
        Assert.Equal([copy], written);
        Assert.Equal("changed Load A", GrtLoadFile.Open(copy).Get("caliber", "name"));
        Assert.Equal(original, File.ReadAllBytes(Path.Combine(_tmp, "Load A.grtload")));
        Assert.Equal(Path.Combine(_tmp, "Load A.grtload"), doc.Path);
        Assert.True(doc.Changed);
    }

    [Fact]
    public void UnchangedLoads_NotWritten()
    {
        Assert.Empty(CrashRecovery.Save([Saved("B", change: false), LoadDocument.CreateNew()], Folder));
        Assert.False(Directory.Exists(Folder));
    }

    [Fact]
    public void UnsavedLoads_InTheSessionFolder_EachItsOwnName()
    {
        var written = CrashRecovery.Save([Untitled(), Untitled()], Folder);
        Assert.Equal(2, written.Count);
        Assert.All(written, p => Assert.Equal(Folder, Path.GetDirectoryName(p)));
        Assert.Equal(written.Count, written.Distinct().Count());
        Assert.All(written, p => Assert.EndsWith(".recovered.grtload", p));
    }

    [Fact]
    public void FolderGone_FallsBackToTheSessionFolder()
    {
        var sub = Directory.CreateDirectory(Path.Combine(_tmp, "gone")).FullName;
        var doc = LoadDocument.CreateNew();
        GrtLoadFile.Save(doc, Path.Combine(sub, "C.grtload"));
        doc.Set("caliber", "name", "y");
        Directory.Delete(sub, recursive: true);
        var written = CrashRecovery.Save([doc], Folder);
        Assert.Equal([Path.Combine(Folder, "C.recovered.grtload")], written);
    }

    [Fact]
    public void NeverOverwritesAnOpenLoadsFile()
    {
        // a load whose own file is named like another's recovery copy
        var a = Saved("D", change: true);
        var b = Saved("D.recovered", change: true);
        var before = File.ReadAllBytes(b.Path!);
        var written = CrashRecovery.Save([a, b], Folder);
        Assert.Equal(2, written.Count);
        Assert.DoesNotContain(b.Path!, written);
        Assert.Equal(before, File.ReadAllBytes(b.Path!));
    }

    /// <summary>Write is what Save runs on the documents' copies (GMP Web hands it its own: a load's file in its loads
    /// folder, a copy kept in the browser): next to the file, else in the folder, never over an open file.</summary>
    [Fact]
    public void Write_TheCopiesAsSaveDoes_NextToTheFileOrInTheFolder_NeverOverAnOpenFile()
    {
        var doc = Saved("E", change: true);
        var open = Path.Combine(_tmp, "E.recovered.grtload");
        var written = CrashRecovery.Write([new(doc.Snapshot(), doc.Path, doc.Caption), new(Untitled().Snapshot(), null, "Mine: new")],
            Folder, [open]);
        Assert.Equal([Path.Combine(_tmp, "E 2.recovered.grtload"), Path.Combine(Folder, "Mine- new.recovered.grtload")], written);
        Assert.Equal("changed E", GrtLoadFile.Open(written[0]).Get("caliber", "name"));
        Assert.False(File.Exists(open));
        Assert.Equal(written, CrashRecovery.TakeNotice(Folder));
        Assert.Equal(CrashRecovery.FolderName, Path.GetFileName(CrashRecovery.DefaultFolder()));
    }

    [Fact]
    public void NeverThrows()
    {
        Assert.Empty(CrashRecovery.Save([Untitled()], "\0bad"));
        Assert.Empty(CrashRecovery.Save(Throwing(), Folder));
    }

    static IEnumerable<LoadDocument> Throwing()
    {
        yield return Untitled();
        throw new InvalidOperationException();
    }

    [Fact]
    public void Notice_ListsTheCopies_ThenIsGone()
    {
        var written = CrashRecovery.Save([Untitled()], Folder);
        Assert.Equal(written, CrashRecovery.TakeNotice(Folder));
        Assert.Empty(CrashRecovery.TakeNotice(Folder));
        Assert.Empty(CrashRecovery.TakeNotice(Path.Combine(_tmp, "none")));
    }

    [Fact]
    public async Task Guarded_ShowsTheErrorInsteadOfCrashing()
    {
        var shown = new List<string>();
        await CrashRecovery.GuardAsync(() => throw new InvalidOperationException("boom"),
            m => { shown.Add(m); return Task.CompletedTask; });
        Assert.Equal([Strings.Format("App_StartFailed", "boom")], shown);
    }
}
