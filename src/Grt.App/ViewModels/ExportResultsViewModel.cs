// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using CommunityToolkit.Mvvm.ComponentModel;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>File ▸ Export simulation results as..'s settings, one object shared by all main windows (GRT's one prefs
/// object).</summary>
public sealed class ExportResultsPrefs
{
    public ExportResultsConfig Config { get; set; } = ExportResultsConfig.Default;
}

/// <summary>One tick box of the results export: what it exports and its label.</summary>
public sealed partial class ExportTick(string key, string label, bool ticked) : ObservableObject
{
    public string Key { get; } = key;
    public string Label { get; } = label;
    [ObservableProperty] bool _ticked = ticked;
}

/// <summary>GRT's ExportResultsWin: the spec sections and result values to export,
/// the whole ladder or the load alone, the format, the curves and their resolution, and "Show exported file".</summary>
public sealed partial class ExportResultsViewModel : ObservableObject
{
    public ExportResultsViewModel(ExportResultsConfig config)
    {
        config = ExportResultsConfig.Valid(config);
        Specs =
        [
            new("caliber", Strings.Get("ExpRes_Caliber"), config.CaliberSpec),
            new("gun", Strings.Get("ExpRes_Gun"), config.GunSpec),
            new("projectile", Strings.Get("ExpRes_Projectile"), config.ProjectileSpec),
            new("propellant", Strings.Get("ExpRes_Propellant"), config.PropellantSpec),
        ];
        Results = ExportResultsConfig.ResultKeys
            .Select(k => new ExportTick(k, Label(k), config.ResultValues.Contains(k))).ToList();
        _ladderAll = config.Ladder;
        _format = Math.Max(0, ExportResultsConfig.Formats.ToList().IndexOf(config.Format));
        _curves = config.Curves;
        _resolution = (int)Math.Clamp(Math.Round(config.Resolution * 100), 1, 100);
    }

    public IReadOnlyList<ExportTick> Specs { get; }
    public IReadOnlyList<ExportTick> Results { get; }

    public IReadOnlyList<string> Formats { get; } =
        [Strings.Get("ExpRes_Xml"), Strings.Get("ExpRes_Json"), Strings.Get("ExpRes_Csv"), Strings.Get("ExpRes_Ods")];

    [ObservableProperty, NotifyPropertyChangedFor(nameof(LadderActive))] bool _ladderAll;
    [ObservableProperty] int _format;
    [ObservableProperty] bool _curves;
    /// <summary>Curve resolution in percent of the computed points (1..100).</summary>
    [ObservableProperty] int _resolution;
    [ObservableProperty] bool _showAfter;

    /// <summary>The other radio: "Currently active load only".</summary>
    public bool LadderActive
    {
        get => !LadderAll;
        set => LadderAll = !value;
    }

    static string Label(string key) => key switch
    {
        "PeakPressure" => Strings.Get("Result_MaxPressure"),
        "BarrelTime" => Strings.Get("Result_MuzzleTime"),
        "BulletLeadTime" => Strings.Get("Result_Blt"),
        "OptimalBarrelTime" => Strings.Format("ExpRes_ObtTime", Strings.Format("Result_ObtTime", "")),   // GRT: label + " (Time)"
        "OptimalBarrelTimeNode" => Strings.Format("ExpRes_ObtNode", Strings.Format("Result_ObtTime", "")),
        "BurnRatio" => Strings.Get("Result_Burnt"),
        "BurnEfficiency" => Strings.Get("Result_Efficiency"),
        "IPSCFactor" => Strings.Get("Result_Ipsc"),
        "MIPFactor" => Strings.Get("Result_Mip"),
        "OutflowVelocity" => Strings.Get("Result_Outflow"),
        _ => Strings.Get("Result_" + key),
    };

    bool Spec(string key) => Specs.First(s => s.Key == key).Ticked;

    /// <summary>Export: the settings (kept for next time) and whether to open the file afterwards.</summary>
    public (ExportResultsConfig Config, bool ShowAfter) Accept() => (ExportResultsConfig.Valid(new ExportResultsConfig(
        Results.Where(r => r.Ticked).Select(r => r.Key).ToList(),
        Spec("caliber"), Spec("gun"), Spec("projectile"), Spec("propellant"),
        LadderAll, ExportResultsConfig.Formats[Math.Clamp(Format, 0, ExportResultsConfig.Formats.Count - 1)],
        Curves, Math.Clamp(Resolution, 1, 100) / 100.0)), ShowAfter);
}
