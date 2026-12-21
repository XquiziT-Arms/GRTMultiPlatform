// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>"Now that Model really isn't an Extra can we move it to the far left, its own space before
/// New". The Model button stood at the right end, after Ballistic calculator and Powder Calibration.</summary>
public sealed class ModelButtonPlaceTests
{
    [Fact]
    public void Toolbar_StartsWithModel_ThenItsOwnSeparator_ThenNew()
    {
        var bar = MenuModel.Toolbar;
        Assert.Equal("ModelButton", bar[0].Name);
        Assert.True(bar[1].IsSeparator);
        Assert.True(bar[1].Bnp1);   // hidden with the button
        Assert.Equal("Cmd_New", bar[2].Key);
        Assert.Single(bar, e => e.Name == "ModelButton");
    }

    [AvaloniaFact]
    public void ModelButton_IsLeftmost_AndAlone_BeforeNew()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null) { Width = 1600 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        w.UpdateLayout();

        var toolbar = w.FindControl<WrapPanel>("Toolbar")!;
        var shown = toolbar.Children.Where(c => c.IsVisible).ToList();
        var model = w.Part<Button>("ModelButton");
        Assert.Same(model, shown[0]);
        Assert.IsType<Separator>(shown[1]);
        Assert.Equal("New", ToolTip.GetTip(shown[2])?.ToString());
        // on screen: the Model button is left of everything else on the bar
        Assert.All(shown.Skip(1), c => Assert.True(c.Bounds.Left >= model.Bounds.Right, $"{c} at {c.Bounds.Left}"));
        w.Close();
    }
}
