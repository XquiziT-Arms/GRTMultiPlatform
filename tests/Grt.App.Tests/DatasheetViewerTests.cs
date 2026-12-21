// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Net;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Load Data ▸ Show caliber datasheet (Ctrl+Shift+D, toolbar PDF) and the database window's PDF button: the
/// sheet is downloaded once into the per-user cache with a progress window, then opened in the system viewer.</summary>
public sealed class DatasheetViewerTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("grtsheetvm-").FullName;
    readonly FakeDialogs _dialogs = new();
    readonly List<string> _opened = new();
    int _requests;
    HttpStatusCode _status = HttpStatusCode.OK;

    public void Dispose() => Directory.Delete(_tmp, recursive: true);

    sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(answer(request));
    }

    string AppSheets => Path.Combine(_tmp, "app", "datasheet");

    DatasheetViewer Viewer(bool canOpen = true) => new(_dialogs, _tmp, AppSheets, new Handler(_ =>
    {
        _requests++;
        return new HttpResponseMessage(_status) { Content = new ByteArrayContent("%PDF-1.4"u8.ToArray()) };
    }))
    {
        Open = p => { _opened.Add(p); return canOpen; },
    };

    [Fact]
    public async Task FirstTime_DownloadsIntoTheCache_ThenOpensTheFile()
    {
        await Viewer().ShowAsync("https://example.org/tab/7x64.pdf", "CIP");
        var path = Path.Combine(_tmp, "CIP", "7x64.pdf");
        Assert.Equal("%PDF-1.4", File.ReadAllText(path));
        Assert.Equal([path], _opened);
        var (_, text) = Assert.Single(_dialogs.Progress);
        Assert.Contains("7x64.pdf", text);
        Assert.Equal(1, _requests);
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task Cached_OpensWithoutDownloading()
    {
        var path = Path.Combine(_tmp, "SAAMI", "a.pdf");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "cached");
        await Viewer().ShowAsync("https://example.org/a.pdf", "SAAMI");
        Assert.Equal([path], _opened);
        Assert.Equal(0, _requests);
        Assert.Empty(_dialogs.Progress);
    }

    [Fact]
    public async Task DownloadFails_ShowsAClearMessage_AndOpensNothing()
    {
        _status = HttpStatusCode.NotFound;
        await Viewer().ShowAsync("https://example.org/a.pdf", "CIP");
        var error = Assert.Single(_dialogs.Errors);
        Assert.Contains("a.pdf", error);
        Assert.Contains("HTTP-Error 404", error);
        Assert.Empty(_opened);
    }

    [Fact]
    public async Task Cancelled_OpensNothing_AndSaysNothing()
    {
        _dialogs.CancelProgress = true;
        await Viewer().ShowAsync("https://example.org/a.pdf", "CIP");
        Assert.Empty(_opened);
        Assert.Empty(_dialogs.Errors);
        Assert.False(File.Exists(Path.Combine(_tmp, "CIP", "a.pdf")));
    }

    [Fact]
    public async Task LinkWithoutFileName_OpensTheLink()
    {
        await Viewer().ShowAsync("https://example.org/sheets/", "CIP");
        Assert.Equal(["https://example.org/sheets/"], _opened);
        Assert.Equal(0, _requests);
    }

    [Fact]
    public async Task LocalNameMissing_SaysWhereItWasLookedFor()
    {
        await Viewer().ShowAsync("7x64.pdf", "CIP");
        var error = Assert.Single(_dialogs.Errors);
        Assert.Contains(Path.Combine(_tmp, "CIP", "7x64.pdf"), error);
        Assert.Contains(Path.Combine(AppSheets, "CIP", "7x64.pdf"), error);
        Assert.Empty(_opened);
    }

    [Theory]
    [InlineData(".22 GT DS.pdf")]                       // GRT's datasheet folder copied next to GRTMultiPlatform
    [InlineData("https://example.org/tab/7x64.pdf")]    // a link whose file is already there: no download
    public async Task InTheAppsDatasheetFolder_OpensItFromThere(string cippdf)
    {
        var path = Path.Combine(AppSheets, "WildCat", Datasheet.Resolve(cippdf)!.FileName);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "%PDF");
        await Viewer().ShowAsync(cippdf, "WildCat");
        Assert.Equal([path], _opened);
        Assert.Equal(0, _requests);
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task NoViewer_SaysSo()
    {
        await Viewer(canOpen: false).ShowAsync("https://example.org/a.pdf", "CIP");
        Assert.Contains("a.pdf", Assert.Single(_dialogs.Errors));
    }

    [Fact]
    public async Task MainWindow_ShowDatasheet_FollowsTheSelectedLoadsCaliber()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(_tmp, "no-such.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), _dialogs, a => a()) { Datasheets = Viewer() };
        Assert.False(vm.ShowDatasheetCommand.CanExecute(null));   // no load
        await vm.NewCommand.ExecuteAsync(null);
        Assert.False(vm.ShowDatasheetCommand.CanExecute(null));   // no caliber
        var changed = 0;
        vm.ShowDatasheetCommand.CanExecuteChanged += (_, _) => changed++;
        vm.Selected!.Document.SetVar("caliberfile", "standard", "CIP");
        vm.Selected.Document.SetVar("caliberfile", "cippdf", "https://example.org/7x64.pdf");
        Assert.True(changed > 0);
        Assert.True(vm.ShowDatasheetCommand.CanExecute(null));
        await vm.ShowDatasheetCommand.ExecuteAsync(null);
        Assert.Equal([Path.Combine(_tmp, "CIP", "7x64.pdf")], _opened);
    }

    [AvaloniaFact]
    public void LoadDataMenu_ToolbarButton_AndCtrlShiftD_ShowTheDatasheet()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(_tmp, "no-such.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), _dialogs, a => Dispatcher.UIThread.Post(a))
            { Datasheets = Viewer() };
        var w = new MainWindow(vm, host: null);
        w.Show();
        try
        {
            var data = w.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Menu_LoadData"));
            var item = data.Items.OfType<MenuItem>().Single(m => (string?)m.Header == Strings.Get("Cmd_ShowDatasheet"));
            var button = w.GetVisualDescendants<Button>().Single(b => ToolTip.GetTip(b) as string == Strings.Plain("Cmd_ShowDatasheet"));
            Assert.Same(vm.ShowDatasheetCommand, item.Command);
            Assert.Same(vm.ShowDatasheetCommand, button.Command);
            Assert.Equal(Key.D, button.HotKey!.Key);
            Assert.Equal(button.HotKey, item.InputGesture);
            Dispatcher.UIThread.RunJobs();
            Assert.False(item.IsEffectivelyEnabled);
            Assert.False(button.IsEffectivelyEnabled);

            vm.NewCommand.Execute(null);
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (vm.Selected == null && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
            vm.Selected!.Document.SetVar("caliberfile", "standard", "CIP");
            vm.Selected.Document.SetVar("caliberfile", "cippdf", "https://example.org/7x64.pdf");
            deadline = DateTime.UtcNow.AddSeconds(5);
            while (!button.IsEffectivelyEnabled && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
            Assert.True(button.IsEffectivelyEnabled);
            data.Open();   // a closed submenu's items refresh when it opens
            Dispatcher.UIThread.RunJobs();
            Assert.True(item.IsEffectivelyEnabled);
            data.Close();
            w.KeyPress(Key.D, (button.HotKey.KeyModifiers.HasFlag(KeyModifiers.Meta) ? RawInputModifiers.Meta : RawInputModifiers.Control)
                | RawInputModifiers.Shift, PhysicalKey.D, "D");
            deadline = DateTime.UtcNow.AddSeconds(5);
            while (_opened.Count == 0 && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
            Assert.Equal([Path.Combine(_tmp, "CIP", "7x64.pdf")], _opened);
        }
        finally { w.Close(); }
    }
}
