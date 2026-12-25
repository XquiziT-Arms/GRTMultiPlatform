// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;

namespace Grt.Core;

/// <summary>A QuickLOAD load file brought in as a new load: the load, the file's caliber, bullet and powder names, and
/// what each was found as in the user's entries or the GMP Database (null: not found).</summary>
public sealed record QuickLoadLoad(LoadDocument Document, string Caliber, string Bullet, string Powder,
    string? CaliberFound, string? BulletFound, string? PowderFound);

/// <summary>Where a QuickLOAD load's caliber, bullet and powder are looked up: each answers the entry's columns
/// (as a database row gives them) and its name, or null when nothing matches.</summary>
public sealed class QuickLoadLookup
{
    /// <summary>A caliber by its exact name or other name (case ignored), the file's standard ("CIP", "SAAMI") when
    /// one name has rows of both; null unless exactly one is left.</summary>
    public Func<string, string, (Func<string, string> Get, string Name)?> Caliber { get; init; } = (_, _) => null;
    /// <summary>The bullet the file's one already is (<see cref="QuickLoadBullets.Match"/>).</summary>
    public Func<UserEntry, (Func<string, string> Get, string Name)?> Bullet { get; init; } = _ => null;
    /// <summary>A powder by its maker and name written together ("Hodgdon H4350"), spaces and marks ignored.</summary>
    public Func<string, (Func<string, string> Get, string Name)?> Powder { get; init; } = _ => null;
    /// <summary>The projectile makers a bullet's name may begin with ("Sierra", "Berger Bullets").</summary>
    public IReadOnlyList<string> BulletMakers { get; init; } = [];

    public static QuickLoadLookup None { get; } = new();

    /// <summary>The user's own entries first, then the GMP Database (either may be missing).</summary>
    public static QuickLoadLookup From(ReloadingDb? db, UserDb? user)
    {
        IReadOnlyList<UserEntry> Yours(string table)
        {
            try { return user?.Entries(table) ?? []; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException) { return []; }
        }
        var calibers = (db?.SearchCalibers("", int.MaxValue) ?? []).Where(i => !i.IsUser).ToList();
        var bullets = (db?.SearchProjectiles("", null, int.MaxValue) ?? []).Where(i => !i.IsUser && i.Bullet != null).ToList();
        var powders = (db?.SearchPropellants("", int.MaxValue) ?? []).Where(i => !i.IsUser).ToList();
        var known = bullets.Select(i => (Known: new QuickLoadBullets.KnownBullet(i.Maker, i.Name, i.Bullet!.Diameter,
                i.Bullet.Grain, () => QuickLoadBullets.Number(db!.Entry("projectile", i.Id).Get("glen")) ?? 0),
            Get: (Func<Func<string, string>>)(() => db!.Entry("projectile", i.Id).Get))).ToList();
        var yourBullets = Yours("projectile").Select(e => (Known: new QuickLoadBullets.KnownBullet(e.Get("mname"),
                e.Get("pname"), QuickLoadBullets.Number(e.Get("gdia")) ?? 0, QuickLoadBullets.Number(e.Get("gmass")) ?? 0,
                () => QuickLoadBullets.Number(e.Get("glen")) ?? 0),
            Get: (Func<Func<string, string>>)(() => e.Get))).ToList();
        return new QuickLoadLookup
        {
            Caliber = (name, standard) =>
            {
                static bool Is(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
                var mine = Yours("caliber").Where(e => Is(e.Get("cipname"), name) || Is(e.Get("altname"), name)).ToList();
                if (mine.Count > 1) mine = mine.Where(e => Is(e.Get("standard"), standard)).ToList();
                if (mine.Count == 1) return (mine[0].Get, mine[0].Get("cipname"));
                var rows = calibers.Where(i => Is(i.Name, name) || Is(i.LotId, name)).ToList();
                if (rows.Count > 1) rows = rows.Where(i => Is(i.Maker, standard)).ToList();
                return rows.Count == 1 && db!.Entry("caliber", rows[0].Id) is var row ? (row.Get, row.Get("cipname")) : null;
            },
            Bullet = bullet =>
            {
                foreach (var list in new[] { yourBullets, known })
                    if (QuickLoadBullets.Match(bullet, list.Select(k => k.Known)) is { } hit)
                    {
                        var get = list.First(k => ReferenceEquals(k.Known, hit)).Get();
                        return (get, $"{get("mname")} {get("pname")}".Trim());
                    }
                return null;
            },
            Powder = text =>
            {
                var key = Letters(text);
                if (key.Length == 0) return null;
                var mine = Yours("propellant").FirstOrDefault(e => Letters(e.Get("mname") + e.Get("pname")) == key);
                if (mine != null) return (mine.Get, $"{mine.Get("mname")} {mine.Get("pname")}".Trim());
                // a powder of several lots: the one without a lot, else the first
                var hit = powders.Where(i => Letters(i.Maker + i.Name) == key).OrderBy(i => i.LotId.Trim().Length > 0).FirstOrDefault();
                return hit == null || db!.Entry("propellant", hit.Id) is not { } row ? null
                    : (row.Get, $"{row.Get("mname")} {row.Get("pname")}".Trim());
            },
            BulletMakers = bullets.Select(i => i.Maker).Concat(Yours("projectile").Select(e => e.Get("mname")))
                .Where(m => m.Trim().Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
        };
    }

    internal static string Letters(string s) => new(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
}

/// <summary>Reads a QuickLOAD load (.dat, its "key=value" lines) into a new GMP load, the way Gordon's imports one, for the
/// user's own files only; GMP ships none of QuickLOAD's data. Lengths in inches, case capacity in grains of water, pressures
/// in MPa or Pa and weights in grains become GMP's millimetres, cm³, bar and grams. The caliber, bullet and powder are looked
/// up as Gordon's does (the caliber by its name, the bullet by maker, size and weight); the file's own numbers are kept over
/// what a match holds. QuickLOAD's powder model does not fit this one, so its burn values are never taken: the powder comes
/// from a match only, else the user picks it.</summary>
public static class QuickLoadLoads
{
    public const string Extension = ".dat";

    const double InchMm = 25.4, GrainPerGram = 15.432358353;

    /// <summary>The keys a QuickLOAD load always writes; a .dat with fewer than two of them is another program's file.</summary>
    static readonly string[] Telltales = ["pattyp", "bultyp", "pulver", "volful", "bulgew", "powwht", "patlan", "maxzul"];

    public static bool IsLoadFile(string path) =>
        string.Equals(Path.GetExtension(path), Extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>The file's values by key (case ignored; a later line wins). Section headers, comments and lines without
    /// "=" are skipped; both sides of the first "=" are trimmed.</summary>
    public static IReadOnlyDictionary<string, string> Values(string text)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] is '[' or ';') continue;
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            values[line[..eq].Trim()] = line[(eq + 1)..].Trim();
        }
        return values;
    }

    /// <summary>Whether the text is a QuickLOAD load's.</summary>
    public static bool IsLoad(IReadOnlyDictionary<string, string> values) => Telltales.Count(values.ContainsKey) >= 2;

    /// <summary>Reads the file into a new load, not saved yet: its name is the file's, and a first save writes it next
    /// to the file as a .grtload (unless one of that name is there already). Throws FormatException for a .dat that is
    /// not a QuickLOAD load.</summary>
    public static QuickLoadLoad Read(string path, QuickLoadLookup? lookup = null) =>
        Convert(QuickLoadBullets.Decode(File.ReadAllBytes(path)), Path.GetFullPath(path), lookup);

    public static QuickLoadLoad Convert(string text, string path, QuickLoadLookup? lookup = null)
    {
        lookup ??= QuickLoadLookup.None;
        var values = Values(text);
        if (!IsLoad(values)) throw new FormatException($"{Path.GetFileName(path)} is not a QuickLOAD load.");
        string Text(string key) => values.TryGetValue(key, out var v) ? v : "";
        double Num(string key) => QuickLoadBullets.Number(Text(key)) ?? 0;
        double Inch(string key) => Num(key) * InchMm;

        var scratch = LoadDocument.CreateNew();
        var doc = scratch;

        // caliber
        var caliberName = Text("pattyp");
        var method = Text("pmetho");
        var standard = method.Contains("SAAMI", StringComparison.OrdinalIgnoreCase) ? "SAAMI" : "CIP";
        var caliber = FindCaliber(caliberName, standard, lookup);
        var cal = new Dictionary<string, double>
        {
            ["L6"] = Inch("patlan"), ["L3"] = Inch("hullen"), ["V"] = Num("volful"), ["c_Z"] = Inch("kalzug"),
            ["c_Q"] = Num("wirkqu"), ["Pmax"] = Num("maxzul") * 10, ["sebert"] = Num("sebert"),
        };
        if (caliber is { } c)
        {
            DbEntry.Apply("caliber", c.Get, doc);
        }
        else if (caliberName.Length > 0) doc.Set("caliber", "CaliberName", caliberName);
        // the file's own numbers, in GMP's fixed units; a missing one keeps the match's
        SetPositive(doc, "caliber", "oal", cal["L6"], "mm");
        SetPositive(doc, "caliber", "caselen", cal["L3"], "mm");
        SetPositive(doc, "caliber", "casevol", cal["V"] / UnitCatalog.GrainH2OPerCm3, "cm3");
        SetPositive(doc, "caliber", "Dz", cal["c_Z"], "mm");
        SetPositive(doc, "caliber", "Aeff", cal["c_Q"], "mm2");
        SetPositive(doc, "caliber", "pMaxZul", cal["Pmax"], "bar");
        SetPositive(doc, "caliber", "sebert", cal["sebert"], "");
        if (method.Length > 0) doc.Set("caliber", "method", method);

        // gun: the barrel length (QuickLOAD's burnt-out point and travel GMP works out itself)
        SetPositive(doc, "gun", "xe", Inch("laflen"), "mm");

        // bullet
        var bulletText = Text("bultyp");
        var (maker, name) = QuickLoadBullets.NameOf(bulletText, lookup.BulletMakers);
        var mass = Num("bulgew");
        var bullet = DbEntry.Blank("projectile")
            .With("mname", maker).With("pname", name)
            .With("caliber", (Num("buldia")).ToString(".000", CultureInfo.InvariantCulture))
            .With("gdia", Show(Inch("buldia")))
            .With("glen", Show(Inch("bullen")))
            .With("gmass", Show(mass));
        var found = bulletText.Length > 0 ? lookup.Bullet(bullet) : null;
        var ps = Num("anfdru") / 1e5;   // Pa
        Func<string, string> bulletRow = column => column switch
        {
            // the file's numbers over the match's; its names when nothing matched
            "mname" or "pname" when found == null => bullet.Get(column),
            "gmass" when mass > 0 => Show(mass),
            "gdia" when Num("buldia") > 0 => bullet.Get("gdia"),
            "glen" when Num("bullen") > 0 => bullet.Get("glen"),
            "gtailh" when Num("conlen") > 0 => Show(Num("conlen")),
            "gtaildiaA" when Num("condia") > 0 => Show(Num("condia")),
            "gtaildiaB" when Num("condid") > 0 => Show(Num("condid")),
            "gtailtype" when values.ContainsKey("ausinn") => ((int)Num("ausinn")).ToString(CultureInfo.InvariantCulture),
            "gpressure" when ps > 0 => Show(ps),
            _ => found?.Get(column) ?? "",
        };
        if (bulletText.Length > 0 || mass > 0) DbEntry.Apply("projectile", bulletRow, doc);
        SetPositive(doc, "projectile", "gdepth", Inch("sdepth"), "mm");
        if (ps > 0) doc.SetNumber("caliber", "ps", ps, "bar");

        // powder: a match only (QuickLOAD's burn values don't fit), the charge and temperature always
        var powderText = Text("pulver");
        var powder = PowderOf(powderText) is { Length: > 0 } p ? lookup.Powder(p) : null;
        if (powder is { } pw) DbEntry.Apply("propellant", pw.Get, doc);
        SetPositive(doc, "propellant", "mc", Num("powwht") / GrainPerGram, "g");
        if (values.ContainsKey("powtmp") && QuickLoadBullets.Number(Text("powtmp")) is { } t) doc.SetNumber("propellant", "pt", t, "Cel");

        var title = Path.GetFileNameWithoutExtension(path);
        var xml = new XDocument(scratch.Xml);
        xml.Root!.Element("InnerBallistikInput")!.Element("title")!.Value = Uri.EscapeDataString(title);
        var load = new LoadDocument(xml)
        {
            Name = title,
            CopyPath = Path.Combine(Path.GetDirectoryName(path) ?? "", title + GrtLoadFile.Extension),
        };
        load.MarkImported();
        return new QuickLoadLoad(load, caliberName, bulletText, powderText, caliber?.Name, found?.Name, powder?.Name);
    }

    /// <summary>Gordon's caliber lookup: the whole name, then one word less at a time down to the first word, each an
    /// exact name; the first that finds exactly one caliber wins ("6.5 Creedmoor Starline LR" → "6.5 Creedmoor").</summary>
    static (Func<string, string> Get, string Name)? FindCaliber(string name, string standard, QuickLoadLookup lookup)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (int n = words.Length; n >= 1; n--)
            if (lookup.Caliber(string.Join(' ', words[..n]), standard) is { } hit) return hit;
        return null;
    }

    /// <summary>The powder's maker and name without QuickLOAD's marks ("Hodgdon H4350 *T" → "Hodgdon H4350").</summary>
    internal static string PowderOf(string text) =>
        System.Text.RegularExpressions.Regex.Replace(text, @"\s+\*\S*", " ").Trim();

    static void SetPositive(LoadDocument doc, string section, string name, double value, string unit)
    {
        if (value > 0 && double.IsFinite(value)) doc.SetNumber(section, name, Math.Round(value, 6), unit);
    }

    static string Show(double v) => Math.Round(v, 4).ToString("0.####", CultureInfo.InvariantCulture);
}
