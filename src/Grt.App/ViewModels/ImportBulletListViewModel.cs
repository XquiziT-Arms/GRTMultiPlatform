// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>One entry of the list (a bullet or a caliber): its name, caliber, values, whether it is new or already
/// there, and its tick.</summary>
public sealed partial class ImportBulletRow(UserEntry entry, string name, string caliber, string values, string status,
    bool suggested) : ObservableObject
{
    public ImportBulletRow(QuickLoadBullet bullet, string status, bool suggested)
        : this(bullet.Entry, $"{bullet.Entry.Get("mname")} {bullet.Entry.Get("pname")}".Trim(), bullet.Entry.Get("caliber"),
            Words(bullet.Entry), status, suggested) { }

    public UserEntry Entry { get; } = entry;

    [ObservableProperty] bool _bring = suggested;

    public string Name { get; } = name;
    public string Caliber { get; } = caliber;
    public string Values { get; } = values;
    public string Status { get; } = status;

    /// <summary>The tick's spoken name: the whole row.</summary>
    public string Spoken => $"{Name}, {Caliber}, {Values}, {Status}";

    /// <summary>∅ mm, weight gr, length mm and the BCs the list gives, as the Projectile Database lists them.</summary>
    static string Words(UserEntry e)
    {
        var words = new List<string> { $"∅ {e.Get("gdia")} mm", $"{e.Get("gmass")} gr", $"{e.Get("glen")} mm" };
        if (QuickLoadBullets.Number(e.Get("g1bc")) is > 0) words.Add("G1 " + e.Get("g1bc"));
        if (QuickLoadBullets.Number(e.Get("g7bc")) is > 0) words.Add("G7 " + e.Get("g7bc"));
        return string.Join(", ", words);
    }
}

/// <summary>Projectile Database ▸ Import… of a QuickLOAD bullet list: its bullets with GMP's values, each with a
/// tick. New ones are ticked; one already in the user's entries, or one the GMP Database already holds under its own
/// name, is not. Import adds the ticked ones to the user's entries.</summary>
public sealed partial class ImportBulletListViewModel : ObservableObject
{
    public ImportBulletListViewModel(string file, QuickLoadBulletList list, IEnumerable<UserEntry> yours,
        IReadOnlyList<QuickLoadBullets.KnownBullet> known)
    {
        Title = Strings.Get("BulletList_Title");
        Descr = Strings.Get("BulletList_Descr");
        ValuesHeader = Strings.Get("BulletList_Values");
        CaliberHeader = Strings.Get("BringBack_Caliber");
        From = Strings.Format("BringBack_From", file);
        LeftOut = list.LeftOut > 0 ? Strings.Format("BulletList_LeftOut", list.LeftOut) : "";
        var mine = yours.ToLookup(e => DbEntry.RowKey("projectile", e));
        Rows = list.Bullets.Select(b =>
        {
            if (mine[DbEntry.RowKey("projectile", b.Entry)].Any(e => QuickLoadBullets.SameValues(e, b.Entry)))
                return new ImportBulletRow(b, Strings.Get("BulletList_InYours"), false);
            if (QuickLoadBullets.Match(b.Entry, known) is { } k)
                return new ImportBulletRow(b, Strings.Format("BulletList_InGmp", $"{k.Maker} {k.Name}".Trim()), false);
            return new ImportBulletRow(b, Strings.Get("BringBack_New"), true);
        }).ToList();
        foreach (var r in Rows) r.PropertyChanged += (_, _) => OnPropertyChanged(nameof(CanImport));
    }

    /// <summary>Caliber Database ▸ Import… of a QuickLOAD caliber list: the same list of its calibers. One
    /// already in the user's entries, or of a name the GMP Database already has (<paramref name="inGmp"/>: its name
    /// there, or null), is not ticked.</summary>
    public ImportBulletListViewModel(string file, QuickLoadCaliberList list, IEnumerable<UserEntry> yours, Func<string, string?> inGmp)
    {
        Title = Strings.Get("CaliberList_Title");
        Descr = Strings.Get("CaliberList_Descr");
        ValuesHeader = Strings.Get("CaliberList_Values");
        CaliberHeader = Strings.Get("CaliberList_Standard");
        From = Strings.Format("BringBack_From", file);
        LeftOut = list.LeftOut > 0 ? Strings.Format("CaliberList_LeftOut", list.LeftOut) : "";
        var mine = yours.Select(e => DbEntry.Key("caliber", e)).ToHashSet();
        Rows = list.Calibers.Select(c =>
        {
            var name = c.Get("cipname");
            var values = CaliberWords(c);
            if (mine.Contains(DbEntry.Key("caliber", c)))
                return new ImportBulletRow(c, name, c.Get("standard"), values, Strings.Get("BulletList_InYours"), false);
            if (inGmp(name) is { } there)
                return new ImportBulletRow(c, name, c.Get("standard"), values, Strings.Format("BulletList_InGmp", there), false);
            return new ImportBulletRow(c, name, c.Get("standard"), values, Strings.Get("BringBack_New"), true);
        }).ToList();
        foreach (var r in Rows) r.PropertyChanged += (_, _) => OnPropertyChanged(nameof(CanImport));
    }

    /// <summary>Case capacity, case length, bore, overall length and maximum pressure, as the caliber holds them.</summary>
    static string CaliberWords(UserEntry e)
    {
        var words = new List<string> { $"{e.Get("V")} gr H₂O", $"L3 {e.Get("L3")} mm", $"∅ {e.Get("c_Z")} mm" };
        if (e.Get("L6").Length > 0) words.Add($"L6 {e.Get("L6")} mm");
        if (e.Get("Pmax").Length > 0) words.Add($"{e.Get("Pmax")} bar");
        return string.Join(", ", words);
    }

    public string Title { get; }
    public string Descr { get; }
    public string ValuesHeader { get; }
    public string CaliberHeader { get; }
    public string From { get; }

    /// <summary>How many rows had no weight, length or diameter; empty when none.</summary>
    public string LeftOut { get; }

    public bool HasLeftOut => LeftOut.Length > 0;
    public IReadOnlyList<ImportBulletRow> Rows { get; }
    public bool CanImport => Rows.Any(r => r.Bring);
    public IEnumerable<UserEntry> Chosen => Rows.Where(r => r.Bring).Select(r => r.Entry);

    [RelayCommand]
    void All() { foreach (var r in Rows) r.Bring = true; }

    [RelayCommand]
    void None() { foreach (var r in Rows) r.Bring = false; }
}
