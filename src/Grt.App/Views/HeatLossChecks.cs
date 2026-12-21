// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Avalonia.Data.Converters;

namespace Grt.App.Views;

/// <summary>Extras ▸ BNP1 heat loss's check marks: ticked while the factor is the item's (the parameter, invariant).</summary>
public static class HeatLossChecks
{
    public static readonly IValueConverter Is =
        new FuncValueConverter<double, string, bool>((factor, item) =>
            item != null && Math.Abs(factor - double.Parse(item, CultureInfo.InvariantCulture)) < 1e-9);
}
