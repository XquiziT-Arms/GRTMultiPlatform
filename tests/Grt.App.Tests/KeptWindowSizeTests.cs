// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>A resizable window opens at the size the user last gave it, as GRT keeps each window's Width and
/// Height in its .cfg (the Cartridge Designer, the database windows, …).</summary>
public class KeptWindowSizeTests
{
    static CartridgeDesignerWindow Designer(FakeDialogs dialogs)
    {
        var vm = new CartridgeDesignerViewModel(new CaliberDesign(DbEntry.Blank("caliber").With("cipname", "Test")), dialogs, () => UnitSet.Metric, null, null);
        var w = new CartridgeDesignerWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        return w;
    }

    static void Close(Window w, FakeDialogs dialogs)
    {
        dialogs.CaliberChanged.Enqueue(SaveChoice.Discard);
        w.Close();
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void CartridgeDesigner_OpensAtTheSizeItWasGiven()
    {
        KeptWindowSize.Enabled = true;
        DbColumnPrefs.Clear();
        var dialogs = new FakeDialogs();
        var w = Designer(dialogs);
        w.Width = 1000;
        w.Height = 700;
        Dispatcher.UIThread.RunJobs();
        Close(w, dialogs);
        Assert.Equal("1000,700", DbColumnPrefs.Get("window.CartridgeDesignerWindow"));

        var again = Designer(dialogs);
        Assert.Equal(new Size(1000, 700), again.ClientSize);
        Close(again, dialogs);
        KeptWindowSize.Enabled = false;
        DbColumnPrefs.Clear();
    }

    /// <summary>A window left at the size it opened keeps nothing, so its default still follows the text size.</summary>
    [AvaloniaFact]
    public void AWindowNotResized_KeepsNothing()
    {
        KeptWindowSize.Enabled = true;
        DbColumnPrefs.Clear();
        var dialogs = new FakeDialogs();
        Close(Designer(dialogs), dialogs);
        Assert.Null(DbColumnPrefs.Get("window.CartridgeDesignerWindow"));
        KeptWindowSize.Enabled = false;
    }

    [AvaloniaFact]
    public void OnlyResizableManualSizedAppWindows_AreKept()
    {
        Assert.Equal("window.CartridgeDesignerWindow", KeptWindowSize.Key(new CartridgeDesignerWindow()));
        Assert.Null(KeptWindowSize.Key(new CartridgeDesignerWindow { CanResize = false }));
        Assert.Null(KeptWindowSize.Key(new CartridgeDesignerWindow { SizeToContent = SizeToContent.Height }));
        Assert.Null(KeptWindowSize.Key(new Window()));   // a plugin's window
    }
}
