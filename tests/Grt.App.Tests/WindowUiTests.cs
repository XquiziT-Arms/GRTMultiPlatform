// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using System.Text.RegularExpressions;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Report 01 (GMP): Find/Replace's rows, Escape in the editors, icon buttons'
/// names, the unsaved tab's second cue and the inputs' accessible names.</summary>
[Collection("IconSet")]   // ViewLook.Current and the application's resources are app-wide
public sealed class WindowUiTests : IDisposable
{
    public void Dispose() => ViewLook.Current.Sizes = ViewSizes.Standard;

    /// <summary>The status has its own row above the buttons, and a Close button answers Escape.</summary>
    [AvaloniaFact]
    public void FindReplace_StatusOnItsOwnRow_AndACloseButton()
    {
        var w = new FindReplaceWindow();
        w.Show();
        try
        {
            var close = w.FindControl<Button>("CloseButton")!;
            Assert.True(close.IsCancel);
            var status = w.FindControl<TextBlock>("StatusText")!;
            Assert.NotSame(status.Parent, w.FindControl<Button>("NextButton")!.Parent);
            Assert.Equal(TextWrapping.Wrap, status.TextWrapping);
            Assert.Same(w.FindControl<TextBlock>("FindLabel"), AutomationProperties.GetLabeledBy(w.FindControl<TextBox>("FindBox")!));
            Assert.Equal(Strings.Get("Find_DoReplace"), AutomationProperties.GetName(w.FindControl<TextBox>("ReplaceBox")!));
            close.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            Assert.False(w.IsVisible);
        }
        finally { w.Close(); }
    }

    static void Escape(Window w)
    {
        w.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Escape closes the report and the translation window (nothing unsaved).</summary>
    [AvaloniaTheory]
    [InlineData(nameof(ReportWindow))]
    [InlineData(nameof(TranslateWindow))]
    public void Escape_Closes(string name)
    {
        var w = (Window)Activator.CreateInstance(typeof(ReportWindow).Assembly.GetType("Grt.App.Views." + name)!)!;
        w.Show();
        Escape(w);
        Assert.False(w.IsVisible);
    }

    /// <summary>In the large cartridge drawing Escape first resets a zoom (GRT's key), then closes.</summary>
    [AvaloniaFact]
    public void CartridgeDrawing_Escape_ResetsTheZoom_ThenCloses()
    {
        var w = new CartridgeDrawingWindow { Width = 600, Height = 800 };
        w.Show();
        try
        {
            w.KeyPress(Key.Add, RawInputModifiers.None, PhysicalKey.NumPadAdd, "+");   // zoom in
            Dispatcher.UIThread.RunJobs();
            Escape(w);
            Assert.True(w.IsVisible);
            Escape(w);
            Assert.False(w.IsVisible);
        }
        finally { w.Close(); }
    }

    static string ViewsDir => Path.Combine(Samples.Root, "src", "Grt.App", "Views");

    /// <summary>A changed load's tab says so to a screen reader and on hover, beside the red name (no " *").</summary>
    [AvaloniaFact]
    public void ChangedTab_NamesAndTipsTheUnsavedChanges()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMinutes(10));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        var doc = ws.New();
        using var vm = new DocumentViewModel(ws, doc, db, TestUserDb.Unused(), new FakeDialogs(), a => a());
        Assert.Equal(vm.Header, vm.TabName);
        Assert.Null(vm.TabTip);
        doc.Set("gun", "name", "G-7");
        vm.RefreshHeader();
        Assert.True(vm.Changed);
        Assert.Equal(Strings.Get("Tab_Unsaved"), vm.TabTip);
        Assert.Equal($"{vm.Header} ({Strings.Get("Tab_Unsaved")})", vm.TabName);
        Assert.DoesNotContain("*", vm.Header);
    }

    /// <summary>Each Ballistic box says what it takes, in the unit shown; a unit change updates the hint.</summary>
    [AvaloniaFact]
    public void BallisticBoxes_SayWhatTheyTake_InTheUnitShown()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMinutes(10));
        var units = UnitSet.Metric;
        var vm = new BallisticViewModel(ws.New(), units, new Settings(), null, new BallisticPrefs(), new FakeDialogs()) { UnitsSource = () => units };
        Assert.Equal(Strings.Get("Ballistic_HintPositive"), vm.Velocity.Hint);
        Assert.Equal(Strings.Get("Ballistic_HintNonNegative"), vm.RangeStart.Hint);
        Assert.Equal(Strings.Get("Ballistic_HintOptional"), vm.G1.Hint);
        Assert.Equal(Strings.Format("Ballistic_HintRange", "0", "100"), vm.Humidity.Hint);
        var metricTemp = vm.Temperature.Hint;
        Assert.Equal(Strings.Format("Ballistic_HintRange", "-100", "100"), metricTemp);
        var changed = new List<string?>();
        vm.Temperature.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        units = UnitSet.Imperial;
        vm.RefreshUnits();
        Assert.Equal(Strings.Format("Ballistic_HintRange", "-148", "212"), vm.Temperature.Hint);
        Assert.Contains(nameof(BallisticInput.Hint), changed);
        foreach (var box in new[] { vm.Velocity, vm.G1, vm.G7, vm.Weight, vm.Diameter, vm.Length, vm.Twist, vm.PowderTemp, vm.SightHeight,
                     vm.Zero, vm.RangeStart, vm.RangeStep, vm.RangeMax, vm.Temperature, vm.Pressure, vm.Altitude, vm.Humidity,
                     vm.WindSpeed, vm.WindDirection, vm.Inclination, vm.Latitude, vm.Azimuth })
            Assert.False(string.IsNullOrEmpty(box.Hint));
    }

    /// <summary>The Ballistic window's boxes take their hint as tip and description, the load grid's inputs
    /// their reason (Tip) as description; a red box without its own tip says "Invalid input value." (theme).</summary>
    [Fact]
    public void InvalidBoxes_SayWhy_InWords()
    {
        var ballistic = File.ReadAllText(Path.Combine(ViewsDir, "BallisticWindow.axaml"));
        Assert.Equal(22, Regex.Matches(ballistic, @"AutomationProperties\.HelpText=""\{Binding \w+\.Hint\}""").Count);
        var grid = File.ReadAllText(Path.Combine(ViewsDir, "PropertyGrid.axaml"));
        // The field inputs' HelpText is their tip, then what the label colour means (ToneHelpTests)
        Assert.True(Regex.Matches(grid, @"AutomationProperties\.HelpText=""\{Binding HelpText\}""").Count >= 4);
        var theme = File.ReadAllText(Path.Combine(Samples.Root, "src", "Grt.App", "Themes", "GrtTheme.axaml"));
        Assert.Matches(@"Selector=""TextBox\.invalid"">\s*<Setter Property=""ToolTip\.Tip"" Value=""\{l:Str Cd_Invalid\}""", theme);
    }

    /// <summary>Every text box, list box and number box in the views has an accessible name (its label's text),
    /// is labelled by a control, or is named by its window's code.</summary>
    [Fact]
    public void EveryInput_HasAnAccessibleName()
    {
        var missing = new List<string>();
        int inputs = 0;
        foreach (var file in Directory.GetFiles(ViewsDir, "*.axaml"))
        {
            var text = File.ReadAllText(file);
            inputs += Regex.Matches(text, @"<(TextBox|ComboBox|NumericUpDown)(?=[\s>])").Count;
            foreach (Match m in Regex.Matches(text, @"<(TextBox|ComboBox|NumericUpDown|AutoCompleteBox)(?=[\s>])([^>]*)>"))
                if (!m.Groups[2].Value.Contains("AutomationProperties.Name=") && !m.Groups[2].Value.Contains("AutomationProperties.LabeledBy="))
                    missing.Add($"{Path.GetFileName(file)}:{text[..m.Index].Count(c => c == '\n') + 1}");
        }
        Assert.True(inputs > 150, $"only {inputs} inputs found");
        Assert.Empty(missing);
    }

    /// <summary>A button showing only an icon or a sign takes its tooltip as its accessible name (Button.icon).</summary>
    [Fact]
    public void IconButtons_HaveATip_ForTheirName()
    {
        var missing = new List<string>();
        foreach (var file in Directory.GetFiles(ViewsDir, "*.axaml"))
        {
            var text = File.ReadAllText(file);
            foreach (Match m in Regex.Matches(text, @"<(Button|ToggleButton)(?=[\s>])([^>]*)>"))
                if (Regex.IsMatch(m.Groups[2].Value, @"Classes=""[^""]*\bicon\b") && !m.Groups[2].Value.Contains("ToolTip.Tip=")
                    && !m.Groups[2].Value.Contains("AutomationProperties.Name="))
                    missing.Add($"{Path.GetFileName(file)}:{text[..m.Index].Count(c => c == '\n') + 1}");
        }
        Assert.Empty(missing);
        Assert.Equal(Strings.Get("Meas_Expand"), new MeasurementRow(MeasurementRowKind.Charge, "", "", "", "").ToggleTip);
        Assert.Equal(Strings.Get("Meas_Collapse"), new MeasurementRow(MeasurementRowKind.Charge, "", "", "", "", 0, true).ToggleTip);
        foreach (var (view, button) in new[] { ("ShotGroupPanel", "DeleteGroupButton") })
            Assert.Matches(@"x:Name=""" + button + @"""[^>]*Classes=""icon""", File.ReadAllText(Path.Combine(ViewsDir, view + ".axaml")));
    }
}
