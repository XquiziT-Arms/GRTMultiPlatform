// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Grt.Core.Import;

/// <summary>The cell text of an Excel 97-2003 .xls workbook, no formatting, in the shape of
/// <see cref="XlsxSheets"/>: an OLE2 compound file whose "Workbook" (or "Book") stream holds BIFF8 records. Strings
/// (shared, LABEL, a formula's cached text), numbers (NUMBER, RK, MULRK, a formula's cached value, as invariant
/// shortest round-trip text) and booleans ("1"/"0"). A cell keeps its column (the gaps become ""); empty rows are left
/// out. Worksheets come in tab order; chart and macro sheets are left out. The file is untrusted: memory and time stay
/// in proportion to its size (at most <see cref="MaxBytes"/>, <see cref="MaxSheets"/> sheets, columns A-IV as in BIFF8,
/// <see cref="MaxCells"/> cells counting the gaps, <see cref="MaxChars"/> characters of cell text, a shared string
/// counted in every cell that shows it).</summary>
public static class XlsSheets
{
    static ReadOnlySpan<byte> Signature => [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
    const uint MaxSector = 0xFFFFFFFA;   // above this: end of chain, FAT/DIFAT sector, free
    public const int MaxBytes = 20 << 20, MaxSheets = 256, MaxColumns = 256, MaxCells = 500_000, MaxChars = 16 << 20;

    /// <summary>The sheets; none when the stream is not a compound file or holds no workbook. Throws
    /// InvalidDataException when the file is damaged, encrypted, older than Excel 97 or over the limits.</summary>
    public static IReadOnlyList<XlsxSheet> Read(Stream stream)
    {
        var size = stream.CanSeek ? stream.Length - stream.Position : 0;
        if (size > MaxBytes) throw Damaged("too big");
        using var ms = new MemoryStream((int)size);
        var buffer = new byte[81920];
        for (int n; (n = stream.Read(buffer)) > 0; ms.Write(buffer, 0, n))
            if (ms.Length + n > MaxBytes) throw Damaged("too big");
        var data = ms.Length == ms.Capacity ? ms.GetBuffer() : ms.ToArray();
        if (data.Length < 512 || !data.AsSpan(0, 8).SequenceEqual(Signature)) return [];
        try
        {
            return Workbook(data) is { } book ? Sheets(book) : [];
        }
        catch (Exception e) when (e is ArgumentException or IndexOutOfRangeException or OverflowException or KeyNotFoundException)
        {
            throw Damaged();
        }
    }

    static InvalidDataException Damaged(string what = "damaged") => new($"the .xls workbook is {what}");

    // ---- OLE2 compound file ----

    delegate ReadOnlySpan<byte> SectorOf(uint n);

    static byte[]? Workbook(byte[] data)
    {
        var shift = U16(data, 30);
        var miniShift = U16(data, 32);
        if (shift is not (9 or 12) || miniShift != 6) throw Damaged();
        int ss = 1 << shift, perSector = ss / 4;
        var sectors = (data.Length - ss + ss - 1) / ss;   // sector 0 starts after the header sector
        ReadOnlySpan<byte> Sector(uint n)
        {
            if (n >= sectors) throw Damaged();
            var at = (long)(n + 1) * ss;
            return data.AsSpan((int)at, (int)Math.Min(ss, data.Length - at));
        }

        // DIFAT: 109 entries in the header, the rest in a chain of DIFAT sectors (last entry: the next one).
        var fatCount = U32(data, 44);
        if (fatCount > sectors) throw Damaged();
        var fatSectors = new List<uint>();
        var listed = new HashSet<uint>();
        for (var i = 0; i < 109 && fatSectors.Count < fatCount; i++) fatSectors.Add(U32(data, 76 + 4 * i));
        var difat = U32(data, 68);
        for (var seen = 0; fatSectors.Count < fatCount; seen++)
        {
            if (difat >= MaxSector || seen > sectors) throw Damaged();
            var s = Sector(difat);
            if (s.Length < ss) throw Damaged();
            for (var k = 0; k < perSector - 1 && fatSectors.Count < fatCount; k++) fatSectors.Add(U32(s, 4 * k));
            difat = U32(s, ss - 4);
        }
        foreach (var f in fatSectors) if (!listed.Add(f)) throw Damaged();   // a FAT sector listed twice
        var fat = new uint[fatSectors.Count * perSector];
        for (var i = 0; i < fatSectors.Count; i++)
        {
            var s = Sector(fatSectors[i]);
            if (s.Length < ss) throw Damaged();
            for (var k = 0; k < perSector; k++) fat[i * perSector + k] = U32(s, 4 * k);
        }

        // A chain of sectors, guarded against loops (a sector twice) and sectors past the FAT or the file: it is never
        // longer than the sectors that exist.
        byte[] Chain(uint first, uint[] table, SectorOf sector, long size = -1)
        {
            using var bytes = new MemoryStream();
            var seen = new HashSet<uint>();
            for (var n = first; n < MaxSector; n = table[n])
            {
                if (n >= table.Length || !seen.Add(n)) throw Damaged();
                bytes.Write(sector(n));
                if (size >= 0 && bytes.Length >= size) break;
            }
            if (size > bytes.Length) throw Damaged();
            if (size >= 0) bytes.SetLength(size);
            return bytes.ToArray();
        }

        var dir = Chain(U32(data, 48), fat, Sector);
        if (dir.Length < 128) throw Damaged();
        var entries = Enumerable.Range(0, dir.Length / 128).Select(i => dir.AsSpan(i * 128, 128).ToArray()).ToList();
        string Name(byte[] e) => Encoding.Unicode.GetString(e, 0, Math.Clamp(U16(e, 64) - 2, 0, 62) & ~1);
        var root = entries[0];
        if (root[66] != 5) throw Damaged();
        // Root's children: the tree of siblings (left at 68, right at 72) under root's child (76). Storages below them
        // (an embedded object's own Workbook) are not looked into.
        var children = new List<byte[]>();
        var seenEntries = new HashSet<uint>();
        var todo = new Stack<uint>([U32(root, 76)]);
        while (todo.Count > 0)
        {
            var i = todo.Pop();
            if (i >= MaxSector) continue;
            if (i >= entries.Count || !seenEntries.Add(i)) throw Damaged();
            children.Add(entries[(int)i]);
            todo.Push(U32(entries[(int)i], 68));
            todo.Push(U32(entries[(int)i], 72));
        }
        var entry = children.FirstOrDefault(e => e[66] == 2 && Name(e).Equals("Workbook", StringComparison.OrdinalIgnoreCase))
            ?? children.FirstOrDefault(e => e[66] == 2 && Name(e).Equals("Book", StringComparison.OrdinalIgnoreCase));
        if (entry == null) return null;

        var start = U32(entry, 116);
        long size = U32(entry, 120);
        if (size == 0) return [];
        if (size >= U32(data, 56)) return Chain(start, fat, Sector, size);

        // A small stream: 64-byte sectors of the mini stream (root's data), listed in the mini FAT.
        var miniData = Chain(U32(root, 116), fat, Sector, U32(root, 120));
        var miniFatBytes = Chain(U32(data, 60), fat, Sector);
        var miniFat = new uint[miniFatBytes.Length / 4];
        for (var k = 0; k < miniFat.Length; k++) miniFat[k] = U32(miniFatBytes, 4 * k);
        ReadOnlySpan<byte> Mini(uint n)
        {
            var at = (long)n * 64;   // the last sector may be short: the stream's size decides
            if (at >= miniData.Length) throw Damaged();
            return miniData.AsSpan((int)at, (int)Math.Min(64, miniData.Length - at));
        }
        return Chain(start, miniFat, Mini, size);
    }

    // ---- BIFF8 ----

    const int Bof = 0x0809, Eof = 0x000A, BoundSheet = 0x0085, Sst = 0x00FC, Continue = 0x003C, FilePass = 0x002F,
        LabelSst = 0x00FD, Label = 0x0204, Number = 0x0203, Rk = 0x027E, MulRk = 0x00BD, Formula = 0x0006, StringRec = 0x0207,
        BoolErr = 0x0205;

    readonly record struct Record(int Type, int At, int Length);

    // The record at byte at; a record running past the stream is damage.
    static Record At(byte[] b, int at)
    {
        if (at + 4 > b.Length) throw Damaged();
        var r = new Record(U16(b, at), at + 4, U16(b, at + 2));
        if (r.At + r.Length > b.Length) throw Damaged();
        return r;
    }

    static List<XlsxSheet> Sheets(byte[] book)
    {
        var bof = At(book, 0);
        if (bof.Type != Bof || bof.Length < 4) throw Damaged();
        if (U16(book, bof.At) != 0x0600) throw Damaged("older than Excel 97");

        var shared = new List<string>();
        var bound = new List<(string Name, int At)>();
        var offsets = new HashSet<int>();
        for (var at = bof.At + bof.Length; ;)
        {
            var r = At(book, at);
            at = r.At + r.Length;
            if (r.Type == Eof) break;
            if (r.Type == FilePass) throw Damaged("encrypted");
            if (r.Type == BoundSheet && r.Length >= 8)
            {
                if (book[r.At + 5] != 0) continue;   // 0 = worksheet (dialog sheets too); charts, macros left out
                var c = new Cursor([new(book, r.At + 6, r.Length - 6)]);
                var name = c.Text(c.Byte());
                if (!offsets.Add((int)U32(book, r.At))) continue;   // a sheet listed twice is read once
                if (bound.Count == MaxSheets) throw Damaged("too big");
                bound.Add((name, (int)U32(book, r.At)));
            }
            else if (r.Type == Sst) shared = Strings(new Cursor(WithContinues(book, r, ref at)));
        }
        int cells = MaxCells, chars = MaxChars;
        return bound.Select(s => new XlsxSheet(s.Name, Rows(book, s.At, shared, ref cells, ref chars))).ToList();
    }

    // A record and the CONTINUE records after it; at moves past them.
    static List<ArraySegment<byte>> WithContinues(byte[] book, Record r, ref int at)
    {
        var parts = new List<ArraySegment<byte>> { new(book, r.At, r.Length) };
        while (at + 4 <= book.Length && U16(book, at) == Continue)
        {
            var c = At(book, at);
            parts.Add(new(book, c.At, c.Length));
            at = c.At + c.Length;
        }
        return parts;
    }

    static List<string> Strings(Cursor c)
    {
        c.Skip(4);
        var count = c.U32();
        var list = new List<string>();
        for (var i = 0u; i < count && !c.AtEnd; i++) list.Add(c.Text(c.U16()));
        return list;
    }

    // left: the cells the workbook may still give, the gaps counted; chars: the characters of cell text.
    static List<List<string>> Rows(byte[] book, int at, List<string> shared, ref int left, ref int chars)
    {
        var bof = At(book, at);
        if (bof.Type != Bof) throw Damaged();
        var cells = new SortedDictionary<int, SortedDictionary<int, string>>();
        var stored = 0;
        void Put(int row, int col, string text)
        {
            if (col >= MaxColumns) return;   // past IV: not BIFF8
            if (!cells.TryGetValue(row, out var r)) cells[row] = r = new();
            if (r.TryAdd(col, text) && ++stored > MaxCells) throw Damaged("too big");   // a cell twice: keep the first
        }
        (int Row, int Col)? pending = null;   // a formula whose text is in the next STRING record
        var inner = 0;   // inside an embedded chart's BOF … EOF
        for (at = bof.At + bof.Length; ;)
        {
            var r = At(book, at);
            at = r.At + r.Length;
            if (r.Type == Bof) { inner++; continue; }
            if (inner > 0) { if (r.Type == Eof) inner--; continue; }
            int p = r.At, row = r.Length >= 4 ? U16(book, p) : 0, col = r.Length >= 4 ? U16(book, p + 2) : 0;
            switch (r.Type)
            {
                case Eof: return Build(cells, ref left, ref chars);
                case LabelSst when r.Length >= 10:
                    var i = U32(book, p + 6);
                    Put(row, col, i < shared.Count ? shared[(int)i] : "");
                    break;
                case Label when r.Length >= 9:
                    var lc = new Cursor([new(book, p + 6, r.Length - 6)]);
                    Put(row, col, lc.Text(lc.U16()));
                    break;
                case Number when r.Length >= 14:
                    Put(row, col, Text(BitConverter.ToDouble(book, p + 6)));
                    break;
                case Rk when r.Length >= 10:
                    Put(row, col, Text(RkValue(U32(book, p + 6))));
                    break;
                case MulRk when r.Length >= 6:
                    for (var k = 0; 4 + 6 * k + 6 <= r.Length - 2; k++) Put(row, col + k, Text(RkValue(U32(book, p + 4 + 6 * k + 2))));
                    break;
                case BoolErr when r.Length >= 8:
                    if (book[p + 7] == 0) Put(row, col, book[p + 6] != 0 ? "1" : "0");
                    break;
                case Formula when r.Length >= 14:
                    if (U16(book, p + 12) != 0xFFFF) Put(row, col, Text(BitConverter.ToDouble(book, p + 6)));
                    else if (book[p + 6] == 0) pending = (row, col);
                    else if (book[p + 6] == 1) Put(row, col, book[p + 8] != 0 ? "1" : "0");
                    break;
                case StringRec when pending is { } f && r.Length >= 3:
                    var sc = new Cursor(WithContinues(book, r, ref at));
                    Put(f.Row, f.Col, sc.Text(sc.U16()));
                    pending = null;
                    break;
            }
        }
    }

    static List<List<string>> Build(SortedDictionary<int, SortedDictionary<int, string>> cells, ref int left, ref int chars)
    {
        var rows = new List<List<string>>();
        foreach (var r in cells.Values)
        {
            var row = new List<string>();
            foreach (var (col, text) in r)
            {
                if ((left -= col + 1 - row.Count) < 0 || (chars -= text.Length) < 0) throw Damaged("too big");
                while (row.Count < col) row.Add("");
                row.Add(text);
            }
            while (row.Count > 0 && row[^1].Length == 0) row.RemoveAt(row.Count - 1);
            if (row.Count > 0) rows.Add(row);
        }
        return rows;
    }

    // RK: a 30-bit integer or the top 30 bits of a double, divided by 100 when bit 0 is set.
    static double RkValue(uint rk)
    {
        var v = (rk & 2) != 0 ? (int)rk >> 2 : BitConverter.Int64BitsToDouble((long)(rk & 0xFFFFFFFC) << 32);
        return (rk & 1) != 0 ? v / 100 : v;
    }

    static string Text(double v) => v.ToString(CultureInfo.InvariantCulture);

    static ushort U16(ReadOnlySpan<byte> b, int at) => BinaryPrimitives.ReadUInt16LittleEndian(b[at..]);
    static uint U32(ReadOnlySpan<byte> b, int at) => BinaryPrimitives.ReadUInt32LittleEndian(b[at..]);

    /// <summary>Reads over a record and its CONTINUE records as one; a string's characters split across a record
    /// boundary go on after a fresh compressed/UTF-16 flag byte.</summary>
    sealed class Cursor(List<ArraySegment<byte>> parts)
    {
        int _part, _pos;

        public bool AtEnd { get { Next(); return _part >= parts.Count; } }

        // Moves past finished parts; false at the very end.
        bool Next()
        {
            while (_part < parts.Count && _pos >= parts[_part].Count) { _part++; _pos = 0; }
            return _part < parts.Count;
        }

        public byte Byte()
        {
            if (!Next()) throw Damaged();
            return parts[_part][_pos++];
        }

        public ushort U16() => (ushort)(Byte() | Byte() << 8);
        public uint U32() => (uint)(U16() | U16() << 16);

        public void Skip(long n)
        {
            while (n > 0)
            {
                if (!Next()) throw Damaged();
                var k = (int)Math.Min(n, parts[_part].Count - _pos);
                _pos += k;
                n -= k;
            }
        }

        /// <summary>An XLUnicodeString after its count: flags, optional run count and extension size, the characters,
        /// then the runs and extension skipped.</summary>
        public string Text(int count)
        {
            var flags = Byte();
            var runs = (flags & 8) != 0 ? U16() : 0;
            var ext = (flags & 4) != 0 ? U32() : 0;
            var wide = (flags & 1) != 0;
            var sb = new StringBuilder(count);
            while (sb.Length < count)
            {
                if (_part < parts.Count && _pos >= parts[_part].Count)
                {
                    _part++;
                    _pos = 0;
                    if (_part >= parts.Count) throw Damaged();
                    wide = (Byte() & 1) != 0;   // the flag again at each split
                    continue;
                }
                if (_part >= parts.Count) throw Damaged();
                var seg = parts[_part];
                var take = Math.Min(count - sb.Length, (seg.Count - _pos) / (wide ? 2 : 1));
                if (take == 0) throw Damaged();   // half a UTF-16 character
                var span = seg.AsSpan(_pos, take * (wide ? 2 : 1));
                sb.Append(wide ? Encoding.Unicode.GetString(span) : Encoding.Latin1.GetString(span));
                _pos += span.Length;
            }
            Skip(4L * runs + ext);
            return sb.ToString();
        }
    }
}
