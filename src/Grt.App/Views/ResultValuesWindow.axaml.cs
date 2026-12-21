// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Interactivity;
using CommunityToolkit.Mvvm.Input;
using Grt.App.ViewModels;
using Grt.Core.Report;

namespace Grt.App.Views;

/// <summary>GRT's ConfigResultsValueViewWin, opened by Dialogs.ShowResultValues; F1 and the help button open
/// doku:report-pragmas. The Add menus are built when opened, so their check marks follow the text.</summary>
public partial class ResultValuesWindow : Window
{
    ResultValuesViewModel? _vm;

    public ResultValuesWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (_vm != null) _vm.CloseRequested -= Close;
            _vm = DataContext as ResultValuesViewModel;
            if (_vm != null) _vm.CloseRequested += Close;
        };
    }

    ResultValuesViewModel Vm => _vm ?? throw new InvalidOperationException("no view model");

    /// <summary>The "Title &amp; Summary" Add menu: GRT's three groups, the used placeholders checked.</summary>
    internal MenuFlyout SummaryAddMenu()
    {
        var menu = new MenuFlyout();
        foreach (var (source, names) in SummaryMarkup.AddMenu)
        {
            if (menu.Items.Count > 0) menu.Items.Add(new Separator());
            foreach (var name in names)
                menu.Items.Add(Item($"{source}.{name}", Vm.SummaryUses(source, name), () => Vm.AddSummary(source, name)));
        }
        return menu;
    }

    /// <summary>The "Lists of the result values" Add menu: GRT's 21 names, the listed ones checked.</summary>
    internal MenuFlyout ListsAddMenu()
    {
        var menu = new MenuFlyout();
        foreach (var name in ResultValueLists.Names)
            menu.Items.Add(Item(name, Vm.ListsUses(name), () => Vm.AddList(name)));
        return menu;
    }

    static MenuItem Item(string header, bool used, Action add) => new()
    {
        Header = header,
        ToggleType = MenuItemToggleType.CheckBox,
        IsChecked = used,
        Command = new RelayCommand(add),
    };

    void OnSummaryAdd(object? sender, RoutedEventArgs e) => SummaryAddMenu().ShowAt(SummaryAdd);

    void OnListsAdd(object? sender, RoutedEventArgs e) => ListsAddMenu().ShowAt(ListsAdd);

    void OnHelp(object? sender, RoutedEventArgs e) => Help.Open(Help.Topic(this));

    void OnClose(object? sender, RoutedEventArgs e) => Close();
}
