// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>GRT's "Assist - Initial Pressure".
/// The boxes are whole numbers in the document's pressure unit; Apply writes ps and gpressure.</summary>
public sealed partial class InitialPressureViewModel : ObservableObject
{
    static readonly CaliberKind[] Kinds = [CaliberKind.Pistol, CaliberKind.Rifle, CaliberKind.Shotgun];
    readonly FieldViewModel _ps;
    readonly FieldViewModel _gpressure;
    readonly UnitDef _unit;

    public InitialPressureViewModel(FieldViewModel ps, FieldViewModel gpressure, LoadDocument doc)
    {
        _ps = ps;
        _gpressure = gpressure;
        _unit = ps.DisplayUnit!;
        Unit = _unit.Symbol;
        // GRT shows the bullet's gpressure, which its open and every edit keep equal to ps: here that is ps
        BaseValueText = Shown(InitialPressureAssist.BaseValueBar(
            doc.GetNumber("caliber", "ps"), doc.GetVar("caliberfile", "ciptype")));
    }

    public string Unit { get; }
    public string BaseValueText { get; }
    public IReadOnlyList<string> Calibers { get; } = Kinds.Select(k => Strings.Get($"Assist_Ps_{k}")).ToList();
    public IReadOnlyList<string> Primers { get; } = [Strings.Get("Assist_Ps_Standard"), Strings.Get("Assist_Ps_Magnum")];

    [ObservableProperty] IReadOnlyList<string> _projectiles = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasCaliber))] int _caliberIndex = -1;
    [ObservableProperty] int _projectileIndex = -1;
    [ObservableProperty] int _primerIndex = -1;
    [ObservableProperty] string _projectileText = "";
    [ObservableProperty] string _primerText = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanApply))] string _resultText = "";
    [ObservableProperty] string? _error;

    public bool HasCaliber => CaliberIndex >= 0;
    CaliberKind? Kind => CaliberIndex >= 0 && CaliberIndex < Kinds.Length ? Kinds[CaliberIndex] : null;
    public bool CanApply => Result() is > 0;

    string Shown(double bar) => _unit.FromBase(bar).ToString("0", CultureInfo.InvariantCulture);

    double? Result() => FieldViewModel.TryParse(ResultText, out double v) ? v : null;

    partial void OnCaliberIndexChanged(int value)
    {
        Projectiles = Kind is { } k
            ? InitialPressureAssist.Projectiles(k).Select((_, i) => Strings.Get($"Assist_Ps_{k}{i}")).ToList()
            : [];
        ProjectileIndex = -1;
        ProjectileText = "";
        FillPrimer();   // Magnum depends on the caliber
    }

    partial void OnProjectileIndexChanged(int value)
    {
        if (Kind is { } k && value >= 0 && value < Projectiles.Count)
            ProjectileText = Shown(InitialPressureAssist.Projectiles(k)[value].Bar);
    }

    partial void OnPrimerIndexChanged(int value) => FillPrimer();

    void FillPrimer()
    {
        if (Kind is { } k && PrimerIndex is 0 or 1) PrimerText = Shown(InitialPressureAssist.PrimerBar(k, PrimerIndex == 1));
    }

    partial void OnProjectileTextChanged(string value) => Calculate();
    partial void OnPrimerTextChanged(string value) => Calculate();

    /// <summary>GRT's Calculate: round(projectile + primer); an empty box is 0, a non-number empties the result.</summary>
    void Calculate() =>
        ResultText = Part(ProjectileText) is { } a && Part(PrimerText) is { } b
            ? Math.Round(a + b, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture)
            : "";

    static double? Part(string text) =>
        text.Trim().Length == 0 ? 0 : FieldViewModel.TryParse(text, out double v) ? v : null;

    /// <summary>Writes the result into ps and gpressure. False (window stays open) when the result is not &gt; 0 or
    /// the document refused a write (Error set).</summary>
    public bool Apply()
    {
        if (Result() is not { } shown || shown <= 0) return false;
        using var step = _ps.UndoStep();
        double bar = _unit.ToBase(shown);
        foreach (var f in new[] { _ps, _gpressure })
        {
            f.SetBase(bar);
            if (f.IsInvalid) { Error = f.Problem; return false; }
        }
        return true;
    }
}
