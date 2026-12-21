// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Grt.Engine;

namespace Grt.Core;

/// <summary>One powder's base in the shipped table (Data/kolbe-powder-base.csv): <paramref name="Source"/> says where
/// it comes from ("Charlie", "Lovex code", "Vihtavuori", "Kolbe book", "GMP" …), <paramref name="Note"/> more ("unverified",
/// "book: single").</summary>
public sealed record Bnp1BaseRow(PowderName Powder, Bnp1Base Base, string Source, string Note);

/// <summary>How a powder's base was found, in <see cref="Bnp1BaseTable.Resolve"/>'s order.</summary>
public enum Bnp1BaseFrom
{
    /// <summary>A row of the shipped table.</summary>
    Table,
    /// <summary>A maker's code rule: Lovex's D/S prefix (Shooters World's Lovex code in brackets), Vihtavuori's N500 series.</summary>
    Rule,
    /// <summary>A user's copy "&lt;powder&gt; (…)" of the same maker: its parent powder's base.</summary>
    Parent,
    /// <summary>A database powder with no row or rule: the base GMP used before (from Qex), noted "unverified".</summary>
    Unverified,
    /// <summary>A powder GMP knows nothing about: guessed from Qex (<see cref="Bnp1Model.DefaultBase"/>).</summary>
    Guess,
}

/// <summary>A powder's base and how it was found; <paramref name="Row"/> is the table's or rule's row (null for a parent
/// or a guess), <paramref name="Parent"/> the powder a user's copy took it from.</summary>
public sealed record Bnp1BaseChoice(Bnp1Base Base, Bnp1BaseFrom From, Bnp1BaseRow? Row, PowderName? Parent = null);

/// <summary>("There are massive errors in the Base selections"): single or double base for Kolbe's
/// model, used before any guess. The shipped table (Data/kolbe-powder-base.csv) is read with the copy in the user's data
/// folder over it (Kolbe powders ▸ Import…, Edit database only); a powder with no row takes a maker's code rule,
/// a user's copy named "&lt;powder&gt; (…)" its parent's base, and Qex's guess comes last. Names match ignoring case, spaces
/// and punctuation ("CFE Pistol" = "CFE-Pistol").</summary>
public sealed class Bnp1BaseTable
{
    public const string FileName = "kolbe-powder-base.csv";
    public const string CharlieSource = "Charlie", LovexSource = "Lovex code", VihtavuoriSource = "Vihtavuori",
        SomchemSource = "Somchem code",
        BookSource = "Kolbe book", GmpSource = "GMP", EditedSource = "XquiziT Arms";
    public const string UnverifiedNote = "unverified";

    readonly object gate = new();
    readonly string? userFile;
    Dictionary<string, Bnp1BaseRow> rows = new(StringComparer.Ordinal);

    Bnp1BaseTable(string? userFile) => this.userFile = userFile;

    static Bnp1BaseTable? current;

    /// <summary>The table GMP uses (the shipped one until the app loads the user's copy over it at start).</summary>
    public static Bnp1BaseTable Current
    {
        get => Volatile.Read(ref current) ?? Interlocked.CompareExchange(ref current, Shipped(), null) ?? current!;
        set => Volatile.Write(ref current, value ?? throw new ArgumentNullException(nameof(value)));
    }

    /// <summary>The shipped table alone (nothing written: <see cref="Save"/> throws).</summary>
    public static Bnp1BaseTable Shipped()
    {
        var t = new Bnp1BaseTable(null);
        foreach (var r in ReadCsv(Embedded())) t.rows[Key(r.Powder)] = r;
        return t;
    }

    /// <summary>The shipped table with <paramref name="userFile"/>'s rows over it (a missing or unreadable file adds none).</summary>
    public static Bnp1BaseTable Load(string userFile)
    {
        var t = new Bnp1BaseTable(userFile);
        foreach (var r in ReadCsv(Embedded())) t.rows[Key(r.Powder)] = r;
        try
        {
            if (File.Exists(userFile))
                foreach (var r in ReadCsv(BoundedFile.ReadAllText(userFile))) t.rows[Key(r.Powder)] = r;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException) { }
        return t;
    }

    /// <summary>A table of <paramref name="csvText"/>'s rows alone (tools/kolbe-base, tests); nothing written.</summary>
    public static Bnp1BaseTable FromCsv(string csvText)
    {
        var t = new Bnp1BaseTable(null);
        foreach (var r in ReadCsv(csvText)) t.rows[Key(r.Powder)] = r;
        return t;
    }

    public static string DefaultFile() => Path.Combine(UserDb.DefaultFolder(), FileName);

    /// <summary>The user's copy this table writes; null for the shipped table alone.</summary>
    public string? UserFile => userFile;

    /// <summary>Every row of the table, by maker then powder.</summary>
    public IReadOnlyList<Bnp1BaseRow> Rows
    {
        get { lock (gate) return Sorted(rows.Values); }
    }

    /// <summary>The table's row for <paramref name="p"/>; a Lovex code in brackets ("AR Plus (D073-04)") may be left off.
    /// Null when the table has none.</summary>
    public Bnp1BaseRow? Find(PowderName p)
    {
        lock (gate)
        {
            if (rows.TryGetValue(Key(p), out var r)) return r;
            var m = CodeInBrackets.Match(p.Name);
            return m.Success && rows.TryGetValue(Key(new PowderName(p.Maker, p.Name[..m.Index])), out var s) ? s : null;
        }
    }

    /// <summary>The table's row, else a maker's code rule's row; null with neither.</summary>
    public Bnp1BaseRow? Shipped(PowderName p) => Find(p) ?? Rule(p);

    static readonly Regex CodeInBrackets = new(@"\s*\(\s*[A-Za-z]\s*\d{3}(?:[-.]\d+)?\s*\)\s*$", RegexOptions.CultureInvariant);
    static readonly Regex LovexCode = new(@"^\s*([DSds])\s*-?\s*\d", RegexOptions.CultureInvariant);
    static readonly Regex LovexInBrackets = new(@"\(\s*([DSds])\s*-?\s*\d{3}", RegexOptions.CultureInvariant);
    static readonly Regex Vihtavuori500 = new(@"^n5\d\d", RegexOptions.CultureInvariant);
    static readonly Regex SomchemS = new(@"^s\d\d([15])$", RegexOptions.CultureInvariant);
    static readonly Regex CopyName = new(@"^(.*\S)\s*\([^()]*\)\s*$", RegexOptions.CultureInvariant);

    /// <summary>The makers' own codes: Lovex's D prefix is double base, S single; Shooters World is mostly
    /// repackaged Lovex, so its Lovex code in brackets says the same; Vihtavuori's powders are single base except the N500
    /// series; Somchem's S series ending in 1 are double base (ball), ending in 5 single base (extruded), and its pistol
    /// powders MS200 and MP200 double base (flake). Null for other makers and for a Shooters World name without a code.</summary>
    public static Bnp1BaseRow? Rule(PowderName p)
    {
        var maker = Norm(p.Maker);
        Match m;
        if (maker == "lovex" && (m = LovexCode.Match(p.Name)).Success)
            return new(p, BaseOf(m.Groups[1].Value), LovexSource, "");
        if (maker == "shootersworld" && (m = LovexInBrackets.Match(p.Name)).Success)
            return new(p, BaseOf(m.Groups[1].Value), LovexSource, "Shooters World = Lovex");
        if (maker == "vihtavuori")
            return new(p, Vihtavuori500.IsMatch(Norm(p.Name)) ? Bnp1Base.Double : Bnp1Base.Single, VihtavuoriSource, "");
        if (maker == "somchem")
        {
            var name = Norm(p.Name);
            if ((m = SomchemS.Match(name)).Success)
                return new(p, m.Groups[1].Value == "1" ? Bnp1Base.Double : Bnp1Base.Single, SomchemSource,
                    m.Groups[1].Value == "1" ? "ball" : "extruded");
            if (name is "ms200" or "mp200") return new(p, Bnp1Base.Double, SomchemSource, "flake");
        }
        return null;
    }

    static Bnp1Base BaseOf(string code) => code is "D" or "d" ? Bnp1Base.Double : Bnp1Base.Single;

    /// <summary>The powder a user's copy came from: "H4350 (calibrated)" of Hodgdon is Hodgdon H4350. Null for a
    /// name without a closing bracket part.</summary>
    public static PowderName? ParentOf(PowderName p) =>
        CopyName.Match(p.Name) is { Success: true } m ? new PowderName(p.Maker, m.Groups[1].Value) : null;

    /// <summary>A database powder with no row or rule: the base GMP used before (Qex's), noted "unverified".</summary>
    public static Bnp1BaseRow Unverified(PowderName p, double qex) => new(p, Bnp1Model.DefaultBase(qex), GmpSource, UnverifiedNote);

    /// <summary>The base Kolbe's model takes for <paramref name="p"/> when the user has none of their own: the table's row, a
    /// user's copy's parent (<paramref name="known"/>: the parent's own or starting base; else the table's or rule's), a
    /// maker's code rule, and last Qex's guess (<paramref name="inDb"/>: a database powder, "unverified").</summary>
    public Bnp1BaseChoice Resolve(PowderName p, double qex, Func<PowderName, Bnp1Base?>? known = null, bool inDb = false)
    {
        ArgumentNullException.ThrowIfNull(p);
        if (Find(p) is { } row) return new(row.Base, Bnp1BaseFrom.Table, row);
        if (ParentOf(p) is { } parent && (known?.Invoke(parent) ?? Shipped(parent)?.Base) is { } pb)
            return new(pb, Bnp1BaseFrom.Parent, null, parent);
        if (Rule(p) is { } rule) return new(rule.Base, Bnp1BaseFrom.Rule, rule);
        return inDb ? new(Bnp1Model.DefaultBase(qex), Bnp1BaseFrom.Unverified, Unverified(p, qex))
            : new(Bnp1Model.DefaultBase(qex), Bnp1BaseFrom.Guess, null);
    }

    /// <summary>Puts <paramref name="changes"/> in the table and writes every row to the user's copy (the dev build can copy
    /// it back into src/Grt.Core/Data). Nothing when there are none.</summary>
    /// <exception cref="InvalidOperationException">The shipped table alone (no user file).</exception>
    /// <exception cref="IOException">The file could not be written (the table is left as it was).</exception>
    public void Save(IReadOnlyCollection<Bnp1BaseRow> changes)
    {
        if (userFile is null) throw new InvalidOperationException("The shipped table alone has no file.");
        if (changes.Count == 0) return;
        lock (gate)
        {
            var next = new Dictionary<string, Bnp1BaseRow>(rows, StringComparer.Ordinal);
            foreach (var c in changes) next[Key(c.Powder)] = c;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(userFile))!);
            AtomicFile.WriteAllText(userFile, WriteCsv(Sorted(next.Values), EmbeddedComments()), new UTF8Encoding(false));
            rows = next;
        }
    }

    /// <summary>The table's rows plus one for every powder of <paramref name="dbPowders"/> it has none for (its rule's, else
    /// Qex's base noted "unverified"), by maker then powder: tools/kolbe-base writes it to Data/kolbe-powder-base.csv.</summary>
    public IReadOnlyList<Bnp1BaseRow> Complete(IEnumerable<(PowderName Powder, double Qex)> dbPowders)
    {
        var all = new Dictionary<string, Bnp1BaseRow>(StringComparer.Ordinal);
        lock (gate) foreach (var (k, r) in rows) all[k] = r;
        foreach (var (p, qex) in dbPowders)
            if (Find(p) is null) all.TryAdd(Key(p), Rule(p) ?? Unverified(p, qex));
        return Sorted(all.Values);
    }

    static List<Bnp1BaseRow> Sorted(IEnumerable<Bnp1BaseRow> rows) =>
        rows.OrderBy(r => r.Powder.Maker, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Powder.Name, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Maker|name ignoring case, spaces and punctuation.</summary>
    internal static string Key(PowderName p) => Norm(p.Maker) + "|" + Norm(p.Name);

    internal static string Norm(string s)
    {
        var b = new StringBuilder(s.Length);
        foreach (var c in s.Normalize(NormalizationForm.FormKC))
            if (char.IsLetterOrDigit(c)) b.Append(char.ToLowerInvariant(c));
        return b.ToString();
    }

    static string Embedded()
    {
        using var s = typeof(Bnp1BaseTable).Assembly.GetManifestResourceStream("Grt.Core.Data." + FileName)
            ?? throw new InvalidOperationException(FileName + " is not embedded");
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    /// <summary>The shipped file's leading comment lines.</summary>
    internal static IReadOnlyList<string> EmbeddedComments() =>
        Embedded().Split('\n').Select(l => l.TrimEnd('\r')).TakeWhile(l => l.StartsWith('#')).ToList();

    /// <summary>The table's CSV (maker,powder,base,source,note; base single|double): comments, header, rows.</summary>
    public static string WriteCsv(IEnumerable<Bnp1BaseRow> rows, IEnumerable<string>? comments = null)
    {
        var b = new StringBuilder();
        foreach (var c in comments ?? []) b.Append(c).Append('\n');
        b.Append("maker,powder,base,source,note\n");
        foreach (var r in rows)
            b.Append(string.Join(',', CsvText.Quote(r.Powder.Maker), CsvText.Quote(r.Powder.Name),
                r.Base == Bnp1Base.Double ? "double" : "single", CsvText.Quote(r.Source), CsvText.Quote(r.Note))).Append('\n');
        return b.ToString();
    }

    /// <summary>The rows of the table's CSV (comments and the header skipped).</summary>
    /// <exception cref="FormatException">A row's base is not single or double, or it has fewer than 3 fields.</exception>
    public static IReadOnlyList<Bnp1BaseRow> ReadCsv(string text)
    {
        var list = new List<Bnp1BaseRow>();
        bool header = true;
        foreach (var f in CsvText.Records(text))
        {
            if (f.Count == 0 || f.Count == 1 && f[0].Length == 0 || f[0].StartsWith('#')) continue;
            if (header) { header = false; continue; }
            if (f.Count < 3) throw new FormatException("a row needs maker, powder and base");
            var b = ParseBase(f[2]) ?? throw new FormatException($"base \"{f[2]}\" is not single or double");
            list.Add(new(new PowderName(f[0], f[1]), b, f.Count > 3 ? f[3].Trim() : "", f.Count > 4 ? f[4].Trim() : ""));
        }
        return list;
    }

    /// <summary>"single"/"double" (any case, or S/D, or the shown words "Single"/"Double"); null for anything else.</summary>
    public static Bnp1Base? ParseBase(string? s) => (s ?? "").Trim().ToLowerInvariant() switch
    {
        "single" or "s" or "single base" => Bnp1Base.Single,
        "double" or "d" or "double base" => Bnp1Base.Double,
        _ => null,
    };
}

/// <summary>A small CSV reader and writer (RFC 4180: quoted fields, doubled quotes, line breaks in quotes), for the base
/// table and the check file Excel and LibreOffice open.</summary>
public static class CsvText
{
    /// <summary>A field, quoted when it holds a comma, a quote or a line break.</summary>
    public static string Quote(string s) =>
        s.IndexOfAny([',', '"', '\n', '\r']) < 0 ? s : "\"" + s.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    /// <summary>Every record of <paramref name="text"/> (a leading BOM skipped), fields split at <paramref name="separator"/>;
    /// an empty line is a record of one empty field.</summary>
    public static IEnumerable<IReadOnlyList<string>> Records(string text, char separator = ',')
    {
        int i = text.Length > 0 && text[0] == '﻿' ? 1 : 0;
        var fields = new List<string>();
        var b = new StringBuilder();
        bool quoted = false, any = false;
        for (; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { b.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else b.Append(c);
                continue;
            }
            if (c == separator) { fields.Add(b.ToString()); b.Clear(); any = true; continue; }
            switch (c)
            {
                case '"': quoted = true; any = true; break;
                case '\r': break;
                case '\n':
                    fields.Add(b.ToString());
                    yield return fields;
                    fields = new List<string>();
                    b.Clear();
                    any = false;
                    break;
                default: b.Append(c); any = true; break;
            }
        }
        if (any || b.Length > 0 || fields.Count > 0)
        {
            fields.Add(b.ToString());
            yield return fields;
        }
    }

    /// <summary>A number written with a dot or (a spreadsheet in another language) a comma.</summary>
    public static bool TryNumber(string s, out double v) =>
        double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)
        || double.TryParse(s.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v);
}
