// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>GRT's blue ◇ info buttons on Bullet resistance and Construction / Material.</summary>
public sealed class InfoWindowTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    public void Dispose() { _ws.Dispose(); _noDb.Dispose(); }

    [SampleAvaloniaFact]
    public void OnlyBulletResistanceAndMaterial_HaveAnInfoButton()
    {
        var vm = new DocumentViewModel(_ws, _ws.Open(Samples.First), _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        var withInfo = vm.Groups.SelectMany(g => g.Fields).Where(f => f.HasInfoWindow).Select(f => f.Def.Section + "." + f.Def.Name);
        Assert.Equal(new[] { "projectile.gfriction", "projectile.gUBCS" }, withInfo.Order());
    }

    [SampleAvaloniaFact]
    public void InfoButtons_OpenTheirWindows()
    {
        var dialogs = new FakeDialogs();
        var vm = new DocumentViewModel(_ws, _ws.Open(Samples.First), _noDb, TestUserDb.Unused(), dialogs, a => a());
        FieldViewModel F(string n) => vm.Groups.SelectMany(g => g.Fields).Single(f => f.Def.Section == "projectile" && f.Def.Name == n);
        F("gfriction").InfoWindow!.Execute(null);
        F("gUBCS").InfoWindow!.Execute(null);
        Assert.Equal(new[] { "friction", "material" }, dialogs.InfoWindows);
    }

    [Fact]
    public void Material_HasGrtsThirteenBulletTypes_InGrtsOrder()
    {
        var vm = new InfoMaterialViewModel();
        Assert.Equal(13, vm.Types.Count);
        Assert.Equal("icn_bullet_type_jacketed_a", vm.Types[0].Image);
        Assert.Equal("icn_bullet_type_solid_copper_c", vm.Types[12].Image);
        Assert.Equal("Solid copper - stress relief", vm.Types[11].Name);
        Assert.Equal("Solid **soft lead** bullet", vm.Types[4].Description);
        Assert.Contains("\n**ATTENTION!\nProjectiles with relief grooves are NOT driving band projectiles!**", vm.Types[9].Description);
    }

    [Fact]
    public void Material_Selecting_ShowsThatTypesNameAndText()
    {
        var vm = new InfoMaterialViewModel();
        Assert.Equal(0, vm.SelectedIndex);
        vm.SelectedIndex = 1;
        Assert.Equal("Standard", vm.Selected.Name);
        Assert.Equal("Regular partly jacketed bullet of normal wall thickness with lead core", vm.Selected.Description);
    }

    /// <summary>The list is a translatable text: a part a translation broke (a ':' dropped) is left out, and an image
    /// name that is not one of ours shows no picture, rather than the ◇ button throwing.</summary>
    [AvaloniaFact]
    public void Material_BrokenTranslation_SkipsBadParts_MissingPictureIsNull()
    {
        var vm = new InfoMaterialViewModel("0 icn_bullet_type_jacketed_a Standard;0:no_such_picture:Gone:Text;"
            + "0:icn_bullet_type_jacketed_b:Standard:Partly jacketed");
        Assert.Equal(["no_such_picture", "icn_bullet_type_jacketed_b"], vm.Types.Select(t => t.Image));
        Assert.Null(vm.Types[0].Picture);
        Assert.NotNull(vm.Types[1].Picture);
        Assert.Equal("Gone", vm.Selected.Name);
    }

    [Fact]
    public void Material_NothingUsable_SelectedIsBlank()
    {
        var vm = new InfoMaterialViewModel("broken");
        Assert.Empty(vm.Types);
        Assert.Equal("", vm.Selected.Name);
    }

    [AvaloniaFact]
    public void FrictionWindow_ShowsAttentionText_AndCloses()
    {
        var w = new InfoFrictionWindow();
        w.Show();
        var text = string.Join(" ", w.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Inlines?.Count > 0
            ? string.Concat(t.Inlines.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text)) : t.Text));
        Assert.Contains("ATTENTION!", text);
        Assert.Contains("DO NOT USE THIS FOR ORDINARY JACKETED BULLETS!", text);
        Assert.Equal("Info - Bullet resistance (bore friction)", w.Title);
        w.GetVisualDescendants().OfType<Button>().Single(b => b.IsCancel)
            .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.False(w.IsVisible);
    }

    [AvaloniaFact]
    public void MaterialWindow_ShowsEveryPicture_AndClickingOneSelectsIt()
    {
        var vm = new InfoMaterialViewModel();
        var w = new InfoMaterialWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Info - Bullet build and material", w.Title);
        var strip = w.FindControl<ListBox>("Strip")!;
        Assert.Equal(13, strip.ItemCount);
        Assert.All(vm.Types, t => Assert.NotNull(t.Picture));
        strip.SelectedIndex = 7;
        Assert.Equal("Solid brass", vm.Selected.Name);
        Assert.Equal(vm.Types[7].Picture, w.FindControl<Image>("Big")!.Source);
        w.Close();
    }

    // GRT locks the jump behind its warning (renamed Primer impulse jump).
    DocumentViewModel Vm(FakeDialogs d, Action<LoadDocument>? setup = null, bool straight = true)
    {
        var doc = _ws.Open(Samples.First);
        if (straight) MakeStraightWall(doc);
        setup?.Invoke(doc);
        return new DocumentViewModel(_ws, doc, _noDb, TestUserDb.Unused(), d, a => a());
    }

    /// <summary>Takes the shoulder out of the load's caliberfile (L1, P2 0): the sample's 30-06 becomes straight-wall.</summary>
    internal static void MakeStraightWall(LoadDocument doc)
    {
        doc.SetVar("caliberfile", "L1", "0.00");
        doc.SetVar("caliberfile", "P2", "0.00");
        Assert.True(DocumentViewModel.JumpAvailable(doc));
    }

    const string NotStraightTip = "Only available for straight-wall cartridges. Unlock to use it for this cartridge anyway.";

    // A case that isn't straight-wall greys the jump out with a tip; the value stays.
    // Behind an Unlock button that can turn the restriction off for the load.
    [SampleAvaloniaFact]
    public void PrimerImpulseJump_NotStraightWall_IsGreyedWithTip_ValueKept()
    {
        var vm = Vm(new FakeDialogs(), d => { d.Set("gun", "gjump", "0.5", "mm", "decimal"); d.Set("gun", "gjumpUnlock", "false", type: "boolean"); },
            straight: false);
        var jump = Jump(vm);
        Assert.False(DocumentViewModel.JumpAvailable(vm.Document));
        Assert.True(jump.IsMuted);
        Assert.True(jump.IsLocked);
        Assert.Equal(NotStraightTip, jump.Tip);
        Assert.Equal(NotStraightTip, jump.UnlockTip);
        Assert.Equal("0.5", vm.Document.Get("gun", "gjump"));
        Assert.Equal(0, GrtLoad.Parse(vm.Document.Xml).W.gjump);

        MakeStraightWall(vm.Document);   // another caliber: usable again, and the solver takes the value
        Assert.False(jump.IsMuted);
        Assert.Null(jump.Tip);
        Assert.False(jump.IsLocked);   // it has a value, so it opens as GRT does
        Assert.Equal(0.0005, GrtLoad.Parse(vm.Document.Xml).W.gjump, 9);
    }

    [SampleAvaloniaFact]
    public void PrimerImpulseJump_UnknownCase_IsGreyed()
    {
        var vm = Vm(new FakeDialogs(), d => d.ReplaceSection(new System.Xml.Linq.XElement("caliberfile")), straight: false);
        Assert.True(Jump(vm).IsMuted);
        Assert.True(Jump(vm).IsLocked);
        Assert.Equal(NotStraightTip, Jump(vm).Tip);
    }

    [SampleAvaloniaFact]
    public void PrimerImpulseJump_GreyedRow_ShowsUnlockWithTheTip_NoTextBox()
    {
        var vm = Vm(new FakeDialogs(), straight: false);
        var w = new Window { Content = new PropertyGrid { Rows = vm.LeftRows }, Width = 600, Height = 900 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain(w.GetVisualDescendants().OfType<TextBox>(), b => b.DataContext == Jump(vm) && b.IsEffectivelyVisible);
        var unlock = w.GetVisualDescendants().OfType<Button>().Single(b => b.DataContext == Jump(vm) && b.IsEffectivelyVisible
            && b.Command == Jump(vm).Unlock);
        Assert.Equal(NotStraightTip, ToolTip.GetTip(unlock));
        w.Close();
    }

    // Shallow shoulders (7.62 x 39, 9.3 x 62, .35 Whelen) jump too, so the straight-wall
    // restriction can be turned off for a load: Unlock asks first, then GRT's warning; the solver then takes the jump.
    [SampleAvaloniaFact]
    public void PrimerImpulseJump_NotStraightWall_UnlockAnyway_UsesTheJump()
    {
        var dialogs = new FakeDialogs { GjumpUnlock = true };
        dialogs.Confirms.Enqueue(true);
        var vm = Vm(dialogs, d => d.Set("gun", "gjump", "0", "mm", "decimal"), straight: false);
        Jump(vm).Unlock!.Execute(null);
        Assert.Contains(dialogs.Asked, c => c.Contains("7.62 x 39") && c.Contains("Use it for this load anyway?"));
        Assert.Equal(new[] { "gjump" }, dialogs.InfoWindows);
        Assert.Equal("true", vm.Document.Get("gun", "gjumpAnyCase"));
        Assert.Equal("true", vm.Document.Get("gun", "gjumpUnlock"));
        var jump = Jump(vm);
        Assert.False(jump.IsMuted);
        Assert.False(jump.IsLocked);
        Assert.Null(jump.Tip);
        Assert.False(DocumentViewModel.JumpAvailable(vm.Document));   // still not straight-wall, only allowed

        vm.Document.Set("gun", "gjump", "0.5", "mm", "decimal");
        Assert.Equal(0.0005, GrtLoad.Parse(vm.Document.Xml).W.gjump, 9);
    }

    [SampleAvaloniaFact]
    public void PrimerImpulseJump_NotStraightWall_UnlockDeclined_StaysGreyed()
    {
        var dialogs = new FakeDialogs { GjumpUnlock = true };
        dialogs.Confirms.Enqueue(false);
        var vm = Vm(dialogs, d => { d.Set("gun", "gjump", "0.5", "mm", "decimal"); d.Set("gun", "gjumpUnlock", "false", type: "boolean"); },
            straight: false);
        Jump(vm).Unlock!.Execute(null);
        Assert.Empty(dialogs.InfoWindows);
        Assert.Null(vm.Document.Get("gun", "gjumpAnyCase"));
        Assert.True(Jump(vm).IsMuted);
        Assert.True(Jump(vm).IsLocked);
        Assert.Equal(0, GrtLoad.Parse(vm.Document.Xml).W.gjump);
    }

    [SampleAvaloniaFact]
    public void PrimerImpulseJump_NotStraightWall_SavedJump_OpensAsSoonAsAllowed()
    {
        var dialogs = new FakeDialogs();
        dialogs.Confirms.Enqueue(true);
        var vm = Vm(dialogs, d => { d.Set("gun", "gjump", "0.5", "mm", "decimal"); d.Set("gun", "gjumpUnlock", "false", type: "boolean"); },
            straight: false);
        Jump(vm).Unlock!.Execute(null);
        Assert.Empty(dialogs.InfoWindows);   // a load with a jump opens without GRT's warning, as on a straight case
        Assert.False(Jump(vm).IsLocked);
        Assert.Equal(0.0005, GrtLoad.Parse(vm.Document.Xml).W.gjump, 9);
    }
    static FieldViewModel Jump(DocumentViewModel vm) => vm.Groups.SelectMany(g => g.Fields).Single(f => f.Def.Name == "gjump");

    [SampleAvaloniaFact]
    public void BulletJump_ZeroAndNotUnlocked_IsLocked_NoTextBox()
    {
        var vm = Vm(new FakeDialogs(), d => { d.Set("gun", "gjump", "0", "mm", "decimal"); d.Set("gun", "gjumpUnlock", "false", type: "boolean"); });
        Assert.True(Jump(vm).IsLocked);
        Assert.False(Jump(vm).IsTextBox);
        Assert.NotNull(Jump(vm).Unlock);
    }

    [SampleAvaloniaFact]
    public void BulletJump_UnlockedOrNonZero_IsOpen()
    {
        Assert.False(Jump(Vm(new FakeDialogs(), d => d.Set("gun", "gjumpUnlock", "True", type: "boolean"))).IsLocked);
        Assert.False(Jump(Vm(new FakeDialogs(), d => d.Set("gun", "gjump", "0.5", "mm", "decimal"))).IsLocked);
    }

    [SampleAvaloniaFact]
    public void BulletJump_UnlockAccepted_WritesGjumpUnlock_UndoLocksAgain()
    {
        var dialogs = new FakeDialogs { GjumpUnlock = true };
        var vm = Vm(dialogs, d => d.Set("gun", "gjump", "0", "mm", "decimal"));
        Jump(vm).Unlock!.Execute(null);
        Assert.Equal(new[] { "gjump" }, dialogs.InfoWindows);
        Assert.Equal("true", vm.Document.Get("gun", "gjumpUnlock"));
        Assert.False(Jump(vm).IsLocked);
        Assert.True(Jump(vm).IsTextBox);
        vm.Document.Undo();
        Assert.True(Jump(vm).IsLocked);
    }

    [SampleAvaloniaFact]
    public void BulletJump_UnlockClosed_StaysLocked()
    {
        var vm = Vm(new FakeDialogs { GjumpUnlock = false }, d => d.Set("gun", "gjump", "0", "mm", "decimal"));
        Jump(vm).Unlock!.Execute(null);
        Assert.True(Jump(vm).IsLocked);
        Assert.NotEqual("true", vm.Document.Get("gun", "gjumpUnlock"));
    }

    [AvaloniaFact]
    public void GjumpWindow_ShowsTheWarning_UnlockNeedsReadAndUnderstood()
    {
        var w = new InfoGjumpWindow();
        w.Show();
        var text = string.Join(" ", w.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Inlines?.Count > 0
            ? string.Concat(t.Inlines.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text)) : t.Text));
        Assert.Equal("Info - Primer impulse jump", w.Title);
        Assert.Contains("The primer impulse jump is for straight-wall cartridges only.", text);
        Assert.DoesNotContain("bullet jump", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("THIS FUNCTION LOWERS THE DISPLAYED PRESSURE AND IS TO BE USED AS A LAST RESORT ONLY!", text);
        Assert.Contains("bullet unseat event", text);
        var unlock = w.FindControl<Button>("UnlockButton")!;
        var understood = w.FindControl<CheckBox>("Understood")!;
        Assert.False(unlock.IsEnabled);
        understood.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True(unlock.IsEnabled);
        var closeButton = w.GetVisualDescendants().OfType<Button>().Single(b => b.IsCancel);
        Assert.True(closeButton.IsDefault);
        unlock.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.False(w.IsVisible);
    }
}
