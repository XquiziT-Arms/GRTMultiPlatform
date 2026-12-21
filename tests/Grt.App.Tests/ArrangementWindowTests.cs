// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.Views;
using Xunit;

namespace Grt.App.Tests;

/// <summary>GRT's LayoutChooseWin: two pictures, Skip, "don't show again".</summary>
public class ArrangementWindowTests
{
    static ArrangementWindow Open()
    {
        var w = new ArrangementWindow();
        w.Show();
        Dispatcher.UIThread.RunJobs();
        return w;
    }

    static void Click(ArrangementWindow w, string name)
    {
        w.FindControl<Button>(name)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaTheory]
    [InlineData("CompactButton", false)]
    [InlineData("ExpertButton", true)]
    [InlineData("SkipButton", null)]
    public void A_Choice_ClosesTheWindow_WithItsArrangement(string button, bool? expert)
    {
        var w = Open();
        bool closed = false;
        w.Closed += (_, _) => closed = true;
        Assert.Equal(Strings.Get("Arrangement_Title"), w.Title);
        Click(w, button);
        Assert.True(closed);
        Assert.Equal(expert, w.Expert);
        Assert.False(w.DontShow);
    }

    [AvaloniaFact]
    public void DontShowAgain_IsReadFromTheBox()
    {
        var w = Open();
        w.FindControl<CheckBox>("DontShowBox")!.IsChecked = true;
        Click(w, "CompactButton");
        Assert.True(w.DontShow);
    }

    /// <summary>The panes are called Cartridge, Projectile and Propellant Properties, here and in
    /// View ▸ Show property fields, without the menu's Alt letter. With GRT_CAPTURE_DIR set, writes the window as a PNG.</summary>
    [AvaloniaFact]
    public void ExpertPicture_NamesTheThreePropertyPanes()
    {
        var w = Open();
        var texts = w.FindControl<Button>("ExpertButton")!.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains("Cartridge Properties", texts);
        Assert.Contains("Projectile Properties", texts);
        Assert.Contains("Propellant Properties", texts);

        var dir = Environment.GetEnvironmentVariable("GRT_CAPTURE_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        w.CaptureRenderedFrame()!.Save(Path.Combine(dir, "grtmultiplatform-arrangement.png"), PngBitmapEncoderOptions.Default);
    }
}
