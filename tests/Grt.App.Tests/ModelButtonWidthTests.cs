// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The toolbar's Model button ("Model: Gordon's" / "Model: Kolbe's") is as wide as its words in both, not the
/// square size of a picture button.</summary>
public sealed class ModelButtonWidthTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ModelButton_IsWideEnoughForItsText(bool kolbe)
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null) { Width = 1600 };
        w.Show();
        vm.Bnp1Model = kolbe;
        var button = w.Part<Button>("ModelButton");
        button.IsVisible = true;
        Dispatcher.UIThread.RunJobs();
        w.UpdateLayout();

        var probe = new TextBlock { Text = vm.ModelButtonText, FontFamily = button.FontFamily, FontSize = button.FontSize, FontWeight = button.FontWeight };
        probe.Measure(Size.Infinity);
        var needed = probe.DesiredSize.Width + button.Padding.Left + button.Padding.Right;
        Assert.True(button.Bounds.Width >= needed, $"button {button.Bounds.Width} wide, text needs {needed}");
        // as tall as the picture buttons beside it, and never narrower than one
        var picture = w.Part<Button>("PowderCalibrationButton");
        Assert.Equal(picture.Bounds.Height, button.Bounds.Height);
        Assert.True(button.Bounds.Width >= picture.Bounds.Width);
        w.Close();
    }
}
