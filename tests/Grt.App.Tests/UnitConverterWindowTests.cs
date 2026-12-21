// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Xunit;
using Avalonia.Media.Imaging;

namespace Grt.App.Tests;

public class UnitConverterWindowTests
{
    sealed class Fx : IDisposable
    {
        public readonly UnitConverterViewModel Vm;
        public readonly UnitConverterWindow W;

        public Fx(UnitConverterState? state = null)
        {
            Vm = new UnitConverterViewModel(state);
            W = new UnitConverterWindow { DataContext = Vm };
            W.Show();
            Dispatcher.UIThread.RunJobs();
        }

        public T Get<T>(string name) where T : Control => W.FindControl<T>(name)!;

        public List<Control> Menu(string button) => Assert.IsType<MenuFlyout>(Get<Button>(button).Flyout).Items.OfType<Control>().ToList();

        public void Type(string box, string text)
        {
            var tb = Get<TextBox>(box);
            tb.Focus();
            tb.SelectAll();
            W.KeyTextInput(text);
            Dispatcher.UIThread.RunJobs();
        }

        public void Dispose()
        {
            if (W.IsVisible) W.Close();
        }
    }

    /// <summary>Visual check against GRT's unitcalculator.png: with GRT_CAPTURE_DIR set, writes the window as a PNG.</summary>
    [AvaloniaFact]
    public void Capture_UnitConverterWindow_WhenAsked()
    {
        var dir = Environment.GetEnvironmentVariable("GRT_CAPTURE_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        using var fx = new Fx(new UnitConverterState("cm³ H2O", "grain H2O", "2.5", "", 5));
        fx.W.CaptureRenderedFrame()!.Save(Path.Combine(dir, "grtmultiplatform-unitconverter.png"), PngBitmapEncoderOptions.Default);
    }

    [AvaloniaFact]
    public void Opens_TitleAndGordonsPair()
    {
        using var fx = new Fx();
        Assert.Equal("Unit converter", fx.W.Title);
        Assert.Equal(("1", "0.06480"), (fx.Get<TextBox>("FromBox").Text, fx.Get<TextBox>("ToBox").Text));
        Assert.Equal(("gr", "g", "5"), ((string?)fx.Get<Button>("FromButton").Content, (string?)fx.Get<Button>("ToButton").Content,
            (string?)fx.Get<Button>("DecimalsButton").Content));
        Assert.Equal("doku:unitcalculator", Help.Topic(fx.W));
    }

    [AvaloniaFact]
    public void TypingInEitherBox_UpdatesTheOther()
    {
        using var fx = new Fx(new UnitConverterState("bar", "psi", "1", "", 3));
        fx.Type("FromBox", "2");
        Assert.Equal("29.008", fx.Get<TextBox>("ToBox").Text);
        fx.Type("ToBox", "14.503773773022");
        Assert.Equal("1.000", fx.Get<TextBox>("FromBox").Text);
        Assert.Equal("14.503773773022", fx.Get<TextBox>("ToBox").Text);
    }

    [AvaloniaFact]
    public void FromMenu_AllGroupsWithSeparators()
    {
        using var fx = new Fx();
        var items = fx.Menu("FromButton");
        Assert.Equal(UnitConverter.Families.Sum(f => f.Count), items.OfType<MenuItem>().Count());
        Assert.Equal(UnitConverter.Families.Count - 1, items.OfType<Separator>().Count());
        Assert.IsType<Separator>(items[2]);   // after bar, psi
        Assert.Equal("° (degree decimal)", (string?)((MenuItem)items[^2]).Header);
    }

    [AvaloniaFact]
    public void ToMenu_TheFromGroupOnly_FromDisabled_AndFollowsFrom()
    {
        using var fx = new Fx(new UnitConverterState("mm", "in", "1", "", 3));
        var to = fx.Menu("ToButton").Cast<MenuItem>().ToList();
        Assert.Equal(["mm", "cm", "m", "in"], to.Select(m => (string?)m.Header));
        Assert.Equal(["mm"], to.Where(m => !m.IsEnabled).Select(m => (string?)m.Header));

        var bar = fx.Menu("FromButton").OfType<MenuItem>().Single(m => (string?)m.Header == "bar");
        bar.Command!.Execute(bar.CommandParameter);
        Dispatcher.UIThread.RunJobs();
        to = fx.Menu("ToButton").Cast<MenuItem>().ToList();
        Assert.Equal(["bar", "psi"], to.Select(m => (string?)m.Header));
        Assert.Equal(("bar", "psi"), ((string?)fx.Get<Button>("FromButton").Content, (string?)fx.Get<Button>("ToButton").Content));
        to[1].Command!.Execute(to[1].CommandParameter);
        Assert.Equal("psi", fx.Vm.To);
    }

    [AvaloniaFact]
    public void DecimalsMenu_1To14()
    {
        using var fx = new Fx();
        var items = fx.Menu("DecimalsButton").Cast<MenuItem>().ToList();
        Assert.Equal(Enumerable.Range(1, 14).Select(n => n.ToString()), items.Select(m => (string?)m.Header));
        items[13].Command!.Execute(items[13].CommandParameter);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(("14", "0.06479890999975"), ((string?)fx.Get<Button>("DecimalsButton").Content, fx.Get<TextBox>("ToBox").Text));
    }

    [AvaloniaFact]
    public void Close_ClosesTheWindow()
    {
        using var fx = new Fx();
        fx.Get<Button>("CloseButton").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.False(fx.W.IsVisible);
    }

    /// <summary>Modeless and owned by the main window (GRT's "floating" window stays in front); a second open brings
    /// the same window back, a closed one opens anew.</summary>
    [AvaloniaFact]
    public void Dialogs_OneOwnedWindow_ASecondOpenBringsItBack()
    {
        var main = new Window();
        main.Show();
        var dialogs = new Grt.App.Services.Dialogs(() => main);
        var vm = new UnitConverterViewModel(null);
        dialogs.ShowUnitConverter(vm);
        Dispatcher.UIThread.RunJobs();
        var w = Assert.Single(main.OwnedWindows.OfType<UnitConverterWindow>());
        Assert.Same(vm, w.DataContext);
        Assert.True(main.IsEnabled);   // not modal

        w.WindowState = WindowState.Minimized;
        dialogs.ShowUnitConverter(vm);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(w, Assert.Single(main.OwnedWindows.OfType<UnitConverterWindow>()));
        Assert.Equal(WindowState.Normal, w.WindowState);

        w.Close();
        dialogs.ShowUnitConverter(vm);
        Dispatcher.UIThread.RunJobs();
        Assert.NotSame(w, Assert.Single(main.OwnedWindows.OfType<UnitConverterWindow>()));
        main.Close();
    }
}
