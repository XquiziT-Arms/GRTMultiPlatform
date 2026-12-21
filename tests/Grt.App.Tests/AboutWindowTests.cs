// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Xunit;
using Avalonia.Media.Imaging;

namespace Grt.App.Tests;

/// <summary>Help ▸ About GRTMultiPlatform: name, build, our copyright, the credit to GRT, the licence.</summary>
public sealed class AboutWindowTests : IDisposable
{
    readonly AboutWindow _w = new() { DataContext = new AboutViewModel() };

    public AboutWindowTests()
    {
        _w.Show();
        Dispatcher.UIThread.RunJobs();
    }

    public void Dispose()
    {
        if (_w.IsVisible) _w.Close();
    }

    string AllText() => string.Join("\n", _w.GetLogicalDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));

    TextBox Shown => _w.FindControl<TextBox>("ShownText")!;

    void Click(string button)
    {
        _w.FindControl<Button>(button)!.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Visual check: with GRT_CAPTURE_DIR set, writes the window as a PNG.</summary>
    [AvaloniaFact]
    public void Capture_AboutWindow_WhenAsked()
    {
        var dir = Environment.GetEnvironmentVariable("GRT_CAPTURE_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        _w.CaptureRenderedFrame()!.Save(Path.Combine(dir, "grtmultiplatform-about.png"), PngBitmapEncoderOptions.Default);
        Click("NoticeButton");
        _w.CaptureRenderedFrame()!.Save(Path.Combine(dir, "grtmultiplatform-about-notice.png"), PngBitmapEncoderOptions.Default);
    }

    [AvaloniaFact]
    public void Shows_NameBuildCopyrightCreditAndLicence()
    {
        Assert.Equal("About GRTMultiPlatform", _w.Title);
        var text = AllText();
        Assert.Contains("GRTMultiPlatform", text);
        Assert.Contains(BuildInfo.Text, text);
        Assert.Contains("© 2026 XquiziT Arms", text);
        Assert.DoesNotContain("Based on GRT", text);
        Assert.DoesNotContain("grtools", text);
        Assert.DoesNotContain("Gordon and Charlie", text);
        Assert.DoesNotContain("rights holders", text);
        Assert.Contains("GNU General Public License v3.0", text);
        Assert.False(Shown.IsVisible);
    }

    [AvaloniaFact]
    public void LicenceButton_ShowsTheLicence_NoticeButton_TheNotice()
    {
        Click("LicenseButton");
        Assert.True(Shown.IsVisible);
        Assert.Contains("GNU GENERAL PUBLIC LICENSE\n                       Version 3, 29 June 2007", Shown.Text);
        Click("NoticeButton");
        Assert.StartsWith("GRTMultiPlatform — Copyright © 2026 XquiziT Arms", Shown.Text);
        Assert.Contains("Not covered by the GPL: material of Gordon's Reloading Tool", Shown.Text);
        Assert.DoesNotContain("grtools", Shown.Text);
        Assert.DoesNotContain(CharliesLastName(), Shown.Text, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>His last name is only written in help/en/tribute.txt (the signature line, "a tester Lastname\\"), so
    /// the test reads it from there instead of spelling it out.</summary>
    static string CharliesLastName()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Grt.sln"))) dir = dir.Parent;
        var line = File.ReadLines(Path.Combine(dir!.FullName, "help", "en", "tribute.txt")).Single(l => l.StartsWith("Charlie "));
        return line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[^1].TrimEnd('\\');
    }

    [AvaloniaFact]
    public void Ok_Closes()
    {
        _w.FindControl<Button>("OkButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.False(_w.IsVisible);
    }

    /// <summary>The app shows the repo's LICENSE and NOTICE as they are (embedded at build time).</summary>
    [AvaloniaFact]
    public void EmbeddedTexts_AreTheRepoFiles()
    {
        Assert.Equal(File.ReadAllText(Path.Combine(Samples.Root, "LICENSE")), AboutInfo.LicenseText);
        Assert.Equal(File.ReadAllText(Path.Combine(Samples.Root, "NOTICE")), AboutInfo.NoticeText);
    }

    /// <summary>macOS: the app menu's About item opens our About window, not Avalonia's.</summary>
    [AvaloniaFact]
    public void AppMenu_HasOurAbout()
    {
        var about = new CommunityToolkit.Mvvm.Input.RelayCommand(() => { });
        var item = Assert.IsType<NativeMenuItem>(Assert.Single(App.AppMenu(about).Items));
        Assert.Equal("About GRTMultiPlatform", item.Header);
        Assert.Same(about, item.Command);
    }
}
