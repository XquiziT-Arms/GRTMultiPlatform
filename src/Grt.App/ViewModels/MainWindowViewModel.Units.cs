// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using CommunityToolkit.Mvvm.Input;
using Grt.Core;

namespace Grt.App.ViewModels;

public sealed partial class MainWindowViewModel
{
    /// <summary>View ▸ Change all units to ▸ default (GRT): every key gets GRT's own default unit, a
    /// mixed set; every window redraws as for metric and imperial.</summary>
    [RelayCommand] void UseDefaultUnits() => _ws.SetUnits(UnitSet.Default);
}
