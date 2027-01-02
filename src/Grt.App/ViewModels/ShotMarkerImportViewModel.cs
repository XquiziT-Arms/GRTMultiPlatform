// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.Core.Import.ShotMarker;

namespace Grt.App.ViewModels;

/// <summary>One string of the export: its name, date, distance, face, shots and firing point, and its tick.</summary>
public sealed partial class ShotMarkerStringRow(SmString s, bool tick) : ObservableObject
{
    public SmString String { get; } = s;

    [ObservableProperty] bool _tick = tick;

    public string Name => String.Name;
    public string Date => String.Timestamp.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    public string Distance => String.DistanceText;
    public string Face => String.FaceId;

    /// <summary>The record shots, then the sighters when there are any.</summary>
    public string Shots
    {
        get
        {
            int sighters = String.Shots.Count(sh => sh.IsSighter), record = String.Shots.Count - sighters;
            return sighters == 0 ? record.ToString(CultureInfo.CurrentCulture) : Strings.Format("ShotMarker_ShotsSighters", record, sighters);
        }
    }

    public string Point => String.FiringPoint is { } p ? ShotMarkerImportViewModel.PointWord(p) : "";

    /// <summary>The tick's spoken name: the whole row.</summary>
    public string Spoken => string.Join(", ", new[] { Name, Date, Distance, Face, Shots, Point }.Where(t => t.Length > 0));
}

/// <summary>A firing point of a shared frame, with its word as the device shows it.</summary>
public sealed record ShotMarkerPoint(string Code, string Word)
{
    public override string ToString() => Word;
}

/// <summary>Import ▸ ShotMarker: the export's strings, each with a tick, as the ShotMarker import plugin listed them. A
/// frame shared by several shooters offers "I shot from"; the strings of that point (and those of no point) are ticked,
/// the point first chosen being the one the device had selected when the export was made, else the first. Import adds
/// the ticked ones.</summary>
public sealed partial class ShotMarkerImportViewModel : ObservableObject
{
    public ShotMarkerImportViewModel(string file, IReadOnlyList<SmString> strings)
    {
        From = Strings.Format("BringBack_From", file);
        Points = [.. ShotMarkerImport.FiringPoints(strings).Select(c => new ShotMarkerPoint(c, PointWord(c)))];
        var mine = ShotMarkerImport.DefaultFiringPoint(strings);
        Rows = [.. strings.Select(s => new ShotMarkerStringRow(s, ShotMarkerImport.Ticked(s, mine)))];
        foreach (var r in Rows) r.PropertyChanged += (_, _) => OnPropertyChanged(nameof(CanImport));
        _selectedPoint = Points.FirstOrDefault(p => p.Code == mine);
    }

    public string From { get; }
    public IReadOnlyList<ShotMarkerStringRow> Rows { get; }
    public IReadOnlyList<ShotMarkerPoint> Points { get; }

    /// <summary>"I shot from" shows only for a frame shared by more than one shooter.</summary>
    public bool HasPoints => Points.Count > 1;

    /// <summary>Picking a firing point ticks its strings (and those of no point) and unticks the others.</summary>
    [ObservableProperty] ShotMarkerPoint? _selectedPoint;

    partial void OnSelectedPointChanged(ShotMarkerPoint? value)
    {
        foreach (var r in Rows) r.Tick = ShotMarkerImport.Ticked(r.String, value?.Code);
    }

    public bool CanImport => Rows.Any(r => r.Tick);
    public IReadOnlyList<SmString> Chosen => [.. Rows.Where(r => r.Tick).Select(r => r.String)];

    [RelayCommand]
    void All() { foreach (var r in Rows) r.Tick = true; }

    [RelayCommand]
    void None() { foreach (var r in Rows) r.Tick = false; }

    /// <summary>The device's word for a firing point code (Right, Middle, Left; One..Four), translated; an unknown code as
    /// it is.</summary>
    internal static string PointWord(string code) =>
        code is "R" or "M" or "L" or "A" or "B" or "C" or "D" ? Strings.Get("ShotMarker_Point" + code) : code;
}
