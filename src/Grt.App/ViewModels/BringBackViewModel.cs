// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>One row of Bring back changes: what it is, its name, how it differs, and whether it comes in.</summary>
public sealed partial class BringBackRow(BringBackItem item) : ObservableObject
{
    public BringBackItem Item { get; } = item;

    [ObservableProperty] bool _bring = item.Suggested;

    public string What { get; } = Strings.Get(item.Kind switch
    {
        BringBackKind.Entry => item.Table switch
        {
            "caliber" => "BringBack_Caliber",
            "projectile" => "BringBack_Bullet",
            "propellant" => "BringBack_Powder",
            _ => "BringBack_Gun",
        },
        BringBackKind.Bnp1Powder => "BringBack_Bnp1Powder",
        BringBackKind.Load => "BringBack_Load",
        _ => "BringBack_File",
    });

    public string Name => Item.Name;

    public string Change { get; } = Strings.Get(item.Change switch
    {
        BringBackChange.New => "BringBack_New",
        BringBackChange.Newer => "BringBack_Newer",
        BringBackChange.Older => "BringBack_Older",
        _ => "BringBack_Changed",
    });
}

/// <summary>Extras ▸ Bring back changes…: what the other copy (a USB stick) has that this copy lacks or holds
/// differently, each with a tick; Bring back brings the ticked ones in.</summary>
public sealed partial class BringBackViewModel : ObservableObject
{
    public BringBackViewModel(string folder, IReadOnlyList<BringBackItem> items)
    {
        From = Strings.Format("BringBack_From", folder);
        Rows = items.Select(i => new BringBackRow(i)).ToList();
        foreach (var r in Rows) r.PropertyChanged += (_, _) => OnPropertyChanged(nameof(CanBring));
    }

    public string From { get; }
    public IReadOnlyList<BringBackRow> Rows { get; }
    public bool CanBring => Rows.Any(r => r.Bring);
    public IEnumerable<BringBackItem> Chosen => Rows.Where(r => r.Bring).Select(r => r.Item);

    [RelayCommand]
    void All() { foreach (var r in Rows) r.Bring = true; }

    [RelayCommand]
    void None() { foreach (var r in Rows) r.Bring = false; }
}
