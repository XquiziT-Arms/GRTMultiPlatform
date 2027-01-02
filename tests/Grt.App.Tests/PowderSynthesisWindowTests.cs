// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Extras ▸ Parametric powder search's window on sample load 006, driven through its controls.</summary>
public class PowderSynthesisWindowTests
{
    static readonly Settings S = new();

    sealed class Fx : IDisposable
    {
        public readonly Workspace Ws = new(S, TimeSpan.FromMilliseconds(20));
        public readonly LoadDocument Doc;
        public readonly PowderSynthesisViewModel Vm;
        public readonly PowderSynthesisWindow W;

        public Fx(int powders = 1)
        {
            Doc = Ws.Open(Samples.Load(Samples.Ladder));
            Ws.SetUnits(UnitSet.Metric);
            var cols = DbEntry.FromLoad("propellant", Doc).ToDictionary(c => c.Column, c => c.Value, StringComparer.OrdinalIgnoreCase);
            var rows = Enumerable.Range(0, powders).Select(i =>
                new Dictionary<string, string>(cols, StringComparer.OrdinalIgnoreCase) { ["pname"] = "P" + i, ["Br"] = "", ["Bp"] = "", ["Brp"] = "" });
            Vm = new PowderSynthesisViewModel(Doc, () => Ws.Units, S, PowderSearch.Rows(rows, []), new FakeDialogs());
            W = new PowderSynthesisWindow { DataContext = Vm };
            W.Show();
            Dispatcher.UIThread.RunJobs();
        }

        public T Get<T>(string name) where T : Control => W.FindControl<T>(name)!;

        public void Wait(Func<bool> done)
        {
            var deadline = DateTime.UtcNow.AddSeconds(60);
            while (!done() && DateTime.UtcNow < deadline) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
            Assert.True(done());
        }

        /// <summary>Finds every powder and puts them all on the shot list, with a pressure target.</summary>
        public void Ready()
        {
            Vm.ToleranceText = "1000";
            Get<Button>("FindButton").Command!.Execute(null);
            foreach (var f in Vm.Found.ToList()) { Vm.SelectedFound = f; Vm.AddCommand.Execute(null); }
            Vm.P.Enabled = true;
            double bar = 54244 * UnitCatalog.Psi.Factor;
            Vm.P.TargetText = bar.ToString("0.###", CultureInfo.InvariantCulture);
            Vm.P.MinText = (bar - 500).ToString("0.###", CultureInfo.InvariantCulture);
            Vm.P.MaxText = (bar + 500).ToString("0.###", CultureInfo.InvariantCulture);
            Dispatcher.UIThread.RunJobs();
        }

        public void Dispose()
        {
            if (W.IsVisible) W.Close();
            Ws.Dispose();
        }
    }

    /// <summary>The powders-to-develop list showed one row under the targets (reported by Bk32); it now shows at least
    /// four, and the window can be dragged taller.</summary>
    [SampleAvaloniaFact]
    public void ShotTab_PowderListShowsSeveralRows()
    {
        using var fx = new Fx(3);
        fx.Ready();
        fx.Get<TabControl>("Tabs").SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        var list = fx.Get<ListBox>("PowderList");
        var row = list.GetVisualDescendants().OfType<ListBoxItem>().FirstOrDefault();
        Assert.True(fx.W.CanResize);
        Assert.True(row != null && list.Bounds.Height >= 4 * row.Bounds.Height, $"list {list.Bounds.Height}, row {row?.Bounds.Height}");
    }

    [SampleAvaloniaFact]
    public void Opens_ThreeTabs_TitleAndHelp()
    {
        using var fx = new Fx();
        Assert.Equal("Parametric powder search", fx.W.Title);
        var tabs = fx.Get<TabControl>("Tabs").Items.Cast<TabItem>().Select(t => t.Header).ToArray();
        Assert.Equal(["Via powder data", "Via shot development", "Synthesis results"], tabs);
        Assert.Equal(Strings.Get("Synth_Start"), fx.Get<Button>("StartButton").Content);
        Assert.Equal("doku:ppsearch", Help.Topic(fx.W));
    }

    [SampleAvaloniaFact]
    public void FileMenu_OpenAndSaveConfiguration()
    {
        using var fx = new Fx();
        var file = (MenuItem)fx.Get<Menu>("SynthMenu").Items[0]!;
        Assert.Equal("_File", file.Header);   // Alt+F, as in the main window
        Assert.Equal("Open configuration…", AltText.Plain(fx.Get<MenuItem>("OpenConfigItem").Header));
        Assert.Same(fx.Vm.OpenConfigCommand, fx.Get<MenuItem>("OpenConfigItem").Command);
        Assert.Equal("Save configuration as…", AltText.Plain(fx.Get<MenuItem>("SaveConfigItem").Header));
        Assert.Same(fx.Vm.SaveConfigCommand, fx.Get<MenuItem>("SaveConfigItem").Command);
    }

    [SampleAvaloniaFact]
    public void ResultsList_FileMenuAndResultsTabButtons()
    {
        using var fx = new Fx();
        foreach (var (name, header, cmd) in new (string, string, object)[]
        {
            ("ShowTextItem", "Show the result list (plain text)…", fx.Vm.ShowResultsTextCommand),
            ("ShowHtmlItem", "Show the result list (HTML)…", fx.Vm.ShowResultsHtmlCommand),
            ("ExportTextItem", "Save the result list as plain text…", fx.Vm.ExportResultsTextCommand),
            ("ExportHtmlItem", "Save the result list as HTML…", fx.Vm.ExportResultsHtmlCommand),
        })
        {
            Assert.Equal(header, AltText.Plain(fx.Get<MenuItem>(name).Header));
            Assert.Same(cmd, fx.Get<MenuItem>(name).Command);
        }
        Assert.Equal("Results: Text", fx.Get<Button>("ResultsTextButton").Content);
        Assert.Same(fx.Vm.ShowResultsTextCommand, fx.Get<Button>("ResultsTextButton").Command);
        Assert.Equal("Results: HTML", fx.Get<Button>("ResultsHtmlButton").Content);
        Assert.Same(fx.Vm.ShowResultsHtmlCommand, fx.Get<Button>("ResultsHtmlButton").Command);
    }

    [SampleAvaloniaFact]
    public void ResultsDiagram_BesideTheList_LiveBox_AndFileMenuItem()
    {
        using var fx = new Fx();
        Assert.Same(fx.Vm.Chart, fx.Get<ChartView>("SynthChart").DataContext);
        Assert.Same(fx.Vm.Chart.Values, fx.Get<ItemsControl>("SynthValues").ItemsSource);
        Assert.Equal("Live diagram", fx.Get<CheckBox>("LiveDiagramBox").Content);
        fx.Get<CheckBox>("LiveDiagramBox").IsChecked = true;
        Assert.True(fx.Vm.LiveDiagram);
        Assert.Equal("Show results diagram…", AltText.Plain(fx.Get<MenuItem>("ShowDiagramItem").Header));
        Assert.Same(fx.Vm.ShowDiagramCommand, fx.Get<MenuItem>("ShowDiagramItem").Command);
    }

    [SampleAvaloniaFact]
    public void SelectingAResult_FillsTheDiagramValues()
    {
        using var fx = new Fx();
        fx.Ready();
        fx.Get<Button>("StartButton").Command!.Execute(null);
        fx.Wait(() => !fx.Vm.Busy && fx.Vm.Results.Count == 1);
        fx.Get<ListBox>("ResultList").SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(9, fx.Get<ItemsControl>("SynthValues").ItemCount);
        Assert.Equal(fx.Vm.Results[0].Name, fx.Get<TextBlock>("SynthTitle").Text);
    }

    [SampleAvaloniaFact]
    public void FindAndStart_FillTheLists()
    {
        using var fx = new Fx();
        fx.Ready();
        Assert.Single(fx.Get<ListBox>("FoundList").Items);
        Assert.Single(fx.Get<ListBox>("PowderList").Items);

        fx.Get<Button>("StartButton").Command!.Execute(null);
        fx.Wait(() => !fx.Vm.Busy && fx.Vm.Results.Count == 1);
        Assert.Single(fx.Get<ListBox>("ResultList").Items);
    }

    [SampleAvaloniaFact]
    public void Closing_WhileRunning_CancelsTheRun()
    {
        using var fx = new Fx(powders: 6);
        fx.Ready();
        fx.Get<Button>("StartButton").Command!.Execute(null);
        Assert.True(fx.Vm.Busy);
        Assert.Equal(Strings.Get("Synth_Cancel"), fx.Get<Button>("StartButton").Content);
        fx.W.Close();
        fx.Wait(() => !fx.Vm.Busy);
        Assert.True(fx.Vm.Results.Count < 6);
        Assert.Equal(Strings.Get("Synth_Cancelled"), fx.Vm.ProgressText);
    }

    static TextBox Box(Fx fx, string helpKey, string name) => fx.W.GetVisualDescendants().OfType<TextBox>().First(b =>
        Avalonia.Automation.AutomationProperties.GetName(b) == name
        && (helpKey == "" || Avalonia.Automation.AutomationProperties.GetHelpText(b) == Strings.Get(helpKey)));

    static void Enter(Window w)
    {
        w.KeyPress(Avalonia.Input.Key.Enter, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();
    }

    // A value typed and ended with Enter is taken at once, as in the main window; it waited until focus left the box.
    [SampleAvaloniaFact]
    public void Target_Enter_CommitsTheValue()
    {
        using var fx = new Fx();
        fx.Vm.P.Enabled = true;
        fx.Get<TabControl>("Tabs").SelectedIndex = 1;   // the shot development tab
        Dispatcher.UIThread.RunJobs();
        var box = Box(fx, "Synth_Target", fx.Vm.P.Label);
        box.Focus();
        box.Text = "3000";
        Enter(fx.W);
        Assert.Equal("3000", fx.Vm.P.TargetText);
        Assert.False(box.IsFocused);
    }

    [SampleAvaloniaFact]
    public void Tolerance_Enter_CommitsTheValue()
    {
        using var fx = new Fx();
        var box = Box(fx, "", Strings.Get("Synth_Tolerance"));
        box.Focus();
        box.Text = "777";
        Enter(fx.W);
        Assert.Equal("777", fx.Vm.ToleranceText);
        Assert.False(box.IsFocused);
    }

    // Enter again opens the same box, selected, so the next value replaces it.
    [SampleAvaloniaFact]
    public void Target_EnterAgain_ReopensTheBoxSelected()
    {
        using var fx = new Fx();
        fx.Vm.P.Enabled = true;
        fx.Get<TabControl>("Tabs").SelectedIndex = 1;   // the shot development tab
        Dispatcher.UIThread.RunJobs();
        var box = Box(fx, "Synth_Min", fx.Vm.P.Label);
        box.Focus();
        box.Text = "2900";
        Enter(fx.W);
        Enter(fx.W);
        Assert.True(box.IsFocused);
        Assert.Equal(box.Text!.Length, box.SelectionEnd - box.SelectionStart);
    }
}
