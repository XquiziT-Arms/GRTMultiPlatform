// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Data.Converters;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>View ▸ Show property fields ▸'s check marks: ticked while the item's panel (the parameter) is shown.</summary>
public static class PanelChecks
{
    public static readonly IValueConverter Shown =
        new FuncValueConverter<Panels, Panels, bool>((shown, panel) => panel != Panels.None && shown.HasFlag(panel));
}
