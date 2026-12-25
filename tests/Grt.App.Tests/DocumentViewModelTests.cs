// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

public sealed class DocumentViewModelTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    public void Dispose() { _ws.Dispose(); _noDb.Dispose(); }

    static void Inline(Action a) => a();

    /// <summary>Waits until the workspace has recomputed the document after <paramref name="trigger"/>. The VM
    /// subscribed first, so its handler has run by then.</summary>
    async Task Computed(LoadDocument doc, Action trigger)
    {
        var done = new TaskCompletionSource();
        void On(LoadDocument d) { if (d == doc) done.TrySetResult(); }
        _ws.Computed += On;
        trigger();
        await done.Task.WaitAsync(TimeSpan.FromSeconds(10));
        _ws.Computed -= On;
    }

    /// <summary>Waits until the VM has shown the first result (its curves are the last thing it sets). Waiting on
    /// the workspace instead races: the result is stored before the VM's Computed handler runs.</summary>
    static async Task Applied(DocumentViewModel vm)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void On(object? _, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(vm.Curves) && vm.Curves.Count > 0) done.TrySetResult();
        }
        vm.PropertyChanged += On;
        if (vm.Curves.Count > 0) done.TrySetResult();
        await done.Task.WaitAsync(TimeSpan.FromSeconds(10));
        vm.PropertyChanged -= On;
    }

    [SampleFact]
    public async Task Open_ShowsFourGroups_AndResults()
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        await Applied(vm);
        Assert.Equal(new[] { "caliber", "gun", "projectile", "propellant" }, vm.Groups.Select(g => g.Def.Section));
        Assert.NotEmpty(vm.Summary);
        Assert.Equal(new[] { ResultKind.Pressure, ResultKind.Velocity }, vm.Headline.Select(r => r.Kind));
        Assert.Single(vm.Curves);
        Assert.False(vm.HasLadder);
        Assert.Null(vm.Error);
    }

    [SampleFact]
    public async Task MeasureNote_ListsTheInputsLeft_AndAPickBringsAMarkBack()   // Measure your own
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        await Applied(vm);
        Assert.Contains(Strings.Get("Field_gun_xe"), vm.MeasureNote);
        var fields = vm.Groups.SelectMany(g => g.Fields).Where(f => f.CanMeasure).ToList();
        Assert.Equal(Measured.Fields.Count, fields.Count);
        foreach (var f in fields) f.ConfirmMeasureCommand.Execute(null);
        Assert.Null(vm.MeasureNote);
        var xe = fields.Single(f => f.Def.Name == "xe");
        doc.SetNumber("gun", "xe", doc.GetNumber("gun", "xe") + 10, doc.UnitOf("gun", "xe") ?? "");   // a gun or database pick
        Assert.True(xe.NeedsMeasure);
        Assert.Equal(Strings.Format("Field_Measure_Note", Strings.Get("Field_gun_xe")), vm.MeasureNote);
        doc.Undo();
        Assert.False(xe.NeedsMeasure);
    }

    [SampleFact]
    public async Task Edit_RecomputesAndUpdatesSummary()
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        await Applied(vm);
        var before = vm.Summary[0].Value;
        var mc = vm.Groups.Single(g => g.Def.Section == "propellant").Fields.Single(f => f.Def.Name == "mc");
        await Computed(doc, () => mc.Text = (double.Parse(mc.Text, System.Globalization.CultureInfo.InvariantCulture) * 1.05)
            .ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.NotEqual(before, vm.Summary[0].Value);
        Assert.True(vm.Changed); // the tab shows red; no " *" on its name
        Assert.DoesNotContain("*", vm.Header);
    }

    /// <summary>Gordon's Reloading Tool's Initial pressure row is the caliber's ps, the solver's input (its projectile
    /// and compact lists name "ps"), in both of GMP's lists.</summary>
    static FieldViewModel InitialPressureRow(DocumentViewModel vm)
    {
        var row = Assert.Single(vm.ProjectileRows.OfType<FieldViewModel>(), f => f.Label == Strings.Get("Field_caliber_ps"));
        Assert.Equal(("caliber", "ps"), (row.Def.Section, row.Def.Name));
        Assert.Contains(row, vm.CompactRows);
        Assert.DoesNotContain(vm.ProjectileRows.Concat(vm.CompactRows), r => r is FieldViewModel { Def.Name: "gpressure" });
        return row;
    }

    [SampleFact]
    public async Task TypingInitialPressure_WritesPs_SoTheResultsChange()
    {
        var doc = _ws.Open(Samples.Load(Samples.Ladder));   // 006: ps = gpressure = 250 bar
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        await Applied(vm);
        var before = vm.Summary[0].Value;
        var ip = InitialPressureRow(vm);
        await Computed(doc, () => ip.Text = ip.ShowBase(400));
        Assert.Equal(400, doc.GetNumber("caliber", "ps"), 6);   // the solver's input (W.ps), stored in bar
        Assert.Equal(400, doc.GetNumber("projectile", "gpressure"), 6);   // GRT's SetValue writes both
        Assert.NotEqual(before, vm.Summary[0].Value);
        doc.Undo();   // one step undoes both
        Assert.Equal(250, doc.GetNumber("caliber", "ps"), 2);
        Assert.Equal(250, doc.GetNumber("projectile", "gpressure"), 2);
    }

    /// <summary>Typing the Initial pressure and saving left ps in the file as it was. The row the user types
    /// in is the one the save writes, in bar and in psi, also when ps differed from the bullet's gpressure (a ps of 0
    /// from a gun, the row showing the bullet's 250 bar / 3626 psi, and the user typing that same number).</summary>
    [SampleTheory]
    [InlineData(false, null, "400", 400.0)]
    [InlineData(true, null, "5000", 0.0)]
    [InlineData(false, "0", "250", 250.0)]
    [InlineData(true, "0", "3626", 0.0)]
    public async Task InitialPressureRow_TypedThenSaved_WritesPsToTheFile(bool psi, string? startPs, string typed, double wantBar)
    {
        var src = Samples.Load(Samples.Ladder);   // 006: ps = gpressure = 250 bar
        var dir = Directory.CreateTempSubdirectory("grt-ip-row-").FullName;
        try
        {
            var path = Path.Combine(dir, "load.grtload");
            var xml = System.Xml.Linq.XDocument.Load(src);
            if (startPs != null)
                xml.Descendants("input").Single(e => (string?)e.Attribute("name") == "ps").SetAttributeValue("value", startPs);
            xml.Save(path);
            _ws.SetUnits(psi ? UnitSet.Imperial : UnitSet.Metric);
            var doc = _ws.Open(path);
            var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
            await Applied(vm);
            var ip = InitialPressureRow(vm);
            Assert.Equal(psi ? "psi" : "bar", ip.DisplayUnit!.Symbol);
            Assert.Equal(startPs ?? ip.ShowBase(250.0039), ip.Text);   // the row shows ps, 0 included
            if (psi) wantBar = UnitSet.Imperial[Quantity.Pressure].ToBase(double.Parse(typed, System.Globalization.CultureInfo.InvariantCulture));
            await Computed(doc, () => ip.Text = typed);
            GrtLoadFile.Save(doc, path);

            var saved = System.Xml.Linq.XDocument.Load(path);
            double In(string section, string name) => GrtLoad.Val((string?)saved.Descendants(section).Single().Elements("input")
                .Single(e => (string?)e.Attribute("name") == name).Attribute("value") ?? "");
            Assert.Equal(wantBar, In("caliber", "ps"), 6);
            Assert.Equal(wantBar, In("projectile", "gpressure"), 6);
            Assert.Equal(wantBar, GrtLoadFile.Open(path).GetNumber("caliber", "ps"), 6);
        }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>Validation load 002 has ps 250 bar and a bullet gpressure of 172: Gordon's Reloading Tool shows and runs
    /// 250, and so does GMP. A ps of 0 shows 0, as it runs.</summary>
    [SampleFact]
    public void InitialPressureRow_ShowsPs_NotTheBulletsGpressure()
    {
        var doc = _ws.Open(Samples.Load("002 6.5_cm_120_heldm_imr4166_2.80_oal_2x2_1"));
        Assert.Equal(172, doc.GetNumber("projectile", "gpressure"));
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        Assert.Equal("250", InitialPressureRow(vm).Text);
        doc.SetNumber("caliber", "ps", 0, "bar");
        Assert.Equal("0", InitialPressureRow(vm).Text);
    }

    static FieldViewModel F(DocumentViewModel vm, string section, string name) =>
        vm.Groups.SelectMany(g => g.Fields).Single(f => f.Def.Section == section && f.Def.Name == name);

    /// <summary>GRT's link: seating depth = projectile length + case length − OAL, in metres.</summary>
    static void AssertSeated(DocumentViewModel vm) =>
        Assert.Equal(F(vm, "projectile", "glen").BaseValue!.Value + F(vm, "caliber", "caselen").BaseValue!.Value
            - F(vm, "caliber", "oal").BaseValue!.Value, F(vm, "projectile", "gdepth").BaseValue!.Value, 9);

    [SampleFact]
    public void TypingOal_SetsSeatingDepth_InOneUndoStep()
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        Assert.False(doc.Changed);   // opening changes nothing
        var oal = F(vm, "caliber", "oal");
        var depth = F(vm, "projectile", "gdepth");
        double oalBefore = oal.BaseValue!.Value, depthBefore = depth.BaseValue!.Value;
        oal.Text = oal.ShowBase(oalBefore - 0.001);
        Assert.NotEqual(oalBefore, oal.BaseValue!.Value, 6);
        Assert.True(depth.BaseValue > depthBefore + 0.0005);
        AssertSeated(vm);
        doc.Undo();
        Assert.Equal(oalBefore, oal.BaseValue!.Value, 9);
        Assert.Equal(depthBefore, depth.BaseValue!.Value, 9);
    }

    /// <summary>With both comparator lengths, CBTO − BBTO is the case head to the bullet's base, so
    /// seating depth = case length − CBTO + BBTO (as the Seating Depth plugin works it out).</summary>
    static void AssertComparatorSeated(DocumentViewModel vm) =>
        Assert.Equal(F(vm, "caliber", "caselen").BaseValue!.Value - F(vm, "projectile", "cbto").BaseValue!.Value
            + F(vm, "projectile", "bbto").BaseValue!.Value, F(vm, "projectile", "gdepth").BaseValue!.Value, 9);

    [SampleFact]
    public void TypingCbtoAndBbto_SetsSeatingDepthAndOal_InOneUndoStep()
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        var depth = F(vm, "projectile", "gdepth");
        var oal = F(vm, "caliber", "oal");
        var cbto = F(vm, "projectile", "cbto");
        var bbto = F(vm, "projectile", "bbto");
        double caselen = F(vm, "caliber", "caselen").BaseValue!.Value, target = depth.BaseValue!.Value + 0.001;
        bbto.Text = bbto.ShowBase(0.02);
        double depthBefore = depth.BaseValue!.Value, oalBefore = oal.BaseValue!.Value;
        cbto.Text = cbto.ShowBase(caselen - target + 0.02);
        Assert.Equal(target, depth.BaseValue!.Value, 5);   // typed text is rounded to the shown 0.01 mm
        AssertComparatorSeated(vm);
        AssertSeated(vm);
        doc.Undo();
        Assert.Equal(depthBefore, depth.BaseValue!.Value, 9);
        Assert.Equal(oalBefore, oal.BaseValue!.Value, 9);
    }

    [SampleTheory]
    [InlineData("cbto")]
    [InlineData("bbto")]
    public void TypingOnlyOneComparatorLength_LeavesSeatingDepthAndOal(string name)
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        var depth = F(vm, "projectile", "gdepth");
        var oal = F(vm, "caliber", "oal");
        double depthBefore = depth.BaseValue!.Value, oalBefore = oal.BaseValue!.Value;
        var f = F(vm, "projectile", name);
        f.Text = f.ShowBase(0.05);
        Assert.Equal(depthBefore, depth.BaseValue!.Value, 9);
        Assert.Equal(oalBefore, oal.BaseValue!.Value, 9);
    }

    [SampleFact]
    public void TypingSeatingDepth_WithBothComparatorLengths_MovesCbto()
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        var cbto = F(vm, "projectile", "cbto");
        var bbto = F(vm, "projectile", "bbto");
        bbto.Text = bbto.ShowBase(0.02);
        cbto.Text = cbto.ShowBase(F(vm, "caliber", "caselen").BaseValue!.Value - F(vm, "projectile", "gdepth").BaseValue!.Value + 0.02);
        double cbtoBefore = cbto.BaseValue!.Value;
        var length = F(vm, "projectile", "gdepth");
        length.Text = length.ShowBase(length.BaseValue!.Value + 0.001);
        Assert.Equal(cbtoBefore - 0.001, cbto.BaseValue!.Value, 5);
        Assert.Equal(0.02, bbto.BaseValue!.Value, 9);
        AssertComparatorSeated(vm);
        AssertSeated(vm);
        Assert.True(F(vm, "caliber", "oal").IsMeasureVerified);   // still worked out from the three
    }

    /// <summary>An OAL worked out from CBTO, BBTO and projectile length is green.</summary>
    [SampleFact]
    public void OalWorkedOutFromCbtoAndBbto_IsVerified()
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        var oal = F(vm, "caliber", "oal");
        var cbto = F(vm, "projectile", "cbto");
        var bbto = F(vm, "projectile", "bbto");
        bbto.Text = bbto.ShowBase(0.02);
        Assert.False(oal.IsMeasureVerified);   // BBTO alone works nothing out
        cbto.Text = cbto.ShowBase(F(vm, "caliber", "caselen").BaseValue!.Value - F(vm, "projectile", "gdepth").BaseValue!.Value - 0.001 + 0.02);
        Assert.True(oal.IsMeasureVerified);
        Assert.Equal(cbto.BaseValue!.Value - bbto.BaseValue!.Value + F(vm, "projectile", "glen").BaseValue!.Value, oal.BaseValue!.Value, 9);
        Assert.StartsWith(Strings.Get("Field_Oal_WorkedOut"), oal.Tip);
        doc.Undo();   // the mark goes with the step that set it
        Assert.False(oal.IsMeasureVerified);
    }

    /// <summary>With CBTO and BBTO, CBTO leads. An OAL typed in that doesn't match the length
    /// they give moves nothing and is red, its tip giving the worked-out length; typing that length makes it green.</summary>
    [SampleFact]
    public void TypingAnotherOal_WithBothComparatorLengths_IsRedAndMovesNothing()
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        var oal = F(vm, "caliber", "oal");
        var depth = F(vm, "projectile", "gdepth");
        var cbto = F(vm, "projectile", "cbto");
        var bbto = F(vm, "projectile", "bbto");
        bbto.Text = bbto.ShowBase(0.02);
        cbto.Text = cbto.ShowBase(F(vm, "caliber", "caselen").BaseValue!.Value - depth.BaseValue!.Value - 0.001 + 0.02);
        double cbtoBefore = cbto.BaseValue!.Value, depthBefore = depth.BaseValue!.Value, worked = oal.BaseValue!.Value;
        oal.Text = oal.ShowBase(worked - 0.0005);
        double typed = oal.BaseValue!.Value;
        Assert.NotEqual(worked, typed, 6);
        Assert.Equal(cbtoBefore, cbto.BaseValue!.Value, 9);
        Assert.Equal(depthBefore, depth.BaseValue!.Value, 9);
        Assert.True(oal.IsMeasureUnverified);
        Assert.StartsWith(Strings.Format("Field_Oal_Mismatch", oal.ShowBase(worked) + " " + oal.UnitLabel), oal.Tip);
        AssertComparatorSeated(vm);
        oal.Text = oal.ShowBase(worked);
        Assert.True(oal.IsMeasureVerified);
        Assert.StartsWith(Strings.Get("Field_Oal_WorkedOut"), oal.Tip);
        doc.Undo();
        Assert.Equal(typed, oal.BaseValue!.Value, 9);
        Assert.True(oal.IsMeasureUnverified);
        doc.Undo();   // the typed OAL and its mark are one step
        Assert.Equal(worked, oal.BaseValue!.Value, 9);
        Assert.True(oal.IsMeasureVerified);
    }

    /// <summary>A new projectile or case length with CBTO and BBTO keeps CBTO; the OAL is worked out again (green).</summary>
    [SampleTheory]
    [InlineData("projectile", "glen")]
    [InlineData("caliber", "caselen")]
    public void ChangingALength_WithBothComparatorLengths_KeepsCbto(string section, string name)
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        var oal = F(vm, "caliber", "oal");
        var cbto = F(vm, "projectile", "cbto");
        var bbto = F(vm, "projectile", "bbto");
        bbto.Text = bbto.ShowBase(0.02);
        cbto.Text = cbto.ShowBase(F(vm, "caliber", "caselen").BaseValue!.Value - F(vm, "projectile", "gdepth").BaseValue!.Value - 0.001 + 0.02);
        double cbtoBefore = cbto.BaseValue!.Value;
        var length = F(vm, section, name);
        length.Text = length.ShowBase(length.BaseValue!.Value + 0.0005);
        Assert.Equal(cbtoBefore, cbto.BaseValue!.Value, 9);
        AssertComparatorSeated(vm);
        AssertSeated(vm);
        Assert.True(oal.IsMeasureVerified);
    }

    /// <summary>A 0 in CBTO or BBTO undoes what the pair did, so the seating depth and OAL go back to
    /// what they were before both were entered.</summary>
    [SampleTheory]
    [InlineData("cbto")]
    [InlineData("bbto")]
    public void ZeroingAComparatorLength_PutsBackSeatingDepthAndOal(string name)
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        var depth = F(vm, "projectile", "gdepth");
        var oal = F(vm, "caliber", "oal");
        var cbto = F(vm, "projectile", "cbto");
        var bbto = F(vm, "projectile", "bbto");
        double depthBefore = depth.BaseValue!.Value, oalBefore = oal.BaseValue!.Value;
        bbto.Text = bbto.ShowBase(0.02);
        cbto.Text = cbto.ShowBase(F(vm, "caliber", "caselen").BaseValue!.Value - depthBefore - 0.001 + 0.02);
        Assert.NotEqual(depthBefore, depth.BaseValue!.Value, 6);
        F(vm, "projectile", name).Text = "0";
        Assert.Equal(depthBefore, depth.BaseValue!.Value, 9);
        Assert.Equal(oalBefore, oal.BaseValue!.Value, 9);
        AssertSeated(vm);
    }

    [SampleFact]
    public void ZeroingAComparatorLength_AfterTheDepthWasMovedAnotherWay_KeepsIt()
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        var depth = F(vm, "projectile", "gdepth");
        var oal = F(vm, "caliber", "oal");
        var cbto = F(vm, "projectile", "cbto");
        var bbto = F(vm, "projectile", "bbto");
        bbto.Text = bbto.ShowBase(0.02);
        cbto.Text = cbto.ShowBase(F(vm, "caliber", "caselen").BaseValue!.Value - depth.BaseValue!.Value - 0.001 + 0.02);
        depth.Text = depth.ShowBase(depth.BaseValue!.Value + 0.001);   // the user's own depth from here on
        double depthTyped = depth.BaseValue!.Value, oalTyped = oal.BaseValue!.Value;
        cbto.Text = "0";
        Assert.Equal(depthTyped, depth.BaseValue!.Value, 9);
        Assert.Equal(oalTyped, oal.BaseValue!.Value, 9);
    }

    [SampleFact]
    public void ZeroingAComparatorLength_AfterReload_KeepsTheReloadedDepth()
    {
        // Reload (and Undo/Redo) forget the depth from before CBTO + BBTO
        var dir = Directory.CreateTempSubdirectory("grtcbto-").FullName;
        try
        {
            var path = Path.Combine(dir, "l.grtload");
            File.Copy(Samples.First, path);
            var doc = _ws.Open(path);
            var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
            var depth = F(vm, "projectile", "gdepth");
            var cbto = F(vm, "projectile", "cbto");
            var bbto = F(vm, "projectile", "bbto");
            bbto.Text = bbto.ShowBase(0.02);
            cbto.Text = cbto.ShowBase(F(vm, "caliber", "caselen").BaseValue!.Value - depth.BaseValue!.Value - 0.001 + 0.02);
            GrtLoadFile.Save(doc, path);
            GrtLoadFile.Reload(doc);
            double reloaded = depth.BaseValue!.Value;
            F(vm, "projectile", "cbto").Text = "0";
            Assert.Equal(reloaded, F(vm, "projectile", "gdepth").BaseValue!.Value, 9);
        }
        finally { Directory.Delete(dir, true); }
    }

    [SampleFact]
    public void TypingSeatingDepth_SetsOal()
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        var oal = F(vm, "caliber", "oal");
        var depth = F(vm, "projectile", "gdepth");
        double oalBefore = oal.BaseValue!.Value;
        depth.Text = depth.ShowBase(depth.BaseValue!.Value + 0.001);
        Assert.True(oal.BaseValue < oalBefore - 0.0005);
        AssertSeated(vm);
    }

    [SampleTheory]
    [InlineData("projectile", "glen")]
    [InlineData("caliber", "caselen")]
    public void TypingBulletOrCaseLength_KeepsOal_MovesSeatingDepth(string section, string name)
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        var oal = F(vm, "caliber", "oal");
        var depth = F(vm, "projectile", "gdepth");
        var length = F(vm, section, name);
        double oalBefore = oal.BaseValue!.Value, depthBefore = depth.BaseValue!.Value;
        length.Text = length.ShowBase(length.BaseValue!.Value + 0.001);
        Assert.Equal(oalBefore, oal.BaseValue!.Value, 9);
        Assert.True(depth.BaseValue > depthBefore + 0.0005);
        AssertSeated(vm);
    }

    [SampleFact]
    public void TypingOal_WithoutCaseLength_LeavesSeatingDepth()
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        F(vm, "caliber", "caselen").Text = "0";
        var oal = F(vm, "caliber", "oal");
        var depth = F(vm, "projectile", "gdepth");
        double depthBefore = depth.BaseValue!.Value;
        oal.Text = oal.ShowBase(oal.BaseValue!.Value - 0.001);
        Assert.Equal(depthBefore, depth.BaseValue!.Value, 9);
    }

    [SampleFact]
    public async Task Pick_LongerBullet_KeepsOal_InOneUndoStep()
    {
        using var u = new TempUserDb();
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, u.Db, new FakeDialogs(), Inline);
        var oal = F(vm, "caliber", "oal");
        var depth = F(vm, "projectile", "gdepth");
        double oalBefore = oal.BaseValue!.Value, depthBefore = depth.BaseValue!.Value;
        double glenMm = F(vm, "projectile", "glen").BaseValue!.Value * 1000 + 1;
        var e = u.Db.Add("projectile", DbEntry.Blank("projectile").With("mname", "Mk").With("pname", "Long")
            .With("gdia", "7.82").With("gmass", "168").With("glen", glenMm.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        var dialogs = new FakeDialogs { PickAnswer = new DbItem(0, "Mk", "Long", "", "", e) };
        vm = new DocumentViewModel(_ws, doc, _noDb, u.Db, dialogs, Inline);
        await vm.PickCommand.ExecuteAsync(vm.Groups.Single(g => g.Def.Section == "projectile"));
        Assert.Equal("Long", doc.Get("projectile", "pname"));
        Assert.Equal(oalBefore, F(vm, "caliber", "oal").BaseValue!.Value, 9);
        Assert.Equal(depthBefore + 0.001, F(vm, "projectile", "gdepth").BaseValue!.Value, 6);
        AssertSeated(vm);
        doc.Undo();
        Assert.Equal(depthBefore, F(vm, "projectile", "gdepth").BaseValue!.Value, 9);
    }

    /// <summary>A write landing while the pick's warning is open (a plugin, another window) is its own Undo, not merged
    /// into the pick's step (review3 M1).</summary>
    [SampleFact]
    public async Task Pick_WriteWhileItsWarningIsOpen_IsNotInThePicksUndoStep()
    {
        using var u = new TempUserDb();
        var doc = _ws.Open(Samples.First);
        var e = u.Db.Add("projectile", DbEntry.Blank("projectile").With("mname", "Mk").With("pname", "Long")
            .With("gdia", "7.82").With("gmass", "168").With("glen", "35"));
        var gun = doc.Get("gun", "GunName");
        var dialogs = new FakeDialogs
        {
            PickAnswer = new DbItem(0, "Mk", "Long", "", "", e),
            OnImportantNote = () => doc.Set("gun", "GunName", "Meanwhile"),
        };
        var vm = new DocumentViewModel(_ws, doc, _noDb, u.Db, dialogs, Inline);
        await vm.PickCommand.ExecuteAsync(vm.Groups.Single(g => g.Def.Section == "projectile"));
        Assert.Contains(Strings.Get("Db_NoteProjectileLength"), dialogs.Asked);
        Assert.Equal("Long", doc.Get("projectile", "pname"));
        doc.Undo();
        Assert.NotEqual("Long", doc.Get("projectile", "pname"));
        Assert.Equal("Meanwhile", doc.Get("gun", "GunName"));
        doc.Undo();
        Assert.Equal(gun, doc.Get("gun", "GunName"));
    }

    [SampleFact]
    public async Task Ladder_ShowsRowsAndOneCurvePerStep()
    {
        var doc = _ws.Open(Samples.Load(Samples.Ladder));
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        await Applied(vm);
        Assert.True(vm.HasLadder);
        Assert.Equal(vm.LadderRows.Count, vm.Curves.Count);   // the last row is the load
    }

    [SampleFact]
    public async Task CustomLadderSteps_StepSizeShowsCustom_AutomaticallyShowsTheGap()
    {
        // With custom steps the Step size row reads "Custom", not the first gap
        var doc = _ws.Open(Samples.Load(Samples.Ladder));
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        await Applied(vm);
        var fields = vm.Groups.SelectMany(g => g.Fields).ToList();
        FieldViewModel F(string name) => fields.Single(f => f.Def.Section == "propellant" && f.Def.Name == name);
        var step = F("laddermc");
        Assert.Null(step.StandIn);
        Assert.True(step.IsTextBox);
        var gap = step.Text;

        var dialog = new LadderStepsViewModel(doc, F("mc"), step) { IsCustom = true };
        dialog.Steps[2].GapText = "0.5";
        Assert.True(dialog.Apply());
        Assert.Equal("Custom", step.StandIn);
        Assert.False(step.IsTextBox);
        Assert.Same(vm.LadderStepsCommand, step.Assist);   // its button opens the dialog again

        var auto = new LadderStepsViewModel(doc, F("mc"), step);
        Assert.True(auto.IsCustom);
        auto.IsAutomatic = true;
        Assert.True(auto.Apply());
        Assert.Null(step.StandIn);
        Assert.Equal(gap, step.Text);

        doc.Undo();   // back to the custom steps
        Assert.Equal("Custom", step.StandIn);
    }

    [SampleFact]
    public async Task EngineException_ShowsError_NoThrow()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.Zero, (_, _) => throw new InvalidOperationException("boom"));
        var doc = LoadDocument.CreateEmpty();
        var vm = new DocumentViewModel(ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        var done = new TaskCompletionSource();
        ws.Computed += _ => done.TrySetResult();   // after the view model's handler, so it has applied the error
        ws.Add(doc);
        await done.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Contains("boom", vm.Error);
        Assert.Empty(vm.Summary);
        Assert.Empty(vm.Headline);
    }

    [SampleFact]
    public void Ruler_ChangesThatFieldInEveryTab_AndNoOtherField()
    {
        var a = new DocumentViewModel(_ws, _ws.Open(Samples.First), _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        var b = new DocumentViewModel(_ws, _ws.New(), _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        FieldViewModel F(DocumentViewModel vm, string name) => vm.Groups.SelectMany(g => g.Fields).Single(f => f.Def.Name == name);
        var mm = F(a, "oal").Text;
        F(a, "oal").ChangeUnit!.Execute(null);
        Assert.Equal("in", F(a, "oal").UnitLabel);
        Assert.Equal("in", F(b, "oal").UnitLabel);
        Assert.NotEqual(mm, F(a, "oal").Text);
        Assert.Equal("mm", F(a, "caselen").UnitLabel);
        Assert.False(a.IsMetric);
        Assert.False(a.IsImperial);
        F(a, "oal").ChangeUnit!.Execute(null);
        Assert.Equal("mm", F(a, "oal").UnitLabel);
        Assert.True(a.IsMetric);
    }

    [Fact]
    public void Ruler_OnlyOnFieldsWithAQuantity()
    {
        var vm = new DocumentViewModel(_ws, _ws.New(), _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        foreach (var f in vm.Groups.SelectMany(g => g.Fields))
            Assert.Equal(f.Def.Quantity != null, f.HasRuler);
    }

    [SampleFact]
    public async Task Imperial_SwitchesFieldsAndSummary()
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        await Applied(vm);
        vm.IsImperial = true;
        Assert.Equal(UnitSet.Imperial, _ws.Units);
        var oal = vm.Groups[0].Fields.Single(f => f.Def.Name == "oal");
        Assert.Equal("in", oal.UnitLabel);
        Assert.EndsWith(" psi", vm.Summary[0].Value);
    }

    [SampleFact]
    public async Task AxisTime_RebuildsCurves()
    {
        // Forces the order the test was flaky in: the result is stored, but the VM's Computed handler hasn't run yet.
        using var gate = new ManualResetEventSlim();
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20), (x, s) => { gate.Wait(); return LadderDriver.Compute(x, s); });
        ws.Computed += _ => Thread.Sleep(100);   // subscribed before the VM, so it delays the VM's handler
        var doc = ws.Open(Samples.First);
        var vm = new DocumentViewModel(ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        gate.Set();
        SpinWait.SpinUntil(() => ws.StateOf(doc) != null, TimeSpan.FromSeconds(10));
        await Applied(vm);
        var travelEnd = vm.Curves[0].X[^1];
        vm.Axis = ChartAxis.Time;
        Assert.NotEqual(travelEnd, vm.Curves[0].X[^1]);
        Assert.Equal(Strings.Get("Chart_TimeAxis"), vm.XLabel);
    }

    [SampleFact]
    public void NoDb_PickStillEnabled_ForUserEntries_WithReason()
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        Assert.False(vm.DbAvailable);
        Assert.Contains("not found", vm.DbReason);
        Assert.True(vm.PickCommand.CanExecute(vm.Groups[0]));
        Assert.False(vm.PickCommand.CanExecute(vm.Groups[1]));   // gun: no picker
    }

    [SampleFact]
    public async Task Pick_UserEntry_FillsTheLoad()
    {
        using var u = new TempUserDb();
        var e = u.Db.Add("projectile", DbEntry.Blank("projectile").With("mname", "Mk").With("pname", "Picked")
            .With("gdia", "7.82").With("gmass", "168"));
        var dialogs = new FakeDialogs { PickAnswer = new DbItem(0, "Mk", "Picked", "", "", e) };
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, u.Db, dialogs, Inline);
        await vm.PickCommand.ExecuteAsync(vm.Groups.Single(g => g.Def.Section == "projectile"));
        Assert.Equal("Picked", doc.Get("projectile", "pname"));
        Assert.Empty(dialogs.Errors);
    }

    [SampleFact]
    public async Task ComputedAfterDispose_IsIgnored()
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        await Applied(vm);
        vm.Dispose();
        var summary = vm.Summary;
        var mc = doc.GetNumber("propellant", "mc");
        await Computed(doc, () => doc.SetNumber("propellant", "mc", mc * 1.05, "g"));
        Assert.Same(summary, vm.Summary);
    }

    [SampleFact]
    public async Task OutsideEdit_RefreshesTheField()
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        await Applied(vm);
        doc.SetNumber("caliber", "oal", 70, "mm");   // e.g. a DB apply or a plugin
        Assert.Equal("70", vm.Groups[0].Fields.Single(f => f.Def.Name == "oal").Text);
    }

    [SampleFact]
    public async Task OutsideEdit_ClearsAnInvalidField()
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        await Applied(vm);
        var oal = vm.Groups[0].Fields.Single(f => f.Def.Name == "oal");
        oal.Text = "abc";
        Assert.True(oal.IsInvalid);
        doc.SetNumber("caliber", "oal", 70, "mm");   // DB picker or plugin
        Assert.False(oal.IsInvalid);
        Assert.Equal("70", oal.Text);
    }

    [Fact]
    public void PathText_Untitled()
    {
        var vm = new DocumentViewModel(_ws, _ws.New(), _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        Assert.Equal(Strings.Get("Path_NotSaved"), vm.PathText);
    }

    [SampleFact]
    public void PathText_IsTheFullPath()
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        Assert.Equal(doc.Path, vm.PathText);
    }

    static string Show(IReadOnlyList<ResultPart> line) => string.Concat(line.Select(p => $"{p.Label}: {p.Value}{p.Tail}"));

    /// <summary>GRT's two lines under the caliber: "Projectile: …, Propellant: … (lot), charge", then the
    /// lengths and case volume, each "Label: value".</summary>
    [SampleFact]
    public async Task ResultText_NamesTheLoad()
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        await Applied(vm);
        string F(string section, string name)
        {
            var f = vm.Groups.SelectMany(g => g.Fields).Single(f => f.Def.Section == section && f.Def.Name == name);
            return $"{f.Text} {f.UnitLabel}";
        }
        Assert.Equal(doc.Get("caliber", "CaliberName"), vm.ResultTitle);
        var lot = doc.Get("propellant", "lotid") is { Length: > 0 } l ? $" ({l})" : "";
        Assert.Equal($"Projectile: {vm.ResultProjectile}, Propellant: {doc.Get("propellant", "mname")} {doc.Get("propellant", "pname")}{lot}, {F("propellant", "mc")}",
            Show(vm.ResultLine1));
        Assert.Equal($"L3/CL: {F("caliber", "caselen")}, L6/OAL: {F("caliber", "oal")}, Seating depth: {F("projectile", "gdepth")}, Projectile length: {F("projectile", "glen")}, Case volume: {F("caliber", "casevol")}",
            Show(vm.ResultLine2));
        Assert.Equal(2, vm.SummaryColumns.Count);
        Assert.All(vm.SummaryColumns[0].Rows, r => Assert.Equal(0, r.Column));
        Assert.All(vm.SummaryColumns[1].Rows, r => Assert.Equal(1, r.Column));
    }

    /// <summary>"Result lists": a blank line starts the next column; set for every tab at once.</summary>
    [SampleFact]
    public async Task ResultsLists_ShowTheConfiguredColumns()
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        await Applied(vm);
        vm.ResultsLists = "MaxPressure\n\nMuzzleVelocity\nImpulse\n\nRecoilForce";
        Assert.Equal(3, vm.SummaryColumns.Count);
        Assert.Equal([Strings.Get("Result_MaxPressure")], vm.SummaryColumns[0].Rows.Select(r => r.Label));
        Assert.Equal(2, vm.SummaryColumns[1].Rows.Count);
        Assert.Equal([Strings.Get("Result_RecoilForce")], vm.SummaryColumns[2].Rows.Select(r => r.Label));
        vm.ResultsLists = null;
        Assert.Equal(ResultView.Summary(_ws.StateOf(doc)!.Outcome!.Main, vm.Units), vm.Summary);
    }

    /// <summary>GRT's "Title &amp; Summary": its markup with the report placeholders and GRT's own words filled in;
    /// blank keeps the built-in heading.</summary>
    [SampleFact]
    public async Task ResultsSummary_IsTheHeading_FilledIn()
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        await Applied(vm);
        Assert.False(vm.HasSummaryHeading);
        Assert.Empty(vm.SummaryHeading);

        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.ResultsSummary = "!!===~~work.CaliberName~~===!!\r{kTextGeschoss}: {kTextUnknown} ~~file.name~~\r----";
        Assert.Contains(nameof(vm.SummaryHeading), changed);
        Assert.True(vm.HasSummaryHeading);
        var lines = vm.SummaryHeading;
        Assert.Equal(new Grt.Core.Report.SummarySpan(doc.Get("caliber", "CaliberName")!, 3, false, false, false, true),
            lines[0].Spans.Single());
        Assert.Equal($"{Strings.Get("Result_Projectile")}: {{kTextUnknown}} {System.IO.Path.GetFileName(doc.Path)}",
            lines[1].Spans.Single().Text);
        Assert.Equal(1, lines[2].Rule);

        vm.ResultsSummary = " ";
        Assert.False(vm.HasSummaryHeading);
    }

    [SampleFact]
    public async Task ResultLines_FollowUnits()
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        await Applied(vm);
        var metric = Show(vm.ResultLine2);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.IsImperial = true;   // a unit switch re-renders without recomputing; Inline posts run at once
        Assert.Contains(nameof(vm.ResultLine2), changed);
        Assert.NotEqual(metric, Show(vm.ResultLine2));
    }

    /// <summary>The results heading shows the value the solver used, not text a box refused (which stays red in the
    /// box).</summary>
    [SampleFact]
    public async Task ResultLines_ShowTheStoredValue_NotARefusedEntry()
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        await Applied(vm);
        var before = Show(vm.ResultLine2);
        var depth = vm.Groups.SelectMany(g => g.Fields).Single(f => f.Def.Section == "projectile" && f.Def.Name == "gdepth");
        depth.Text = "2,8,1";
        Assert.True(depth.IsInvalid);
        vm.IsImperial = true;   // a re-render keeps the refused text in the box but not in the heading
        vm.IsImperial = false;
        Assert.Equal("2,8,1", depth.Text);
        Assert.Equal(before, Show(vm.ResultLine2));
        Assert.DoesNotContain("2,8,1", Show(vm.ResultLine2));
    }

    /// <summary>The toolbar's units button switches Metric <-> Imperial in one click, masses included (from Imperial
    /// the masses changed only on a second click); Default goes to Imperial, a mixed set to Metric, and its tip names
    /// the set, so the View menu's radios and the button agree.</summary>
    [SampleFact]
    public async Task CycleUnits_SwitchesMetricAndImperial()
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        await Applied(vm);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        _ws.SetUnits(UnitSet.Imperial);
        Assert.Equal(Strings.Format("Units_Tip", Strings.Plain("Units_Imperial")), vm.UnitsTip);
        vm.CycleUnitsCommand.Execute(null);
        Assert.True(vm.IsMetric);
        Assert.Equal(Strings.Format("Units_Tip", Strings.Plain("Units_Metric")), vm.UnitsTip);
        Assert.Contains(nameof(vm.UnitsTip), changed);
        vm.CycleUnitsCommand.Execute(null);
        Assert.True(vm.IsImperial);
        _ws.SetUnits(UnitSet.Default);
        Assert.Equal(Strings.Format("Units_Tip", Strings.Plain("Units_Default")), vm.UnitsTip);
        vm.CycleUnitsCommand.Execute(null);
        Assert.True(vm.IsImperial);
        _ws.SetUnits(UnitSet.Metric.CycleResult(Quantity.Pressure));   // a mixed set goes to Metric
        Assert.Equal(Strings.Format("Units_Tip", Strings.Plain("Units_Mixed")), vm.UnitsTip);
        vm.CycleUnitsCommand.Execute(null);
        Assert.True(vm.IsMetric);
    }

    async Task<(DocumentViewModel Vm, LoadDocument Doc, ComputeOutcome O)> Ladder()
    {
        var doc = _ws.Open(Samples.Load(Samples.Ladder));
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        await Applied(vm);
        return (vm, doc, _ws.StateOf(doc)!.Outcome!);
    }

    [SampleFact]
    public async Task Ladder_TheLoadIsSelectedAtFirst()
    {
        var (vm, _, o) = await Ladder();
        Assert.True(vm.SelectedLadderRow!.IsLoad);
        Assert.Equal(ResultView.Summary(o.Main, vm.Units), vm.Summary);
        Assert.EndsWith(" (Loading ladder)", vm.ResultLine1[^1].Tail);
    }

    /// <summary>The strip's charges follow the Powder mass field's unit and decimals, not the "charge" key's.</summary>
    [SampleFact]
    public async Task Ladder_TabCharges_FollowThePowderMassUnit()
    {
        _ws.SetUnits(UnitSet.Default);   // grain everywhere
        var (vm, _, o) = await Ladder();
        var mc = vm.Groups.SelectMany(g => g.Fields).Single(f => f.Def.Section == "propellant" && f.Def.Name == "mc");
        var kg = o.Steps.Select(s => s.ChargeKg).Append(o.MainChargeKg).Order().ToList();
        string[] Tabs() => vm.LadderRows.Select(r => r.Charge).ToArray();
        string[] In(UnitDef unit) => kg.Select(k => ResultView.Charge(k, unit)).ToArray();
        Assert.Equal(In(UnitCatalog.Grain), Tabs());

        mc.ChangeUnit!.Execute(null);   // the field's ruler: grain → g
        Assert.Equal(UnitCatalog.Gram, mc.DisplayUnit);
        Assert.Equal(In(UnitCatalog.Gram), Tabs());
        Assert.Matches(@"^\d+\.\d{3}$", vm.LadderRows[0].Amount);
        Assert.EndsWith(" g", vm.ResultLine1[^1].Value);

        mc.ChangeUnit!.Execute(null);   // and back
        Assert.Equal(In(UnitCatalog.Grain), Tabs());
    }

    /// <summary>Clicking a box of the strip shows that step as GRT does: its numbers, its charge, its curve on top.</summary>
    [SampleFact]
    public async Task Ladder_SelectingAStep_ShowsItsResults()
    {
        var (vm, _, o) = await Ladder();
        var step = o.Steps[0];
        vm.SelectedLadderRow = vm.LadderRows.Single(r => r.Run == step.Index);
        var u = vm.Units;
        Assert.Equal(ResultView.Summary(step.Result, u), vm.Summary);
        Assert.NotEqual(ResultView.Summary(o.Main, u), vm.Summary);
        Assert.Equal(ResultView.Messages(step.Result, o.MaxAllowedPressure), vm.Messages);
        Assert.EndsWith(", " + ResultView.Charge(step.ChargeKg, u), vm.ResultLine1[^1].Value);
        var main = vm.Curves[^1];
        Assert.True(main.IsMain);
        Assert.Contains(ResultView.Charge(step.ChargeKg, u), main.Label);
        Assert.Single(vm.Curves, c => c.IsMain);
        Assert.Equal(o.Steps.Count + 1, vm.Curves.Count);
    }

    /// <summary>Optimal Barrel Time opens with the selected box's computed muzzle velocity filled in.</summary>
    [SampleFact]
    public async Task Obt_FillsInTheSelectedBoxsComputedVelocity()
    {
        var (vm, _, o) = await Ladder();
        var vel = vm.Units[Quantity.Velocity];
        string F(double ms) => vel.FromBase(ms).ToString("0." + new string('0', vel.Decimals), System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(F(o.Main.MuzzleVelocity), vm.NewObt(new ObtPrefs()).VelocityText);
        var step = o.Steps[1];
        vm.SelectedLadderRow = vm.LadderRows.Single(r => r.Run == step.Index);
        Assert.Equal(F(step.Result.MuzzleVelocity), vm.NewObt(new ObtPrefs()).VelocityText);
    }

    /// <summary>OBT and the Ballistic calculator opened while an edit's compute is pending take the selected box's
    /// charge from the load as it is now, never the previous run's; OBT then fills in no computed velocity.</summary>
    [SampleFact]
    public async Task Obt_Ballistic_WhileAComputeIsPending_UseTheNewLaddersCharge()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMinutes(5));   // an edit's recompute stays pending
        var doc = ws.Open(Samples.Load(Samples.Ladder));
        using var vm = new DocumentViewModel(ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        await Applied(vm);   // opening computes at once
        var o = ws.StateOf(doc)!.Outcome!;
        vm.SelectedLadderRow = vm.LadderRows.Single(r => r.Run == o.Steps[2].Index);
        var p0 = GrtLoad.Parse(doc.Snapshot()).P;
        doc.SetNumber("propellant", "laddermc", p0.laddermc * 1.5);
        Assert.Null(ws.CurrentStateOf(doc));
        var load = doc.Snapshot();
        double now = LadderDriver.StepCharges(GrtLoad.Parse(load).P, GrtLoad.LadderSteps(load))[2];
        Assert.NotEqual(o.Steps[2].ChargeKg, now, 9);

        var obt = vm.NewObt(new ObtPrefs());
        Assert.Equal(Strings.Format("Obt_Velocity", ResultView.Charge(now, vm.Units)), obt.VelocityLabel);
        Assert.Equal("", obt.VelocityText);
        var ballistic = vm.NewBallistic(new BallisticPrefs());
        Assert.Equal(Strings.Format("Ballistic_MvSimulated", ResultView.Charge(now, vm.Units)), ballistic.Sources[0].Text);
    }

    /// <summary>OBT's velocity is the leftmost Measurements tab's average for the charge in use (the selected
    /// ladder step's, else the load's mc); with no such charge there, the computed velocity of that step or load.</summary>
    [SampleFact]
    public async Task Obt_TakesTheLeftmostMeasurementsAverage_ForTheChargeInUse()
    {
        var (_, _, o0) = await Ladder();
        double mc = o0.MainChargeKg, s1 = o0.Steps[1].ChargeKg, s2 = o0.Steps[2].ChargeKg;
        string Kg(double kg) => kg.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        // index 1 is leftmost; it comes second in the file, and the other tab has charges at the same masses
        var xml = $"""
            <appendix>
              <Measurement index="2" hasfocus="false" showinreport="false" title="Right">
                <charge name="" value="{Kg(mc)}"><shot name="" velocity="700" pressure="0" note="" /></charge>
                <charge name="" value="{Kg(s2)}"><shot name="" velocity="700" pressure="0" note="" /></charge>
              </Measurement>
              <Measurement index="1" hasfocus="false" showinreport="false" title="Left">
                <charge name="" value="{Kg(s1)}"><shot name="" velocity="900" pressure="0" note="" /></charge>
                <charge name="" value="{Kg(mc)}"><shot name="" velocity="800" pressure="0" note="" /><shot name="" velocity="810" pressure="0" note="" /></charge>
              </Measurement>
            </appendix>
            """;
        var dir = Directory.CreateTempSubdirectory("grt-dvm-obt-").FullName;
        try
        {
            var path = AppendixFixture.Write(Samples.Load(Samples.Ladder), Path.Combine(dir, "a.grtload"), xml);
            var doc = _ws.Open(path);
            using var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
            await Applied(vm);
            var o = _ws.StateOf(doc)!.Outcome!;
            var vel = vm.Units[Quantity.Velocity];
            string F(double ms) => vel.FromBase(ms).ToString("0." + new string('0', vel.Decimals), System.Globalization.CultureInfo.InvariantCulture);

            Assert.Equal(0, vm.SelectedTab);   // Results in front: the tabs are read anyway
            Assert.Equal(F(805), vm.NewObt(new ObtPrefs()).VelocityText);   // the load's mc
            vm.SelectedLadderRow = vm.LadderRows.Single(r => r.Run == o.Steps[1].Index);
            var obt = vm.NewObt(new ObtPrefs());
            Assert.Equal(F(900), obt.VelocityText);
            Assert.Equal(Strings.Format("Obt_Velocity", ResultView.Charge(s1, vm.Units)), obt.VelocityLabel);
            vm.SelectedLadderRow = vm.LadderRows.Single(r => r.Run == o.Steps[2].Index);   // only in the right tab
            Assert.Equal(F(o.Steps[2].Result.MuzzleVelocity), vm.NewObt(new ObtPrefs()).VelocityText);
        }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>A click on the chart shows the next higher charge, and after the highest the lowest again.</summary>
    [SampleFact]
    public async Task Ladder_NextRow_StepsUpTheChargesAndWraps()
    {
        var (vm, _, _) = await Ladder();
        var rows = vm.LadderRows;
        vm.SelectedLadderRow = rows[0];
        for (int i = 1; i < rows.Count; i++)
        {
            vm.NextLadderRow();
            Assert.Equal(rows[i], vm.SelectedLadderRow);
        }
        vm.NextLadderRow();
        Assert.Equal(rows[0], vm.SelectedLadderRow);
        Assert.Contains(rows[0].Charge, vm.Curves[^1].Label);
    }

    /// <summary>GRT's ▤▲/▼ button: highest charge first, the load leftmost; the selection stays.</summary>
    [SampleFact]
    public async Task Ladder_Descending_ReversesTheStrip_KeepsTheSelection()
    {
        var (vm, _, _) = await Ladder();
        var rows = vm.LadderRows;
        Assert.False(vm.LadderDescending);   // GRT's default, not saved
        vm.SelectedLadderRow = rows[1];
        vm.LadderDescending = true;
        Assert.Equal(rows.Reverse(), vm.LadderRows);
        Assert.Same(rows[1], vm.SelectedLadderRow);
        vm.LadderDescending = false;
        Assert.Equal(rows, vm.LadderRows);
    }

    /// <summary>The strip's ListBox clears its selection when its items are replaced; after ▲/▼ the shown box is
    /// picked again.</summary>
    [SampleFact]
    public async Task Ladder_Descending_ReselectsTheShownBox_AfterTheStripClearedIt()
    {
        var (vm, _, _) = await Ladder();
        vm.SelectedLadderRow = vm.LadderRows[1];
        int run = vm.LadderRows[1].Run;
        vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.LadderRows)) vm.SelectedLadderRow = null; };   // the ListBox
        vm.LadderDescending = true;
        Assert.Equal(run, vm.SelectedLadderRow?.Run);
        vm.LadderDescending = false;
        Assert.Equal(run, vm.SelectedLadderRow?.Run);
    }

    /// <summary>With the strip reversed, a chart click still moves one box right: the next lower charge.</summary>
    [SampleFact]
    public async Task Ladder_Descending_NextRow_StepsDownTheChargesAndWraps()
    {
        var (vm, _, _) = await Ladder();
        vm.LadderDescending = true;
        var rows = vm.LadderRows;
        vm.SelectedLadderRow = rows[0];
        for (int i = 1; i < rows.Count; i++)
        {
            vm.NextLadderRow();
            Assert.Equal(rows[i], vm.SelectedLadderRow);
        }
        vm.NextLadderRow();
        Assert.Equal(rows[0], vm.SelectedLadderRow);
    }

    /// <summary>The order survives a recompute.</summary>
    [SampleFact]
    public async Task Ladder_Descending_SurvivesARecompute()
    {
        var (vm, doc, _) = await Ladder();
        vm.LadderDescending = true;
        var first = vm.LadderRows[0].Run;
        await Computed(doc, () => doc.SetNumber("caliber", "pMaxZul", 100, "bar"));
        Assert.Equal(first, vm.LadderRows[0].Run);
        Assert.True(vm.LadderRows[0].IsLoad);
    }

    [SampleFact]
    public async Task NextLadderRow_NoLadder_DoesNothing()
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        await Applied(vm);
        vm.NextLadderRow();
        Assert.Null(vm.SelectedLadderRow);
    }

    [SampleFact]
    public async Task Ladder_SelectionSurvivesARecompute()
    {
        var (vm, doc, o) = await Ladder();
        var run = o.Steps[1].Index;
        vm.SelectedLadderRow = vm.LadderRows.Single(r => r.Run == run);
        await Computed(doc, () => doc.SetNumber("caliber", "pMaxZul", 100, "bar"));
        Assert.Equal(run, vm.SelectedLadderRow!.Run);
        Assert.Equal(ResultView.Summary(_ws.StateOf(doc)!.Outcome!.Steps[1].Result, vm.Units), vm.Summary);
    }

    [SampleFact]
    public async Task HasMessages_WhenPressureOverMax()
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        await Applied(vm);
        await Computed(doc, () => doc.SetNumber("caliber", "pMaxZul", 100, "bar"));
        Assert.True(vm.HasMessages);
        Assert.Contains(Strings.Get("Flag_PressureOverMax"), vm.Messages);
    }

    FieldGroupViewModel Projectile(DocumentViewModel vm) => vm.Groups.Single(g => g.Def.Section == "projectile");

    [SampleFact]
    public async Task AddToDb_AddsTheLoadsProjectile_InDbUnits()
    {
        using var u = new TempUserDb();
        var dialogs = new FakeDialogs { OnEdit = _ => true };
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, u.Db, dialogs, Inline);
        await vm.AddToDbCommand.ExecuteAsync(Projectile(vm));
        var e = Assert.Single(u.Db.Entries("projectile"));
        Assert.Equal(doc.Get("projectile", "pname") ?? "", e.Get("pname"));
        Assert.Equal("userfile", e.Get("mode"));
        var mm = UnitCatalog.Find(doc.UnitOf("projectile", "Dbul") ?? "mm")!.ToBase(doc.GetNumber("projectile", "Dbul")) * 1000;
        Assert.Equal(mm, double.Parse(e.Get("gdia"), System.Globalization.CultureInfo.InvariantCulture), 9);
        Assert.Single(dialogs.Infos);
    }

    [SampleFact]
    public async Task AddToDb_Caliber_SavesTheWholeCaliberfileRecord()
    {
        using var u = new TempUserDb();
        var dialogs = new FakeDialogs { OnEdit = _ => true };
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, u.Db, dialogs, Inline);
        await vm.AddToDbCommand.ExecuteAsync(vm.Groups.Single(g => g.Def.Section == "caliber"));
        var e = Assert.Single(u.Db.Entries("caliber"));
        foreach (var c in new[] { "R1", "E1", "P1", "ciptype", "c_L3", "c_N" })
            Assert.Equal(doc.GetVar("caliberfile", c) ?? "", e.Get(c));
        Assert.NotEqual("", e.Get("R1"));
    }

    [SampleFact]
    public void AddToDb_WorksWithoutMainDb()
    {
        var vm = new DocumentViewModel(_ws, _ws.Open(Samples.First), _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        Assert.True(vm.AddToDbCommand.CanExecute(Projectile(vm)));
        Assert.False(vm.AddToDbCommand.CanExecute(vm.Groups.Single(g => g.Def.Section == "gun")));
    }

    [SampleFact]
    public async Task AddToDb_Duplicate_CancelAddShowSimilar()
    {
        using var u = new TempUserDb();
        var dialogs = new FakeDialogs { OnEdit = _ => true };
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, u.Db, dialogs, Inline);
        await vm.AddToDbCommand.ExecuteAsync(Projectile(vm));
        var name = doc.Get("projectile", "pname") ?? "";

        dialogs.Duplicates.Enqueue(DuplicateChoice.Cancel);
        await vm.AddToDbCommand.ExecuteAsync(Projectile(vm));
        Assert.Single(u.Db.Entries("projectile"));
        Assert.Equal(name, dialogs.Asked[^1]);

        dialogs.Duplicates.Enqueue(DuplicateChoice.Add);
        await vm.AddToDbCommand.ExecuteAsync(Projectile(vm));
        Assert.Equal(name + " Copy1", u.Db.Entries("projectile")[1].Get("pname"));

        dialogs.Duplicates.Enqueue(DuplicateChoice.ShowSimilar);
        await vm.AddToDbCommand.ExecuteAsync(Projectile(vm));
        Assert.Equal(2, u.Db.Entries("projectile").Count);
        Assert.Equal(name + " Copy1", dialogs.LastPicker?.SearchText);   // the load took the copy's name
    }

    [SampleFact]
    public async Task Pick_OpensAtTheLoadsCurrentEntry()
    {
        using var u = new TempUserDb();
        var dialogs = new FakeDialogs { OnEdit = _ => true };
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, u.Db, dialogs, Inline);
        await vm.AddToDbCommand.ExecuteAsync(Projectile(vm));   // the load's projectile is now listed
        await vm.PickCommand.ExecuteAsync(Projectile(vm));
        var picked = dialogs.LastPicker!.Selected;
        Assert.NotNull(picked);
        Assert.Equal(doc.Get("projectile", "pname"), picked!.Name);
        Assert.Contains(dialogs.LastPicker.Rows, r => r.IsMaker && r.IsExpanded && r.Maker == picked.Maker);
    }

    // A name field clicked while the load's entry is not in either database exactly (GRT's OpenFind "No exact match").

    [SampleFact]
    public async Task Pick_NoExactMatch_Asks_CancelOpensTheWholeList_SavesNothing()   // as Gordon's: its window stays open
    {
        using var u = new TempUserDb();
        var dialogs = new FakeDialogs();
        dialogs.NoMatch.Enqueue(DuplicateChoice.Cancel);
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, u.Db, dialogs, Inline);
        await vm.PickCommand.ExecuteAsync(Projectile(vm));
        Assert.Equal(Strings.Format("Db_NoMatch", doc.Get("projectile", "pname")!), Assert.Single(dialogs.Asked));
        var picker = dialogs.LastPicker!;
        Assert.Equal("", picker.SearchText);
        Assert.Null(picker.Selected);
        Assert.Empty(u.Db.Entries("projectile"));
    }

    [SampleFact]
    public async Task Pick_NoExactMatch_ShowSimilar_SearchesTheName()
    {
        using var u = new TempUserDb();
        var dialogs = new FakeDialogs();
        dialogs.NoMatch.Enqueue(DuplicateChoice.ShowSimilar);
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, u.Db, dialogs, Inline);
        await vm.PickCommand.ExecuteAsync(Projectile(vm));
        Assert.Equal(doc.Get("projectile", "pname"), dialogs.LastPicker!.SearchText);
    }

    [SampleFact]
    public async Task Pick_NoExactMatch_ShowAll_OpensTheWholeList_AsOnANewLoad()
    {
        using var u = new TempUserDb();
        var dialogs = new FakeDialogs();
        dialogs.NoMatch.Enqueue(DuplicateChoice.ShowAll);
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, u.Db, dialogs, Inline);
        await vm.PickCommand.ExecuteAsync(Projectile(vm));
        var picker = dialogs.LastPicker!;
        Assert.Equal("", picker.SearchText);
        Assert.Equal(0, picker.DiameterFilter);
        Assert.Null(picker.Selected);
    }

    [SampleFact]
    public async Task Pick_NoExactMatch_AddToDb_SavesTheEntry_AndTheLoadTakesItsName()
    {
        using var u = new TempUserDb();
        var dialogs = new FakeDialogs
        {
            OnEdit = ed =>
            {
                ed.Document.Set("projectile", "mname", "My Maker");
                ed.Document.Set("projectile", "pname", "My Renamed Bullet");
                return true;
            },
        };
        dialogs.NoMatch.Enqueue(DuplicateChoice.Add);
        var doc = _ws.Open(Samples.First);
        double mass = doc.GetNumber("projectile", "mp");
        var vm = new DocumentViewModel(_ws, doc, _noDb, u.Db, dialogs, Inline);
        await vm.PickCommand.ExecuteAsync(Projectile(vm));

        Assert.Equal("My Renamed Bullet", Assert.Single(u.Db.Entries("projectile")).Get("pname"));
        Assert.Equal("My Renamed Bullet", doc.Get("projectile", "pname"));
        Assert.Equal("My Maker", doc.Get("projectile", "mname"));
        Assert.Equal(mass, doc.GetNumber("projectile", "mp"), 9);
        Assert.Null(dialogs.LastPicker);

        await vm.PickCommand.ExecuteAsync(Projectile(vm));   // now an exact match: straight to the list
        Assert.Single(dialogs.Asked);
        Assert.Equal("My Renamed Bullet", dialogs.LastPicker!.Selected!.Name);
    }

    [SampleFact]
    public async Task Pick_NoExactMatch_AddToDb_EditorCancelled_LeavesTheLoad()
    {
        using var u = new TempUserDb();
        var dialogs = new FakeDialogs { OnEdit = _ => false };
        dialogs.NoMatch.Enqueue(DuplicateChoice.Add);
        var doc = _ws.Open(Samples.First);
        var name = doc.Get("projectile", "pname");
        var vm = new DocumentViewModel(_ws, doc, _noDb, u.Db, dialogs, Inline);
        await vm.PickCommand.ExecuteAsync(Projectile(vm));
        Assert.Empty(u.Db.Entries("projectile"));
        Assert.Equal(name, doc.Get("projectile", "pname"));
    }

    // His N550 (other Qex) shared maker, name and date with GRT's, so a click opened on GRT's entry.

    [SampleFact]
    public async Task Pick_SameNameOtherValues_Asks()
    {
        using var u = new TempUserDb();
        var doc = _ws.Open(Samples.First);
        var mine = DbEntry.EntryFromLoad("projectile", doc);
        u.Db.Add("projectile", mine.With("g1bc", (Math.Max(0.1, doc.GetNumber("projectile", "g1bc")) * 1.1).ToString(System.Globalization.CultureInfo.InvariantCulture)));
        var dialogs = new FakeDialogs();
        dialogs.NoMatch.Enqueue(DuplicateChoice.Cancel);
        var vm = new DocumentViewModel(_ws, doc, _noDb, u.Db, dialogs, Inline);
        await vm.PickCommand.ExecuteAsync(Projectile(vm));
        Assert.Equal(Strings.Format("Db_NoMatch", doc.Get("projectile", "pname")!), Assert.Single(dialogs.Asked));
    }

    [SampleFact]
    public async Task Pick_SameNameOtherValues_AddToDb_SavesACopy_TheLoadTakesItsName()
    {
        using var u = new TempUserDb();
        var doc = _ws.Open(Samples.First);
        var name = doc.Get("projectile", "pname")!;
        u.Db.Add("projectile", DbEntry.EntryFromLoad("projectile", doc).With("g1bc", "0.999"));
        var dialogs = new FakeDialogs { OnEdit = _ => true };
        dialogs.NoMatch.Enqueue(DuplicateChoice.Add);
        var vm = new DocumentViewModel(_ws, doc, _noDb, u.Db, dialogs, Inline);
        await vm.PickCommand.ExecuteAsync(Projectile(vm));
        Assert.Equal(name + " Copy1", doc.Get("projectile", "pname"));
        await vm.PickCommand.ExecuteAsync(Projectile(vm));   // now it matches: straight to the list, on the copy
        Assert.Single(dialogs.Asked);
        Assert.Equal(name + " Copy1", dialogs.LastPicker!.Selected!.Name);
    }

    [SampleTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Pick_UserAndGrtShareTheName_OpensOnTheOneWithTheLoadsValues(bool userHoldsTheLoad)
    {
        var dir = Directory.CreateTempSubdirectory("grtpick-").FullName;
        try
        {
            var doc = _ws.Open(Samples.First);
            var load = DbEntry.EntryFromLoad("projectile", doc);
            var other = load.With("g1bc", "0.999");
            var grt = userHoldsTheLoad ? other : load;
            var cols = DbEntry.Columns["projectile"].Where(c => c != "mode").ToList();
            string Q(string v) => "'" + v.Replace("'", "''") + "'";
            using var db = ReloadingDb.Open(TestSupport.GrtTestDb.Create(dir,
                $"INSERT INTO projectile(id,{string.Join(",", cols)},mode) VALUES(9,{string.Join(",", cols.Select(c => Q(grt.Get(c))))},'');"));
            using var u = new TempUserDb();
            u.Db.Add("projectile", userHoldsTheLoad ? load : other);
            var dialogs = new FakeDialogs();
            var vm = new DocumentViewModel(_ws, doc, db, u.Db, dialogs, Inline);
            await vm.PickCommand.ExecuteAsync(Projectile(vm));
            Assert.Empty(dialogs.Asked);
            Assert.Equal(userHoldsTheLoad, dialogs.LastPicker!.Selected!.User != null);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    /// <summary>Renamed in the editor to a maker + name + lot GRT already has, the entry is saved as "… Copy1",
    /// never as a second entry under GRT's key.</summary>
    [SampleTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AddToDb_RenamedToAGrtEntry_IsSavedAsACopy(bool fromPick)
    {
        var dir = Directory.CreateTempSubdirectory("grtadd-").FullName;
        try
        {
            using var db = ReloadingDb.Open(TestSupport.GrtTestDb.Create(dir,
                "INSERT INTO projectile(id,mname,pname,lotid,mode) VALUES(7,'Zmaker','Zbullet','','');"));
            using var u = new TempUserDb();
            var dialogs = new FakeDialogs
            {
                OnEdit = ed =>
                {
                    ed.Document.Set("projectile", "mname", "Zmaker");
                    ed.Document.Set("projectile", "pname", "Zbullet");
                    ed.Document.Set("projectile", "lotid", "");
                    return true;
                },
            };
            dialogs.NoMatch.Enqueue(DuplicateChoice.Add);
            var doc = _ws.Open(Samples.First);
            var vm = new DocumentViewModel(_ws, doc, db, u.Db, dialogs, Inline);
            if (fromPick) await vm.PickCommand.ExecuteAsync(Projectile(vm));
            else await vm.AddToDbCommand.ExecuteAsync(Projectile(vm));
            Assert.Equal("Zbullet Copy1", Assert.Single(u.Db.Entries("projectile")).Get("pname"));
            Assert.Equal("Zbullet Copy1", doc.Get("projectile", "pname"));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [SampleFact]
    public async Task Pick_BlankName_OpensTheList_NoQuestion()
    {
        using var u = new TempUserDb();
        var dialogs = new FakeDialogs();
        var doc = _ws.Open(Samples.First);
        doc.Set("projectile", "pname", "");
        var vm = new DocumentViewModel(_ws, doc, _noDb, u.Db, dialogs, Inline);
        await vm.PickCommand.ExecuteAsync(Projectile(vm));
        Assert.Empty(dialogs.Asked);
        Assert.NotNull(dialogs.LastPicker);
        Assert.Equal("", dialogs.LastPicker!.SearchText);
    }

    [SampleFact]
    public async Task AddToDb_UnreadableUserFile_ShowsError()
    {
        using var u = new TempUserDb();
        File.WriteAllText(u.Db.PathOf("projectile"), "garbage");
        var dialogs = new FakeDialogs();
        var vm = new DocumentViewModel(_ws, _ws.Open(Samples.First), _noDb, u.Db, dialogs, Inline);
        await vm.AddToDbCommand.ExecuteAsync(Projectile(vm));
        Assert.StartsWith("User database:", Assert.Single(dialogs.Errors));
        Assert.Equal("garbage", File.ReadAllText(u.Db.PathOf("projectile")));
    }

    [SampleFact]
    public async Task AddToDb_OpensTheEditorFilledFromTheLoad_SavesWhatTheUserNamed()
    {
        using var u = new TempUserDb();
        string? shown = null;
        var dialogs = new FakeDialogs
        {
            OnEdit = ed =>
            {
                shown = ed.Document.Get("projectile", "pname");
                ed.Document.Set("projectile", "pname", "My Renamed Bullet");
                return true;
            },
        };
        var doc = _ws.Open(Samples.First);
        var before = doc.Get("projectile", "pname") ?? "";
        var vm = new DocumentViewModel(_ws, doc, _noDb, u.Db, dialogs, Inline);
        await vm.AddToDbCommand.ExecuteAsync(Projectile(vm));
        Assert.Equal(before, shown);
        Assert.Equal("My Renamed Bullet", Assert.Single(u.Db.Entries("projectile")).Get("pname"));
        Assert.Equal(Strings.Format("UserDb_Added", "My Renamed Bullet"), Assert.Single(dialogs.Infos));
    }

    [SampleFact]
    public async Task AddToDb_Renamed_TheLoadTakesTheSavedName_SoTheNextPickIsAnExactMatch()
    {
        using var u = new TempUserDb();
        var dialogs = new FakeDialogs
        {
            OnEdit = ed => { ed.Document.Set("projectile", "pname", "My Renamed Bullet"); return true; },
        };
        var doc = _ws.Open(Samples.First);
        double mass = doc.GetNumber("projectile", "mp");
        var vm = new DocumentViewModel(_ws, doc, _noDb, u.Db, dialogs, Inline);
        await vm.AddToDbCommand.ExecuteAsync(Projectile(vm));

        Assert.Equal("My Renamed Bullet", doc.Get("projectile", "pname"));
        Assert.Equal(mass, doc.GetNumber("projectile", "mp"), 9);

        await vm.PickCommand.ExecuteAsync(Projectile(vm));
        Assert.Empty(dialogs.Asked);
        Assert.Equal("My Renamed Bullet", dialogs.LastPicker!.Selected!.Name);
    }

    [SampleFact]
    public async Task AddToDb_EditorCancelled_AddsNothing()
    {
        using var u = new TempUserDb();
        var dialogs = new FakeDialogs { OnEdit = _ => false };
        var vm = new DocumentViewModel(_ws, _ws.Open(Samples.First), _noDb, u.Db, dialogs, Inline);
        await vm.AddToDbCommand.ExecuteAsync(Projectile(vm));
        Assert.Empty(u.Db.Entries("projectile"));
        Assert.Empty(dialogs.Infos);
    }

    [SampleFact]
    public async Task GunDb_Match_OpensWithItSelected_NoPrompt()
    {
        using var u = new TempUserDb();
        var doc = _ws.Open(Samples.First);
        var name = doc.Get("gun", "GunName") ?? "";
        u.Db.Add("gun", DbEntry.Blank("gun").With("name", name).With("data", GunData.FromLoad(doc, name)));
        var d = new FakeDialogs();
        var vm = new DocumentViewModel(_ws, doc, _noDb, u.Db, d, Inline);

        await vm.GunDbCommand.ExecuteAsync(null);

        Assert.Empty(d.Asked);
        Assert.Equal(name, Assert.Single(d.GunDbs).Selected!.Name);
    }

    [SampleFact]
    public async Task GunDb_NoMatch_AddToDb_EditorRename_Saved_AndSelected()
    {
        using var u = new TempUserDb();
        var doc = _ws.Open(Samples.First);
        doc.Set("gun", "GunName", "My Rifle");
        var d = new FakeDialogs { OnEditGun = e => { e.Name = "Renamed Gun"; return true; } };
        d.GunNoMatch.Enqueue(GunNoMatchChoice.AddToDb);
        var vm = new DocumentViewModel(_ws, doc, _noDb, u.Db, d, Inline);

        await vm.GunDbCommand.ExecuteAsync(null);

        Assert.Equal(Strings.Format("Db_NoMatch", "My Rifle"), Assert.Single(d.Asked));
        Assert.Equal(["Renamed Gun"], u.Db.Entries("gun").Select(e => e.Get("name")));
        Assert.Equal("Renamed Gun", Assert.Single(d.GunDbs).Selected!.Name);
    }

    [SampleFact]
    public async Task GunDb_NoMatch_AddToDb_PutsTheSavedGunOnTheLoad_SoTheNextOpenMatches()
    {
        using var u = new TempUserDb();
        var doc = _ws.Open(Samples.First);
        doc.Set("gun", "GunName", "");
        var d = new FakeDialogs { OnEditGun = e => { e.Name = "Renamed Gun"; return true; } };
        d.GunNoMatch.Enqueue(GunNoMatchChoice.AddToDb);
        var vm = new DocumentViewModel(_ws, doc, _noDb, u.Db, d, Inline);

        await vm.GunDbCommand.ExecuteAsync(null);
        Assert.Equal("Renamed Gun", doc.Get("gun", "GunName"));

        await vm.GunDbCommand.ExecuteAsync(null);   // Asked "No exact match" again
        Assert.Single(d.Asked);
        Assert.Equal("Renamed Gun", d.GunDbs[1].Selected!.Name);
    }

    [SampleFact]
    public async Task GunDb_NoMatch_Cancel_SavesNothing_OpensNothing()
    {
        using var u = new TempUserDb();
        var d = new FakeDialogs();
        d.GunNoMatch.Enqueue(GunNoMatchChoice.Cancel);
        var vm = new DocumentViewModel(_ws, _ws.Open(Samples.First), _noDb, u.Db, d, Inline);

        await vm.GunDbCommand.ExecuteAsync(null);

        Assert.False(File.Exists(u.Db.PathOf("gun")));
        Assert.Empty(d.GunDbs);
    }

    [SampleFact]
    public async Task GunDb_NoMatch_AddToDb_EditorCancelled_SavesNothing_OpensNothing()
    {
        using var u = new TempUserDb();
        var d = new FakeDialogs { OnEditGun = _ => false };
        d.GunNoMatch.Enqueue(GunNoMatchChoice.AddToDb);
        var vm = new DocumentViewModel(_ws, _ws.Open(Samples.First), _noDb, u.Db, d, Inline);

        await vm.GunDbCommand.ExecuteAsync(null);

        Assert.False(File.Exists(u.Db.PathOf("gun")));
        Assert.Empty(d.GunDbs);
    }

    [SampleFact]
    public async Task GunDb_NoMatch_WithGunsSaved_OffersSelect_WhichOpensTheDatabase()
    {
        using var u = new TempUserDb();
        var doc = _ws.Open(Samples.First);
        var other = GunData.Read(GunData.FromLoad(doc, "Other Gun"))!.Data;
        other.Set("gun", "xe", "1");   // another gun's values (the same values under another name match)
        u.Db.Add("gun", DbEntry.Blank("gun").With("name", "Other Gun").With("data", GunData.FromLoad(other, "Other Gun")));
        var d = new FakeDialogs();
        d.GunNoMatch.Enqueue(GunNoMatchChoice.Select);
        var vm = new DocumentViewModel(_ws, doc, _noDb, u.Db, d, Inline);

        await vm.GunDbCommand.ExecuteAsync(null);

        Assert.Equal([true], d.GunNoMatchCanSelect);
        Assert.Single(u.Db.Entries("gun"));
        Assert.Equal(["Other Gun"], Assert.Single(d.GunDbs).Rows.Select(r => r.Name));
    }

    // A load named "Krieger-1 Copy1" with Krieger-1's values asked "No exact match" on every open.
    [SampleFact]
    public async Task GunDb_CopyNamedLoad_OpensWithTheOriginalGunSelected_WithoutAsking()
    {
        using var u = new TempUserDb();
        var doc = _ws.Open(Samples.First);
        u.Db.Add("gun", DbEntry.Blank("gun").With("name", "Krieger-1").With("data", GunData.FromLoad(doc, "Krieger-1")));
        doc.Set("gun", "GunName", "Krieger-1 Copy1");
        var d = new FakeDialogs();
        var vm = new DocumentViewModel(_ws, doc, _noDb, u.Db, d, Inline);

        await vm.GunDbCommand.ExecuteAsync(null);

        Assert.Empty(d.GunNoMatchCanSelect);
        Assert.Single(u.Db.Entries("gun"));
        Assert.Equal("Krieger-1", Assert.Single(d.GunDbs).Selected!.Name);
    }

    [SampleFact]
    public async Task GunDb_NoMatch_BlankGunName_AsksWithoutEmptyQuotes()
    {
        using var u = new TempUserDb();
        var doc = _ws.Open(Samples.First);
        doc.Set("gun", "GunName", "");
        var d = new FakeDialogs();
        var vm = new DocumentViewModel(_ws, doc, _noDb, u.Db, d, Inline);

        await vm.GunDbCommand.ExecuteAsync(null);

        Assert.Equal(Strings.Get("GunDb_NoMatchUnnamed"), Assert.Single(d.Asked));
    }

    [SampleFact]
    public async Task GunDb_NoMatch_EmptyDatabase_DoesNotOfferSelect()
    {
        using var u = new TempUserDb();
        var d = new FakeDialogs();
        var vm = new DocumentViewModel(_ws, _ws.Open(Samples.First), _noDb, u.Db, d, Inline);

        await vm.GunDbCommand.ExecuteAsync(null);

        Assert.Equal([false], d.GunNoMatchCanSelect);
    }

    [SampleFact]
    public async Task GunDb_DamagedFile_NoPrompt_OpensToShowTheError()
    {
        using var u = new TempUserDb();
        File.WriteAllText(u.Db.PathOf("gun"), "<GordonsReloadingTool><gunfile><var");
        var d = new FakeDialogs();
        var vm = new DocumentViewModel(_ws, _ws.Open(Samples.First), _noDb, u.Db, d, Inline);

        await vm.GunDbCommand.ExecuteAsync(null);

        Assert.Empty(d.Asked);
        Assert.NotNull(Assert.Single(d.GunDbs).UserError);
    }

    [SampleFact]
    public void CaliberRow_HasTheRifle()
    {
        var vm = new DocumentViewModel(_ws, _ws.Open(Samples.First), _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        var row = (SearchRow)vm.LeftRows[0];
        Assert.Same(vm.GunDbCommand, row.Gun);
        Assert.False(((SearchRow)vm.ProjectileRows[0]).HasGun);
    }

    [SampleFact]
    public void AppendixTabs_InIndexOrder_ResultsSelected()
    {
        var dir = Directory.CreateTempSubdirectory("grt-dvm-appendix-").FullName;
        try
        {
            var path = AppendixFixture.Write(Samples.Load(Samples.Ladder), Path.Combine(dir, "a.grtload"));
            using var vm = new DocumentViewModel(_ws, _ws.Open(path), _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
            Assert.Equal(["My Note", "Imported Measurement", "Pictures", "Group 1", "Old Report"], vm.AppendixTabs.Select(t => t.Title));
            Assert.Equal(0, vm.SelectedTab);   // Results, not the saved focus tab
            Assert.False(vm.Document.Changed);
        }
        finally { Directory.Delete(dir, true); }
    }

    [SampleFact]
    public void NoAppendix_ResultsSelected()
    {
        using var vm = new DocumentViewModel(_ws, _ws.Open(Samples.Load(Samples.Ladder)), _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        Assert.Empty(vm.AppendixTabs);
        Assert.Equal(0, vm.SelectedTab);
    }

    [SampleAvaloniaFact]
    public void Dispose_ReleasesTheGalleryPictures()
    {
        var dir = Directory.CreateTempSubdirectory("grt-dvm-appendix-").FullName;
        try
        {
            var path = AppendixFixture.Write(Samples.Load(Samples.Ladder), Path.Combine(dir, "a.grtload"));
            var vm = new DocumentViewModel(_ws, _ws.Open(path), _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
            var card = vm.AppendixTabs.OfType<GalleryTabViewModel>().Single().Cards[0];
            Assert.True(card.HasImage);
            vm.Dispose();
            Assert.Null(card.Image);
        }
        finally { Directory.Delete(dir, true); }
    }

    [SampleFact]
    public async Task CurveFocusIdx_IsWrittenOnSelection()
    {
        var (vm, doc, o) = await Ladder();
        var step = o.Steps[1];
        vm.SelectedLadderRow = vm.LadderRows.Single(r => r.Run == step.Index);
        Assert.Equal(step.Index + 1, doc.CurveFocusIdx);
        vm.SelectedLadderRow = vm.LadderRows.Single(r => r.IsLoad);
        Assert.Equal(0, doc.CurveFocusIdx);
    }

    [SampleFact]
    public async Task CurveFocusIdx_IsAppliedOnOpen_AndSurvivesSaveAndReopen()
    {
        var dir = Directory.CreateTempSubdirectory("grtfocus-").FullName;
        try
        {
            var path = Path.Combine(dir, "l.grtload");
            File.Copy(Samples.Load(Samples.Ladder), path);
            var (vm, doc, o) = await Ladder();
            var step = o.Steps[2];
            vm.SelectedLadderRow = vm.LadderRows.Single(r => r.Run == step.Index);
            GrtLoadFile.Save(doc, path);
            using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
            var again = ws.Open(path);
            var vm2 = new DocumentViewModel(ws, again, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
            await Applied(vm2);
            Assert.Equal(step.Index, vm2.SelectedLadderRow!.Run);
        }
        finally { Directory.Delete(dir, true); }
    }

    [SampleFact]
    public async Task CurveFocusIdx_PastTheLastStep_SelectsTheLoad()
    {
        var doc = _ws.Open(Samples.Load(Samples.Ladder));
        doc.CurveFocusIdx = 999;
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        await Applied(vm);
        Assert.True(vm.SelectedLadderRow!.IsLoad);
    }

    /// <summary>A shorter ladder drops the selected step: the load is selected and the document says so too
    /// (the report underlines the load's charge, a save keeps 0).</summary>
    [SampleFact]
    public async Task CurveFocusIdx_StepGoneAfterARecompute_IsTheLoad()
    {
        var (vm, doc, o) = await Ladder();
        var last = o.Steps[^1];
        vm.SelectedLadderRow = vm.LadderRows.Single(r => r.Run == last.Index);
        Assert.Equal(last.Index + 1, doc.CurveFocusIdx);
        await Computed(doc, () => doc.SetNumber("propellant", "laddercnt", 2, ""));
        Assert.True(vm.SelectedLadderRow!.IsLoad);
        Assert.Equal(0, doc.CurveFocusIdx);
    }

    /// <summary>The heading's charge and the ladder's use the Powder mass field's unit (not the "charge" key's),
    /// for the load and a step alike, so the unit doesn't flip when a box is clicked.</summary>
    [SampleFact]
    public async Task Charge_FollowsThePowderMassUnit_ForTheLoadAndAStep()
    {
        var (vm, _, o) = await Ladder();
        _ws.SetUnits(UnitSet.Metric.With("mc", UnitCatalog.Grain));   // "charge" stays g
        Assert.EndsWith(" gr", vm.ResultLine1[^1].Value);
        Assert.All(vm.LadderRows, r => Assert.EndsWith(" gr", r.Charge));
        vm.SelectedLadderRow = vm.LadderRows.Single(r => r.Run == o.Steps[0].Index);
        Assert.EndsWith(" gr", vm.ResultLine1[^1].Value);
    }

    [SampleFact]
    public async Task Undo_RefreshesEveryField_ClearingAnInvalidOne()
    {
        var doc = _ws.Open(Samples.First);
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        await Applied(vm);
        var oal = vm.Groups[0].Fields.Single(f => f.Def.Name == "oal");
        var mc = vm.Groups.Single(g => g.Def.Section == "propellant").Fields.Single(f => f.Def.Name == "mc");
        var before = oal.Text;
        Assert.NotEqual("70", before);
        oal.Text = "70";
        mc.Text = "abc";
        Assert.True(mc.IsInvalid);
        doc.Undo();
        Assert.Equal(before, oal.Text);
        Assert.False(mc.IsInvalid);
    }

    [SampleFact]
    public async Task LeakageCommand_OpensTheEditor_InTheGridsUnits()
    {
        var doc = _ws.Open(Samples.Load("031 leak gap and round hole"));
        _ws.SetUnits(UnitSet.Imperial);
        var d = new FakeDialogs();
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), d, Inline);
        Assert.Same(vm.LeakageCommand, vm.LeftRows.OfType<InfoRow>().Single(r => r.Label == Strings.Get("Grid_Leakage")).Edit);
        await vm.LeakageCommand.ExecuteAsync(null);
        var editor = Assert.Single(d.Leakages);
        Assert.Equal(("in", "in²"), (editor.Items[0].LengthUnit, editor.Items[0].AreaUnit));
        Assert.Equal("1.9887", editor.Items[0].PositionText);
        editor.Items[1].WidthText = "0.1";
        editor.Apply();
        Assert.Equal(0.00254, doc.ToEngineInputs().W.Leakage![1].Width, 12);
    }
    // GRT's kErr_laddermc on the powder mass row: shown, not blocking.
    [SampleFact]
    public void LadderError_FlagsThePowderMassRow_AndClearsWhenFixed()
    {
        var doc = _ws.Open(Samples.Load(Samples.Ladder));
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        var mc = F(vm, "propellant", "mc");
        var laddermc = F(vm, "propellant", "laddermc");
        Assert.Null(mc.LoadError);
        var gap = laddermc.Text;
        laddermc.Text = "0";
        Assert.Equal(Strings.Get("Err_laddermc"), mc.LoadError);
        Assert.False(mc.IsInvalid);                  // the value itself is fine: assistants still write it
        Assert.False(laddermc.IsInvalid);
        laddermc.Text = gap;
        Assert.Null(mc.LoadError);
    }

    [SampleFact]
    public void LadderError_ShowsOnOpen_AndForCustomSteps()
    {
        var doc = _ws.Open(Samples.Load(Samples.Ladder));
        var edit = LadderStepsEdit.Open(doc.Snapshot());
        edit.Custom = true;
        edit.SetGap(1, 0);                           // an error step
        doc.SetElement("propellant", edit.Xml());
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        Assert.Equal(Strings.Get("Err_laddermc"), F(vm, "propellant", "mc").LoadError);
        edit.SetGap(1, edit.Gap(0));
        doc.SetElement("propellant", edit.Xml());
        Assert.Null(F(vm, "propellant", "mc").LoadError);
    }

    /// <summary>The ladder check (a whole-load serialise + parse) runs only for a change it reads: mc, the ladder
    /// values or steps, or the whole load (undo/redo), not for every other field (review3 M4).</summary>
    [SampleFact]
    public void LadderCheck_RunsOnlyForTheValuesItReads()
    {
        var doc = _ws.Open(Samples.Load(Samples.Ladder));
        var vm = new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), Inline);
        var mc = F(vm, "propellant", "mc");
        var check = mc.Check!;
        var runs = 0;
        mc.Check = () => { runs++; return check(); };
        doc.Set("gun", "GunName", "Other");
        doc.Set("cartridge", "comment", "x");
        Assert.Equal(0, runs);
        F(vm, "propellant", "laddermc").Text = "0";
        Assert.Equal(1, runs);
        Assert.Equal(Strings.Get("Err_laddermc"), mc.LoadError);
        doc.Undo();
        Assert.Equal(2, runs);
        Assert.Null(mc.LoadError);
    }
}
