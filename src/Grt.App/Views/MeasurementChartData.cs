// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia;
using Grt.App.ViewModels;
using Grt.Core;

namespace Grt.App.Views;

/// <summary>GRT's "Export chart data.. (JSON)": the chart's data as its renderer keeps it (GetMSMTChartData), every value
/// a string. Per axis (c charge, v velocity, p pressure) the unit, format, window min/max, division, span, cells and
/// pixels per unit; colors; v/p visibility and the v~p flag; one curve with each charge's active flag, mass and
/// averages, and its shots. Always the charges' view, as drawn at <paramref name="size"/> (a charge's own view exports
/// the charges too). GRT pads each charge's ashots to the load's total shot count; here it has one flag per shot.</summary>
public static class MeasurementChartData
{
    public static string Json(MeasurementChartPicture picture, Size size, ChartZoom? zoom = null)
    {
        var p = picture with { Focus = -1 };
        var l = MeasurementChartLayout.Of(p, size, zoom);
        var charges = p.Charges.Where(c => c.MassKg > 0 && c.Shots.Count > 0).ToList();
        double V(double ms) => ms > 0 ? p.Velocity.FromBase(ms) : 0;
        double P(double bar) => bar > 0 ? p.Pressure.FromBase(bar) : 0;
        double C(ChartCharge c) => p.Mass.FromBase(c.MassKg);

        var j = new JsonObject
        {
            ["vunit"] = p.Velocity.Symbol,
            ["punit"] = p.Pressure.Symbol,
            ["vform"] = "-#.0",
            ["pform"] = Form(p.Pressure.Decimals),
            ["cunit"] = p.Mass.Symbol,
            ["cform"] = Form(p.Mass.Decimals),
        };
        var axes = new[] { ('c', l.X, l.Plot.Width), ('v', l.Velocity, l.Plot.Height), ('p', l.Pressure, l.Plot.Height) };
        // GRT's key order: cmin vmin pmin, cmax vmax pmax, … (an axis the mode hides is all 0, one cell)
        var fields = new (string Name, Func<MeasurementChartAxis, double> Of)[]
        {
            ("min", a => a.Min), ("max", a => a.Max), ("div", a => a.Step), ("diff", a => a.Max - a.Min),
        };
        foreach (var (name, of) in fields)
            foreach (var (k, a, _) in axes) j[$"{k}{name}"] = S(a is null ? 0 : of(a));
        foreach (var (k, a, _) in axes) j[$"{k}cells"] = S(a is null ? 1 : Math.Max(1, Math.Round((a.Max - a.Min) / a.Step)));
        j["ccolor"] = ViewLook.Current.Colours.Hex("color_diagram_force");
        j["vcolor"] = ViewLook.Current.Colours.Hex("color_diagram_velocity");
        j["pcolor"] = ViewLook.Current.Colours.Hex("color_diagram_pressure");
        foreach (var (k, a, px) in axes) j[$"{k}ratio"] = S(a is null || a.Max <= a.Min ? 0 : px / (a.Max - a.Min));
        j["visiblev"] = B(p.Mode != ChartMode.P);
        j["visiblep"] = B(p.Mode != ChartMode.V);
        j["title"] = p.Title;
        j["cshotsDistributed"] = B(p.Mode == ChartMode.VSpreadP);

        static double Avg(IEnumerable<double> v) => v.Where(x => x > 0).DefaultIfEmpty(0).Average();
        static double Min(IEnumerable<double> v) => v.Where(x => x > 0).DefaultIfEmpty(0).Min();
        static double Max(IEnumerable<double> v) => v.Where(x => x > 0).DefaultIfEmpty(0).Max();
        IEnumerable<Shot> Active(ChartCharge c) => c.Shots.Where(s => !s.Excluded);
        j["curves"] = new JsonArray(new JsonObject
        {
            ["aarray"] = Array(charges.Select(c => B(Active(c).Any()))),
            ["carray"] = Array(charges.Select(c => S(C(c)))),
            ["varray"] = Array(charges.Select(c => S(Avg(Active(c).Select(s => V(s.VelocityMs)))))),
            ["parray"] = Array(charges.Select(c => S(Avg(Active(c).Select(s => P(s.PressureBar)))))),
            ["cshots"] = new JsonArray(charges.Select(c => (JsonNode)new JsonObject
            {
                ["cvalue"] = S(C(c)),
                ["vmin"] = S(Min(Active(c).Select(s => V(s.VelocityMs)))),
                ["vmax"] = S(Max(Active(c).Select(s => V(s.VelocityMs)))),
                ["pmin"] = S(Min(Active(c).Select(s => P(s.PressureBar)))),
                ["pmax"] = S(Max(Active(c).Select(s => P(s.PressureBar)))),
                ["ashots"] = Array(c.Shots.Select(s => B(!s.Excluded))),
                ["vshots"] = Array(c.Shots.Select(s => S(V(s.VelocityMs)))),
                ["pshots"] = Array(c.Shots.Select(s => S(P(s.PressureBar)))),
            }).ToArray()),
        });
        return j.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    static string Form(int decimals) => decimals > 0 ? "-#." + new string('0', decimals) : "-#";
    static string S(double v) => v.ToString("R", CultureInfo.InvariantCulture);
    static string B(bool v) => v ? "true" : "false";
    static JsonArray Array(IEnumerable<string> values) => new(values.Select(v => (JsonNode)JsonValue.Create(v)).ToArray());
}
