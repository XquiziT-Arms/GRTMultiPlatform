// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>GRT's chart modes: v:p, v~p (shots spread side by side), v only, p only.</summary>
public enum ChartMode { VP, VSpreadP, V, P }

/// <summary>A charge on the chart: its position in the tab, mass (kg) and shots (m/s, bar).</summary>
public sealed record ChartCharge(int Index, double MassKg, IReadOnlyList<Shot> Shots);

/// <summary>What the Measurement chart draws, in the document's display units. Focus is a charge index, −1 none.</summary>
public sealed record MeasurementChartPicture(string Title, IReadOnlyList<ChartCharge> Charges, ChartMode Mode, int Focus,
    UnitDef Velocity, UnitDef Pressure, UnitDef Mass);

/// <summary>A button above the chart: a mode (Value = (int)ChartMode) or a charge (Value = its index).</summary>
public sealed record ChartButton(int Value, string Label, bool IsSelected);
