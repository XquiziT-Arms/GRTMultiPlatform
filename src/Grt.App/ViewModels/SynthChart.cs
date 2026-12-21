// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Grt.Core;
using Grt.Engine;

namespace Grt.App.ViewModels;

/// <summary>One value beside powder search's results diagram.</summary>
public sealed record SynthValue(string Label, string Text);

/// <summary>Powder search's results diagram (GRT's synth_ResultsDiagram): one result's
/// curves with energy, the engine's markers and the Pmax lines, and its nine values. GRT writes the values over the
/// chart; here they sit beside it.</summary>
public sealed partial class SynthChart(UnitSet units, double maxAllowedBar) : ObservableObject, IChartSource
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    UnitSet _units = units;
    string? _name;
    double _kg;
    Result? _result;

    [ObservableProperty] IReadOnlyList<ChartCurve> _curves = [];
    [ObservableProperty] IReadOnlyList<ChartMarker> _markers = [];
    [ObservableProperty] IReadOnlyList<ChartBand> _bands = [];
    [ObservableProperty] IReadOnlyList<SynthValue> _values = [];
    [ObservableProperty] string _title = "";
    [ObservableProperty] PressureLevel _level;
    [ObservableProperty] ChartAxis _axis = ChartAxis.Travel;

    public UnitSet Units => _units;
    public string XLabel => ChartSeries.XLabel(_units, Axis);
    public string PressureLabel => ChartSeries.PressureLabel(_units);
    public string VelocityLabel => ChartSeries.VelocityLabel(_units);
    public string EnergyLabel => ChartSeries.EnergyLabel(_units);

    /// <summary>The app's units changed: the shown result is drawn and listed again in them.</summary>
    public void SetUnits(UnitSet units)
    {
        _units = units;
        foreach (var name in new[] { nameof(Units), nameof(XLabel), nameof(PressureLabel), nameof(VelocityLabel), nameof(EnergyLabel) })
            OnPropertyChanged(name);
        Show(_name, _kg, _result);
    }

    /// <summary>Not a ladder: a click does nothing.</summary>
    public void NextLadderRow() { }

    partial void OnAxisChanged(ChartAxis value)
    {
        OnPropertyChanged(nameof(XLabel));
        Build();
    }

    /// <summary>Shows a result (null clears the chart).</summary>
    public void Show(string? name, double chargeKg, Result? result)
    {
        (_name, _kg, _result) = (name, chargeKg, result);
        Title = name ?? "";
        Level = result == null ? PressureLevel.Ok : ResultView.Level(result, maxAllowedBar);
        Values = result == null ? [] : ValuesOf(chargeKg, result);
        Build();
    }

    void Build()
    {
        var r = _result;
        bool has = r != null && ResultView.HasNumbers(r);
        Markers = has ? ChartSeries.Markers(r!, _units, Axis) : [];
        Bands = has ? ChartSeries.Bands(maxAllowedBar, _units) : [];
        Curves = has && r!.Points.Count > 0 ? [ChartSeries.MainCurve(_name ?? "", r, _units, Axis)] : [];
    }

    IReadOnlyList<SynthValue> ValuesOf(double kg, Result r)
    {
        UnitDef p = _units.Result(Quantity.Pressure), v = _units.Result(Quantity.Velocity), e = _units.Result(Quantity.Energy);
        static string Ms(double ms) => ms.ToString("0.0000", Inv) + " ms";
        static string Pct(double f) => (f * 100).ToString("0.0", Inv) + " %";
        return
        [
            new(Strings.Get("Obt_PowderMass"), ResultView.Charge(kg, _units)),
            new(Strings.Get("SynthRep_P"), ResultView.Q(r.MaxPressure, p, "0")),
            new(Strings.Get("SynthRep_V"), ResultView.Q(r.MuzzleVelocity, v, "0")),
            new(Strings.Get("Result_MuzzleEnergy"), ResultView.Q(r.MuzzleEnergy, e, "0")),
            new(Strings.Get("SynthRep_Bt"), Ms(r.MuzzleTime)),
            new(Strings.Get("SynthRep_Blt"), Ms(r.BulletLeadTime10Pmax)),
            new(Strings.Get("SynthRep_Lv"), Pct(r.LoadRatio)),
            new(Strings.Get("SynthRep_Z"), Pct(r.z)),
            new(Strings.Get("Result_Efficiency"), Pct(r.Efficiency)),
        ];
    }
}
