// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text.RegularExpressions;
using Xunit;

namespace Grt.App.Tests;

public class StringsTests
{
    [Fact]
    public void Get_ReturnsEnglishText() => Assert.Equal("GRTMultiPlatform", Strings.Get("AppTitle"));

    [Fact]
    public void Get_MissingKey_Throws() => Assert.Throws<KeyNotFoundException>(() => Strings.Get("NoSuchKey"));

    /// <summary>Every {l:Str Key} in any .axaml names an existing string, so a typo fails here, not at runtime.</summary>
    [Fact]
    public void EveryXamlKey_Exists()
    {
        var src = Path.Combine(Samples.Root, "src", "Grt.App");
        var keys = Directory.GetFiles(src, "*.axaml", SearchOption.AllDirectories)
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"\{l:Str (\w+)\}").Select(m => m.Groups[1].Value))
            .Distinct().ToList();
        Assert.NotEmpty(keys);
        foreach (var k in keys) Strings.Get(k);
    }

    /// <summary>Labels as GRT's own input panels show them (doku/en/media/inputfield-*.png, GRT's en.mo).</summary>
    [Theory]
    [InlineData("caliber_Dz", "Barrel ∅ (grooves)")]
    [InlineData("caliber_pMaxZul", "Max. allowed pressure")]
    [InlineData("caliber_Aeff", "Effective cross-section")]
    [InlineData("caliber_oal", "Cartridge length")]
    [InlineData("caliber_ps", "Initial pressure")]
    [InlineData("gun_gjump", "Primer impulse jump")]   // GRT's "Bullet Jump"
    [InlineData("projectile_Dbul", "Projectile ∅")]
    [InlineData("projectile_mp", "Projectile mass")]
    [InlineData("projectile_glen", "Projectile length")]
    [InlineData("projectile_gdepth", "Seating depth")]
    [InlineData("projectile_gTailType", "Tail type")]
    [InlineData("projectile_gfriction", "Bullet resistance")]
    [InlineData("projectile_gpressure", "Initial pressure")]
    [InlineData("projectile_g1bc", "G1 BC")]
    [InlineData("propellant_Qex", "Heat of explosion per mass (Qex)")]
    [InlineData("propellant_k", "Isentropic exponent (k)")]
    [InlineData("propellant_Ba", "Combustion coefficient (Ba)")]
    [InlineData("propellant_a0", "Burn progression factor (a0)")]
    [InlineData("propellant_z1", "Transition limit (z1)")]
    [InlineData("propellant_pc", "Material density (Pc)")]
    [InlineData("propellant_pcd", "Bulk density (Pcd)(Effective)")]
    [InlineData("propellant_pt", "Powder temperature (Pt)")]
    [InlineData("propellant_tcc", "Cold temp. coefficient (tcc)")]
    [InlineData("propellant_mc", "Powder mass (mc)")]
    [InlineData("propellant_laddermc", "Step size")]
    public void FieldLabels_MatchGrt(string field, string label) => Assert.Equal(label, Strings.Get("Field_" + field));

    /// <summary>GRT's GasLeakageWin captions (en.mo; accelerators dropped, the delete confirmation is ours).</summary>
    [Theory]
    [InlineData("Cmd_GasLeakageEdit", "Gas leaks (pressure loss)…")]   // The grid row's wording
    [InlineData("Leak_Understood", "Read & understood")]
    [InlineData("Leak_Next", "Next")]
    [InlineData("Leak_ShowInfo", "Show info")]
    [InlineData("Leak_Add", "Add")]
    [InlineData("Leak_ChangeTo", "Change to…")]
    [InlineData("Leak_Delete", "Delete entry…")]
    [InlineData("Leak_DeleteConfirm", "Delete {0}?")]
    [InlineData("Leak_DeleteYes", "Delete")]
    [InlineData("Leak_Apply", "Apply & Close")]
    [InlineData("Leak_NoCaliber", "Choose a caliber from the database first.")]
    [InlineData("Leak_Row_Name", "Name")]
    [InlineData("Leak_Row_Descr", "Description")]
    [InlineData("Leak_Row_Position", "Position (x)")]
    [InlineData("Leak_Row_Width", "Width (w)")]
    [InlineData("Leak_Row_Height", "Height (h)")]
    [InlineData("Leak_Row_Area", "Area (A)")]
    public void LeakageEditorTexts_AsGrt(string key, string text) => Assert.Equal(text, Strings.Plain(key));

    [Fact]
    public void LeakNotes_StartWithTheHeading() =>
        Assert.StartsWith("**Gas leaks: one or more openings in the rifled part of the barrel.**",
            Strings.Get("Leak_Notes"));
}

