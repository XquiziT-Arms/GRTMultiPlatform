// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>UI review fixes: macOS shortcuts, Esc in viewer windows, resizable dialogs, update-check error words.</summary>
public sealed class UxFixesTests
{
    [Theory]
    [InlineData("3")]
    [InlineData("4")]
    [InlineData("5")]
    public void MacShortcuts_DoNotUseTheOsScreenshotKeys(string digit)
    {
        // the main window's gestures are MenuModel's
        var entry = MenuModel.Main.SelectMany(e => e.Flatten()).Single(e => e.Gesture == "Ctrl+Shift+D" + digit);
        Assert.Equal("Cmd+Alt+D" + digit, entry.MacGesture);
        Assert.DoesNotContain(MenuModel.Main.SelectMany(e => e.Flatten()), e => e.MacGesture == "Cmd+Shift+D" + digit);
    }

    [AvaloniaFact]
    public void Escape_ClosesTheNotePreview()
    {
        var w = new NotePreviewWindow();
        w.Show();
        w.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.False(w.IsVisible);
    }

    [AvaloniaFact]
    public void Escape_ClosesTheBurnRateChart()
    {
        var w = new BurnRateChartWindow
        {
            DataContext = new BurnRateChartViewModel(BurnRateChartViewModelTests.Props, new BurnRatePrefs { HideNote = true }, new FakeDialogs()),
        };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        w.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.False(w.IsVisible);
    }

    [AvaloniaFact]
    public void ExportAndProgressDialogs_AreResizable()
    {
        Assert.True(new ExportDrawingWindow().CanResize);
        Assert.True(new ExportDiagramWindow().CanResize);
        Assert.True(new ExportResultsWindow().CanResize);
        Assert.True(new ProgressWindow("Download", "a.pdf").CanResize);
    }

    [AvaloniaFact]
    public void About_SaysWhoMadeIt()
    {
        var w = new AboutWindow { DataContext = new AboutViewModel() };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var text = string.Join("\n", w.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));
        Assert.Contains("Made by XquiziT Arms with Charlie.", text);
        w.Close();
    }

    [Fact]
    public void UpdateError_NoConnection_AndServerProblem_AreToldApart()
    {
        var offline = AppShell.UpdateErrorText(new UpdateCheckException("x", new HttpRequestException("x")));
        Assert.Equal("Can't reach the update server. Please check your internet connection and try again.", offline);
        var server = AppShell.UpdateErrorText(new UpdateCheckException("HTTP 403"));
        Assert.Contains("HTTP 403", server);
        Assert.DoesNotContain("internet connection", server);
    }
}
