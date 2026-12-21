// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>Extras ▸ Black Powder Calculator (GRT's SpCalcWin): formula, powder, barrel
/// length (in), bullet weight (gr), bullet type and powder charge (gr), as GRT has them; every change recalculates
/// the muzzle velocity. Ours: a bore diameter (in), which adds the muzzle velocity and peak pressure of Kolbe's
/// numerical model (BNP1). One per app, kept in the session.</summary>
public sealed partial class BlackPowderViewModel : ObservableObject
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly BlackPowderFormula[] FormulaOrder = [BlackPowderFormula.MuzzleLoader, BlackPowderFormula.Cartridge];
    static readonly BlackPowderBullet[] BulletOrder = [BlackPowderBullet.RoundBall, BlackPowderBullet.RoundNose, BlackPowderBullet.Minie];

    /// <summary>Kolbe's model waits this long after the last change, so typing does not start a run per keystroke.</summary>
    public static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(150);

    bool _loading;
    int _kolbeRun;
    CancellationTokenSource? _kolbeCts;

    public BlackPowderViewModel(BlackPowderState? state) => Load(state);

    /// <summary>The pending Kolbe run (completed when none is pending); the window stays responsive meanwhile.</summary>
    public Task KolbeTask { get; private set; } = Task.CompletedTask;

    /// <summary>Last session's inputs (missing or bad → GRT's defaults: Muzzle loader, nothing else set); a number
    /// that is 0 shows an empty field.</summary>
    public void Load(BlackPowderState? state)
    {
        var s = (state ?? BlackPowderState.Default).Checked();
        _loading = true;
        try
        {
            FormulaIndex = Array.IndexOf(FormulaOrder, s.FormulaValue);
            PowderIndex = BlackPowderCalculator.Powders.ToList().FindIndex(p => p.Name == s.Powder);
            BulletTypeIndex = s.BulletValue is { } b ? Array.IndexOf(BulletOrder, b) : -1;
            BarrelLengthText = Text(s.BarrelLength);
            BulletWeightText = Text(s.BulletWeight);
            PowderChargeText = Text(s.PowderCharge);
            BoreDiameterText = Text(s.BoreDiameter);
        }
        finally { _loading = false; }
        Calculate();
    }

    static string Text(double v) => v > 0 ? v.ToString("0.###############", Inv) : "";

    public IReadOnlyList<string> Formulas { get; } = [Strings.Get("BlackPowder_MuzzleLoader"), Strings.Get("BlackPowder_Cartridge")];
    public IReadOnlyList<string> Powders { get; } = BlackPowderCalculator.Powders.Select(p => p.Name).ToList();
    public IReadOnlyList<string> BulletTypes { get; } =
        [Strings.Get("BlackPowder_RoundBall"), Strings.Get("BlackPowder_RoundNose"), Strings.Get("BlackPowder_Minie")];

    [ObservableProperty] int _formulaIndex;
    [ObservableProperty] int _powderIndex = -1;
    [ObservableProperty] int _bulletTypeIndex = -1;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(BarrelLengthValid))] string _barrelLengthText = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(BulletWeightValid))] string _bulletWeightText = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PowderChargeValid))] string _powderChargeText = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(BoreDiameterValid)), NotifyPropertyChangedFor(nameof(NeedsBore))]
    string _boreDiameterText = "";

    /// <summary>GRT's result label "m/s (ft/s)"; empty while an input is missing.</summary>
    [ObservableProperty] string _resultText = "";

    /// <summary>Kolbe's model "m/s (ft/s), peak bar (psi)"; empty while an input or the bore is missing.</summary>
    [ObservableProperty] string _kolbeText = "";

    /// <summary>Kolbe's run for the graphs window (BNP1: pressure over time and travel, velocity over travel); null
    /// while there is no Kolbe result.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasKolbe))] IReadOnlyList<Grt.Engine.BlackPowderPoint>? _kolbeTrace;

    /// <summary>The hint that Kolbe's model runs once a bore diameter is filled in; on while there is
    /// none (empty or not a number above zero).</summary>
    public bool NeedsBore => Num(BoreDiameterText) <= 0;

    /// <summary>The Graphs button: on while Kolbe's model has a result.</summary>
    public bool HasKolbe => KolbeTrace != null;

    /// <summary>The app's units (View ▸ Metric / Imperial) for the graphs' axes; the main window sets it.</summary>
    public Func<UnitSet> Units { get; set; } = () => UnitSet.Metric;

    /// <summary>A field is marked when it holds something that is not a number above zero (empty is just not set).</summary>
    public bool BarrelLengthValid => Valid(BarrelLengthText);
    public bool BulletWeightValid => Valid(BulletWeightText);
    public bool PowderChargeValid => Valid(PowderChargeText);
    public bool BoreDiameterValid => Valid(BoreDiameterText);

    static bool Valid(string text) => text.Trim().Length == 0 || Num(text) > 0;

    /// <summary>GRT's ',' for '.'; anything that is not a number above zero counts as 0, as GRT stores it.</summary>
    static double Num(string text) => FieldViewModel.TryParse(text, out double v) && v > 0 ? v : 0;

    BlackPowderFormula Formula => FormulaIndex >= 0 && FormulaIndex < FormulaOrder.Length ? FormulaOrder[FormulaIndex] : BlackPowderFormula.MuzzleLoader;
    BlackPowder? Powder => PowderIndex >= 0 && PowderIndex < BlackPowderCalculator.Powders.Count ? BlackPowderCalculator.Powders[PowderIndex] : null;
    BlackPowderBullet? Bullet => BulletTypeIndex >= 0 && BulletTypeIndex < BulletOrder.Length ? BulletOrder[BulletTypeIndex] : null;

    public BlackPowderState State => new(Formula.ToString(), Powder?.Name ?? "", Bullet?.ToString() ?? "",
        Num(BarrelLengthText), Num(BulletWeightText), Num(PowderChargeText), Num(BoreDiameterText));

    partial void OnFormulaIndexChanged(int value) => Calculate();
    partial void OnPowderIndexChanged(int value) => Calculate();
    partial void OnBulletTypeIndexChanged(int value) => Calculate();
    partial void OnBarrelLengthTextChanged(string value) => Calculate();
    partial void OnBulletWeightTextChanged(string value) => Calculate();
    partial void OnPowderChargeTextChanged(string value) => Calculate();
    partial void OnBoreDiameterTextChanged(string value) => Calculate();

    /// <summary>SpCalcWin.Calculate: the velocity from the inputs, nothing while one is missing.</summary>
    void Calculate()
    {
        if (_loading) return;
        double? v = BlackPowderCalculator.Velocity(Formula, Powder?.P ?? 0, Num(BarrelLengthText), Num(BulletWeightText),
            Bullet, Num(PowderChargeText));
        if (v is { } fps)
        {
            var (mps, f) = BlackPowderCalculator.Rounded(fps);
            ResultText = Strings.Format("BlackPowder_Velocity", mps.ToString(Inv), f.ToString(Inv));
        }
        else ResultText = "";
        StartKolbe();
        OnPropertyChanged(nameof(State));
    }

    /// <summary>Kolbe's model is a long numerical run (up to 250 000 steps when the bullet stalls): it runs off the
    /// UI thread after a short pause, and only the latest inputs' result is shown.</summary>
    void StartKolbe()
    {
        _kolbeCts?.Cancel();
        int run = ++_kolbeRun;
        double bore = Num(BoreDiameterText), barrel = Num(BarrelLengthText), bullet = Num(BulletWeightText), charge = Num(PowderChargeText);
        if (Powder is not { } powder || bore <= 0 || barrel <= 0 || bullet <= 0 || charge <= 0)
        {
            KolbeText = "";
            KolbeTrace = null;
            KolbeTask = Task.CompletedTask;
            return;
        }
        var cts = _kolbeCts = new CancellationTokenSource();
        KolbeTask = KolbeAsync(run, powder, bore, barrel, bullet, charge, cts.Token);
    }

    async Task KolbeAsync(int run, BlackPowder powder, double bore, double barrel, double bullet, double charge, CancellationToken ct)
    {
        try { await Task.Delay(Debounce, ct); }
        catch (OperationCanceledException) { return; }
        var k = await Task.Run(() => BlackPowderCalculator.Kolbe(powder, bore, barrel, bullet, charge), CancellationToken.None);
        if (run != _kolbeRun) return;   // newer inputs since; their run shows its own result
        if (k is { } r)
        {
            var (mps, f) = BlackPowderCalculator.Rounded(r.Fps);
            double bar = Math.Round(r.Psi * Grt.Engine.Units.BarPerPsi, MidpointRounding.AwayFromZero);
            double psi = Math.Round(r.Psi, MidpointRounding.AwayFromZero);
            KolbeText = Strings.Format("BlackPowder_Kolbe", mps.ToString(Inv), f.ToString(Inv), bar.ToString(Inv), psi.ToString(Inv));
            KolbeTrace = r.Trace;
        }
        else
        {
            KolbeText = "";
            KolbeTrace = null;
        }
    }
}
