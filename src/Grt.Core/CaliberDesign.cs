// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using Grt.Engine;

namespace Grt.Core;

public enum CaliberTab { General, Cartridge, Chamber }

/// <summary>What a caliber value is: text, a date (yyyy-mm-dd), or a number of a quantity stored in GRT's unit
/// (Length mm, Angle °, Pressure bar, Energy J, Area mm², Volume grain H2O; Number has no unit).</summary>
public enum CaliberValueKind { Text, Date, Length, Angle, Pressure, Energy, Area, Volume, Number }

/// <summary>One row of the Cartridge Designer's value list: the caliber column, the
/// symbol GRT shows (chamber symbols without "c_", Greek letters for the angles), the tab and group it is listed
/// under, its kind, and whether GRT emphasises it (importantValue).</summary>
public sealed record CaliberField(string Column, string Symbol, CaliberTab Tab, string Group, CaliberValueKind Kind)
{
    /// <summary>GRT's importantValue: the rows whose name is emphasised, one list for shot shells
    /// (Caliber.isShotShell, ciptype 7) and one for the rest.</summary>
    public bool IsImportant(bool shotShell) => (shotShell ? CaliberFields.ImportantShotShell : CaliberFields.Important).Contains(Column);

    /// <summary>GRT's mInfo: the CIP letter a shot shell's list row adds as " (CIP: 'x')"; null for the
    /// other rows. (GRT's M row gets " (Piezo pressure test hole)" instead, kTextPiezoPressureTestHole;
    /// the designer adds that text.)</summary>
    public string? CipLetter => Column switch
    {
        "c_F" => "B", "P1" => "d", "c_P1" => "D", "R1" => "g", "c_R1" => "G", "H2" => "h", "c_H2" => "H",
        "L3" => "l", "c_L3" => "L", "R" => "t", "c_R" => "T", _ => null,
    };
}

/// <summary>The value list's rows in GRT's order.</summary>
public static class CaliberFields
{
    // GRT also lists Q and c_L6 (and keeps them important), which have no row here.
    internal static readonly HashSet<string> Important = new(StringComparer.Ordinal)
    {
        "cipname", "ciptype", "standard", "L3", "L6", "R1", "P1", "H2", "G1", "R", "V",
        "c_L3", "c_R1", "c_P1", "c_H2", "c_R", "c_Q", "c_F", "c_Z", "sebert", "Pmax",
    };

    internal static readonly HashSet<string> ImportantShotShell = new(StringComparer.Ordinal)
    {
        "cipname", "ciptype", "standard", "L2", "L3", "H2", "R", "R1", "P1", "V", "G1",
        "c_L3", "c_r_", "c_delta", "c_alpha1", "c_G", "c_R", "c_R1", "c_P1", "c_H2", "c_Q", "c_F", "c_Z", "sebert", "Pmax",
    };

    public static IReadOnlyList<CaliberField> All { get; } = Build();

    public static IEnumerable<CaliberField> Of(CaliberTab tab) => All.Where(f => f.Tab == tab);

    public static CaliberField? Find(string column) =>
        All.FirstOrDefault(f => f.Column.Equals(column, StringComparison.OrdinalIgnoreCase));

    static List<CaliberField> Build()
    {
        var list = new List<CaliberField>();
        void Add(CaliberTab tab, string group, CaliberValueKind kind, params string[] columns)
        {
            foreach (var c in columns) list.Add(new(c, Symbol(c), tab, group, kind));
        }
        const CaliberValueKind T = CaliberValueKind.Text, D = CaliberValueKind.Date, L = CaliberValueKind.Length, A = CaliberValueKind.Angle;
        var g = CaliberTab.General;
        Add(g, "Definition", T, "cipname", "altname", "ciptype", "standard");
        Add(g, "Definition", D, "cipdate", "ciprevdate");
        Add(g, "Definition", T, "ciporigin");
        Add(g, "Info", T, "cby", "mby", "cippdf", "descr", "status");
        // groups in the order of GRT's CaliberLoadValues strings
        Add(g, "Coefficients", CaliberValueKind.Number, "sebert");
        Add(g, "Pressures", CaliberValueKind.Pressure, "Pmax", "PK", "PE");
        Add(g, "Pressures", L, "M");
        Add(g, "Pressures", CaliberValueKind.Energy, "EE");
        var c = CaliberTab.Cartridge;
        Add(c, "Lengths", L, "L0", "L1", "L2", "L3", "L4", "L5", "L6");
        Add(c, "Neck", L, "H1", "H2");
        Add(c, "Shoulder", A, "alpha");
        Add(c, "Shoulder", L, "S", "r1min", "r2");
        Add(c, "CaseHead", L, "R", "R1", "R3", "E", "E1", "Emin");
        Add(c, "CaseHead", A, "delta");
        Add(c, "CaseHead", L, "f");
        Add(c, "CaseHead", A, "beta");
        Add(c, "CasePowderChamber", L, "P0", "P1", "P2");
        Add(c, "CasePowderChamber", CaliberValueKind.Volume, "V");
        Add(c, "Bullet", L, "G1", "G2");
        var k = CaliberTab.Chamber;
        Add(k, "Lengths", L, "c_L0", "c_L1", "c_L2", "c_L3");
        Add(k, "Breech", L, "c_R", "c_R1", "c_R2", "c_R3", "c_r_");
        Add(k, "Breech", A, "c_delta");
        Add(k, "PowderChamber", L, "c_E", "c_P0", "c_P1", "c_P2");
        Add(k, "JunctionCone", A, "c_alpha");
        Add(k, "JunctionCone", L, "c_S", "c_r1max", "c_r2_");
        Add(k, "Collar", L, "c_H1", "c_H2");
        Add(k, "Rifling", L, "c_G", "c_G1");
        Add(k, "Rifling", A, "c_alpha1");
        Add(k, "Rifling", L, "c_h_", "c_s_");
        Add(k, "Rifling", A, "c_i_");
        Add(k, "Rifling", L, "c_w_");
        Add(k, "Headspace", L, "c_Fe", "c_Fe_proof", "c_Fe_auto");
        Add(k, "Barrel", L, "c_F", "c_Z");
        Add(k, "Grooves", L, "c_b_");
        Add(k, "Grooves", CaliberValueKind.Number, "c_N");
        Add(k, "Grooves", L, "c_u_");
        Add(k, "Grooves", CaliberValueKind.Area, "c_Q");
        return list;
    }

    /// <summary>GRT's row label (mUpdateRow): the column name, for a c_ column its second "_" field
    /// ("c_alpha1" → "alpha1", "c_r2_" → "r2"). GRT gives c_Fe_proof and c_Fe_auto "Fe" too; we keep them apart
    /// (three rows reading "Fe" cannot be told apart).</summary>
    static string Symbol(string column) =>
        column.StartsWith("c_", StringComparison.Ordinal) ? column[2..].TrimEnd('_') : column;
}

/// <summary>A caliber being edited in the Cartridge Designer. The values live in a scratch load's caliberfile
/// section, so the cartridge drawing can show it and LoadDocument's undo covers every edit. Entry is the original
/// entry with the edited columns written in: untouched fields and fields this code does not know keep their raw
/// text, so an unedited caliber is saved byte for byte.</summary>
public sealed class CaliberDesign
{
    public const string Section = "caliberfile";

    public CaliberDesign(UserEntry original)
    {
        Original = original;
        Document = LoadDocument.CreateEmpty();
        Document.ReplaceSection(DbEntry.CaliberFile(original.Get));
        Document = new LoadDocument(Document.Snapshot());   // no undo step, not changed
    }

    /// <summary>A new caliber, "Noname" (GRT's CaliberNew).</summary>
    public static CaliberDesign New() => new(DbEntry.Blank("caliber").With("cipname", "Noname"));

    /// <summary>The caliber a load carries (its caliberfile section, in its own order), or null when it has none.</summary>
    public static CaliberDesign? FromLoad(LoadDocument load)
    {
        var section = load.Snapshot().Root?.Element("InnerBallistikInput")?.Elements()
            .FirstOrDefault(e => e.Name.LocalName.Equals(Section, StringComparison.OrdinalIgnoreCase));
        if (section == null) return null;
        return new(UserEntry.FromRaw(section.Elements("var")
            .Select(v => ((string?)v.Attribute("name") ?? "", (string?)v.Attribute("value") ?? ""))
            .Where(f => f.Item1.Length > 0)));
    }

    /// <summary>The entry the design started from or was last saved as.</summary>
    public UserEntry Original { get; private set; }

    /// <summary>The scratch load holding the values (caliberfile vars); its undo is the designer's undo.</summary>
    public LoadDocument Document { get; }

    public string Get(string column) => Document.GetVar(Section, column) ?? "";

    public void Set(string column, string value) => Document.SetVar(Section, column, value);

    /// <summary>The stored number, as GRT reads it (leading number, else 0).</summary>
    public double Number(string column) =>
        double.TryParse(Get(column), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : GrtLoad.Val(Get(column));

    /// <summary>Stores a number invariant, rounded to 12 decimals so a converted value (inch → mm) does not keep
    /// binary noise; GRT stores up to 15.</summary>
    public void SetNumber(string column, double value) => Set(column, LoadDocument.Format(Math.Round(value, 12)));

    public UserEntry Entry
    {
        get
        {
            var e = Original;
            foreach (var c in DbEntry.Columns["caliber"])
            {
                var v = Get(c);
                if (v.Length > 0 || e.Has(c)) e = e.With(c, v);
            }
            return e;
        }
    }

    public bool Changed => !Entry.SameAs(Original);

    /// <summary>After a save: <paramref name="saved"/> (with the save's stamps) becomes the original.</summary>
    public void Rebase(UserEntry saved)
    {
        foreach (var c in DbEntry.Columns["caliber"])
            if (saved.Get(c) != Get(c)) Set(c, saved.Get(c));
        Original = saved;
    }

    /// <summary>Tab mode (CaliberSaveTab): writes the caliber into the load as one undo step: its caliberfile
    /// section, and the load inputs filled from the columns edited here (caliber name, Pmax, case length…).
    /// Inputs of columns not edited keep the user's values. Then this is the original.</summary>
    public void ApplyTo(LoadDocument load)
    {
        var entry = Entry;
        var edited = DbEntry.Columns["caliber"].Where(c => entry.Get(c) != Original.Get(c)).ToHashSet(StringComparer.Ordinal);
        using (load.UndoStep())
        {
            DbEntry.Apply("caliber", entry.Get, load, edited.Contains);
            load.ReplaceSection(new XElement(Section, entry.Fields.Select(f =>
                new XElement("var", new XAttribute("name", f.Name), new XAttribute("value", f.Raw)))));
        }
        Original = entry;
    }

    /// <summary>The first caliber in a .caliber (or any GRT user) file; null when it has none. Throws
    /// FormatException when the file is not a GRT user file.</summary>
    public static UserEntry? ReadFile(string path) =>
        UserDbFile.Read(path).Where(e => e.Table == "caliber").Select(e => e.Entry).FirstOrDefault();

    /// <summary>Writes one caliber as a .caliber file in GRT's format; with <paramref name="user"/>, never over one of its
    /// live table files (UserDbLiveFileException).</summary>
    public static void WriteFile(UserEntry entry, string path, UserDb? user = null)
    {
        if (user != null) user.Export("caliber", [entry], path);
        else UserDb.WriteFile("caliber", [entry], path);
    }
}
