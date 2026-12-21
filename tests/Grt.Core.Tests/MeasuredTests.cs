// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

public class MeasuredTests
{
    static LoadDocument Doc()
    {
        var d = LoadDocument.CreateEmpty();
        d.SetNumber("caliber", "casevol", 4.1, "cm3");
        d.SetNumber("gun", "xe", 600, "mm");
        return d;
    }

    [Fact]
    public void The_inputs_a_user_measures()
    {
        Assert.Equal(
            ["caliber.caselen", "caliber.casevol", "caliber.oal", "caliber.Dz", "gun.xe", "projectile.Dbul", "projectile.glen",
                "projectile.cbto", "projectile.bbto", "propellant.pcd", "propellant.mc"],
            Measured.Fields.Select(f => $"{f.Section}.{f.Name}"));
        Assert.True(Measured.Applies("Caliber", "CaseVol"));
        Assert.True(Measured.Applies("caliber", "dz"));   // Barrel grooves and projectile diameter
        Assert.False(Measured.Applies("caliber", "Aeff"));
    }

    [Fact]
    public void Unconfirmed_until_confirmed_and_again_after_the_value_changes()
    {
        var d = Doc();
        Assert.False(Measured.IsConfirmed(d, "caliber", "casevol"));
        Measured.Confirm(d, "caliber", "casevol");
        Assert.True(Measured.IsConfirmed(d, "caliber", "casevol"));
        d.SetNumber("caliber", "casevol", 4.2, "cm3");   // e.g. another caliber picked from the database
        Assert.False(Measured.IsConfirmed(d, "caliber", "casevol"));
    }

    [Fact]
    public void An_empty_input_can_be_confirmed()
    {
        var d = Doc();
        Measured.Confirm(d, "projectile", "cbto");
        Assert.True(Measured.IsConfirmed(d, "projectile", "cbto"));
        d.SetNumber("projectile", "cbto", 55, "mm");
        Assert.False(Measured.IsConfirmed(d, "projectile", "cbto"));
    }

    [Fact]
    public void Powder_mass_is_measured_and_another_charge_takes_the_tick_back()
    {
        var d = Doc();
        d.SetNumber("propellant", "mc", 2.9, "g");
        Assert.Equal(MeasureState.Unverified, Measured.State(d, "propellant", "mc"));
        Assert.Contains(("propellant", "mc"), Measured.Unconfirmed(d));
        Measured.Confirm(d, "propellant", "mc");
        Assert.Equal(MeasureState.Verified, Measured.State(d, "propellant", "mc"));
        Assert.DoesNotContain(("propellant", "mc"), Measured.Unconfirmed(d));
        d.SetNumber("propellant", "mc", 3.0, "g");   // another charge
        Assert.Equal(MeasureState.Unverified, Measured.State(d, "propellant", "mc"));
    }

    [Fact]
    public void Bulk_density_is_measured_and_a_powder_pick_takes_the_tick_back()
    {
        var d = Doc();
        d.SetNumber("propellant", "pcd", 950, "kg/m3");
        Assert.Equal(MeasureState.Unverified, Measured.State(d, "propellant", "pcd"));
        Measured.Confirm(d, "propellant", "pcd");
        Assert.Equal(MeasureState.Verified, Measured.State(d, "propellant", "pcd"));
        d.SetNumber("propellant", "pcd", 870, "kg/m3");   // another powder picked from the database
        Assert.Equal(MeasureState.Unverified, Measured.State(d, "propellant", "pcd"));
    }

    [Fact]
    public void Unconfirmed_lists_the_rest_in_order()
    {
        var d = Doc();
        foreach (var (s, n) in Measured.Fields.Where(f => f.Name != "xe" && f.Name != "cbto")) Measured.Confirm(d, s, n);
        Assert.Equal([("gun", "xe"), ("projectile", "cbto")], Measured.Unconfirmed(d));
    }

    [Fact]
    public void The_mark_is_a_string_input_beside_the_value_and_is_no_number()
    {
        var d = Doc();
        Measured.Confirm(d, "caliber", "casevol");
        Assert.True(Measured.IsMark("casevol" + Measured.Suffix));
        Assert.False(Measured.IsMark("casevol"));
        Assert.Empty(d.InvalidFields());
        Assert.Equal("string", (string?)d.Xml.Descendants("input")
            .Single(i => (string?)i.Attribute("name") == "casevol" + Measured.Suffix).Attribute("type"));
    }

    [Fact]
    public void Confirm_is_one_undo_step_with_nothing_else()
    {
        var d = Doc();
        Measured.Confirm(d, "gun", "xe");
        d.Undo();
        Assert.Null(d.Get("gun", "xe" + Measured.Suffix));
        Assert.Equal(600, d.GetNumber("gun", "xe"));
    }

    // A saved gun is the user's own data, so it keeps their confirmations (a DB pick still doesn't).
    [Fact]
    public void A_saved_gun_keeps_the_marks_and_still_matches()
    {
        var d = Doc();
        d.Set("gun", "GunName", "G");
        Measured.Confirm(d, "caliber", "casevol");
        Measured.Confirm(d, "gun", "xe");
        var gun = GunData.Read(GunData.FromLoad(d, "G"))!;
        Assert.Equal(d.Get("caliber", "casevol"), gun.Data.Get("caliber", "casevol" + Measured.Suffix));
        Assert.Equal(d.Get("gun", "xe"), gun.Data.Get("gun", "xe" + Measured.Suffix));
        Assert.True(GunData.Matches(gun, d));
    }

    [Fact]
    public void Applying_a_gun_brings_its_marks_to_the_load()
    {
        var gunDoc = Doc();
        gunDoc.Set("gun", "GunName", "G");
        Measured.Confirm(gunDoc, "caliber", "casevol");
        Measured.Enter(gunDoc, "gun", "xe");
        var gun = GunData.Read(GunData.FromLoad(gunDoc, "G"))!;
        var load = LoadDocument.CreateEmpty();
        GunData.ApplyTo(gun, load);
        Assert.Equal(MeasureState.Verified, Measured.State(load, "caliber", "casevol"));
        Assert.Equal(MeasureState.Entered, Measured.State(load, "gun", "xe"));
    }

    [Fact]
    public void An_old_gun_without_marks_applies_unverified()
    {
        var gunDoc = Doc();   // as an older gun file saved before guns kept the marks
        var load = LoadDocument.CreateEmpty();
        GunData.ApplyTo(new GunSettings(gunDoc), load);
        Assert.Equal(4.1, load.GetNumber("caliber", "casevol"));
        Assert.Equal(MeasureState.Unverified, Measured.State(load, "caliber", "casevol"));
        Assert.Equal(MeasureState.Unverified, Measured.State(load, "gun", "xe"));
    }

    [Fact]
    public void State_is_unverified_then_entered_then_verified_and_back()
    {
        var d = Doc();
        Assert.Equal(MeasureState.Unverified, Measured.State(d, "caliber", "casevol"));
        Measured.Enter(d, "caliber", "casevol");
        Assert.Equal(MeasureState.Entered, Measured.State(d, "caliber", "casevol"));
        Assert.True(Measured.IsUsers(d, "caliber", "casevol"));
        Assert.False(Measured.IsConfirmed(d, "caliber", "casevol"));
        Measured.Confirm(d, "caliber", "casevol");
        Assert.Equal(MeasureState.Verified, Measured.State(d, "caliber", "casevol"));
        Measured.Unconfirm(d, "caliber", "casevol");
        Assert.Equal(MeasureState.Entered, Measured.State(d, "caliber", "casevol"));
        d.SetNumber("caliber", "casevol", 4.2, "cm3");   // a database pick
        Assert.Equal(MeasureState.Unverified, Measured.State(d, "caliber", "casevol"));
    }

    [Fact]
    public void Both_marks_are_marks_and_name_their_input()
    {
        Assert.True(Measured.IsMark("casevol" + Measured.EnteredSuffix));
        Assert.Equal("casevol", Measured.Owner("casevol" + Measured.EnteredSuffix));
        Assert.Equal("xe", Measured.Owner("xe" + Measured.Suffix));
        Assert.Equal("dz", Measured.Owner("dz"));
    }

    [Fact]
    public void A_saved_gun_keeps_the_entered_marks_too()
    {
        var d = Doc();
        Measured.Enter(d, "caliber", "casevol");
        var gun = GunData.FromLoad(d, "test");
        Assert.Contains("casevol" + Measured.EnteredSuffix, gun);
    }
}
