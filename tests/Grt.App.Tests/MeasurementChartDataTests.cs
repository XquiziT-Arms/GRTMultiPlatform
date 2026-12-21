// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text.Json.Nodes;
using Avalonia;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

[Collection("IconSet")]   // drawn in the app-wide ViewLook colours
public class MeasurementChartDataTests
{
    static readonly Size Size = new(520, 370);

    static MeasurementChartPicture Picture(ChartMode mode = ChartMode.VP, int focus = -1) =>
        new("Ladder", [new(0, 0.0026, [new("", 800, 3000, ""), new("", 820, 3200, ""), new("", 900, 0, "", Excluded: true)]),
                       new(1, 0.0027, [new("", 830, 0, ""), new("", 850, 0, "")])],
            mode, focus, UnitCatalog.MetrePerSecond, UnitCatalog.Bar, UnitCatalog.Gram);

    static JsonObject Json(MeasurementChartPicture p) => JsonNode.Parse(MeasurementChartData.Json(p, Size))!.AsObject();
    static double N(JsonNode? n) => double.Parse(n!.GetValue<string>(), CultureInfo.InvariantCulture);

    [Fact]
    public void TopLevel_UnitsAxesColoursAndFlags_AllStrings_AsGrt()
    {
        var j = Json(Picture());
        Assert.Equal("m/s", (string?)j["vunit"]);
        Assert.Equal("bar", (string?)j["punit"]);
        Assert.Equal("g", (string?)j["cunit"]);
        Assert.Equal(PresetColours.DefaultDark.Hex("color_diagram_velocity"), (string?)j["vcolor"]);
        Assert.Equal(PresetColours.DefaultDark.Hex("color_diagram_pressure"), (string?)j["pcolor"]);
        Assert.Equal(PresetColours.DefaultDark.Hex("color_diagram_force"), (string?)j["ccolor"]);
        Assert.Equal("Ladder", (string?)j["title"]);
        Assert.Equal("true", (string?)j["visiblev"]);
        Assert.Equal("true", (string?)j["visiblep"]);
        Assert.Equal("false", (string?)j["cshotsDistributed"]);
        Assert.All(j.Where(kv => kv.Key != "curves"), kv => Assert.Equal(System.Text.Json.JsonValueKind.String, kv.Value!.GetValueKind()));

        var l = MeasurementChartLayout.Of(Picture(), Size);
        Assert.Equal(l.X!.Min, N(j["cmin"]), 9);
        Assert.Equal(l.X.Max, N(j["cmax"]), 9);
        Assert.Equal(l.X.Step, N(j["cdiv"]), 9);
        Assert.Equal(l.X.Max - l.X.Min, N(j["cdiff"]), 9);
        Assert.Equal(Math.Round((l.X.Max - l.X.Min) / l.X.Step), N(j["ccells"]));
        Assert.Equal(l.Plot.Width / (l.X.Max - l.X.Min), N(j["cratio"]), 9);   // pixels per unit
        Assert.Equal(l.Plot.Height / (l.Velocity!.Max - l.Velocity.Min), N(j["vratio"]), 9);
        Assert.Equal(l.Pressure!.Min, N(j["pmin"]), 9);
    }

    [Fact]
    public void Curve_PerCharge_AveragesOfActiveShots_PerShotValues()
    {
        var c = Json(Picture())["curves"]!.AsArray().Single()!;
        Assert.Equal(["true", "true"], c["aarray"]!.AsArray().Select(n => (string)n!));
        Assert.Equal(2.6, N(c["carray"]![0]), 9);
        Assert.Equal(810, N(c["varray"]![0]), 9);   // the excluded 900 left out
        Assert.Equal(3100, N(c["parray"]![0]), 9);
        Assert.Equal(0, N(c["parray"]![1]));
        var s = c["cshots"]![0]!;
        Assert.Equal(2.6, N(s["cvalue"]), 9);
        Assert.Equal(800, N(s["vmin"]));
        Assert.Equal(820, N(s["vmax"]));
        Assert.Equal(3200, N(s["pmax"]));
        Assert.Equal(["true", "true", "false"], s["ashots"]!.AsArray().Select(n => (string)n!));
        Assert.Equal([800.0, 820, 900], s["vshots"]!.AsArray().Select(N));
        Assert.Equal([0.0, 0], c["cshots"]![1]!["pshots"]!.AsArray().Select(N));
        Assert.Equal(0, N(c["cshots"]![1]!["pmin"]));
    }

    [Fact]
    public void Modes_SetTheFlags_AChargesViewStillExportsTheCharges()
    {
        Assert.Equal("false", (string?)Json(Picture(ChartMode.V))["visiblep"]);
        Assert.Equal("false", (string?)Json(Picture(ChartMode.P))["visiblev"]);
        Assert.Equal("true", (string?)Json(Picture(ChartMode.VSpreadP))["cshotsDistributed"]);
        var v = Json(Picture(ChartMode.V));
        Assert.Equal(0, N(v["pratio"]));
        Assert.Equal(1, N(v["pcells"]));
        Assert.Equal(2, Json(Picture(focus: 1))["curves"]![0]!["cshots"]!.AsArray().Count);
    }
}
