// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;

namespace Grt.App.ViewModels;

/// <summary>GRT's leak texts: type names and the short forms for the diagram.</summary>
public static class LeakText
{
    public static string Long(int type) => Strings.Find($"Leak_Type{type}") ?? type.ToString(CultureInfo.InvariantCulture);
    public static string Short(int type) => Strings.Find($"Leak_Short{type}") ?? type.ToString(CultureInfo.InvariantCulture);
}
