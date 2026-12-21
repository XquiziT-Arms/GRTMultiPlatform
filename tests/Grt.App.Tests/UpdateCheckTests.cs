// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Help ▸ Check for new version/update… and the check at startup: GRT's
/// alerts, the toolbar button once a newer version is known, the prefs kept in the session.</summary>
public sealed class UpdateCheckTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly FakeDialogs _dialogs = new();
    readonly List<string> _opened = new();
    int _fetches;
    long _now = 10_000_000;
    Func<UpdateInfo> _answer = () => new UpdateInfo("0.1.48", "1010", "- FX import");
    readonly MainWindowViewModel _vm;

    public UpdateCheckTests() => _vm = new MainWindowViewModel(_ws, _noDb, TestUserDb.Unused(), _dialogs, a => a())
    {
        Opener = p => { _opened.Add(p); return true; },
        Updates = new UpdateCheck
        {
            Current = "0.1.47",
            Now = () => _now,
            Fetch = _ => { _fetches++; return Task.FromResult(_answer()); },
        },
    };

    public void Dispose()
    {
        _vm.Dispose();
        _ws.Dispose();
        _noDb.Dispose();
    }

    [Fact]
    public async Task Manual_NewerVersion_ShowsTheButtonAndTheWindow()
    {
        Assert.False(_vm.Updates.IsAvailable);
        _dialogs.UpdateChoices.Enqueue(UpdateChoice.Download);
        await _vm.CheckForUpdateCommand.ExecuteAsync(null);
        Assert.True(_vm.Updates.IsAvailable);
        Assert.Equal("New version 0.1.48 is available!", _vm.Updates.Caption);
        Assert.Equal(("New version 0.1.48 is available!", "- FX import"), Assert.Single(_dialogs.UpdatesShown));
        Assert.Equal([UpdateCheck.DownloadsUrl], _opened);
        Assert.Equal(_now, _vm.Updates.LastCheck);
    }

    [Fact]
    public async Task ToolbarButton_ShowsTheWindowAgain_DiscordOpensTheServer()
    {
        _dialogs.UpdateChoices.Enqueue(UpdateChoice.Close);
        await _vm.CheckForUpdateCommand.ExecuteAsync(null);
        _dialogs.UpdateChoices.Enqueue(UpdateChoice.Discord);
        await _vm.ShowUpdateCommand.ExecuteAsync(null);
        Assert.Equal(2, _dialogs.UpdatesShown.Count);
        Assert.Equal([MainWindowViewModel.DiscordUrl], _opened);
        Assert.Equal(1, _fetches);   // the button shows what was read, it doesn't read again
    }

    [Fact]
    public async Task Manual_UpToDate_SaysSo_ShowInfoShowsTheText()
    {
        _answer = () => new UpdateInfo("0.1.47", "1004", "- older");
        _dialogs.UpToDateShowInfo.Enqueue(false);
        _dialogs.UpToDateShowInfo.Enqueue(true);
        await _vm.CheckForUpdateCommand.ExecuteAsync(null);
        Assert.Empty(_dialogs.UpdatesShown);
        await _vm.CheckForUpdateCommand.ExecuteAsync(null);
        Assert.Equal(["0.1.47", "0.1.47"], _dialogs.UpToDateShown);
        Assert.Equal(("Newest version: 0.1.47", "- older"), Assert.Single(_dialogs.UpdatesShown));
        Assert.False(_vm.Updates.IsAvailable);
    }

    [Fact]
    public async Task Manual_NoConnection_GrtsError()
    {
        _answer = () => throw new UpdateCheckException("offline", new HttpRequestException("offline"));
        await _vm.CheckForUpdateCommand.ExecuteAsync(null);
        Assert.Equal(("Update Check", "Can't reach the update server. Please check your internet connection and try again.", Strings.Get("Ok")),
            Assert.Single(_dialogs.Alerts));
        Assert.False(_vm.Updates.IsAvailable);
        Assert.Equal(_now, _vm.Updates.LastCheck);   // GRT writes LastUpdateCheck on every check
    }

    [Fact]
    public async Task Start_FirstTime_Asks_YesTurnsTheCheckOn_AndChecks()
    {
        _dialogs.AutoUpdateAnswers.Enqueue((true, false));
        await _vm.UpdateCheckAtStartAsync();
        Assert.Equal(1, _dialogs.AutoUpdateAsked);
        Assert.True(_vm.Updates.Auto);
        Assert.Equal(1, _fetches);
        Assert.True(_vm.Updates.IsAvailable);
        // The update window opens once for a new version
        Assert.Equal(("New version 0.1.48 is available!", "- FX import"), Assert.Single(_dialogs.UpdatesShown));
        Assert.Equal("0.1.48", _vm.Updates.Shown);
    }

    [Fact]
    public async Task Start_TheWindowOpensOncePerVersion_ThenOnlyTheButton()
    {
        _vm.Updates.Auto = true;
        _dialogs.UpdateChoices.Enqueue(UpdateChoice.Download);
        await _vm.UpdateCheckAtStartAsync();
        Assert.Single(_dialogs.UpdatesShown);
        Assert.Equal([UpdateCheck.DownloadsUrl], _opened);
        _now += 86_400;
        await _vm.UpdateCheckAtStartAsync();   // the same version a day later: the button only
        Assert.Equal(2, _fetches);
        Assert.Single(_dialogs.UpdatesShown);
        Assert.True(_vm.Updates.IsAvailable);
        _answer = () => new UpdateInfo("0.1.49", "1011", "- more");
        _now += 86_400;
        await _vm.UpdateCheckAtStartAsync();   // a newer one opens it again
        Assert.Equal(2, _dialogs.UpdatesShown.Count);
        Assert.Equal("0.1.49", _vm.Updates.Shown);
        _answer = () => new UpdateInfo("0.1.47", "1004", "- same");
        _now += 86_400;
        _vm.Updates.Available = null;
        await _vm.UpdateCheckAtStartAsync();   // up to date: nothing
        Assert.Equal(2, _dialogs.UpdatesShown.Count);
    }

    [Fact]
    public async Task Start_No_AsksAgainNextTime_UnlessDontShow()
    {
        _dialogs.AutoUpdateAnswers.Enqueue((false, false));
        await _vm.UpdateCheckAtStartAsync();
        _dialogs.AutoUpdateAnswers.Enqueue((false, true));
        await _vm.UpdateCheckAtStartAsync();
        await _vm.UpdateCheckAtStartAsync();
        Assert.Equal(2, _dialogs.AutoUpdateAsked);
        Assert.False(_vm.Updates.Auto);
        Assert.True(_vm.Updates.DontAsk);
        Assert.Equal(0, _fetches);
    }

    [Fact]
    public async Task Start_Auto_ChecksOnceADay_AndAnErrorIsSilent()
    {
        _vm.Updates.Auto = true;
        _answer = () => throw new UpdateCheckException("offline", new HttpRequestException("offline"));
        await _vm.UpdateCheckAtStartAsync();
        Assert.Equal(1, _fetches);
        Assert.Empty(_dialogs.Alerts);
        _now += 3_600;
        await _vm.UpdateCheckAtStartAsync();
        Assert.Equal(1, _fetches);
        _now += 86_400;
        await _vm.UpdateCheckAtStartAsync();
        Assert.Equal(2, _fetches);
        Assert.Equal(0, _dialogs.AutoUpdateAsked);
    }

    [Fact]
    public void Prefs_SavedAndLoaded_SharedWithANewWindow()
    {
        Assert.Null(_vm.LastOpen().UpdateAuto);
        Assert.Null(_vm.LastOpen().UpdateDontAsk);
        Assert.Null(_vm.LastOpen().UpdateLastCheck);
        Assert.Null(_vm.LastOpen().UpdateShown);
        _vm.LoadDrawingFlags(new LastOpen([], 0, UpdateAuto: true, UpdateDontAsk: true, UpdateLastCheck: 123, UpdateShown: "0.1.48"));
        Assert.True(_vm.Updates.Auto);
        Assert.True(_vm.Updates.DontAsk);
        Assert.Equal(123, _vm.Updates.LastCheck);
        Assert.Equal("0.1.48", _vm.Updates.Shown);
        var s = _vm.LastOpen();
        Assert.Equal((true, true, 123L, "0.1.48"), (s.UpdateAuto, s.UpdateDontAsk, s.UpdateLastCheck, s.UpdateShown));
        using var sibling = _vm.Sibling();
        Assert.Same(_vm.Updates, sibling.Updates);
        _vm.LoadDrawingFlags(new LastOpen([], 0));
        Assert.False(_vm.Updates.Auto);
        Assert.False(_vm.Updates.DontAsk);
        Assert.Null(_vm.Updates.LastCheck);
        Assert.Null(_vm.Updates.Shown);
    }

    [Fact]
    public void BuiltInLinks_AreThePublicReposLatestRelease()
    {
        Assert.Equal("https://github.com/XquiziT-Arms/GRTMultiPlatform/releases/latest/download/update.info", UpdateCheck.FileUrl);
        Assert.Equal("https://github.com/XquiziT-Arms/GRTMultiPlatform/releases/latest", UpdateCheck.DownloadsUrl);
        Assert.Equal(BuildInfo.Version, new UpdateCheck().Current);
    }
}
