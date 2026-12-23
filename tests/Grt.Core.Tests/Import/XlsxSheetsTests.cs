// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.IO.Compression;
using System.Text;
using Grt.Core.Import;
using Xunit;

namespace Grt.Core.Tests.Import;

public class XlsxSheetsTests
{
    const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    const string Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>A workbook whose sheets are listed in <paramref name="sheets"/> order; each points at its part, through
    /// relationship ids numbered backwards (sheets naming one part share it; the first one's rows are written).</summary>
    internal static MemoryStream Book(string? sharedStrings, params (string Name, string Part, string Rows)[] sheets)
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Put(string path, string xml)
            {
                using var w = new StreamWriter(zip.CreateEntry(path).Open(), new UTF8Encoding(false));
                w.Write(xml);
            }
            Put("xl/workbook.xml", $"<workbook xmlns=\"{Main}\" xmlns:r=\"{Rel}\"><sheets>"
                + string.Concat(sheets.Select((s, i) => $"<sheet name=\"{s.Name}\" sheetId=\"{i + 1}\" r:id=\"rId{sheets.Length - i}\"/>"))
                + "</sheets></workbook>");
            Put("xl/_rels/workbook.xml.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                + string.Concat(sheets.Select((s, i) => $"<Relationship Id=\"rId{sheets.Length - i}\" Target=\"{s.Part}\"/>"))
                + "</Relationships>");
            if (sharedStrings != null) Put("xl/sharedStrings.xml", $"<sst xmlns=\"{Main}\">{sharedStrings}</sst>");
            foreach (var s in sheets.DistinctBy(s => s.Part))
                Put("xl/" + s.Part, $"<worksheet xmlns=\"{Main}\"><sheetData>{s.Rows}</sheetData></worksheet>");
        }
        ms.Position = 0;
        return ms;
    }

    [Fact]
    public void Cells_SharedInlineNumberAndRichText_GapsKeepTheirColumns()
    {
        using var book = Book("<si><t>a</t></si><si><r><t>b</t></r><r><t>c</t></r></si>",
            ("S", "worksheets/sheet1.xml",
                "<row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c><c r=\"C1\"><v>2620.5</v></c></row>"
                + "<row r=\"2\"><c r=\"B2\" t=\"inlineStr\"><is><t>in</t></is></c><c r=\"D2\" t=\"s\"><v>1</v></c></row>"));
        var sheet = Assert.Single(XlsxSheets.Read(book));
        Assert.Equal("S", sheet.Name);
        Assert.Equal([["a", "", "2620.5"], ["", "in", "", "bc"]], sheet.Rows);
    }

    [Fact]
    public void Sheets_InWorkbookOrder_NotPartOrder()
    {
        using var book = Book(null,
            ("Second part", "worksheets/sheet2.xml", "<row><c t=\"inlineStr\"><is><t>2</t></is></c></row>"),
            ("First part", "worksheets/sheet1.xml", "<row><c t=\"inlineStr\"><is><t>1</t></is></c></row>"));
        var sheets = XlsxSheets.Read(book);
        Assert.Equal(["Second part", "First part"], sheets.Select(s => s.Name));
        Assert.Equal([[["2"]], [["1"]]], sheets.Select(s => s.Rows));
    }

    [Fact]
    public void ColumnsPast255_LeftOut()
    {
        using var book = Book(null, ("S", "worksheets/sheet1.xml",
            "<row><c r=\"XFD1\" t=\"inlineStr\"><is><t>far</t></is></c></row>"
            + "<row><c r=\"IV2\" t=\"inlineStr\"><is><t>IV</t></is></c><c r=\"IW2\" t=\"inlineStr\"><is><t>IW</t></is></c></row>"
            + "<row><c r=\"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA3\" t=\"inlineStr\"><is><t>overflow</t></is></c></row>"));
        var row = Assert.Single(Assert.Single(XlsxSheets.Read(book)).Rows);
        Assert.Equal(256, row.Count);
        Assert.Equal("IV", row[255]);
    }

    /// <summary>A zip that is cut short or holds broken XML is damage (InvalidDataException), as a damaged .xls is.</summary>
    [Fact]
    public void Damaged_Throws()
    {
        using var good = Book(null, ("S", "worksheets/sheet1.xml", "<row><c t=\"inlineStr\"><is><t>1</t></is></c></row>"));
        var bytes = good.ToArray();
        Assert.Throws<InvalidDataException>(() => XlsxSheets.Read(new MemoryStream(bytes[..(bytes.Length / 2)])));
        using var badXml = Book(null, ("S", "worksheets/sheet1.xml", "<row><c>"));
        Assert.Throws<InvalidDataException>(() => XlsxSheets.Read(badXml));
    }

    static Task Bounded(Action read, int maxMb) => Task.Run(() =>
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        try { read(); } catch (InvalidDataException) { }
        var mb = (GC.GetAllocatedBytesForCurrentThread() - before) >> 20;
        Assert.True(mb < maxMb, $"{mb} MB allocated");
    });

    /// <summary>Sheets listed many times over one part read it once, as the .xls reader reads a sheet offset once.</summary>
    [Fact(Timeout = 30_000)]
    public async Task OnePartListedManyTimes_ReadOnce()
    {
        var rows = string.Concat(Enumerable.Range(1, 20_000).Select(r => $"<row><c t=\"inlineStr\"><is><t>{r}</t></is></c></row>"));
        using var book = Book(null, [.. Enumerable.Range(0, 256).Select(i => ($"S{i}", "worksheets/sheet1.xml", rows))]);
        IReadOnlyList<XlsxSheet>? sheets = null;
        await Bounded(() => sheets = XlsxSheets.Read(book), 64);
        Assert.Equal(20_000, Assert.Single(sheets!).Rows.Count);
        Assert.Equal("S0", sheets![0].Name);
    }

    /// <summary>A part that unpacks to more than 16 MB is damage, found before it is parsed.</summary>
    [Fact(Timeout = 30_000)]
    public async Task PartOver16MB_DamagedWithoutParsingIt()
    {
        using var ok = Book(null, ("S", "worksheets/sheet1.xml", new string(' ', 16_000_000)));
        Assert.Single(XlsxSheets.Read(ok));
        using var big = Book(null, ("S", "worksheets/sheet1.xml", new string(' ', (16 << 20) + 1)));
        await Bounded(() => Assert.Throws<InvalidDataException>(() => XlsxSheets.Read(big)), 8);
    }

    /// <summary>All parts read (sheets and shared strings) may unpack to at most 32 MB together, each under its own
    /// 16 MB: many big parts in a small zip are damage.</summary>
    [Fact(Timeout = 30_000)]
    public async Task PartsOver32MBTogether_Damaged() => await Task.Run(() =>
    {
        var big = new string(' ', 10 << 20);
        using var ok = Book($"<si><t>a</t></si>{big}", ("A", "worksheets/a.xml", big), ("B", "worksheets/b.xml", big));
        Assert.Equal(2, XlsxSheets.Read(ok).Count);
        using var shared = Book($"<si><t>a</t></si>{big}",
            ("A", "worksheets/a.xml", big), ("B", "worksheets/b.xml", big), ("C", "worksheets/c.xml", "<row><c><v>1</v></c></row>" + new string(' ', 3 << 20)));
        Assert.Throws<InvalidDataException>(() => XlsxSheets.Read(shared));
    }, TestContext.Current.CancellationToken);

    [Fact(Timeout = 30_000)]
    public async Task MoreThan256Sheets_Damaged() => await Task.Run(() =>
    {
        static MemoryStream Sheets(int n) => Book(null,
            [.. Enumerable.Range(0, n).Select(i => ($"S{i}", $"worksheets/sheet{i}.xml", "<row><c t=\"inlineStr\"><is><t>a</t></is></c></row>"))]);
        using var most = Sheets(256);
        Assert.Equal(256, XlsxSheets.Read(most).Count);
        using var tooMany = Sheets(257);
        Assert.Throws<InvalidDataException>(() => XlsxSheets.Read(tooMany));
    }, TestContext.Current.CancellationToken);

    /// <summary>More than 500 000 cells in all, the gaps counted, is damage.</summary>
    [Fact(Timeout = 30_000)]
    public async Task TooManyCells_Damaged() => await Task.Run(() =>
    {
        static MemoryStream Rows(int n) => Book(null, ("S", "worksheets/sheet1.xml",
            string.Concat(Enumerable.Range(1, n).Select(r => $"<row><c r=\"IV{r}\"><v>1</v></c></row>"))));
        using var most = Rows(1953);   // 1953 × 256 = 499 968 cells
        Assert.Equal(1953, Assert.Single(XlsxSheets.Read(most)).Rows.Count);
        using var tooMany = Rows(1954);
        Assert.Throws<InvalidDataException>(() => XlsxSheets.Read(tooMany));
    }, TestContext.Current.CancellationToken);

    /// <summary>More than 16M characters of cell text in all, a shared string counted in every cell that shows it, is
    /// damage: one long shared string in many cells would blow up every copy made of the cells after.</summary>
    [Fact(Timeout = 30_000)]
    public async Task OneLongSharedStringInManyCells_OverTheCharBudget_Damaged() => await Task.Run(() =>
    {
        var si = $"<si><t>{new string('a', 100_000)}</t></si>";
        static string Cells(int n) => string.Concat(Enumerable.Range(1, n).Select(r => "<row><c t=\"s\"><v>0</v></c></row>"));
        using var most = Book(si, ("S", "worksheets/sheet1.xml", Cells(160)));   // 16 000 000 chars
        Assert.Equal(160, Assert.Single(XlsxSheets.Read(most)).Rows.Count);
        using var tooMany = Book(si, ("S", "worksheets/sheet1.xml", Cells(170)));   // 17 000 000 chars
        Assert.True(tooMany.Length < 100_000);
        Assert.Throws<InvalidDataException>(() => XlsxSheets.Read(tooMany));
    }, TestContext.Current.CancellationToken);

    /// <summary>A stream that can't seek, giving "PK" over and over, and counting what was read.</summary>
    sealed class Endless(long length) : Stream
    {
        public long Taken { get; private set; }
        public override int Read(byte[] buffer, int offset, int count)
        {
            var n = (int)Math.Min(count, length - Taken);
            for (var i = 0; i < n; i++) buffer[offset + i] = (byte)((Taken + i) % 2 == 0 ? 'P' : 'K');
            Taken += n;
            return n;
        }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>A stream that can't seek is copied only up to the 20 MB file limit, not read whole.</summary>
    [Fact(Timeout = 30_000)]
    public void NonSeekableStream_Over20MB_DamagedWithoutReadingItAll()
    {
        var s = new Endless(64 << 20);
        Assert.Throws<InvalidDataException>(() => XlsxSheets.Read(s));
        Assert.True(s.Taken <= XlsSheets.MaxBytes + (1 << 20), $"{s.Taken} bytes read");
    }

    /// <summary>A part whose zip header claims a few bytes but holds 20 MB is refused, not read past its claim: the
    /// header's size is not trusted (.NET stops at it today; XlsxSheets also counts what it is given).</summary>
    [Fact(Timeout = 30_000)]
    public void PartUnpackingPastItsDeclaredSize_Damaged()
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var w = new StreamWriter(zip.CreateEntry("xl/workbook.xml", CompressionLevel.Optimal).Open(), new UTF8Encoding(false));
            w.Write($"<workbook xmlns=\"{Main}\"><sheets/>");
            w.Write(new string(' ', 20 << 20));
            w.Write("</workbook>");
        }
        var bytes = ms.ToArray();
        // Make the local and central headers claim 100 bytes unpacked.
        for (var i = 0; i + 4 <= bytes.Length; i++)
        {
            var sig = BitConverter.ToUInt32(bytes, i);
            if (sig == 0x04034b50) BitConverter.TryWriteBytes(bytes.AsSpan(i + 22, 4), 100u);
            else if (sig == 0x02014b50) BitConverter.TryWriteBytes(bytes.AsSpan(i + 24, 4), 100u);
        }
        Assert.Throws<InvalidDataException>(() => XlsxSheets.Read(new MemoryStream(bytes)));
    }

    [Fact]
    public void NotAWorkbook_GivesNoSheets()
    {
        Assert.Empty(XlsxSheets.Read(new MemoryStream(Encoding.UTF8.GetBytes("#,SPEED (FPS)"))));
        using var empty = new MemoryStream();
        using (new ZipArchive(empty, ZipArchiveMode.Create, leaveOpen: true)) { }
        empty.Position = 0;
        Assert.Empty(XlsxSheets.Read(empty));
    }
}
