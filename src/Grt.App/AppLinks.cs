// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.App;

/// <summary>Every web address the app goes to, in one place, so a move (the update file's
/// home may still move) is one edit. The older names (UpdateCheck.FileUrl, MainWindowViewModel.DiscordUrl, ...) point here.</summary>
public static class AppLinks
{
    const string Releases = "https://github.com/XquiziT-Arms/GRTMultiPlatform/releases/latest";
    /// <summary>update.info of the newest release on the public repo: GitHub redirects /latest/download/ to that release's asset.</summary>
    public const string UpdateInfo = Releases + "/download/update.info";
    /// <summary>The newest release's page, where the update window's Download goes.</summary>
    public const string Downloads = Releases;
    /// <summary>Help ▸ Discord and Update Check's Discord button: the public GRTMultiPlatform server's invite, not GRT's.</summary>
    public const string Discord = "https://discord.gg/ngujG5n2au";
    /// <summary>Help ▸ Gordon's memorial site: GRT's pages at grtools.de, kept in Gordon's memory.</summary>
    public const string GordonMemorial = "https://www.grtools.de/doku.php?id=start";
}
