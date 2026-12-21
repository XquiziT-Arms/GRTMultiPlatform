// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core.Report;
using Xunit;

namespace Grt.App.Tests;

/// <summary>GRT's ConfigResultsValueViewWin: two tabs with Add menus, OK / Apply / Close.</summary>
public class ResultValuesWindowTests
{
    (string? Summary, string? Lists)? _applied;

    ResultValuesWindow Open(string? summary = null, string? lists = null)
    {
        var w = new ResultValuesWindow { DataContext = new ResultValuesViewModel(summary, lists, (s, l) => _applied = (s, l)) };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        return w;
    }

    [AvaloniaFact]
    public void ShowsBothTexts_F1IsThePragmaPage()
    {
        var w = Open(lists: "Impulse");
        Assert.Equal(SummaryMarkup.Default, w.FindControl<TextBox>("SummaryBox")!.Text);
        Assert.Equal("Impulse", w.FindControl<TextBox>("ListsBox")!.Text);
        Assert.Equal(2, w.FindControl<TabControl>("Tabs")!.ItemCount);
        Assert.Equal("doku:report-pragmas", Help.Topic(w));
    }

    [AvaloniaFact]
    public void SummaryAddMenu_GroupsChecked_PickInserts()
    {
        var w = Open("~~work.oal~~");
        var items = w.SummaryAddMenu().Items.ToList();
        Assert.Equal(2 + 23 + 46 + 2, items.Count);
        Assert.IsType<Separator>(items[2]);
        var oal = items.OfType<MenuItem>().Single(i => (string?)i.Header == "work.oal");
        Assert.True(oal.IsChecked);
        var name = items.OfType<MenuItem>().First();
        Assert.Equal("file.name", name.Header);
        Assert.False(name.IsChecked);
        name.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("~~file.name~~~~work.oal~~", w.FindControl<TextBox>("SummaryBox")!.Text);
    }

    [AvaloniaFact]
    public void ListsAddMenu_NamesChecked_PickInserts()
    {
        var w = Open(lists: "MaxPressure");
        var items = w.ListsAddMenu().Items.OfType<MenuItem>().ToList();
        Assert.Equal(ResultValueLists.Names, items.Select(i => (string?)i.Header));
        Assert.True(items.Single(i => (string?)i.Header == "MaxPressure").IsChecked);
        items.Single(i => (string?)i.Header == "Impulse").Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Impulse\nMaxPressure", w.FindControl<TextBox>("ListsBox")!.Text);
    }

    [AvaloniaFact]
    public void Ok_AppliesAndCloses_CloseDoesNotApply()
    {
        var w = Open();
        bool closed = false;
        w.Closed += (_, _) => closed = true;
        w.FindControl<TextBox>("ListsBox")!.Text = "Impulse";
        w.FindControl<Button>("CloseButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.True(closed);
        Assert.Null(_applied);

        w = Open();
        closed = false;
        w.Closed += (_, _) => closed = true;
        w.FindControl<TextBox>("ListsBox")!.Text = "Impulse";
        w.FindControl<Button>("OkButton")!.Command!.Execute(null);
        Assert.True(closed);
        Assert.Equal((null, "Impulse"), _applied);
    }

    /// <summary>OK is the default button (GRT's order OK / Apply / Close stays), so Enter applies
    /// and closes; in the text boxes Enter still starts a new line.</summary>
    [AvaloniaFact]
    public void Enter_IsOk_ButANewLineInTheTextBoxes()
    {
        var w = Open(summary: "Impulse");
        bool closed = false;
        w.Closed += (_, _) => closed = true;
        Assert.True(w.FindControl<Button>("OkButton")!.IsDefault);
        var box = w.FindControl<TextBox>("SummaryBox")!;
        box.Focus();
        box.CaretIndex = box.Text!.Length;
        Assert.True(box.IsKeyboardFocusWithin, "focus");
        w.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.False(closed);
        Assert.Equal("Impulse" + Environment.NewLine, box.Text);

        w.FocusManager!.Focus(null);   // nothing focused (a focused button clicks itself on Enter)
        w.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.True(closed);
        Assert.Equal(("Impulse" + Environment.NewLine, null), _applied);
    }
}
