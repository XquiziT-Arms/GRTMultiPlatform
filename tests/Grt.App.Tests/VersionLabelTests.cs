// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>A version label at the right end of the toolbar, red as GRT's "PATREON NIGHTLY VERSION".</summary>
[Collection("IconSet")]   // ViewLook.Current is app-wide
public sealed class VersionLabelTests
{
    [Fact]
    public void Text_IsVersionAndTheNumber_NoBeta() => Assert.Equal("VERSION " + BuildInfo.Version, BuildInfo.VersionLabel);

    [AvaloniaFact]
    public void MainWindow_ShowsItRedAtTheToolbarsRightEnd()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null) { Width = 1800 };
        w.Show();
        try
        {
            var label = w.VersionLabel;
            Assert.Equal(BuildInfo.VersionLabel, label.Text);
            Assert.Equal(Color.Parse("#F07272"), ((ISolidColorBrush)label.Foreground!).Color);
            var right = label.TranslatePoint(new Point(label.Bounds.Width, 0), w)!.Value.X;
            Assert.True(w.Bounds.Width - right < 20, $"label ends at {right} of {w.Bounds.Width}");
        }
        finally { w.Close(); }
    }
}
