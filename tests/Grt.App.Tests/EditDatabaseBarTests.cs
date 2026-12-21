// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>With the Kolbe-only password the main window shows the red Edit database
/// bar with its Turn off button too, and the bar says Kolbe mode.</summary>
[Collection("IconSet")]   // ViewLook.Current is app-wide
public sealed class EditDatabaseBarTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grt-test-").FullName;
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly FakeDialogs _dialogs = new();
    readonly TempUserDb _user = new();

    public void Dispose()
    {
        _ws.Dispose();
        _user.Dispose();
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [AvaloniaFact]
    public async Task KolbePassword_ShowsTheRedBar_SayingKolbeMode_AndItsTurnOffClearsIt()
    {
        using var db = ReloadingDb.Open(TestSupport.GrtTestDb.Create(_dir, "INSERT INTO caliber(id,cipname,mode) VALUES(1,'.308 Win','');"));
        var mode = new DbEditMode { Check = p => p == "charlie pass", KolbeCheck = p => p == "kolbe pass" };
        using var vm = new MainWindowViewModel(_ws, db, _user.Db, _dialogs, a => a())
            { DbEdit = mode, Datasheets = new(_dialogs, Path.Combine(_dir, "sheets")) };
        var w = new MainWindow(vm, host: null);
        var bar = w.FindControl<Border>("DbEditBanner")!;
        var text = w.FindControl<TextBlock>("DbEditBannerText")!;
        Assert.False(bar.IsVisible);

        _dialogs.PasswordAnswers.Enqueue("kolbe pass");
        await vm.ToggleDbEditCommand.ExecuteAsync(null);
        Assert.True(mode.KolbeOnly);
        Assert.True(bar.IsVisible);
        Assert.Equal("Edit database is on (Kolbe mode): only the Kolbe powders window can be edited. Gordon's side of the database stays locked.",
            text.Text);

        var turnOff = Assert.Single(bar.GetLogicalDescendants().OfType<Button>());   // the bar's Turn off button
        Assert.Same(vm.ToggleDbEditCommand, turnOff.Command);
        await vm.ToggleDbEditCommand.ExecuteAsync(null);
        Assert.False(mode.KolbeOn);
        Assert.False(bar.IsVisible);

        mode.On = true;   // the Edit database password: the bar keeps its own text
        Assert.True(bar.IsVisible);
        Assert.Equal(Strings.Get("DbEdit_Banner"), text.Text);
    }
}
