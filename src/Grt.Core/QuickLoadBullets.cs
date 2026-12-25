// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Grt.Core;

/// <summary>One bullet of a QuickLOAD bullet list, as a GMP projectile entry; <see cref="Missing"/> names the values the
/// file left out, which carry GMP's defaults.</summary>
public sealed record QuickLoadBullet(UserEntry Entry, string Line, IReadOnlyList<string> Missing);

/// <summary>What a QuickLOAD bullet list (.bul) holds: its bullets, and how many rows were left out for lacking a weight,
/// a length or a diameter (GMP can't seat or shoot a bullet without them).</summary>
public sealed record QuickLoadBulletList(IReadOnlyList<QuickLoadBullet> Bullets, int LeftOut);

/// <summary>Reads a QuickLOAD bullet list (.bul, one file per maker) into projectile entries for the user's database.
/// The user's own files only; GMP ships none of QuickLOAD's data.
/// <para>A row is 21 quoted values joined by <c>","</c>: name (".308, 175, Sierra MatchKing #2275"), weight gr,
/// length in, base diameter mm, boat-tail start diameter mm, boat-tail length mm, drag model, tail type, diameter in, BC,
/// BC (the one Gordon's takes), velocity-banded BCs and their velocities, and the shot-start pressure in MPa. Gordon's
/// own import is followed, with three fixes: a G7 BC goes into G7, not G1; the G1 and G7 rows of one bullet become one
/// entry; and a name with more commas keeps all of its text.</para></summary>
public static class QuickLoadBullets
{
    public const string Extension = ".bul";

    /// <summary>The note on every imported bullet (Gordon's: "QL imported data, missing variables were filled with default values").</summary>
    public const string Note = "Imported from QuickLOAD {0}; values the file left out were filled with defaults";

    /// <summary>The status Gordon's gives an imported bullet.</summary>
    public const string Status = "qlimport";

    const int Fields = 21;

    static readonly Regex Prefix = new(@"^\s*\d*\.?\d+\s*,\s*\d+(?:[.,]\d+)?\s*(?:grs?|g)?\.?\s*(?:,|\s)\s*(?<rest>\S.*)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    const double DefaultPressureBar = 250;   // QuickLOAD's own 25 MPa

    public static bool IsBulletList(string path) =>
        string.Equals(Path.GetExtension(path), Extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>Reads the file. <paramref name="makers"/> are the GMP Database's projectile makers: a bullet whose name
    /// begins with one is filed under it (as the database spells it) with that word taken off its name.</summary>
    public static QuickLoadBulletList Read(string path, IEnumerable<string>? makers = null, Func<string, bool>? taken = null) =>
        Parse(Decode(File.ReadAllBytes(path)), Path.GetFileName(path), makers, taken);

    /// <summary>The file's text: UTF-8 when it is valid UTF-8, else Windows-1252 (QuickLOAD's own; "Härtel", "Müller").</summary>
    public static string Decode(byte[] bytes)
    {
        try
        {
            return new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF');
        }
        catch (DecoderFallbackException)
        {
            try
            {
                return CodePagesEncodingProvider.Instance.GetEncoding(1252)?.GetString(bytes) ?? Encoding.Latin1.GetString(bytes);
            }
            catch (ArgumentException)
            {
                return Encoding.Latin1.GetString(bytes);
            }
        }
    }

    /// <summary>Reads a bullet list's text. <paramref name="taken"/>, when given, says whether a projectile key
    /// (<see cref="DbEntry.RowKey(string, UserEntry)"/>) is already used elsewhere: the user's entries or the GMP Database.</summary>
    public static QuickLoadBulletList Parse(string text, string fileName, IEnumerable<string>? makers = null,
        Func<string, bool>? taken = null)
    {
        var known = (makers ?? []).Where(m => !string.IsNullOrWhiteSpace(m)).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(m => m.Length).ToList();
        var fileMaker = FileMaker(fileName, known);
        var rows = new List<Row>();
        int leftOut = 0;
        foreach (var raw in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == ';') continue;
            if (line.Length > 1 && line[0] == '"') line = line[1..];
            if (line.Length > 0 && line[^1] == '"') line = line[..^1];
            var f = line.Split("\",\"").Select(v => v.Trim()).ToList();
            if (f.Count < 9 || Regex.IsMatch(f[0], @"^\d+\s*\[")) continue;   // the " 279 [bullet]" header
            while (f.Count < Fields) f.Add("");
            if (ToRow(f, fileMaker, known) is { } row) rows.Add(row);
            else leftOut++;
        }
        var merged = Merge(rows).ToList();
        Name(merged, taken ?? (_ => false));
        // the same bullet twice in the file is taken once; two that still share a name after that are numbered
        var bullets = new List<QuickLoadBullet>();
        var used = new HashSet<string>();
        var byKey = new Dictionary<string, List<UserEntry>>();
        foreach (var b in merged.Select(r => Bullet(r, fileName)))
        {
            var key = DbEntry.RowKey("projectile", b.Entry);
            if (!byKey.TryGetValue(key, out var same)) byKey[key] = same = [];
            if (same.Any(x => x.SameAs(b.Entry))) continue;
            same.Add(b.Entry);
            var named = b;
            if (!used.Add(key))
                for (int n = 2; ; n++)
                {
                    named = b with { Entry = b.Entry.With("pname", $"{b.Entry.Get("pname")} ({n})") };
                    var k = DbEntry.RowKey("projectile", named.Entry);
                    if (!(taken?.Invoke(k) ?? false) && used.Add(k)) break;
                }
            bullets.Add(named);
        }
        return new(bullets, leftOut);
    }

    /// <summary>Whether two projectile entries are the same bullet with the same values, whatever their dates, author
    /// and note: a bullet imported before and imported again.</summary>
    public static bool SameValues(UserEntry a, UserEntry b)
    {
        foreach (var c in Compared)
        {
            string x = a.Get(c).Trim(), y = b.Get(c).Trim();
            if (string.Equals(x, y, StringComparison.OrdinalIgnoreCase)) continue;
            if (Number(x) is not { } u || Number(y) is not { } v || Math.Abs(u - v) > 1e-6) return false;
        }
        return true;
    }

    static readonly string[] Compared = ["mname", "pname", "lotid", "caliber", "gdia", "glen", "gmass", "gpressure",
        "gtaildiaA", "gtaildiaB", "gtailh", "gtailtype", "gdepthmax", "g1bc", "g7bc"];

    /// <summary>A bullet of the GMP Database, for <see cref="Match"/>: its maker, name, diameter (mm), weight (gr) and
    /// length (mm, read only when the rest matches).</summary>
    public sealed record KnownBullet(string Maker, string Name, double DiaMm, double Grain, Func<double> LenMm)
    {
        internal string MakerKey { get; } = Letters(Maker);
    }

    /// <summary>The GMP Database bullet an imported one already is, if any: the same maker (ignoring spaces and marks,
    /// "Kriek" = "Kriek Bullets"), diameter within 0.03 mm, weight within 0.06 gr, and the same product code in both
    /// names ("#2275" and "2275", "GB422") or, when not both have one, a shared word and the length within 0.15 mm.</summary>
    public static KnownBullet? Match(UserEntry bullet, IEnumerable<KnownBullet> known)
    {
        var maker = Letters(bullet.Get("mname"));
        double dia = Number(bullet.Get("gdia")) ?? 0, mass = Number(bullet.Get("gmass")) ?? 0, len = Number(bullet.Get("glen")) ?? 0;
        if (maker.Length == 0 || dia <= 0 || mass <= 0) return null;
        var name = bullet.Get("pname");
        var codes = Codes(name, dia, mass);
        var same = known.Where(k => k.MakerKey.Length > 0
                && (k.MakerKey.StartsWith(maker, StringComparison.Ordinal) || maker.StartsWith(k.MakerKey, StringComparison.Ordinal))
                && Math.Abs(k.DiaMm - dia) <= 0.03 && Math.Abs(k.Grain - mass) <= 0.06)
            .Select(k => (Bullet: k, Codes: Codes(k.Name, dia, mass))).ToList();
        // The same code first ("#2275" = "2275"), then the same number in it ("Target26401" = "26401"), then one written with spaces ("MTAC 338 277" = "MTAC338277"), then,
        // when not both names carry a code, a shared word and the length.
        return same.FirstOrDefault(k => codes.Overlaps(k.Codes)).Bullet
            ?? same.FirstOrDefault(k => Digits(codes).Overlaps(Digits(k.Codes))).Bullet
            ?? same.FirstOrDefault(k => SpacedCode(codes, name, k.Codes, k.Bullet.Name)).Bullet
            ?? same.FirstOrDefault(k => (codes.Count == 0 || k.Codes.Count == 0) && len > 0
                && SharesAWord(name, k.Bullet.Name, maker) && Math.Abs(k.Bullet.LenMm() - len) <= 0.15).Bullet;
    }

    /// <summary>Whether two names share a word of letters ("RNFP" in ".452-250RNFP"), the maker's name aside; without
    /// one, a bullet of the same size is another bullet ("Super Penetr." is not "HDB Universal"). A name with no words
    /// ("A30-167", "J36") passes.</summary>
    static bool SharesAWord(string a, string b, string maker)
    {
        List<string> Words(string s) => Regex.Matches(s.ToUpperInvariant(), @"\p{L}{2,}").Select(m => m.Value)
            .Where(w => !maker.Contains(w.ToLowerInvariant(), StringComparison.Ordinal)).ToList();
        List<string> wa = Words(a), wb = Words(b);
        if (wa.Count == 0 || wb.Count == 0) return true;
        string x = string.Concat(wa), y = string.Concat(wb);
        return wa.Any(w => y.Contains(w, StringComparison.Ordinal)) || wb.Any(w => x.Contains(w, StringComparison.Ordinal));
    }

    /// <summary>A name's product codes: its words with at least three digits, other than a weight ("168", "102gr")
    /// and the caliber ("308" on a .308 bullet, "270" on a .277 one).</summary>
    static HashSet<string> Codes(string name, double diaMm, double mass)
    {
        var weight = Show(mass, 2);
        var caliber = diaMm / 25.4 * 1000;
        return Regex.Matches(name.ToUpperInvariant(), @"[A-Z0-9]+").Select(m => m.Value)
            .Where(w => w.Count(char.IsDigit) >= 3)
            .Where(w => w.TrimStart('0') != weight && !Regex.IsMatch(w, @"^\d+(GR|GRS|GRAIN|G)$"))
            .Where(w => !(w.Length == 3 && w.All(char.IsAsciiDigit) && Math.Abs(int.Parse(w, CultureInfo.InvariantCulture) - caliber) <= 10))
            .ToHashSet();
    }

    /// <summary>The runs of four or more digits in codes ("26401" in "TARGET26401").</summary>
    static HashSet<string> Digits(HashSet<string> codes) =>
        codes.SelectMany(c => Regex.Matches(c, @"\d{4,}").Select(m => m.Value)).ToHashSet();

    /// <summary>A code with letters in one name written with spaces in the other ("MTAC 338 277" = "MTAC338277").</summary>
    static bool SpacedCode(HashSet<string> codes, string name, HashSet<string> theirs, string theirName)
    {
        static string Joined(string s) => string.Concat(Regex.Matches(s.ToUpperInvariant(), @"[A-Z0-9]+").Select(m => m.Value));
        static bool Lettered(string c) => c.Length >= 6 && c.Any(char.IsAsciiLetter);
        string mine = Joined(name), other = Joined(theirName);
        return theirs.Where(Lettered).Any(c => mine.Contains(c, StringComparison.Ordinal))
            || codes.Where(Lettered).Any(c => other.Contains(c, StringComparison.Ordinal));
    }

    /// <summary>A tester (Kriek): no "… CopyN". Without the caliber and weight, one maker's name often stands
    /// for several bullets ("Hammer HH" in 90 weights): those, and a name already used elsewhere, get the caliber and
    /// weight back after it ("HH .308 124gr"); one still alike (the same bullet twice in the file) also gets its length.</summary>
    static void Name(List<Row> rows, Func<string, bool> taken)
    {
        string Sized(Row r) => $"{r.Name} {r.DiaIn.ToString(".000", CultureInfo.InvariantCulture)} {Show(r.Mass, 2)}gr";
        string Long(Row r) => $"{Sized(r)} {Show(r.LenMm, 2)}mm";
        string[] Step(string[] names, Func<int, bool> moves, Func<Row, string> next)
        {
            var keys = rows.Select((r, i) => DbEntry.RowKey("projectile", r.Maker, names[i], "")).ToArray();
            var count = keys.GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count());
            return rows.Select((r, i) => moves(i) && (count[keys[i]] > 1 || taken(keys[i])) ? next(r) : names[i]).ToArray();
        }
        var plain = rows.Select(r => r.Name).ToArray();
        var first = Step(plain, _ => true, Sized);
        var second = Step(first, i => first[i] != plain[i], Long);
        for (int i = 0; i < rows.Count; i++) rows[i].Name = second[i];
    }

    sealed record Row(string Maker, string Name, string Line, double Mass, double LenMm, double DiaIn, string TailB,
        string TailA, string TailH, string TailType, double Depth, double Bc, string Drag, double PressureMpa,
        List<string> Missing)
    {
        public string Name { get; set; } = Name;
        public double G1 { get; set; }
        public double G7 { get; set; }
    }

    static Row? ToRow(List<string> f, string fileMaker, List<string> known)
    {
        var name = f[0];
        double depth = 0;
        int smax = name.IndexOf("smax:", StringComparison.OrdinalIgnoreCase);
        if (smax >= 0)
        {
            depth = Number(name[(smax + 5)..]) ?? 0;
            name = name[..smax];
        }
        name = Collapse(name.Trim().TrimEnd(','));
        if (name.Length == 0) return null;
        // ".308, 175, Sierra MatchKing #2275", ".510 , 671 Fortek Solid": the caliber and weight are the bullet's own
        // columns, so they come off the name (all the rest stays, more commas too); a name without them is kept whole
        if (Prefix.Match(name) is { Success: true } m) name = Collapse(m.Groups["rest"].Value.Trim());

        var mass = Number(f[1]) ?? 0;
        var lenIn = Number(f[2]) ?? 0;
        var diaIn = Number(f[8]) ?? 0;
        if (mass <= 0 || lenIn <= 0 || diaIn <= 0) return null;

        var drag = f[6].Trim().ToUpperInvariant();
        if (drag == "G7") name = Collapse(Regex.Replace(name, @"(?<=\s|^)G7(?=\s|$)", " ")).Trim();
        var (maker, bare) = MakerOf(name, fileMaker, known);

        var missing = new List<string>();
        string Mm(string v, string what)
        {
            if (Number(v) is { } n and > 0) return Show(n, 2);
            missing.Add(what);
            return "0";
        }
        var tailB = Mm(f[3], "gtaildiaB");
        var tailA = Mm(f[4], "gtaildiaA");
        var tailH = Mm(f[5], "gtailh");
        var tailType = int.TryParse(f[7], NumberStyles.None, CultureInfo.InvariantCulture, out var t) ? t.ToString(CultureInfo.InvariantCulture) : "0";
        var bc = Number(f[10]) is { } b and > 0 ? b : Number(f[9]) ?? 0;
        if (bc <= 0 || bc >= 2) { bc = 0; missing.Add("bc"); }
        var pressure = Number(f[20]) ?? 0;
        if (pressure <= 0) missing.Add("gpressure");
        return new Row(maker, bare, f[0].Trim(), mass, Math.Round(lenIn * 25.4, 2), diaIn, tailB, tailA, tailH, tailType,
            depth, bc, drag, pressure, missing);
    }

    /// <summary>The G1 and G7 rows of one bullet (same maker, name, weight, length and diameter) become one entry; a
    /// BC of another drag model (GS, G6) is not taken, as GMP has no place for it.</summary>
    static IEnumerable<Row> Merge(List<Row> rows)
    {
        var merged = new List<Row>();
        var byKey = new Dictionary<string, Row>();
        foreach (var r in rows)
        {
            bool g7 = r.Drag == "G7";
            bool g1 = r.Drag is "" or "G1" or "1";
            var key = string.Join("\u001f", r.Maker.ToUpperInvariant(), r.Name.ToUpperInvariant(), Show(r.Mass, 2), Show(r.LenMm, 2), Show(r.DiaIn, 4));
            if (byKey.TryGetValue(key, out var first) && (g7 ? first.G7 == 0 : first.G1 == 0))
            {
                if (g7) first.G7 = r.Bc; else if (g1) first.G1 = r.Bc;
                if (r.Bc > 0) first.Missing.Remove("bc");
                continue;
            }
            if (g7) r.G7 = r.Bc;
            else if (g1) r.G1 = r.Bc;
            else if (!r.Missing.Contains("bc")) r.Missing.Add("bc");
            byKey.TryAdd(key, r);
            merged.Add(r);
        }
        return merged;
    }

    static QuickLoadBullet Bullet(Row r, string fileName)
    {
        var entry = DbEntry.Blank("projectile")
            .With("mname", r.Maker)
            .With("pname", r.Name)
            .With("caliber", r.DiaIn.ToString(".000", CultureInfo.InvariantCulture))
            .With("gdia", Show(Math.Round(r.DiaIn * 25.4, 2), 2))
            .With("glen", Show(r.LenMm, 2))
            .With("gmass", Show(r.Mass, 2))
            .With("gpressure", Show(r.PressureMpa > 0 ? Math.Round(r.PressureMpa) * 10 : DefaultPressureBar, 0))
            .With("gfriction", "0")
            .With("gtaildiaA", r.TailA)
            .With("gtaildiaB", r.TailB)
            .With("gtailh", r.TailH)
            .With("gtailtype", r.TailType)
            .With("gdepthmax", Show(r.Depth, 2))
            .With("g1bc", Show(r.G1, 3))
            .With("g7bc", Show(r.G7, 3))
            .With("status", Status)
            .With("descr", string.Format(CultureInfo.InvariantCulture, Note, fileName));
        return new QuickLoadBullet(entry, r.Line, r.Missing);
    }

    /// <summary>The maker a bullet is filed under, and its name without it: a GMP Database maker its name begins with
    /// ("Sierra MatchKing #2275" → Sierra, "MatchKing #2275"), else the file's own maker with the name kept whole.</summary>
    static (string Maker, string Name) MakerOf(string name, string fileMaker, List<string> known)
    {
        foreach (var m in known)
            if (name.Length > m.Length && name.StartsWith(m, StringComparison.OrdinalIgnoreCase) && name[m.Length] is ' ' or ',')
                return (m, name[(m.Length + 1)..].Trim(' ', ','));
        if (name.StartsWith(fileMaker + " ", StringComparison.OrdinalIgnoreCase))
            return (fileMaker, name[(fileMaker.Length + 1)..].Trim());
        return (fileMaker, name);
    }

    /// <summary>A QuickLOAD bullet name's maker and name (".264, 140, Hornady BTHP 26335" → Hornady, "BTHP 26335"): the
    /// caliber and weight come off its front; the maker is a known maker it begins with, else its first word (Gordon's).</summary>
    public static (string Maker, string Name) NameOf(string text, IEnumerable<string>? makers = null)
    {
        var name = Collapse(text.Trim().TrimEnd(','));
        if (Prefix.Match(name) is { Success: true } m) name = Collapse(m.Groups["rest"].Value.Trim());
        var known = (makers ?? []).Where(k => !string.IsNullOrWhiteSpace(k)).OrderByDescending(k => k.Length).ToList();
        int space = name.IndexOf(' ');
        var first = space > 0 ? name[..space].Trim(',') : name;
        return MakerOf(name, first, known) is var (maker, rest) && rest.Length > 0 ? (maker, rest) : (first, name);
    }

    /// <summary>The file's maker: the GMP Database maker of the same letters ("sellier_bellot.bul" → "Sellier-Bellot"),
    /// else the file name with spaces for underscores and a capital first letter (Gordon's: "berger.bul" → "Berger").</summary>
    public static string FileMaker(string fileName, IEnumerable<string> makers)
    {
        var bare = Path.GetFileNameWithoutExtension(fileName).Trim();
        var letters = Letters(bare);
        foreach (var m in makers)
            if (letters.Length > 0 && Letters(m) == letters) return m;
        var spaced = Collapse(bare.Replace('_', ' '));
        return spaced.Length == 0 ? "QuickLOAD" : char.ToUpperInvariant(spaced[0]) + spaced[1..];
    }

    static string Letters(string s) => new(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    static string Collapse(string s) => Regex.Replace(s, @"\s{2,}", " ");

    /// <summary>A number of the file: a decimal point or (in a few hand-made files) a decimal comma; trailing marks
    /// ("25\"*") are ignored; null for none or a garbled one (".9.73").</summary>
    public static double? Number(string text)
    {
        var s = text.Trim().Trim('"', '*', ' ');
        if (s.Length == 0) return null;
        if (!s.Contains('.') && s.Count(c => c == ',') == 1) s = s.Replace(',', '.');
        s = s.TrimEnd(',');
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;
    }

    static string Show(double v, int decimals) =>
        Math.Round(v, decimals).ToString("0." + new string('#', Math.Max(decimals, 1)), CultureInfo.InvariantCulture);
}
