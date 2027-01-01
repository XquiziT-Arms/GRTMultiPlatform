// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Grt.App.Services;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>The app's one help window on GRT's handbook: Help ▸ Documentation / doku Syntax description open it,
/// and so does F1 (on the window's own page). Opening it again brings it up on the new page.</summary>
public static class Help
{
    static IDialogs? _dialogs;

    public static HelpWindow? Window { get; private set; }

    static bool _f1;

    /// <summary>Called once at start-up: the dialogs the help window reports print failures with, and F1 in every
    /// window (tunnelling, so a focused field does not take it).</summary>
    public static void Install(IDialogs dialogs)
    {
        _dialogs = dialogs;
        if (_f1) return;
        _f1 = true;
        InputElement.KeyDownEvent.AddClassHandler<Window>(OnKey, RoutingStrategies.Tunnel);
    }

    /// <summary>The handbook page F1 opens in <paramref name="w"/> (GRT's page ids).</summary>
    public static string Topic(Window w) => w switch
    {
        DbWindow { DataContext: DbPickerViewModel { Table: "caliber" or "projectile" or "propellant" } p } => "doku:db" + p.Table,
        EntryEditorWindow { DataContext: EntryEditorViewModel { Table: "caliber" or "projectile" or "propellant" } e } => "doku:inputfields-" + e.Table,
        AeffWindow => "doku:assist-aeffcalculator",
        PtWindow => "doku:assist-powdertempcoeff",
        PowderMassWindow => "doku:assist-powdermass",
        InitialPressureWindow => "doku:assist-initialpressure",
        TailWindow => "doku:assist-projectile-tail",
        ReportWindow => "doku:report",
        UnitConverterWindow => "doku:unitcalculator",
        BurnRateChartWindow => "doku:burnratechart",
        ObtWindow => "doku:obtconcept",
        PowderSynthesisWindow => "doku:ppsearch",
        ShotGroupWindow or ShotNoteEditWindow => "doku:shotgroup",
        BlackPowderWindow or BlackPowderGraphsWindow => "doku:bpcalculator",
        CartridgeDesignerWindow => "doku:cartridgedesigner",
        ResultValuesWindow => "doku:report-pragmas",
        BallisticWindow or BcTruingWindow => "doku:ballisticcalculator",
        _ => HelpViewModel.StartId,
    };

    static void OnKey(Window w, KeyEventArgs e)
    {
        if (e.Key != Key.F1 || e.KeyModifiers != KeyModifiers.None || w is HelpWindow) return;
        e.Handled = true;
        Open(Topic(w));
    }

    public static HelpWindow Open(string id)
    {
        if (Window is { DataContext: HelpViewModel vm } open)
        {
            vm.Show(id);
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            return open;
        }
        var w = Window = new HelpWindow
        {
            DataContext = new HelpViewModel(HelpViewModel.DefaultPages(),
                _dialogs ?? throw new InvalidOperationException("Help.Install was not called"), id),
        };
        w.Closed += (_, _) => { if (ReferenceEquals(Window, w)) Window = null; };
        w.Show();
        return w;
    }
}
