// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Help ▸ Documentation (PDF) Shift+F1 and the link items: GRT's manual in the user's
/// language from doku/pdf, English otherwise; Discord (GMP) and Check for new version/update.. (UpdateCheckTests).
/// Gordon's memorial site (grtools.de); no Patreon or licence item.</summary>
public sealed class HelpMenuTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("grthelp-").FullName;
    readonly FakeDialogs _dialogs = new();
    readonly List<string> _opened = new();

    public void Dispose() => Directory.Delete(_tmp, recursive: true);

    string Pdf(string name)
    {
        var path = Path.Combine(_tmp, name);
        File.WriteAllText(path, "%PDF");
        return path;
    }

    [Fact]
    public void FindManual_PrefersTheUsersLanguage_ThenEnglish_NewestFirst()
    {
        Pdf("grt-manual-2021-09-29-en.pdf");
        var de = Pdf("grt-manual-2021-09-29-de.pdf");
        var newer = Pdf("grt-manual-2022-01-01-de.pdf");
        Assert.Equal(newer, MainWindowViewModel.FindManual(_tmp, "de"));
        File.Delete(newer);
        Assert.Equal(de, MainWindowViewModel.FindManual(_tmp, "DE"));
        Assert.Equal(Path.Combine(_tmp, "grt-manual-2021-09-29-en.pdf"), MainWindowViewModel.FindManual(_tmp, "fr"));
    }

    [Fact]
    public void FindManual_NoneShipped_IsNull()
    {
        Assert.Null(MainWindowViewModel.FindManual(_tmp, "en"));
        Assert.Null(MainWindowViewModel.FindManual(Path.Combine(_tmp, "missing"), "en"));
        Pdf("other-en.pdf");
        Assert.Null(MainWindowViewModel.FindManual(_tmp, "en"));
    }

    MainWindowViewModel Vm(Workspace ws, ReloadingDb db, bool canOpen = true, string? manualFolder = null) =>
        new(ws, db, TestUserDb.Unused(), _dialogs, a => a())
        {
            ManualFolder = manualFolder ?? _tmp,
            Opener = p => { _opened.Add(p); return canOpen; },
        };

    /// <summary>No zip ships a manual, so without the doku/pdf folder the item is not shown at all; with the folder
    /// it shows, greyed out until a manual PDF is in it.</summary>
    [AvaloniaFact]
    public void DocumentationPdf_IsHiddenWithoutTheManualFolder_GreyedWithoutAManual()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(_tmp, "no-such.db"));
        using var without = Vm(ws, db, manualFolder: Path.Combine(_tmp, "missing"));
        Assert.False(without.HasManualFolder);
        using var with = Vm(ws, db);
        Assert.True(with.HasManualFolder);
        var hidden = PdfItem(without, out var w1);
        try { Assert.False(hidden.IsVisible); } finally { w1.Close(); }
        var item = PdfItem(with, out var w2);
        try
        {
            Assert.True(item.IsVisible);
            Assert.Same(with.OpenManualCommand, item.Command);   // a menu item greys out on its command's CanExecute
            Assert.False(item.Command!.CanExecute(null));
            Pdf("grt-manual-2021-09-29-en.pdf");
            Assert.True(item.Command.CanExecute(null));
        }
        finally { w2.Close(); }
    }

    static MenuItem PdfItem(MainWindowViewModel vm, out MainWindow w)
    {
        w = new MainWindow(vm, host: null);
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var help = w.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Last();
        return help.Items.OfType<MenuItem>().Single(i => (string?)i.Header == Strings.Get("Cmd_DocumentationPdf"));
    }

    [Fact]
    public async Task DocumentationPdf_OpensTheManual_DisabledWhenNotShipped()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(_tmp, "no-such.db"));
        using var vm = Vm(ws, db);
        Assert.False(vm.OpenManualCommand.CanExecute(null));
        var en = Pdf("grt-manual-2021-09-29-en.pdf");
        Assert.True(vm.OpenManualCommand.CanExecute(null));
        await vm.OpenManualCommand.ExecuteAsync(null);
        Assert.Equal([en], _opened);
    }

    [Fact]
    public async Task Links_OpenInTheBrowser_AndSaySoWhenTheyCannot()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(_tmp, "no-such.db"));
        using var vm = Vm(ws, db, canOpen: false);
        await vm.OpenLinkCommand.ExecuteAsync(MainWindowViewModel.DiscordUrl);
        // the public GRTMultiPlatform server's invite, not GRT's
        Assert.Equal(["https://discord.gg/ngujG5n2au"], _opened);
        Assert.Contains("https://discord.gg/ngujG5n2au", Assert.Single(_dialogs.Errors));
    }

    [AvaloniaFact]
    public void HelpMenu_HasGrtsItems_AndShiftF1()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(_tmp, "no-such.db"));
        Pdf("grt-manual-2021-09-29-en.pdf");
        using var vm = Vm(ws, db);
        var w = new MainWindow(vm, host: null);
        w.Show();
        try
        {
            var help = w.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().Last();
            var items = help.Items.OfType<MenuItem>().ToList();
            Assert.Equal(new[] { "Cmd_Documentation", "Cmd_DocumentationPdf", "Cmd_DokuSyntax", "Cmd_Translate", "Cmd_KeyboardShortcuts", "Cmd_Discord", "Cmd_CharlieTribute", "Cmd_GordonMemorial", "Cmd_CheckUpdate", "Cmd_About" }
                .Select(Strings.Get), items.Select(i => (string?)i.Header));
            Assert.Same(vm.OpenManualCommand, items[1].Command);
            Assert.Equal(new KeyGesture(Key.F1, KeyModifiers.Shift), items[1].InputGesture);
            Assert.Same(vm.OpenTranslateCommand, items[3].Command);
            items.RemoveAt(4);   // Keyboard shortcuts (ShortcutsWindowTests)
            Assert.Same(vm.OpenLinkCommand, items[4].Command);
            Assert.Equal(MainWindowViewModel.DiscordUrl, items[4].CommandParameter);
            Assert.Equal("GRTMultiPlatform on Discord…", AltText.Plain(items[4].Header));
            items.RemoveAt(5);   // A tester's tribute to Gordon, a help page (SmokeTests)
            Assert.Same(vm.OpenLinkCommand, items[5].Command);
            Assert.Equal("https://www.grtools.de/doku.php?id=start", items[5].CommandParameter);
            Assert.Equal("Gordon's memorial site…", AltText.Plain(items[5].Header));
            Assert.Same(vm.CheckForUpdateCommand, items[6].Command);
            // GRT's tbUpdateAvailable: hidden until a newer version is found
            var update = w.Part<Button>("UpdateButton");
            Assert.False(update.IsVisible);
            Assert.Same(vm.ShowUpdateCommand, update.Command);

            w.KeyPress(Key.F1, RawInputModifiers.Shift, PhysicalKey.F1, null);
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (_opened.Count == 0 && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
            Assert.Equal([Path.Combine(_tmp, "grt-manual-2021-09-29-en.pdf")], _opened);
        }
        finally { w.Close(); }
    }
}
