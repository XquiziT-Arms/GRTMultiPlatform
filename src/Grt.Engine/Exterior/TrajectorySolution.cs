// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
// Ported from the author's own MIT-licensed strelok ballistics-core.

namespace Grt.Engine.Exterior;

/// <summary>One sampled point of the firing solution at a given range.</summary>
/// <param name="RangeM">Downrange distance, m.</param>
/// <param name="DropM">Height relative to the line of sight, m (negative = below).</param>
/// <param name="WindM">Lateral offset, m (positive = right).</param>
/// <param name="Velocity">Speed, m/s.</param>
/// <param name="EnergyJ">Kinetic energy, J.</param>
/// <param name="TimeOfFlight">s.</param>
/// <param name="ElevationMil">Come-up hold, mrad (positive = up).</param>
/// <param name="WindageMil">Windage correction, mrad (positive = right).</param>
/// <param name="SpinDriftM">Lateral spin-drift contribution, m (+right).</param>
/// <param name="AeroJumpM">Vertical aero-jump contribution, m (+up).</param>
/// <param name="LeadMil">Full-value crossing lead, mrad (+right).</param>
public sealed record TrajectoryRow(
    double RangeM,
    double DropM,
    double WindM,
    double Velocity,
    double Mach,
    double EnergyJ,
    double TimeOfFlight,
    double ElevationMil,
    double ElevationMoa,
    double WindageMil,
    double WindageMoa,
    bool Supersonic,
    double SpinDriftM = 0.0,
    double AeroJumpM = 0.0,
    double LeadMil = 0.0,
    double LeadMoa = 0.0);

/// <summary>Zero angle (rad, bore above line of sight) and the sampled rows.</summary>
public sealed record TrajectorySolution(double ZeroAngleRad, IReadOnlyList<TrajectoryRow> Rows);
