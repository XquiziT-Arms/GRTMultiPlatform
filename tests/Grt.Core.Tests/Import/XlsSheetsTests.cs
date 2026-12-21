// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;
using Grt.Core.Import;
using Xunit;

namespace Grt.Core.Tests.Import;

public class XlsSheetsTests
{
    // ---- BIFF8 records ----

    static byte[] U16(int v) => BitConverter.GetBytes((ushort)v);
    static byte[] U32(uint v) => BitConverter.GetBytes(v);
    static byte[] F64(double v) => BitConverter.GetBytes(v);
    static byte[] Cat(params byte[][] parts) => parts.SelectMany(p => p).ToArray();
    static byte[] Rec(int type, params byte[][] parts) { var body = Cat(parts); return Cat(U16(type), U16(body.Length), body); }

    static byte[] Chars(string s, bool wide) => wide ? Encoding.Unicode.GetBytes(s) : Encoding.Latin1.GetBytes(s);
    /// <summary>XLUnicodeString: cch, flags, the characters.</summary>
    static byte[] Str(string s, bool wide = false) => Cat(U16(s.Length), [(byte)(wide ? 1 : 0)], Chars(s, wide));
    static byte[] Cell(int row, int col) => Cat(U16(row), U16(col), U16(15));
    internal static byte[] LabelSst(int row, int col, uint i) => Rec(0x00FD, Cell(row, col), U32(i));
    internal static byte[] Label(int row, int col, string s, bool wide = false) => Rec(0x0204, Cell(row, col), Str(s, wide));
    static byte[] Number(int row, int col, double v) => Rec(0x0203, Cell(row, col), F64(v));
    static byte[] Rk(int row, int col, uint rk) => Rec(0x027E, Cell(row, col), U32(rk));
    internal static byte[] Sst(params string[] strings) =>
        Rec(0x00FC, U32((uint)strings.Length), U32((uint)strings.Length), Cat(strings.Select(s => Str(s)).ToArray()));

    static byte[] Bof(int dt) => Rec(0x0809, U16(0x0600), U16(dt), U16(0), U16(0), U32(0), U32(0));
    static readonly byte[] Eof = Rec(0x000A);

    /// <summary>A workbook stream: globals (BOF, <paramref name="globals"/>, one BOUNDSHEET per sheet in tab order, EOF),
    /// then each sheet's BOF, cell records and EOF; <paramref name="reverse"/> writes the sheets backwards.</summary>
    internal static byte[] Biff(byte[] globals, (string Name, byte[] Cells)[] sheets, bool reverse = false, int dt = 0)
    {
        byte[] Bound(string name, uint at) => Rec(0x0085, U32(at), [0, (byte)dt, (byte)name.Length, 0], Encoding.Latin1.GetBytes(name));
        var head = Bof(5).Length + globals.Length + sheets.Sum(s => Bound(s.Name, 0).Length) + Eof.Length;
        var bodies = sheets.Select(s => Cat(Bof(0x10), s.Cells, Eof)).ToArray();
        var order = Enumerable.Range(0, sheets.Length).ToArray();
        if (reverse) Array.Reverse(order);
        var at = new uint[sheets.Length];
        var pos = (uint)head;
        foreach (var i in order) { at[i] = pos; pos += (uint)bodies[i].Length; }
        return Cat(Bof(5), globals, Cat(sheets.Select((s, i) => Bound(s.Name, at[i])).ToArray()), Eof, Cat(order.Select(i => bodies[i]).ToArray()));
    }

    // ---- OLE2 compound file, 512-byte sectors ----

    const uint End = 0xFFFFFFFE, Free = 0xFFFFFFFF;

    /// <summary>A compound file holding <paramref name="stream"/> as <paramref name="name"/>: in the mini stream when under
    /// 4096 bytes. <paramref name="fatSectors"/> pads the FAT (over 109 needs DIFAT sectors); <paramref name="cycle"/> makes
    /// the directory's sector point back at itself; <paramref name="exactMini"/> gives the root (the mini stream) the
    /// stream's own size, not whole 64-byte sectors; <paramref name="embedded"/> puts a storage holding a cut-short
    /// "Workbook" before ours in the directory (an embedded object).</summary>
    internal static byte[] Ole(byte[] stream, string name = "Workbook", int fatSectors = 1, bool cycle = false,
        bool exactMini = false, bool embedded = false)
    {
        const int S = 512;
        static int Secs(int bytes) => (bytes + S - 1) / S;
        var mini = stream.Length < 4096;
        var miniCount = mini ? (stream.Length + 63) / 64 : 0;
        var miniFatBytes = miniCount * 4;
        int dataSecs = Secs(stream.Length), miniFatSecs = Secs(miniFatBytes);
        int F = fatSectors, D;
        while (true)
        {
            D = F > 109 ? (F - 109 + 126) / 127 : 0;
            if (F + D + 1 + (mini ? miniFatSecs : 0) + dataSecs <= F * 128) break;
            F++;
        }
        var fat = Enumerable.Repeat(Free, F * 128).ToArray();
        for (var i = 0; i < F; i++) fat[i] = 0xFFFFFFFD;
        for (var i = 0; i < D; i++) fat[F + i] = 0xFFFFFFFC;
        var next = F + D;
        int Chain(int count)
        {
            var first = next;
            for (var i = 0; i < count; i++) fat[next + i] = i == count - 1 ? End : (uint)(next + i + 1);
            next += count;
            return count == 0 ? unchecked((int)End) : first;
        }
        var dir = Chain(1);
        var miniFat = mini ? Chain(miniFatSecs) : unchecked((int)End);
        var data = Chain(dataSecs);
        if (cycle) fat[dir] = (uint)dir;

        var file = new byte[S + next * S];
        void Put(int at, byte[] b) => b.CopyTo(file, at);
        int Off(int sector) => S + sector * S;
        Put(0, [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]);
        Put(24, U16(0x3E)); Put(26, U16(3)); Put(28, U16(0xFFFE)); Put(30, U16(9)); Put(32, U16(6));
        Put(44, U32((uint)F)); Put(48, U32((uint)dir)); Put(56, U32(4096));
        Put(60, U32((uint)miniFat)); Put(64, U32((uint)(mini ? miniFatSecs : 0)));
        Put(68, U32(D > 0 ? (uint)F : End)); Put(72, U32((uint)D));
        for (var i = 0; i < 109; i++) Put(76 + 4 * i, U32(i < F ? (uint)i : Free));
        for (var d = 0; d < D; d++)
        {
            for (var k = 0; k < 127; k++) { var f = 109 + d * 127 + k; Put(Off(F + d) + 4 * k, U32(f < F ? (uint)f : Free)); }
            Put(Off(F + d) + 508, U32(d == D - 1 ? End : (uint)(F + d + 1)));
        }
        for (var i = 0; i < fat.Length; i++) Put(Off(i / 128) + 4 * (i % 128), U32(fat[i]));

        byte[] Entry(string n, byte type, uint start, uint size, uint right = Free, uint child = Free)
        {
            var e = new byte[128];
            Encoding.Unicode.GetBytes(n).CopyTo(e, 0);
            U16((n.Length + 1) * 2).CopyTo(e, 64);
            e[66] = type;
            for (var k = 68; k < 80; k++) e[k] = 0xFF;   // no left sibling
            U32(right).CopyTo(e, 72);
            U32(child).CopyTo(e, 76);
            U32(start).CopyTo(e, 116);
            U32(size).CopyTo(e, 120);
            return e;
        }
        // Root's mini stream container lives in regular sectors (here: the data chain). Root's children: our stream
        // (entry 1), or the storage (1), whose right sibling is our stream (3) and whose child is its own Workbook (2).
        var rootSize = mini ? (uint)(exactMini ? stream.Length : miniCount * 64) : 0;
        Put(Off(dir), Entry("Root Entry", 5, mini ? (uint)data : End, rootSize, child: 1));
        if (embedded)
        {
            Put(Off(dir) + 128, Entry("MBD0001", 1, 0, 0, right: 3, child: 2));
            Put(Off(dir) + 256, Entry("Workbook", 2, mini ? 0u : (uint)data, 8));
        }
        Put(Off(dir) + (embedded ? 384 : 128), Entry(name, 2, mini ? 0u : (uint)data, (uint)stream.Length));
        if (mini)
            for (var i = 0; i < miniCount; i++) Put(Off(miniFat) + 4 * i, U32(i == miniCount - 1 ? End : (uint)(i + 1)));
        Put(Off(data), stream);
        return file;
    }

    static IReadOnlyList<XlsxSheet> Read(byte[] file) => XlsSheets.Read(new MemoryStream(file));
    static bool Throws(byte[] file)
    {
        try { Read(file); return false; }
        catch (InvalidDataException) { return true; }
    }

    static readonly (string, byte[])[] OneSheet = [("S", Cat(Label(0, 0, "a"), Number(0, 2, 2620.5)))];

    [Fact]
    public void Cells_EveryKind_GapsKeepTheirColumns_EmptyRowsLeftOut()
    {
        var cells = Cat(
            LabelSst(0, 0, 1), Label(0, 1, "Δ Avg", wide: true), Number(0, 3, 2620.5),
            Rk(2, 0, (37580u << 2) | 3),                                    // int ×100: 375.8
            Rk(2, 1, (uint)(BitConverter.DoubleToInt64Bits(1118.0) >> 32)),  // float
            Rec(0x00BD, U16(3), U16(1), U16(15), U32((7u << 2) | 2), U16(15), U32((unchecked((uint)-3) << 2) | 2), U16(2)),   // MULRK B4:C4
            Rec(0x0006, Cell(4, 0), F64(1.5), U16(0), U32(0), U16(0)),         // FORMULA, cached number
            Rec(0x0006, Cell(4, 1), [0, 0, 0, 0, 0, 0, 0xFF, 0xFF], U16(0), U32(0), U16(0)), Rec(0x0207, Str("text")),
            Rec(0x0205, Cell(4, 2), [1, 0]),                                     // BOOLERR true
            Rec(0x0201, Cell(5, 0)));                                            // BLANK: an empty row
        var sheet = Assert.Single(Read(Ole(Biff(Sst("x", "Speed (FPS)"), [("Rifle", cells)]))));
        Assert.Equal("Rifle", sheet.Name);
        Assert.Equal([["Speed (FPS)", "Δ Avg", "", "2620.5"], ["375.8", "1118"], ["", "7", "-3"], ["1.5", "text", "1"]], sheet.Rows);
    }

    [Fact]
    public void Sst_StringsSplitAcrossContinue_FlagReadAgainAtEachSplit()
    {
        // String 0 "abcdef" starts compressed and goes on in a CONTINUE as UTF-16 ("déΔf"); string 1 has rich-text runs
        // whose formatting bytes run over into a second CONTINUE; string 2 starts there, wide.
        var sst = Rec(0x00FC, U32(3), U32(3), U16(6), [0], Chars("ab", false));
        var c1 = Rec(0x003C, [1], Chars("déΔf", true), U16(2), [8], U16(1), Chars("gh", false), [0, 0]);
        var c2 = Rec(0x003C, [0, 0], Str("Δ Avg", wide: true));
        var book = Biff(Cat(sst, c1, c2), [("S", Cat(LabelSst(0, 0, 0), LabelSst(0, 1, 1), LabelSst(0, 2, 2)))]);
        Assert.Equal([["abdéΔf", "gh", "Δ Avg"]], Assert.Single(Read(Ole(book))).Rows);
    }

    [Fact]
    public void Sst_SplitRightBeforeTheCharacters_StillReadsTheFlag()
    {
        var sst = Rec(0x00FC, U32(1), U32(1), U16(3), [0]);
        var c = Rec(0x003C, [1], Chars("ΔΔΔ", true));
        Assert.Equal([["ΔΔΔ"]], Assert.Single(Read(Ole(Biff(Cat(sst, c), [("S", LabelSst(0, 0, 0))])))).Rows);
    }

    [Fact]
    public void Sheets_InTabOrder_NotStreamOrder()
    {
        var book = Biff([], [("First", Label(0, 0, "1")), ("Second", Label(0, 0, "2"))], reverse: true);
        var sheets = Read(Ole(book));
        Assert.Equal(["First", "Second"], sheets.Select(s => s.Name));
        Assert.Equal([[["1"]], [["2"]]], sheets.Select(s => s.Rows));
    }

    [Fact]
    public void ChartSheets_LeftOut()
    {
        Assert.Empty(Read(Ole(Biff([], OneSheet, dt: 2))));
    }

    [Fact]
    public void MiniStreamOrRegular_ExtraDifat_BookName_SameCells()
    {
        var small = Biff([], OneSheet);
        var big = Biff([], [("S", Cat(Label(0, 0, "a"), Number(0, 2, 2620.5), Label(1, 0, new string('x', 6000))))]);
        Assert.True(small.Length < 4096 && big.Length > 4096);
        List<List<string>> expected = [["a", "", "2620.5"]];
        Assert.Equal(expected, Assert.Single(Read(Ole(small))).Rows);
        Assert.Equal(expected, Assert.Single(Read(Ole(big))).Rows[..1]);
        Assert.Equal(expected, Assert.Single(Read(Ole(small, fatSectors: 240))).Rows);   // two DIFAT sectors
        Assert.Equal(expected, Assert.Single(Read(Ole(big, fatSectors: 110))).Rows[..1]);
        Assert.Equal(expected, Assert.Single(Read(Ole(small, name: "Book"))).Rows);
        Assert.Empty(Read(Ole(small, name: "Other")));
    }

    [Fact]
    public void NotACompoundFile_GivesNoSheets()
    {
        Assert.Empty(Read(Encoding.UTF8.GetBytes("#,SPEED (FPS),Δ AVG (FPS)")));
        Assert.Empty(Read([]));
    }

    [SampleFact(Timeout = 30_000)]
    public async Task Damaged_Throws_NeverHangs() => await Task.Run(() =>
    {
        var good = Ole(Biff([], OneSheet));
        var garbage = new byte[2048];
        new Random(7).NextBytes(garbage);
        good.AsSpan(0, 8).CopyTo(garbage);
        byte[][] bad =
        [
            good[..600],                     // truncated
            garbage,                          // the signature, then noise
            Ole(Biff([], OneSheet), cycle: true),   // a sector chain that loops
            Ole(Biff([], OneSheet)[..^10]),   // a record cut short
        ];
        for (var i = 0; i < bad.Length; i++) Assert.True(Throws(bad[i]), $"case {i}");
        var real = File.ReadAllBytes(Path.Combine(Repo.Root, "validation", "chrono", "Garmin C1", "Garmin-C1-Single-Rifle_Bullet_2026-09-07_10-49-41.xls"));
        // Every cut of a real file: too short for a header gives no sheets; a longer cut is damage, or (cut inside the
        // unused end of the last sector) the whole file's cells, never some other cells.
        var whole = Read(real);
        for (var n = 0; n < real.Length; n += 97)
        {
            if (n < 512) { Assert.Empty(Read(real[..n])); continue; }
            if (Throws(real[..n])) continue;
            var cut = Read(real[..n]);
            Assert.True(n > real.Length - 512, $"cut at {n} of {real.Length} read");
            // names and cells apart: xUnit v3 compares a tuple with the tuple's own Equals (the lists by reference)
            Assert.Equal(whole.Select(s => s.Name), cut.Select(s => s.Name));
            Assert.Equal(whole.Select(s => s.Rows), cut.Select(s => s.Rows));
        }
    });

    [Fact]
    public void MiniStream_SizeNotWholeSectors_Read()
    {
        var small = Biff([], OneSheet);
        Assert.NotEqual(0, small.Length % 64);
        Assert.Equal([["a", "", "2620.5"]], Assert.Single(Read(Ole(small, exactMini: true))).Rows);
    }

    [Fact]
    public void Workbook_OnlyAChildOfTheRoot_NotOneInsideAnEmbeddedObject()
    {
        Assert.Equal([["a", "", "2620.5"]], Assert.Single(Read(Ole(Biff([], OneSheet), embedded: true))).Rows);
        Assert.Equal([["a", "", "2620.5"]], Assert.Single(Read(Ole(Biff([], OneSheet), embedded: true, name: "Book"))).Rows);
    }

    // ---- Untrusted files: bounded memory and time (findings 1-3) ----

    /// <summary>Runs <paramref name="read"/> on a worker thread and checks it allocated under <paramref name="maxMb"/>; the
    /// caller's [Fact] Timeout stops a hang. Damage (InvalidDataException) is an accepted outcome.</summary>
    static Task Bounded(Action read, int maxMb = 32) => Task.Run(() =>
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        try { read(); } catch (InvalidDataException) { }
        var mb = (GC.GetAllocatedBytesForCurrentThread() - before) >> 20;
        Assert.True(mb < maxMb, $"{mb} MB allocated");
    });

    static void Header(byte[] f, uint fatCount, uint dir, uint cutoff, uint miniFat, uint difat)
    {
        new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 }.CopyTo(f, 0);
        U16(0x3E).CopyTo(f, 24); U16(3).CopyTo(f, 26); U16(0xFFFE).CopyTo(f, 28); U16(9).CopyTo(f, 30); U16(6).CopyTo(f, 32);
        U32(fatCount).CopyTo(f, 44); U32(dir).CopyTo(f, 48); U32(cutoff).CopyTo(f, 56); U32(miniFat).CopyTo(f, 60);
        U32(difat).CopyTo(f, 68);
    }

    /// <summary>The reviewer's case A: a FAT of <paramref name="n"/> copies of sector 0 (the header and a DIFAT sector
    /// that names itself as the next), and a directory chain looping on itself (fat[1] = 1).</summary>
    static byte[] FatOfOneSectorRepeated(int n)
    {
        var f = new byte[512 + n * 512];
        Header(f, (uint)n, 1, 4096, End, 2);
        for (var i = 0; i < 109; i++) U32(0).CopyTo(f, 76 + 4 * i);
        for (var k = 0; k < 128; k++) U32(Free).CopyTo(f, 512 + 4 * k);
        U32(0xFFFFFFFD).CopyTo(f, 512); U32(1).CopyTo(f, 516);
        for (var k = 0; k < 127; k++) U32(0).CopyTo(f, 1536 + 4 * k);
        U32(2).CopyTo(f, 1536 + 508);
        return f;
    }

    [Fact(Timeout = 30_000)]
    public async Task FatSectorRepeated_ChainLoop_DamagedWithLittleMemory()
    {
        var f = FatOfOneSectorRepeated(2048);   // 1 MB
        await Bounded(() => Assert.True(Throws(f)));
        // A FAT sector listed twice in the DIFAT, the file otherwise good.
        var twice = Ole(Biff([], OneSheet), fatSectors: 2);
        U32(0).CopyTo(twice, 80);
        Assert.True(Throws(twice));
    }

    [Fact(Timeout = 30_000)]
    public async Task MiniChainLoop_EverythingInTheMiniStream_DamagedWithLittleMemory()
    {
        // The cutoff at its maximum sends a 1 MB stream through the mini FAT, whose sector 0 points at itself.
        var f = Ole(Biff([], OneSheet));
        U32(0xFFFFFFFF).CopyTo(f, 56);
        var miniFatSector = BitConverter.ToUInt32(f, 60);
        U32(0).CopyTo(f, 512 + (int)miniFatSector * 512);
        var dir = BitConverter.ToUInt32(f, 48);
        U32(1 << 20).CopyTo(f, 512 + (int)dir * 512 + 128 + 120);
        await Bounded(() => Assert.True(Throws(f)), maxMb: 4);
    }

    /// <summary>The reviewer's case B: <paramref name="k"/> BOUNDSHEETs all pointing at one sheet of <paramref name="m"/>
    /// rows.</summary>
    static byte[] OneSheetListed(int k, int m)
    {
        byte[] Bound(uint at) => Rec(0x0085, U32(at), [0, 0, 1, 0], [(byte)'S']);
        var sst = Sst("x");
        var head = Bof(5).Length + sst.Length + k * Bound(0).Length + Eof.Length;
        var body = Cat(Bof(0x10), Cat(Enumerable.Range(0, m).Select(r => LabelSst(r, 0, 0)).ToArray()), Eof);
        return Cat(Bof(5), sst, Cat(Enumerable.Range(0, k).Select(_ => Bound((uint)head)).ToArray()), Eof, body);
    }

    [Fact(Timeout = 30_000)]
    public async Task OneSheetListedManyTimes_ReadOnce()
    {
        var f = Ole(OneSheetListed(1000, 1000));
        IReadOnlyList<XlsxSheet>? sheets = null;
        await Bounded(() => sheets = Read(f));
        Assert.Equal(1000, Assert.Single(sheets!).Rows.Count);
    }

    [Fact]
    public void MoreThan256Sheets_Damaged()
    {
        var sheets = Enumerable.Range(0, 257).Select(i => ($"S{i}", Label(0, 0, "a"))).ToArray();
        Assert.Equal(256, Read(Ole(Biff([], sheets[..256]))).Count);
        Assert.True(Throws(Ole(Biff([], sheets))));
    }

    [Fact(Timeout = 30_000)]
    public async Task ColumnsPast255_LeftOut()
    {
        var cells = Cat(Cat(Enumerable.Range(0, 1000).Select(r => Label(r, 65535, "far")).ToArray()),
            Label(1000, 255, "IV"), Label(1000, 256, "IW"),
            Rec(0x00BD, U16(1001), U16(254), U16(15), U32((7u << 2) | 2), U16(15), U32((8u << 2) | 2), U16(15), U32((9u << 2) | 2), U16(256)));
        IReadOnlyList<XlsxSheet>? sheets = null;
        await Bounded(() => sheets = Read(Ole(Biff([], [("S", cells)]))));
        var rows = Assert.Single(sheets!).Rows;
        Assert.Equal(2, rows.Count);
        Assert.Equal([256, 256], rows.Select(r => r.Count));
        Assert.Equal(("IV", "7", "8"), (rows[0][255], rows[1][254], rows[1][255]));
    }

    [Fact(Timeout = 30_000)]
    public async Task TooManyCells_Damaged()
    {
        // 3000 rows padded out to column 255: 768 000 cells, over the 500 000 a workbook may give.
        var cells = Cat(Enumerable.Range(0, 3000).Select(r => Label(r, 255, "a")).ToArray());
        await Bounded(() => Assert.True(Throws(Ole(Biff([], [("S", cells)])))), maxMb: 64);
    }

    /// <summary>More than 16M characters of cell text in all, a shared string counted in every cell that shows it, is
    /// damage.</summary>
    [Fact(Timeout = 30_000)]
    public async Task OneLongSharedStringInManyCells_OverTheCharBudget_Damaged()
    {
        var sst = Sst(new string('a', 60_000));
        byte[] Cells(int n) => Cat(Enumerable.Range(0, n).Select(r => LabelSst(r, 0, 0)).ToArray());
        Assert.Equal(270, Assert.Single(Read(Ole(Biff(sst, [("S", Cells(270))])))).Rows.Count);   // 16 200 000 chars
        await Bounded(() => Assert.True(Throws(Ole(Biff(sst, [("S", Cells(290))])))));         // 17 400 000 chars
    }

    [Fact(Timeout = 30_000)]
    public async Task Over20MB_DamagedWithoutReadingIt()
    {
        var big = new byte[20 * 1024 * 1024 + 1];
        Ole(Biff([], OneSheet)).CopyTo(big, 0);
        await Bounded(() => Assert.True(Throws(big)), maxMb: 4);
    }
}
