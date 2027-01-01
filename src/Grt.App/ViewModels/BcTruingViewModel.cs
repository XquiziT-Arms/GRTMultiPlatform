// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.Core;
using Ext = Grt.Engine.Exterior;

namespace Grt.App.ViewModels;

/// <summary>One line of the truing table: a distance and the speed or drop measured there (as typed), and what the
/// trued BC's flight gives there.</summary>
public sealed partial class BcTruingLine(Action changed) : ObservableObject
{
    [ObservableProperty] string _range = "";
    [ObservableProperty] string _value = "";
    [ObservableProperty] string _calculated = "";

    partial void OnRangeChanged(string value) => changed();
    partial void OnValueChanged(string value) => changed();

    internal bool Empty => string.IsNullOrWhiteSpace(Range) && string.IsNullOrWhiteSpace(Value);
}

/// <summary>A drop unit offered in the truing window.</summary>
public sealed record BcTruingDropUnit(Ext.TruingDropUnit Unit, string Text, string Label)
{
    public override string ToString() => Text;
}

/// <summary>Ballistic calculator ▸ True the BC… (modal): the G1 or G7 BC that makes the calculator's flight (its muzzle
/// speed, rifle, air and wind as they are now) match speeds measured at two or more distances, or drops measured past the
/// zero range (<see cref="Ext.BcTruing"/>). Keep in load hands <see cref="Result"/> back to the calculator, which keeps it
/// in the load as its trued BC (never in place of the projectile's own BC) and, with <see cref="AddToUserDb"/>, adds a
/// copy of the bullet with it to the user's projectiles.</summary>
public sealed partial class BcTruingViewModel : ObservableObject
{
    public const int LineCount = 6;
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    readonly Func<Ext.ShotInputs?> _shot;
    readonly double _g1, _g7;

    /// <param name="shot">The calculator's shot as it is now; null when its inputs can't be flown.</param>
    /// <param name="g7">The model the calculator flies now.</param>
    /// <param name="databaseG1">The load's own G1 BC (0 when none), shown beside the trued one.</param>
    /// <param name="databaseG7">The load's own G7 BC (0 when none).</param>
    /// <param name="rangeUnit">The distances' unit (the calculator's zero range unit).</param>
    /// <param name="speedUnit">The speeds' unit (the calculator's muzzle velocity unit).</param>
    /// <param name="bullet">The load's bullet, named in the window's heading.</param>
    /// <param name="canAddToUserDb">Keep in load can also add the bullet to the user's projectiles.</param>
    public BcTruingViewModel(Func<Ext.ShotInputs?> shot, bool g7, double databaseG1, double databaseG7, UnitDef rangeUnit,
        UnitDef speedUnit, string bullet, bool canAddToUserDb)
    {
        (_shot, _useG7, _g1, _g7) = (shot, g7, databaseG1, databaseG7);
        RangeUnit = rangeUnit;
        SpeedUnit = speedUnit;
        Bullet = bullet;
        CanAddToUserDb = canAddToUserDb;
        Lines = [.. Enumerable.Range(0, LineCount).Select(_ => new BcTruingLine(Changed))];
        DropUnits =
        [
            new(Ext.TruingDropUnit.Moa, Strings.Get("BcTruing_DropMoa"), "MOA"),
            new(Ext.TruingDropUnit.Mil, Strings.Get("BcTruing_DropMil"), "mil"),
            new(Ext.TruingDropUnit.Inch, Strings.Get("BcTruing_DropInch"), "in"),
            new(Ext.TruingDropUnit.Cm, Strings.Get("BcTruing_DropCm"), "cm"),
        ];
        _dropUnit = DropUnits[0];
        CalculateCommand = new AsyncRelayCommand(CalculateAsync);
    }

    public string Bullet { get; }
    public UnitDef RangeUnit { get; }
    public UnitDef SpeedUnit { get; }
    public bool CanAddToUserDb { get; }
    public IReadOnlyList<BcTruingLine> Lines { get; }
    public IReadOnlyList<BcTruingDropUnit> DropUnits { get; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(UseDrops), nameof(ValueHeader), nameof(Hint))] bool _useSpeeds = true;
    public bool UseDrops { get => !UseSpeeds; set => UseSpeeds = !value; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(UseG1))] bool _useG7;
    public bool UseG1 { get => !UseG7; set => UseG7 = !value; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(ValueHeader))] BcTruingDropUnit _dropUnit;

    [ObservableProperty] bool _addToUserDb;

    /// <summary>The found BC line, the load's own BC beside it and what is left over; empty until one is found.</summary>
    [ObservableProperty] string _resultText = "";
    /// <summary>Why no BC was found; empty when none is.</summary>
    [ObservableProperty] string _message = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanKeep))] TruedBc? _result;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanKeep))] bool _busy;

    public bool CanKeep => Result != null && !Busy;

    public string RangeHeader => Strings.Format("BcTruing_Distance", RangeUnit.Label);
    public string ValueHeader => UseSpeeds ? Strings.Format("BcTruing_Speed", SpeedUnit.Label) : Strings.Format("BcTruing_Drop", DropUnit.Label);
    public string Hint => Strings.Get(UseSpeeds ? "BcTruing_HintSpeeds" : "BcTruing_HintDrops");

    public IAsyncRelayCommand CalculateCommand { get; }

    /// <summary>A change of the method, model, unit or a number: the found BC no longer goes with what is shown.</summary>
    void Changed()
    {
        if (Busy) return;
        Result = null;
        ResultText = "";
        Message = "";
        foreach (var l in Lines) l.Calculated = "";
    }

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(UseSpeeds) or nameof(UseG7) or nameof(DropUnit)) Changed();
    }

    /// <summary>The filled lines as points in SI (index = line), or the message for the first line that can't be used.</summary>
    (List<(int Line, Ext.TruingPoint Point)>? Points, string? Problem) Read()
    {
        var points = new List<(int, Ext.TruingPoint)>();
        for (int i = 0; i < Lines.Count; i++)
        {
            var l = Lines[i];
            if (l.Empty) continue;
            if (!FieldViewModel.TryParse(l.Range, out var r) || !FieldViewModel.TryParse(l.Value, out var v))
                return (null, Strings.Format("BcTruing_Incomplete", i + 1));
            double value = UseSpeeds ? SpeedUnit.ToBase(v) : Ext.BcTruing.DropToBase(v, DropUnit.Unit);
            points.Add((i, new Ext.TruingPoint(RangeUnit.ToBase(r), value)));
        }
        return (points, null);
    }

    async Task CalculateAsync()
    {
        Changed();
        var (read, problem) = Read();
        if (read == null) { Message = problem!; return; }
        if (_shot() is not { } shot) { Message = Strings.Get("BcTruing_ShotInvalid"); return; }
        bool speeds = UseSpeeds, g7 = UseG7;
        var unit = DropUnit.Unit;
        var points = read.Select(p => p.Point).ToList();
        Busy = true;
        Ext.TruingOutcome outcome;
        try
        {
            outcome = await Task.Run(() => speeds
                ? Ext.BcTruing.FromSpeeds(shot, g7, points)
                : Ext.BcTruing.FromDrops(shot, g7, points, Ext.BcTruing.Angular(unit)));
        }
        finally { Busy = false; }
        if (outcome.Result is not { } r)
        {
            int line = outcome.Point >= 0 && outcome.Point < read.Count ? read[outcome.Point].Line + 1 : 0;
            Message = outcome.Problem switch
            {
                Ext.TruingProblem.TooFew => Strings.Get(speeds ? "BcTruing_TooFewSpeeds" : "BcTruing_TooFewDrops"),
                Ext.TruingProblem.BadPoint => Strings.Format("BcTruing_BadPoint", line),
                Ext.TruingProblem.SameRange => Strings.Format("BcTruing_SameRange", line),
                Ext.TruingProblem.NotSlower => Strings.Format("BcTruing_NotSlower", line),
                Ext.TruingProblem.InsideZero => Strings.Format("BcTruing_InsideZero", line, Show(RangeUnit.FromBase(shot.ZeroRange), 0) + " " + RangeUnit.Label),
                Ext.TruingProblem.NotBelow => Strings.Format("BcTruing_NotBelow", line),
                _ => Strings.Format("BcTruing_NoSolution", line, Show(Ext.BcTruing.MinBc, 2), Show(Ext.BcTruing.MaxBc, 1)),
            };
            return;
        }
        for (int j = 0; j < read.Count; j++)
            Lines[read[j].Line].Calculated = speeds
                ? Show(SpeedUnit.FromBase(r.Fitted[j]), SpeedUnit.Decimals)
                : Show(Ext.BcTruing.DropFromBase(r.Fitted[j], unit), 2);
        var model = g7 ? "G7" : "G1";
        var lines = new List<string> { Strings.Format("BcTruing_Result", model, Bc(r.Bc)) };
        double database = g7 ? _g7 : _g1;
        if (database > 0)
            lines.Add(Strings.Format("BcTruing_Database", model, Bc(database),
                ((r.Bc / database - 1) * 100).ToString("+0.0;-0.0;0.0", Inv) + " %"));
        if (read.Count > (speeds ? 2 : 1))
            lines.Add(Strings.Format("BcTruing_Rms", speeds
                ? Show(SpeedUnit.FromBase(r.Rms), SpeedUnit.Decimals) + " " + SpeedUnit.Label
                : Show(Ext.BcTruing.DropFromBase(r.Rms, unit), 2) + " " + DropUnit.Label));
        ResultText = string.Join("\n", lines);
        Result = new TruedBc(Math.Round(r.Bc, 4), g7, speeds ? LoadTruedBc.Speeds : LoadTruedBc.Drops,
            DateTime.Now.ToString("yyyy-MM-dd", Inv));
    }

    /// <summary>A BC as the calculator's boxes show one.</summary>
    internal static string Bc(double bc) => bc.ToString("0.000#", Inv);

    static string Show(double v, int decimals) => v.ToString(decimals <= 0 ? "0" : "0." + new string('0', decimals), Inv);
}
