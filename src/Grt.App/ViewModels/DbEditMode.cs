// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using CommunityToolkit.Mvvm.ComponentModel;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>Extras ▸ Edit database…, one for the app. On, the caliber, projectile
/// and propellant database windows can move or copy user entries to Gordon's side and edit or delete Gordon's entries
/// (GordonsSide). The password is asked each time it is turned on; it stays on only through a restart.
/// A second level for BNP1: his own password turns on <see cref="KolbeOnly"/>, which unlocks only the
/// Kolbe powders window (<see cref="KolbeOn"/>); <see cref="On"/> stays the Edit database password alone.</summary>
public sealed partial class DbEditMode : ObservableObject
{
    /// <summary>The password check (tests bring their own salt and hash).</summary>
    public Func<string, bool> Check { get; init; } = DbEditPassword.Check;

    /// <summary>The Kolbe-only password's check (tests bring their own).</summary>
    public Func<string, bool> KolbeCheck { get; init; } = KolbeEditPassword.Check;

    /// <summary>the Edit database password: the database windows, Gordon's side and the Kolbe powders window.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(KolbeOn), nameof(MenuText), nameof(BannerText))]
    bool _on;

    /// <summary>BNP1's password: only the Kolbe powders window.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(KolbeOn), nameof(MenuText), nameof(BannerText))]
    bool _kolbeOnly;

    /// <summary>The main window's red bar shows with either password; with BNP1's it says Kolbe mode.</summary>
    public string BannerText => Strings.Get(KolbeOnly ? "DbEdit_BannerKolbe" : "DbEdit_Banner");

    partial void OnOnChanged(bool value)
    {
        if (value) KolbeOnly = false;
    }

    partial void OnKolbeOnlyChanged(bool value)
    {
        if (value) On = false;
    }

    /// <summary>Edit is on with either password: the Kolbe powders window can be edited.</summary>
    public bool KolbeOn => On || KolbeOnly;

    /// <summary>Extras ▸ Edit database…'s text; it says so while only the Kolbe powders are unlocked.</summary>
    public string MenuText => Strings.Get(KolbeOnly ? "Cmd_DbEditKolbe" : "Cmd_DbEdit");

    /// <summary>Turns Edit off, both levels.</summary>
    public void TurnOff()
    {
        On = false;
        KolbeOnly = false;
    }

    /// <summary>Gordon's side was written (and the DB reloaded): every open database window re-reads its list.</summary>
    public event Action<string>? Edited;

    public void NotifyEdited(string table) => Edited?.Invoke(table);
}
