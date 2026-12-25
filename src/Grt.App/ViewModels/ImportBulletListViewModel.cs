// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>One bullet of the list: its maker and name, caliber, values, whether it is new or already there, and its tick.</summary>
public sealed partial class ImportBulletRow(QuickLoadBullet bullet, string status, bool suggested) : ObservableObject
{
    public QuickLoadBullet Item { get; } = bullet;

    [ObservableProperty] bool _bring = suggested;

    public string Name { get; } = $"{bullet.Entry.Get("mname")} {bullet.Entry.Get("pname")}".Trim();
    public string Caliber { get; } = bullet.Entry.Get("caliber");
    public string Values { get; } = Words(bullet.Entry);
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

    public string From { get; }

    /// <summary>How many rows had no weight, length or diameter; empty when none.</summary>
    public string LeftOut { get; }

    public bool HasLeftOut => LeftOut.Length > 0;
    public IReadOnlyList<ImportBulletRow> Rows { get; }
    public bool CanImport => Rows.Any(r => r.Bring);
    public IEnumerable<UserEntry> Chosen => Rows.Where(r => r.Bring).Select(r => r.Item.Entry);

    [RelayCommand]
    void All() { foreach (var r in Rows) r.Bring = true; }

    [RelayCommand]
    void None() { foreach (var r in Rows) r.Bring = false; }
}
