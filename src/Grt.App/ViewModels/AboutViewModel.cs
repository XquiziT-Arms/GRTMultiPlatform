// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Grt.App.ViewModels;

/// <summary>Help ▸ About: the build as the title bar shows it, our copyright, the credit to GRT, and the license or
/// notice text on request.</summary>
public sealed partial class AboutViewModel : ObservableObject
{
    public string Name => Strings.Get("AppTitle");
    public string Version => BuildInfo.Text;
    public string Copyright => AboutInfo.Copyright;

    /// <summary>LICENSE or NOTICE once a button asked for it, else null (hidden).</summary>
    [ObservableProperty] string? _shownText;

    [RelayCommand] void ShowLicense() => ShownText = AboutInfo.LicenseText;
    [RelayCommand] void ShowNotice() => ShownText = AboutInfo.NoticeText;
}
