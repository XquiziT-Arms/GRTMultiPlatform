// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using Grt.Engine;

namespace Grt.Core;

/// <summary>GRT's DB tables as entries: their columns, identity, and the mapping between a row (DB units) and a
/// load's inputs (each input's own unit). ReloadingDb rows and user-file entries both go through Apply, so units
/// and conversions live here only.</summary>
public static class DbEntry
{
    /// <summary>Each table's columns in GRT's DB order, without id and geloescht (the fields GRT writes per entry).</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Columns { get; } = new Dictionary<string, IReadOnlyList<string>>
    {
        ["caliber"] =
        [
            "cipname", "altname", "standard", "ciporigin", "ciptype", "cipdate", "ciprevdate", "cippdf",
            "L0", "L1", "L2", "L3", "L4", "L5", "L6", "R", "R1", "R3", "E", "E1", "Emin", "delta", "FG", "beta",
            "P0", "P1", "P2", "alpha", "S", "r1min", "r2", "H1", "H2", "G1", "G2", "f", "L3G", "Pmax", "PK", "PE", "EE",
            "V", "M", "c_L0", "c_L1", "c_L2", "c_L3", "c_R", "c_R1", "c_R2", "c_R3", "c_r_", "c_E", "c_P0", "c_P1",
            "c_P2", "c_alpha", "c_S", "c_r1max", "c_r2_", "c_H1", "c_H2", "c_G", "c_G1", "c_alpha1", "c_h_", "c_s_",
            "c_i_", "c_w_", "c_F", "c_Z", "c_b_", "c_N", "c_u_", "c_Q", "c_delta", "c_Fe", "c_Fe_proof", "c_Fe_auto",
            "sebert", "cdate", "cby", "mdate", "mby", "type", "mode", "status", "origin", "descr",
        ],
        ["projectile"] =
        [
            "mname", "pname", "lotid", "caliber", "gdia", "glen", "gmass", "gpressure", "gfriction", "gtaildiaA",
            "gtaildiaB", "gtailh", "gtailtype", "gdepthmax", "g1bc", "g7bc", "gUBCS", "cdate", "cby", "mdate", "mby",
            "type", "mode", "status", "origin", "descr", "imageUuid",
        ],
        ["propellant"] =
        [
            "mname", "pname", "lotid", "Br", "Bp", "Brp", "Ba", "Qex", "k", "eta", "a0", "a1", "z1", "z2", "pc", "pcd",
            "pt", "tcc", "tch", "Lp", "Lr", "L01", "L02", "L03", "L04", "L05", "L06", "L07", "L08", "L09", "Qlty",
            "cdate", "cby", "mdate", "mby", "type", "mode", "status", "origin", "descr", "imageUuid", "imageDetailUuid",
        ],
        ["gun"] = ["name", "data", "cdate", "cby", "mdate", "mby", "type", "mode", "status", "descr"],
    };

    /// <summary>A column and the load input it fills. Numbers are stored in DbUnit; InputUnit is the unit a missing
    /// input is created with (null: DbUnit). An Optional column is GMP's own, kept only in the user DB (not in GRT's
    /// DB, so not in Columns): blank means not entered.
    /// Fallback: the column read instead when Column is blank or 0 on a pick.</summary>
    sealed record Map(string Column, string Input, bool Number, string DbUnit = "", string? InputUnit = null,
        bool Optional = false, double? Standard = null, string? Fallback = null);

    static Map S(string column, string input) => new(column, input, false);
    static Map N(string column, string input, string dbUnit = "", string? inputUnit = null) => new(column, input, true, dbUnit, inputUnit);
    static Map O(string column, string dbUnit) => new(column, column, true, dbUnit, Optional: true);

    /// <summary>GMP's own powder value with a standard (pn: 1), kept only in the user DB: blank means the standard, and
    /// the standard is saved blank, so Gordon's powders and old entries read as the standard. Unlike an Optional
    /// column it belongs to the powder, so a blank one sets the load back to the standard (as Qex would change).</summary>
    static Map D(string column, double standard) => new(column, column, true, Standard: standard);

    /// <summary>A standard column's value as a number: blank or 0 is the standard.</summary>
    static double StandardOf(Map f, string text) => Num(text) is > 0 and var v ? v : f.Standard!.Value;

    static readonly Dictionary<string, Map[]> Maps = new()
    {
        ["propellant"] =
        [
            S("mname", "mname"), S("pname", "pname"), S("lotid", "lotid"), S("imageUuid", "imageUuid"),
            S("imageDetailUuid", "imageDetailUuid"),
            N("Ba", "Ba"), N("Qex", "Qex", "kJ/kg"), N("k", "k"), N("eta", "eta", "cm3/kg"), N("a0", "a0"), N("a1", "a1"),
            N("z1", "z1"), N("z2", "z2"), N("pc", "pc", "kg/m3"), N("pcd", "pcd", "kg/m3"), N("pt", "pt", "Cel"),
            N("tcc", "tcc"), N("tch", "tch"),
            D("pn", 1),   // A fitted pressure exponent goes with the powder, not into a note
        ],
        ["projectile"] =
        [
            S("mname", "mname"), S("pname", "pname"), S("lotid", "lotid"), S("gUBCS", "gUBCS"),
            N("gmass", "mp", "grain", "g"), N("gdia", "Dbul", "mm"), N("glen", "glen", "mm"), N("gtailh", "gtailh", "mm"),
            N("gtaildiaA", "gTailDiaA", "mm"), N("gtaildiaB", "gTailDiaB", "mm"), N("gtailtype", "gTailType"),
            N("gfriction", "gfriction", "bar"), N("gpressure", "gpressure", "bar"), N("g1bc", "g1bc"), N("g7bc", "g7bc"),
            O("bbto", "mm"),   // Each user's own base-to-ogive length, saved with their bullet
        ],
        // L3 is the CIP case length, L6 the maximum cartridge length, V the case capacity, c_Q the bore area.
        // c_Z is the CIP groove diameter Z, what GRT's help calls the box ("groove diameter … according to spec");
        // G1 is the bullet diameter at the case mouth (.308 Win 7.85 mm = .309" against Z 7.82 = .308"). A caliber
        // without Z (a user entry made before) still fills the box from G1.
        ["caliber"] =
        [
            S("cipname", "CaliberName"), N("Pmax", "pMaxZul", "bar"), N("c_Z", "Dz", "mm") with { Fallback = "G1" },
            N("sebert", "sebert"),
            N("L3", "caselen", "mm"), N("L6", "oal", "mm"), N("V", "casevol", "grain H2O", "cm3"), N("c_Q", "Aeff", "mm2"),
        ],
    };

    public static string NameColumn(string table) => table switch
    {
        "caliber" => "cipname",
        "gun" => "name",
        _ => "pname",
    };

    /// <summary>The load input that holds the entry's name (pname, CaliberName); null for gun.</summary>
    public static string? NameInput(string table) =>
        Maps.TryGetValue(table, out var m) ? m.Single(f => f.Column == NameColumn(table)).Input : null;

    /// <summary>Identity: maker + name + lot; caliber and gun by name only. Case-insensitive.</summary>
    public static string Key(string table, string maker, string name, string lot) =>
        (table is "caliber" or "gun" ? name : $"{maker}\u001f{name}\u001f{lot}").Trim().ToUpperInvariant();

    public static string Key(string table, UserEntry e) =>
        Key(table, e.Get("mname"), e.Get(NameColumn(table)), e.Get("lotid"));

    /// <summary>Identity of a row in a list: <see cref="Key(string, string, string, string)"/>, and for a caliber its Org.
    /// too (<paramref name="maker"/>, as DbItem holds it): the CIP and the SAAMI cartridge of one name are two rows. A load
    /// knows its cartridge by name only, so what is asked about a load stays with Key.</summary>
    public static string RowKey(string table, string maker, string name, string lot) =>
        table == "caliber" ? $"{name.Trim()}\u001f{maker.Trim()}".ToUpperInvariant() : Key(table, maker, name, lot);

    public static string RowKey(string table, UserEntry e) =>
        RowKey(table, e.Get(table == "caliber" ? "standard" : "mname"), e.Get(NameColumn(table)), e.Get("lotid"));

    const string Saami = "(SAAMI)";

    /// <summary>A SAAMI caliber's name without the "(SAAMI)" at its end, which its Org. says already; null when the Org. is
    /// another, the name has none, or nothing else is in it.</summary>
    public static string? WithoutSaami(string org, string name) =>
        org.Trim().Equals("SAAMI", StringComparison.OrdinalIgnoreCase)
        && name.TrimEnd() is var text && text.EndsWith(Saami, StringComparison.OrdinalIgnoreCase)
        && text[..^Saami.Length].TrimEnd() is { Length: > 0 } bare ? bare : null;

    /// <summary>Every column of the table, empty.</summary>
    public static UserEntry Blank(string table) => UserEntry.FromValues(Columns[table].Select(c => (c, "")));

    /// <summary>The load inputs the table fills (none for gun).</summary>
    public static IReadOnlyList<string> LoadFields(string table) =>
        Maps.TryGetValue(table, out var m) ? m.Select(f => f.Input).ToList() : [];

    /// <summary>Fills the load's inputs from a row. A number goes into GRT's fixed unit for the input (mp: its
    /// existing unit), as GRT's solver reads it whatever the unit attribute says. With <paramref name="only"/>,
    /// only the inputs of the columns it accepts are filled. A blank Optional column clears the input when the row
    /// is another entry (a stale BBTO gives a wrong seating depth) and keeps it for the same one.</summary>
    public static void Apply(string table, Func<string, string> get, LoadDocument doc, Func<string, bool>? only = null)
    {
        using var step = doc.UndoStep();   // a pick is one undo step
        var map = MapOf(table);
        string Loaded(string column) =>
            map.FirstOrDefault(m => m.Column == column) is { } m ? doc.Get(table, m.Input) ?? "" : "";
        bool same = Key(table, Loaded("mname"), Loaded(NameColumn(table)), Loaded("lotid"))
            == Key(table, get("mname"), get(NameColumn(table)), get("lotid"));   // read before the names are written
        foreach (var m in map)
        {
            var f = m.Fallback is { } fb && !(Num(get(m.Column)) > 0) ? m with { Column = fb } : m;
            if (only != null && !only(f.Column)) continue;
            if (f.Standard != null && !(Num(get(f.Column)) > 0))
            {
                doc.RemoveInput(table, f.Input);   // the standard (pn 1), whatever the last powder had
                continue;
            }
            if (f.Optional && !(Num(get(f.Column)) > 0))
            {
                if (!same) doc.RemoveInput(table, f.Input);
                continue;
            }
            if (!f.Number) { doc.Set(table, f.Input, get(f.Column)); continue; }
            var unit = InputUnit(doc, table, f);
            doc.SetNumber(table, f.Input, Convert(Num(get(f.Column)), f.DbUnit, unit), unit);
        }
        if (table == "caliber")
        {
            doc.ReplaceSection(CaliberFile(get));   // the cartridge drawing reads it
            if (only == null && BarrelIsPreset(doc)) PresetBarrel(doc, get("ciptype"));
            // The CIP drawing's rifling twist u (mm) fills the Twist Length; a caliber without one
            // keeps the load's twist
            if ((only == null || only("c_u_")) && Num(get("c_u_")) is > 0 and var twist)
                doc.SetNumber("gun", "twistlen", twist, FileUnit(doc, "gun", "twistlen", "mm"));
        }
        if (table == "projectile")
        {
            // GRT's pick (SetValuesFromProjectile) sets ps, the solver's input and the Initial pressure row: the
            // bullet's gpressure, or for a bullet without one 80 bar for CIP types 4 and 7, else 250 (a new
            // load picked its bullet but ran at ps 0)
            if (only == null || only("gpressure"))
                doc.SetNumber("caliber", "ps", InitialPressureAssist.PickedBar(Num(get("gpressure")),
                    doc.GetVar("caliberfile", "ciptype")), FileUnit(doc, "caliber", "ps", "bar"));
            doc.Set("projectile", "ProjectileName", string.Create(CultureInfo.InvariantCulture,
                $"{get("mname")}, {get("pname")}, {Num(get("gdia")) / 25.4:0.000}, {Num(get("gmass")):0.00} grain"));
        }
    }

    /// <summary>The preset barrel lengths in mm: pistol/revolver, every other type (24"), and the 600 mm older
    /// versions preset.</summary>
    static readonly double[] BarrelPresets = [170, 609.6, 600];

    /// <summary>True when the barrel length is empty, or still a preset the user hasn't typed in or verified: a
    /// pistol's 170 mm left in the tab must not stay for a rifle picked next.</summary>
    static bool BarrelIsPreset(LoadDocument doc)
    {
        double xe = doc.GetNumber("gun", "xe");   // mm whatever the unit attribute says, as GRT reads it
        return xe == 0 || (!Measured.IsUsers(doc, "gun", "xe") && BarrelPresets.Any(p => Math.Abs(xe - p) < 0.05));
    }

    /// <summary>A tester's barrel length for a picked caliber: 170 mm for a pistol/revolver (type 4), 24" for
    /// every other type. Written in mm, the unit GRT reads xe in whatever the attribute says.</summary>
    static void PresetBarrel(LoadDocument doc, string ciptype)
    {
        doc.SetNumber("gun", "xe", GrtLoad.Val(ciptype) == 4 ? 170 : 609.6, "mm");
    }

    /// <summary>A caliber record as GRT's caliberfile section: one &lt;var name value/&gt; per caliber column in GRT's
    /// order, the value URL-encoded as the .grtload stores text, numbers as the record holds them.</summary>
    public static XElement CaliberFile(Func<string, string> get) =>
        new("caliberfile", Columns["caliber"].Select(c =>
            new XElement("var", new XAttribute("name", c), new XAttribute("value", Uri.EscapeDataString(get(c))))));

    /// <summary>The table's mapped columns from the load, numbers in DB units, an Optional one blank when not
    /// entered. A projectile also gets its caliber
    /// column (diameter in inches, ".308"), as GRT lists it.</summary>
    public static IReadOnlyList<(string Column, string Value)> FromLoad(string table, LoadDocument doc)
    {
        var list = new List<(string, string)>();
        foreach (var f in MapOf(table))
            list.Add((f.Column, f.Standard is { } standard
                    ? (doc.GetNumber(table, f.Input) is > 0 and var v && v != standard ? ToDb(v, InputUnit(doc, table, f), f.DbUnit) : "")
                : f.Optional && !(doc.GetNumber(table, f.Input) > 0) ? ""
                : f.Number ? ToDb(doc.GetNumber(table, f.Input), InputUnit(doc, table, f), f.DbUnit)
                : doc.Get(table, f.Input) ?? ""));
        if (table == "projectile")
        {
            // the bullet's initial pressure is the load's ps, which the Initial pressure row edits: GRT's gpressure
            // follows ps (XmlImport, SetValue), so a file's other gpressure is not what the user sees
            int i = list.FindIndex(c => c.Item1 == "gpressure");
            if (i >= 0) list[i] = ("gpressure", ToDb(doc.GetNumber("caliber", "ps"), "bar", "bar"));
            var mm = doc.GetNumber("projectile", "Dbul");   // mm whatever the unit attribute says
            list.Add(("caliber", (mm / 25.4).ToString(".000", CultureInfo.InvariantCulture)));
        }
        return list;
    }

    /// <summary>The load's caliber, projectile or propellant as a database entry, read from the file. A caliber takes the load's whole caliberfile record (drawing
    /// dimensions, type, CIP data); its name, any column the record leaves blank and any input the user changed (a measured case
    /// capacity, a trim length, a cartridge length) come from the inputs. An input equal to the record's number keeps the record's raw text. A projectile or propellant
    /// takes its inputs, which are all the file holds of it.</summary>
    public static UserEntry EntryFromLoad(string table, LoadDocument doc)
    {
        var entry = Blank(table);
        bool caliber = table == "caliber";
        if (caliber)
            foreach (var c in Columns[table])
                if (doc.GetVar("caliberfile", c) is { } v) entry = entry.With(c, v);
        foreach (var (column, value) in FromLoad(table, doc))
        {
            var held = entry.Get(column).Trim();
            if (!caliber || column == NameColumn(table) || held.Length == 0
                || !SameNumber(held, value))
                entry = entry.With(column, value);
        }
        return entry;
    }

    /// <summary>The load's projectile or propellant holds this entry's values: every column the table fills in a
    /// load (Qex, Ba, bulk density, mass, BCs …) equal to the entry's, numbers within unit-conversion rounding,
    /// text ignoring case. Pictures and GMP's own optional columns (BBTO) don't count. A matching name with other
    /// values is not the load's entry (a changed Qex hid behind GRT's N550 of the same date).</summary>
    public static bool SameValues(string table, LoadDocument doc, UserEntry entry)
    {
        foreach (var f in MapOf(table))
        {
            if (f.Optional || f.Column.StartsWith("image", StringComparison.Ordinal)) continue;
            var load = f.Number ? ToDb(doc.GetNumber(table, f.Input), InputUnit(doc, table, f), f.DbUnit) : doc.Get(table, f.Input) ?? "";
            var held = entry.Get(f.Column);
            if (f.Standard != null)
            {
                if (!Near(StandardOf(f, doc.GetNumber(table, f.Input) > 0 ? load : ""), StandardOf(f, held))) return false;
                continue;
            }
            if (f.Number ? !Near(Num(load), Num(held)) : !string.Equals(load.Trim(), held.Trim(), StringComparison.OrdinalIgnoreCase))
                return false;
        }
        return true;
    }

    /// <summary>Equal within 0.01 %: a DB's rounded grams (11.664 g) read back as grains (180.003 gr) still match,
    /// a changed Qex (3950 to 4000, 1.3 %) does not.</summary>
    static bool Near(double x, double y) => Math.Abs(x - y) <= 1e-4 * Math.Max(1e-12, Math.Max(Math.Abs(x), Math.Abs(y)));

    /// <summary>Two DB texts of one number, the same within conversion noise (a cm3 round trip of gr H2O).</summary>
    static bool SameNumber(string a, string b)
    {
        double x = Num(a), y = Num(b);
        return Math.Abs(x - y) <= 1e-9 * Math.Max(1, Math.Max(Math.Abs(x), Math.Abs(y)));
    }

    /// <summary>Writes into <paramref name="entry"/> only the columns whose value differs between before and after,
    /// so numbers the user did not touch keep GRT's raw text.</summary>
    public static UserEntry Merge(UserEntry entry, IReadOnlyList<(string Column, string Value)> before,
        IReadOnlyList<(string Column, string Value)> after)
    {
        var old = before.ToDictionary(c => c.Column, c => c.Value);
        foreach (var (column, value) in after)
            if (!old.TryGetValue(column, out var was) || was != value) entry = entry.With(column, value);
        return entry;
    }

    /// <summary>A load number as DB text. A converted one is cut to 11 significant digits, so a 26 gr bullet
    /// stored in grams comes back as 26, not 25.999999999901327; an unconverted one is kept as it is.</summary>
    static string ToDb(double v, string from, string to)
    {
        var d = Convert(v, from, to);
        return LoadDocument.Format(from.Equals(to, StringComparison.OrdinalIgnoreCase) ? d
            : double.Parse(d.ToString("G11", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture));
    }

    static Map[] MapOf(string table) =>
        Maps.TryGetValue(table, out var m) ? m : throw new ArgumentException($"no load mapping for '{table}'", nameof(table));

    static string InputUnit(LoadDocument doc, string table, Map f) => FileUnit(doc, table, f.Input, f.InputUnit ?? f.DbUnit);

    /// <summary>The unit an input's value is in, as GRT's solver reads it: the attribute on mp, else the fixed unit.</summary>
    static string FileUnit(LoadDocument doc, string section, string name, string fixedUnit) =>
        GrtLoad.ReadsUnit(section, name) && doc.UnitOf(section, name) is { Length: > 0 } u ? u : fixedUnit;

    static double Convert(double v, string from, string to)
    {
        if (from.Equals(to, StringComparison.OrdinalIgnoreCase)) return v;
        return UnitCatalog.Find(from) is { } a && UnitCatalog.Find(to) is { } b && a.Quantity == b.Quantity
            ? b.FromBase(a.ToBase(v))
            : v;
    }

    /// <summary>A stored number: invariant text as GRT writes it, else REALbasic Val (leading number, else 0).</summary>
    static double Num(string s) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : GrtLoad.Val(s);
}
