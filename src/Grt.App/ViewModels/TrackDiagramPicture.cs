// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>What a LabRadar series' tracking diagram draws: every shot's tracking points (ms, m/s, m), the highlighted
/// shot (−1 none), the display velocity unit and the series' MenuValue and MenuUnit (the marker, the distance unit).
/// Equal by content, so a table rebuild with the same data keeps its rows.</summary>
public sealed record TrackDiagramPicture(IReadOnlyList<IReadOnlyList<TrackPoint>> Tracks, int Highlight, UnitDef Velocity,
    string MenuValue, string MenuUnit)
{
    /// <summary>A series' picture; <paramref name="highlight"/> is a shot index, −1 none.</summary>
    public static TrackDiagramPicture Of(Charge c, int highlight, UnitDef velocity) =>
        new(c.Shots.Select(s => s.Track).ToList(), highlight, velocity, c.MenuValue, c.MenuUnit);

    /// <summary>GRT's menuunit: the distance unit a series' tracks are shown in.</summary>
    public static (string Symbol, double Metres) RangeOf(string menuUnit) => menuUnit == "yard" ? ("yd", Grt.Engine.Units.Yard) : ("m", 1);

    public (string Symbol, double Metres) Range => RangeOf(MenuUnit);

    public bool Equals(TrackDiagramPicture? other) =>
        other is not null && Highlight == other.Highlight && Velocity == other.Velocity && MenuValue == other.MenuValue
        && MenuUnit == other.MenuUnit && Tracks.Count == other.Tracks.Count
        && Tracks.Zip(other.Tracks).All(t => t.First.SequenceEqual(t.Second));

    public override int GetHashCode() => HashCode.Combine(Highlight, Velocity, MenuValue, MenuUnit, Tracks.Sum(t => t.Count));
}
