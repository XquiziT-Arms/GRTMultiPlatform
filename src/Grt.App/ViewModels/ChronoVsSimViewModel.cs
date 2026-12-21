// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Grt.Core;
using Grt.Engine;

namespace Grt.App.ViewModels;

/// <summary>One table row: the numbers in the display units, one decimal as the measurement tab shows them.</summary>
public sealed record ChronoVsSimRowView(string Name, string Charge, string Shots, string Measured, string Sim, string Diff,
    string Sd, string Es, bool IsBest);

/// <summary>One chart point in the display units (charge, velocity); Sim is null when the run gave no numbers.</summary>
public sealed record ChronoVsSimPoint(string Name, double Charge, double Measured, double? Sim);

/// <summary>Measurement ▸ Chrono vs Sim..: the measured charges against the load run at each
/// one, worked out off the UI thread on a copy taken when it opens. The numbers are kept in engine units and shown in
/// the app's current units (<see cref="RefreshUnits"/> when they change while the window is open).</summary>
public sealed partial class ChronoVsSimViewModel : ObservableObject
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    readonly Func<UnitSet> _units;
    UnitDef _vel, _mass;
    ChronoVsSimResult? _result;

    readonly Func<byte[], bool>? _save;

    /// <summary><paramref name="save"/> stores the window's picture (PNG) in the load: false when it could not.</summary>
    public ChronoVsSimViewModel(XDocument load, Settings settings, IReadOnlyList<Charge> charges, Func<UnitSet> units,
        string title, Func<byte[], bool>? save = null)
        : this(Computer(load, settings, charges.ToList()), units, title, save) { }

    /// <summary>With the work given (tests: one that throws).</summary>
    internal ChronoVsSimViewModel(Func<ChronoVsSimResult> compute, Func<UnitSet> units, string title, Func<byte[], bool>? save = null)
    {
        _save = save;
        _units = units;
        (_vel, _mass) = Defs(units());
        Title = title;
        Ready = Fill(compute);
    }

    static (UnitDef Vel, UnitDef Mass) Defs(UnitSet u) => (u.Result(Quantity.Velocity), u["charge", Quantity.Mass]);

    /// <summary>The main window changed its units: labels, rows, points and summary are shown again from the
    /// engine-unit result; nothing is converted twice.</summary>
    public void RefreshUnits()
    {
        (_vel, _mass) = Defs(_units());
        foreach (var name in new[] { nameof(VelocityUnit), nameof(ChargeUnit), nameof(ChargeHeader), nameof(MeasuredHeader), nameof(SimHeader) })
            OnPropertyChanged(name);
        if (_result is { } r) Show(r);
    }

    static Func<ChronoVsSimResult> Computer(XDocument load, Settings settings, List<Charge> copy) =>
        () => ChronoVsSim.Compute(load, settings, copy);

    /// <summary>The load's file name.</summary>
    public string Title { get; }
    public string WindowTitle => Strings.Get("ChronoVsSim_Title") + " – " + Title;
    public string VelocityUnit => _vel.Label;
    public string ChargeUnit => _mass.Label;
    public string ChargeHeader => Strings.Format("ChronoVsSim_Charge", _mass.Label);
    public string MeasuredHeader => Strings.Format("ChronoVsSim_Measured", _vel.Label);
    public string SimHeader => Strings.Format("ChronoVsSim_Sim", _vel.Label);

    /// <summary>Done when the rows, points and summary are set.</summary>
    public Task Ready { get; }

    [ObservableProperty] bool _busy = true;
    [ObservableProperty] IReadOnlyList<ChronoVsSimRowView> _rows = [];
    [ObservableProperty] IReadOnlyList<ChronoVsSimPoint> _points = [];
    [ObservableProperty] string _summary = "";
    /// <summary>Which model made the simulated speeds: "" for GRT, "BNP1 model" (", Ba seeded from GRT") for BNP1 mode.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasModelLabel))] string _modelLabel = "";
    public bool HasModelLabel => ModelLabel.Length > 0;

    /// <summary>Save to Pictures/Files is offered.</summary>
    public bool CanSave => _save != null;
    /// <summary>Save draws the picture on white in the light preset's colors, whatever the screen
    /// shows, so a printed Pictures/Files tab takes little toner. On by default; the choice holds for the session.</summary>
    public bool LightPicture
    {
        get => s_lightPicture;
        set => SetProperty(ref s_lightPicture, value);
    }
    static bool s_lightPicture = true;
    /// <summary>What the last save did, beside the buttons.</summary>
    [ObservableProperty] string _saveStatus = "";

    /// <summary>Save to Pictures/Files: the window as a picture (PNG) into the load's Pictures/Files tab.</summary>
    public void Save(byte[] png) =>
        SaveStatus = Strings.Get(_save != null && _save(png) ? "ChronoVsSim_Saved" : "ChronoVsSim_NotSaved");

    async Task Fill(Func<ChronoVsSimResult> compute)
    {
        ChronoVsSimResult r;
        try { r = await Task.Run(compute); }
        catch (Exception e)   // a load that won't parse or a solver fault: say so, as Workspace does for the main run
        {
            Summary = Strings.Format("ChronoVsSim_Failed", e.Message);
            Busy = false;
            return;
        }
        ModelLabel = ResultView.ModelText(r.ModelLabel);
        _result = r;
        Show(r);
        Busy = false;
    }

    /// <summary>The rows, points and summary in the current display units.</summary>
    void Show(ChronoVsSimResult r)
    {
        Rows = r.Rows.Select(x => new ChronoVsSimRowView(x.Name, ResultView.ChargeNumber(x.ChargeKg, _mass),
            x.Shots.ToString(Inv), Num(x.MeasuredMs), Num(x.SimMs), Num(x.DiffMs, signed: true), Num(x.SdMs), Num(x.EsMs),
            ReferenceEquals(x, r.Best))).ToList();
        Points = r.Rows.OrderBy(x => x.ChargeKg)
            .Select(x => new ChronoVsSimPoint(x.Name, _mass.FromBase(x.ChargeKg), _vel.FromBase(x.MeasuredMs),
                x.SimMs is { } s ? _vel.FromBase(s) : null)).ToList();
        var lines = new List<string>();
        if (r.MeanOffsetMs is { } off)
            lines.Add(Strings.Format("ChronoVsSim_Offset", Num(off, signed: true), _vel.Label, r.Matched));
        if (r.Best is { } best)
            lines.Add(Strings.Format("ChronoVsSim_Best", best.Name, ResultView.ChargeNumber(best.ChargeKg, _mass), _mass.Label,
                Num(best.SdMs), _vel.Label));
        Summary = string.Join("\n", lines);
    }

    string Num(double? ms, bool signed = false)
    {
        if (ms is not { } v) return "";
        var x = Math.Round(_vel.FromBase(v), 1);
        if (x == 0) x = 0;   // no "-0.0"
        return (signed && x > 0 ? "+" : "") + x.ToString("0.0", Inv);
    }
}
