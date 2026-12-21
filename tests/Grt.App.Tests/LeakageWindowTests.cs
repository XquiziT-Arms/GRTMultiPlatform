// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;
using Avalonia.Media.Imaging;

namespace Grt.App.Tests;

public class LeakageWindowTests
{
    sealed class Fx : IDisposable
    {
        public readonly Workspace Ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
        public readonly LoadDocument Doc;
        public readonly LeakageViewModel Vm;
        public readonly LeakageWindow W;

        public Fx()
        {
            Doc = Ws.Open(Samples.Load("031 leak gap and round hole"));
            Vm = new LeakageViewModel(Doc, UnitCatalog.Millimetre, UnitCatalog.SquareMillimetre, new FakeDialogs());
            W = new LeakageWindow { DataContext = Vm };
            W.Show();
            Dispatcher.UIThread.RunJobs();
        }

        public T Get<T>(string name) where T : Control => W.FindControl<T>(name)!;

        public void ToEditor()
        {
            Vm.Understood = true;
            Vm.NextCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
        }

        public void Click(string button)
        {
            Get<Button>(button).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
        }

        public void Dispose()
        {
            if (W.IsVisible) W.Close();
            Ws.Dispose();
        }
    }

    /// <summary>Visual check against GRT's editor: with GRT_CAPTURE_DIR set, writes the editor page on load 031 as a PNG.</summary>
    [AvaloniaFact]
    public void Capture_LeakageWindow_WhenAsked()
    {
        var dir = Environment.GetEnvironmentVariable("GRT_CAPTURE_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        using var fx = new Fx();
        fx.ToEditor();
        fx.W.CaptureRenderedFrame()!.Save(Path.Combine(dir, "grtmultiplatform-leakage.png"), PngBitmapEncoderOptions.Default);
    }

    [SampleAvaloniaFact]
    public void OpensOnTheNotes_NextNeedsReadAndUnderstood()
    {
        using var fx = new Fx();
        var notes = fx.Get<TextBlock>("Notes");
        Assert.True(notes.IsEffectivelyVisible);
        Assert.Contains(notes.Inlines!.OfType<Run>(), r => r.FontWeight == FontWeight.Bold);
        Assert.False(fx.Get<Button>("Next").IsEffectivelyEnabled);
        Assert.False(fx.Get<Button>("Apply").IsVisible);
        fx.Get<CheckBox>("Understood").IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True(fx.Vm.Understood);
        Assert.True(fx.Get<Button>("Next").IsEffectivelyEnabled);
        fx.Get<Button>("Next").Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(notes.IsEffectivelyVisible);
        Assert.True(fx.Get<Button>("Apply").IsEffectivelyVisible);
        Assert.Equal(2, fx.Get<ListBox>("List").ItemCount);
        Assert.True(fx.Get<LeakageDrawing>("Drawing").IsEffectivelyVisible);
        fx.Get<Button>("ShowInfo").Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(notes.IsEffectivelyVisible);
    }

    [SampleAvaloniaFact]
    public void AddAndChangeTo_OfferTheFourTypes_DeleteIsInTheListMenu()
    {
        using var fx = new Fx();
        string[] types = ["Cylinder gap", "Round hole", "Square hole", "Slot"];
        var add = Assert.IsType<MenuFlyout>(fx.Get<Button>("AddButton").Flyout);
        var adds = add.Items.OfType<MenuItem>().ToList();
        Assert.Equal(types, adds.Select(m => (string?)m.Header));
        var menu = fx.Get<ListBox>("List").ContextMenu!.Items.OfType<MenuItem>().ToList();
        Assert.Equal([Strings.Get("Leak_ChangeTo"), Strings.Get("Leak_Delete")], menu.Select(m => (string?)m.Header));
        Assert.Equal(types, menu[0].Items.OfType<MenuItem>().Select(m => (string?)m.Header));
        Assert.Same(fx.Vm.DeleteCommand, menu[1].Command);
        adds[3].Command!.Execute(adds[3].CommandParameter);
        Assert.Equal("Slot", fx.Vm.Selected!.TypeName);
        var change = menu[0].Items.OfType<MenuItem>().ToList();
        change[1].Command!.Execute(change[1].CommandParameter);
        Assert.Equal("Round hole", fx.Vm.Selected!.TypeName);
    }

    [SampleAvaloniaFact]
    public void ListMenu_OpensOnALeak_NotOnEmptySpace()
    {
        using var fx = new Fx();
        fx.ToEditor();
        var list = fx.Get<ListBox>("List");
        void Request(Control on)
        {
            on.RaiseEvent(new ContextRequestedEventArgs { RoutedEvent = Control.ContextRequestedEvent, Source = on });
            Dispatcher.UIThread.RunJobs();
        }
        Request(list);                       // empty space: the menu would act on the stale selection
        Assert.False(list.ContextMenu!.IsOpen);
        Request(list.ContainerFromIndex(1)!);
        Assert.True(list.ContextMenu!.IsOpen);
        list.ContextMenu.Close();
    }

    [SampleAvaloniaFact]
    public void Values_ShowTheSelectedLeak()
    {
        using var fx = new Fx();
        fx.ToEditor();
        var values = fx.Get<ContentControl>("Values");
        Assert.Same(fx.Vm.Items[0], values.Content);
        var boxes = values.GetVisualDescendants().OfType<TextBox>().Select(t => t.Text).ToList();
        Assert.Equal(["A", "", "50.514", "0.15", "0"], boxes);
        fx.Vm.Select(1);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("300", values.GetVisualDescendants().OfType<TextBox>().Select(t => t.Text));
    }

    [SampleAvaloniaFact]
    public void Cancel_WritesNothing()
    {
        using var fx = new Fx();
        fx.ToEditor();
        fx.Vm.Selected!.WidthText = "0.3";
        fx.Click("Cancel");
        Assert.False(fx.W.IsVisible);
        Assert.Equal(0.00015, fx.Doc.ToEngineInputs().W.Leakage![0].Width, 12);
        Assert.False(fx.Doc.CanUndo);
    }

    [SampleAvaloniaFact]
    public void Apply_WritesAndCloses()
    {
        using var fx = new Fx();
        fx.ToEditor();
        fx.Vm.Selected!.WidthText = "0.3";
        fx.Click("Apply");
        Assert.False(fx.W.IsVisible);
        Assert.Equal(0.0003, fx.Doc.ToEngineInputs().W.Leakage![0].Width, 12);
    }

    [SampleAvaloniaFact]
    public void DrawingPress_SelectsTheLeak()
    {
        using var fx = new Fx();
        fx.ToEditor();
        var view = fx.Get<LeakageDrawing>("Drawing");
        var lay = view.CurrentLayout!;
        var p = view.TranslatePoint(lay.Openings.Single(o => o.Index == 1).Shape.Center, fx.W)!.Value;
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();   // hit-testing reads the last rendered frame
        fx.W.MouseDown(p, MouseButton.Left);
        fx.W.MouseUp(p, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(fx.Vm.Items[1], fx.Vm.Selected);
        Assert.Equal(1, fx.Vm.Picture!.Selected);
    }

    [SampleAvaloniaFact]
    public void ManyLabelRows_ScrollInsideTheDrawingArea()
    {
        using var fx = new Fx();
        fx.ToEditor();
        for (int i = 0; i < 10; i++) fx.Vm.AddCommand.Execute(Leak.HoleRound);
        foreach (var (item, i) in fx.Vm.Items.Select((it, i) => (it, i)))
        {
            item.PositionText = (570 + i).ToString(System.Globalization.CultureInfo.InvariantCulture);
            item.WidthText = "2";
        }
        Dispatcher.UIThread.RunJobs();
        var drawing = fx.Get<LeakageDrawing>("Drawing");
        var scroller = drawing.FindAncestorOfType<ScrollViewer>();
        Assert.NotNull(scroller);
        Assert.True(drawing.Bounds.Height > scroller.Bounds.Height);
        Assert.Equal(170 - 8, scroller.Bounds.Height, 6);
    }
}
