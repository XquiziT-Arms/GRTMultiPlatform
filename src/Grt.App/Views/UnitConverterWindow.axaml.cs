// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>GRT's UnitConvWin: modeless, opened by Dialogs.ShowUnitConverter. The unit and decimals popups are
/// built here because their items pass the unit or number to the view model's commands; the To list follows From.</summary>
public partial class UnitConverterWindow : Window
{
    UnitConverterViewModel? _vm;

    public UnitConverterWindow()
    {
        InitializeComponent();
        DialogFrame.CloseOnly(this);
        Opened += (_, _) => FromBox.Focus();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm != null) _vm.PropertyChanged -= OnVmChanged;
        _vm = DataContext as UnitConverterViewModel;
        if (_vm == null) return;
        _vm.PropertyChanged += OnVmChanged;

        var from = new MenuFlyout();
        foreach (var family in _vm.Families)
        {
            if (from.Items.Count > 0) from.Items.Add(new Separator());
            foreach (var unit in family)
                from.Items.Add(new MenuItem { Header = Core.UnitConverter.Label(unit), Command = _vm.SetFromCommand, CommandParameter = unit });
        }
        FromButton.Flyout = from;

        var decimals = new MenuFlyout();
        foreach (int n in _vm.DecimalChoices)
            decimals.Items.Add(new MenuItem { Header = n.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Command = _vm.SetDecimalsCommand, CommandParameter = n });
        DecimalsButton.Flyout = decimals;
        BuildToMenu();
    }

    void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(UnitConverterViewModel.ToUnits)) BuildToMenu();
    }

    void BuildToMenu()
    {
        if (_vm == null) return;
        var to = new MenuFlyout();
        foreach (var u in _vm.ToUnits)
            to.Items.Add(new MenuItem { Header = u.Label, IsEnabled = u.Enabled, Command = _vm.SetToCommand, CommandParameter = u.Unit });
        ToButton.Flyout = to;
    }

    protected override void OnClosed(EventArgs e)
    {
        if (_vm != null) _vm.PropertyChanged -= OnVmChanged;
        base.OnClosed(e);
    }

    void OnClose(object? sender, RoutedEventArgs e) => Close();
}
