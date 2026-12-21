// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using CommunityToolkit.Mvvm.ComponentModel;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>Help ▸ Check for new version/update..'s state, one for the app (every window's toolbar shows the same
/// button): GRT's AutoCheckUpdate / DontAskAutoCheckUpdate / LastUpdateCheck prefs and the newer version once one is
/// read. The file is update.info in the releases Drive folder, written by release.sh; a
/// "moved" pointer in it sends the check to a new place, one level (UpdateInfo.FetchAsync).</summary>
public sealed partial class UpdateCheck : ObservableObject
{
    /// <summary><see cref="AppLinks.UpdateInfo"/>.</summary>
    public const string FileUrl = AppLinks.UpdateInfo;
    /// <summary><see cref="AppLinks.Downloads"/>.</summary>
    public const string DownloadsUrl = AppLinks.Downloads;

    static readonly Lazy<HttpClient> Http = new(() =>
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd(UserDb.AppName);
        return http;
    });

    /// <summary>Reads update.info; throws UpdateCheckException. Tests swap it.</summary>
    public Func<CancellationToken, Task<UpdateInfo>> Fetch { get; init; } =
        ct => UpdateInfo.FetchAsync(Http.Value, new Uri(FileUrl), ct);
    /// <summary>Unix seconds. Tests swap it.</summary>
    public Func<long> Now { get; init; } = () => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    public string Current { get; init; } = BuildInfo.Version;

    public bool Auto { get; set; }
    public bool DontAsk { get; set; }
    public long? LastCheck { get; set; }
    /// <summary>The newest version the start-up check has already shown in the update window:
    /// it opens once for each new version, after that only the toolbar button shows it.</summary>
    public string? Shown { get; set; }

    /// <summary>The newer version read, or null: GRT's tbUpdateAvailable shows while it is set.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAvailable), nameof(Caption))]
    UpdateInfo? _available;

    public bool IsAvailable => Available != null;
    public string Caption => Available is { } a ? Strings.Format("Update_Available", a.Version) : "";

    /// <summary>Reads update.info and keeps it when it is newer than this build. The time is kept on every try, as
    /// GRT writes LastUpdateCheck on each check. Throws UpdateCheckException.</summary>
    public async Task<UpdateInfo> CheckAsync(CancellationToken ct = default)
    {
        LastCheck = Now();
        var info = await Fetch(ct);
        if (UpdateInfo.IsNewer(info.Version, Current)) Available = info;
        return info;
    }

    public void Load(LastOpen session)
    {
        Auto = session.UpdateAuto ?? false;
        DontAsk = session.UpdateDontAsk ?? false;
        LastCheck = session.UpdateLastCheck;
        Shown = session.UpdateShown;
    }
}
