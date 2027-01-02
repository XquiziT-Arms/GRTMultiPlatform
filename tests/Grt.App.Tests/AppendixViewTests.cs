// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Core.Import;
using Grt.Engine;
using TestSupport;
using Xunit;
using Avalonia.Media.Imaging;

namespace Grt.App.Tests;

[Collection("IconSet")]   // ViewLook.Current is app-wide
public sealed class AppendixViewTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly string _dir = Directory.CreateTempSubdirectory("grtappendix-").FullName;
    readonly FakeDialogs _dialogs = new();
    readonly MainWindowViewModel _vm;
    readonly MainWindow _w;

    public AppendixViewTests()
    {
        _vm = new MainWindowViewModel(_ws, _db, TestUserDb.Unused(), _dialogs, a => Dispatcher.UIThread.Post(a));
        _w = new MainWindow(_vm, host: null);
        _w.Show();
    }

    public void Dispose() { _w.Close(); _vm.Dispose(); _ws.Dispose(); _db.Dispose(); Directory.Delete(_dir, true); }

    string Fixture() => AppendixFixture.Write(Samples.Load(Samples.Ladder), Path.Combine(_dir, "a.grtload"));

    string Plain()
    {
        var p = Path.Combine(_dir, "p.grtload");
        File.Copy(Samples.Load(Samples.Ladder), p);
        return p;
    }

    void Open(params string[] paths)
    {
        foreach (var p in paths) _ws.Open(p);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (_vm.Tabs.Count < paths.Length && DateTime.UtcNow < deadline) Dispatcher.UIThread.RunJobs();
        Pump();
    }

    static void Pump()
    {
        for (var i = 0; i < 20; i++) Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Runs the dispatcher until <paramref name="until"/> holds (an async write or a thread-pool clipboard call
    /// can take longer than a few runs on a busy machine); fails after 30 s.</summary>
    static void Pump(Func<bool> until)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!until())
        {
            Assert.True(DateTime.UtcNow < deadline, "timed out waiting");
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
    }

    /// <summary>The file's JSON, or null while it is missing or not completely written.</summary>
    static System.Text.Json.Nodes.JsonNode? ReadJson(string path)
    {
        try { return System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path)); }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException) { return null; }
    }

    TabControl ResultTabs => _w.Documents.SelectedView!.GetVisualDescendants<TabControl>().Single(t => t.Name == "ResultTabs");
    /// <summary>Results and the appendix tabs, without the "+".</summary>
    List<TabItem> Shown => ResultTabs.Items.OfType<TabItem>().Where(t => t.Name != "AddTab").ToList();
    TabItem Plus => ResultTabs.Items.OfType<TabItem>().Single(t => t.Name == "AddTab");
    DocumentViewModel Doc => _vm.Selected!;

    IEnumerable<string> Texts => _w.GetVisualDescendants<TextBlock>().Select(t => t.Text ?? "");

    void Show(int tab)
    {
        ResultTabs.SelectedIndex = tab;
        Pump();
    }

    [SampleAvaloniaFact]
    public void AppendixTabs_FollowResults_InOrder_WithShortTitles()
    {
        Open(Fixture());
        var headers = Shown.Skip(1).Select(t => (AppendixHeader)t.Header!).ToList();
        Assert.Equal(["My Note", "Imported Measurement", "Pictures", "Group 1", "Old Report"], headers.Select(h => h.Title));
        Assert.Equal(["My N..", "Impo..", "Pict..", "Grou..", "Old.."], headers.Select(h => h.ShortTitle));
        Assert.All(headers, h => Assert.NotNull(h.Icon));
    }

    [SampleAvaloniaFact]
    public void SelectedTabs_HaveNoUnderline()
    {
        // GRT marks the selected tab by its top border only; Fluent's selected pipe drew an orange line under the
        // titles of the result, Table/Chart and Cartridge/Chamber tabs
        Open(Fixture());
        var pipes = _w.GetVisualDescendants<Visual>().Where(v => v.Name == "PART_SelectedPipe").ToList();
        Assert.NotEmpty(pipes);
        Assert.All(pipes, p => Assert.False(p.IsEffectivelyVisible, p.TemplatedParent?.GetType().Name));
    }

    [SampleAvaloniaFact]
    public void Results_IsSelectedOnOpen_NotTheSavedFocusTab()
    {
        Open(Fixture());
        Assert.Equal(0, ResultTabs.SelectedIndex);
    }

    [SampleAvaloniaFact]
    public void NoAppendix_ResultsOnly()
    {
        Open(Plain());
        Assert.Single(Shown);
        Assert.Equal(0, ResultTabs.SelectedIndex);
    }

    [SampleAvaloniaFact]
    public void SwitchingDocuments_ShowsEachDocumentsOwnTabs()
    {
        Open(Fixture(), Plain());
        _vm.Selected = _vm.Tabs[0];
        Pump();
        Show(3);
        _vm.Selected = _vm.Tabs[1];
        Pump();
        Assert.Single(Shown);
        Assert.Equal(0, ResultTabs.SelectedIndex);
        _vm.Selected = _vm.Tabs[0];
        Pump();
        Assert.Equal(6, Shown.Count);
        Assert.Equal(3, ResultTabs.SelectedIndex);
    }

    [SampleAvaloniaFact]
    public void SubTabSelection_DoesNotMoveTheAppendixSelection()
    {
        Open(Fixture(), Plain());
        _vm.Selected = _vm.Tabs[0];
        Pump();
        Show(2);   // Measurement: its Table/Chart TabControl raises SelectionChanged that bubbles
        Assert.Equal(2, _vm.Tabs[0].SelectedTab);
        _vm.Selected = _vm.Tabs[1];
        Pump();
        _vm.Selected = _vm.Tabs[0];
        Pump();
        Assert.Equal(2, ResultTabs.SelectedIndex);
    }

    [SampleAvaloniaFact]
    public void Measurement_ShowsValues_AndFollowsUnits()
    {
        Open(Fixture());
        Show(2);
        _vm.Selected!.IsImperial = true;
        Pump();
        Assert.Contains("2650.3 ft/s", Texts);
        Assert.Contains("41.90 gr", Texts);
        _vm.Selected!.IsImperial = false;
        Pump();
        Assert.Contains("807.8 m/s", Texts);
        Assert.DoesNotContain("2650.3 ft/s", Texts);
    }

    [SampleAvaloniaFact]
    public void Gallery_CardHeaders()
    {
        Open(Fixture());
        Show(3);
        Assert.Contains("dot.png (1 × 1 px, 0 KB)", Texts);
        Assert.Contains("XLS", Texts);
    }

    [SampleAvaloniaFact]
    public void Note_ShotGroup_And_Placeholder_ShowTheirContent()
    {
        Open(Fixture());
        Show(1);
        Assert.Contains(_w.GetVisualDescendants<NoteTabView>(), v => !string.IsNullOrEmpty(v.Body.Text));
        Show(4);
        Assert.Single(_w.GetVisualDescendants<ShotGroupTabView>());
        Show(5);
        Assert.Contains("This tab can't be shown yet. It is kept when you save.", Texts);
    }

    [SampleAvaloniaFact]
    public void ViewingEveryTab_LeavesTheLoadUnchanged()
    {
        Open(Fixture());
        for (var i = 0; i < Shown.Count; i++) Show(i);
        Assert.False(_vm.Selected!.Document.Changed);
        Assert.DoesNotContain("*", _vm.Selected.Header);
    }
    ShrinkTabPanel Strip => ResultTabs.GetVisualDescendants<ShrinkTabPanel>().Single();

    [SampleAvaloniaFact]
    public void TabStrip_StaysOnOneLine_ShrinkingHeadersToFit()
    {
        Open(Fixture());
        ResultTabs.Width = 420;   // the six headers need ~500, at the minimum width ~384
        Pump();
        var items = ResultTabs.Items.OfType<TabItem>().ToList();
        Assert.Single(items.Select(t => t.Bounds.Y).Distinct());
        Assert.True(items[^1].Bounds.Right <= Strip.Bounds.Width + 0.5, $"last tab ends at {items[^1].Bounds.Right}");
        Assert.Equal(0, Strip.Offset);
    }

    [SampleAvaloniaFact]
    public void TabStrip_StopsShrinkingAtTheMinimum_AndScrollsTheSelectedTabIntoView()
    {
        Open(Fixture());
        ResultTabs.Width = 200;
        Pump();
        var items = Shown;
        // "Results" is narrower than the minimum by itself
        Assert.All(items.Skip(1), t => Assert.True(t.Bounds.Width >= ShrinkTabPanel.MinTabWidth - 0.5, $"tab is {t.Bounds.Width} wide"));
        foreach (var i in new[] { 5, 0, 4 })
        {
            Show(i);
            Assert.True(items[i].Bounds.X >= -0.5 && items[i].Bounds.Right <= Strip.Bounds.Width + 0.5,
                $"tab {i} at {items[i].Bounds.X}..{items[i].Bounds.Right} in {Strip.Bounds.Width}");
        }
    }

    [SampleAvaloniaFact]
    public void TabStrip_ScrollsWithTheMouseWheel_WithinItsEnds()
    {
        Open(Fixture());
        ResultTabs.Width = 200;
        _w.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();   // hit-testing reads the last rendered frame
        var at = Strip.TranslatePoint(new Avalonia.Point(10, 5), _w)!.Value;
        _w.MouseWheel(at, new Avalonia.Vector(0, -1));
        Pump();
        Assert.True(Strip.Offset > 0, "wheel down scrolls right");
        for (var i = 0; i < 50; i++) _w.MouseWheel(at, new Avalonia.Vector(0, -1));
        Pump();
        var last = ResultTabs.Items.OfType<TabItem>().Last();
        Assert.Equal(Strip.Bounds.Width, last.Bounds.Right, 1);   // stops at the end, no gap
        for (var i = 0; i < 50; i++) _w.MouseWheel(at, new Avalonia.Vector(0, 1));
        Pump();
        Assert.Equal(0, Strip.Offset);
    }

    [SampleAvaloniaFact]
    public void TabStrip_KeepsNaturalWidths_WhenThereIsRoom()
    {
        Open(Fixture());
        foreach (var t in ResultTabs.Items.OfType<TabItem>())
            Assert.Equal(t.DesiredSize.Width, t.Bounds.Width, 1);
    }

    [SampleAvaloniaFact]
    public void MeasurementNote_TrimsWithEllipsis_AndShowsFullTextAsTooltip()
    {
        Open(Fixture());
        Show(2);
        var note = _w.GetVisualDescendants<TextBlock>().Single(t => t.Text == "first");
        Assert.Equal(Avalonia.Media.TextTrimming.CharacterEllipsis, note.TextTrimming);
        Assert.Equal("first", ToolTip.GetTip(note));
    }

    [SampleAvaloniaFact]
    public void GalleryCards_FillThePaneWidth_AndPicturesFitOnScreen()
    {
        Open(Fixture());
        Show(3);
        var pane = _w.GetVisualDescendants<ScrollViewer>().Single(s => s.Name == "Pictures");
        var card = _w.GetVisualDescendants<Border>().First(b => b.Classes.Contains("card"));
        Assert.True(card.Bounds.Width >= pane.Bounds.Width - 30, $"card {card.Bounds.Width} in pane {pane.Bounds.Width}");
        var picture = pane.GetVisualDescendants<Image>()
            .Single(i => i.IsVisible && i.Source != null && i.FindAncestorOfType<ToolbarIcon>() == null);
        Assert.True(picture.Bounds.Height > 100, $"picture is {picture.Bounds.Height} high");   // the 1 x 1 px dot is scaled up
        Assert.True(picture.Bounds.Height <= pane.Bounds.Height, $"picture {picture.Bounds.Height} in pane {pane.Bounds.Height}");
        Assert.Equal(picture.Bounds.Width, picture.Bounds.Height, 1);   // square stays square
    }

    [SampleAvaloniaFact]
    public void Gallery_ClickSelects_RightClickOpensGrtsMenu_EmptyShowsTheHint()
    {
        Open(Fixture());
        Show(3);
        var cards = _w.GetVisualDescendants<Border>().Where(b => b.Classes.Contains("card")).ToList();
        cards[1].BringIntoView();   // the first picture fills the pane
        Pump();
        Click(cards[1]);
        Assert.Equal([false, true], cards.Select(c => c.Classes.Contains("selected")));
        cards[0].BringIntoView();
        Pump();
        Click(cards[0], MouseButton.Right);
        Assert.Equal([true, false], cards.Select(c => c.Classes.Contains("selected")));
        var pane = _w.GetVisualDescendants<ScrollViewer>().Single(s => s.Name == "Pictures");
        var menu = pane.ContextMenu!;
        Assert.True(menu.IsOpen);
        Assert.Equal(["Show…", "Change Name/Description…", "-", "Use as a new shot group (calculator)…", "-", "Rotate image left",
            "Rotate image right", "-", "Add…", "Save as…", "-", "Cut", "Copy", "Paste", "-", "Delete", "-", "Select all"],
            menu.Items.Select(i => i is MenuItem m ? AltText.Plain(m.Header) : "-"));
        Assert.True(menu.Items.OfType<MenuItem>().Single(m => AltText.Plain(m.Header) == "Rotate image left").IsEnabled);
        menu.Close();
        Pump();

        var empty = _w.GetVisualDescendants<TextBlock>().Single(t => t.Name == "EmptyHint");
        Assert.False(empty.IsVisible);
        Key(PhysicalKey.Delete);
        _w.KeyPressQwerty(PhysicalKey.A, RawInputModifiers.Control);
        _w.KeyReleaseQwerty(PhysicalKey.A, RawInputModifiers.Control);
        Pump();
        Key(PhysicalKey.Delete);
        Assert.Empty(LoadAppendix.Read(_vm.Selected!.Document).OfType<GalleryTab>().Single().Items);
        Assert.True(empty.IsVisible);
        Assert.StartsWith("Add files & images by drag & drop", empty.Text);
    }

    string MeasFixture() => AppendixFixture.Write(Samples.Load(Samples.Ladder), Path.Combine(_dir, "m.grtload"), MeasurementFixture.Xml);

    void Click(Control c, MouseButton button = MouseButton.Left)
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();   // hit-testing reads the last rendered frame
        var p = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), _w)!.Value;
        _w.MouseDown(p, button);
        _w.MouseUp(p, button);
        Pump();
    }

    void Key(PhysicalKey key)
    {
        _w.KeyPressQwerty(key, RawInputModifiers.None);
        _w.KeyReleaseQwerty(key, RawInputModifiers.None);
        Pump();
    }

    // first in screen order: the rows panel recycles its containers, so tree order is not row order
    CellEditor Cell(string text) => _w.GetVisualDescendants<CellEditor>().Where(c => c.Text == text && c.IsEffectivelyVisible)
        .OrderBy(c => c.TranslatePoint(default, _w)!.Value.Y).ThenBy(c => c.TranslatePoint(default, _w)!.Value.X).First();

    // GRT's two clicks: the first selects the line, the second opens the cell
    void Edit(string text)
    {
        Click(Cell(text));
        Click(Cell(text));
    }

    TextBox? OpenBox =>_w.GetVisualDescendants<CellEditor>().SelectMany(c => c.Children.OfType<TextBox>()).SingleOrDefault(b => b.IsVisible);

    MeasurementTab Stored => (MeasurementTab)LoadAppendix.Read(_vm.Selected!.Document)[0];

    void OpenMeasurement()
    {
        Open(MeasFixture());
        _vm.Selected!.IsImperial = true;
        Show(1);
    }

    [SampleAvaloniaFact]
    public void MeasurementCell_ClickOpensTheBareValue_EnterCommits()
    {
        OpenMeasurement();
        var m = (MeasurementTabViewModel)_vm.Selected!.AppendixTabs[0];
        Edit("2624.7 ft/s");
        var box = OpenBox!;
        Assert.Equal("2624.7", box.Text);
        box.Text = "2700";
        Key(PhysicalKey.Enter);
        Assert.Contains("2700.0 ft/s", Texts);
        Assert.Equal(MeasurementTabViewModel.EditText(m.Rows[3], MeasurementField.Value), OpenBox?.Text);   // the next shot's
        Assert.Equal(822.96, Stored.Charges[0].Shots[0].VelocityMs, 9);
    }

    [SampleAvaloniaFact]
    public void MeasurementCell_EscCancels()
    {
        OpenMeasurement();
        Edit("2624.7 ft/s");
        OpenBox!.Text = "1";
        Key(PhysicalKey.Escape);
        Assert.Null(OpenBox);
        Assert.Contains("2624.7 ft/s", Texts);
        Assert.False(_vm.Selected!.Document.CanUndo);
    }

    [SampleAvaloniaFact]
    public void MeasurementCell_InvalidText_StaysOpenWithTheRedOutline()
    {
        OpenMeasurement();
        Edit("2624.7 ft/s");
        OpenBox!.Text = "abc";
        Key(PhysicalKey.Enter);
        Assert.NotNull(OpenBox);
        Assert.Contains("invalid", OpenBox!.Classes);
        Assert.False(_vm.Selected!.Document.CanUndo);
    }

    [SampleAvaloniaFact]
    public void MeasurementCell_RowChangeUnderOpenBox_ClosesIt()
    {
        OpenMeasurement();
        var m = (MeasurementTabViewModel)_vm.Selected!.AppendixTabs[0];
        m.Commit(m.Rows[1], MeasurementField.Note, "cold");   // one undo step to take back
        Pump();
        Edit("cold");
        OpenBox!.Text = "typed";
        _vm.Selected.Document.Undo();
        Pump();
        Assert.Null(OpenBox);
        Assert.Equal("hot day", Stored.Charges[0].Note);
    }

    // an undo that changes another line closes the open box unwritten too: its line keeps its controls now
    [SampleAvaloniaFact]
    public void MeasurementCell_UndoOfAnotherLine_ClosesTheBoxUnwritten()
    {
        OpenMeasurement();
        var m = (MeasurementTabViewModel)_vm.Selected!.AppendixTabs[0];
        m.Commit(m.Rows[1], MeasurementField.Note, "cold");
        Pump();
        Edit("2624.7 ft/s");
        OpenBox!.Text = "2700";
        _vm.Selected.Document.Undo();
        Pump();
        Assert.Null(OpenBox);
        Assert.Equal("hot day", Stored.Charges[0].Note);
        Assert.Equal("2624.7 ft/s", m.Rows[2].Value);   // the typed text was not written
    }

    // a cell edit rebuilds only the lines it changed (the shot, its charge's stats): every other line keeps its controls
    [SampleAvaloniaFact]
    public void MeasurementCell_Edit_KeepsTheOtherLinesControls()
    {
        OpenMeasurement();
        var m = (MeasurementTabViewModel)_vm.Selected!.AppendixTabs[0];
        var table = _w.GetVisualDescendants<MeasurementTabView>().Single().FindControl<ItemsControl>("Table")!;
        Dictionary<object, Control?> Lines() => table.ItemsPanelRoot!.Children.OfType<Avalonia.Controls.Presenters.ContentPresenter>()
            .Where(p => p.IsVisible && p.Content is MeasurementRow).ToDictionary(p => p.Content!, p => p.Child, ReferenceEqualityComparer.Instance);
        var before = Lines();
        Edit("2624.7 ft/s");
        OpenBox!.Text = "2700";
        Key(PhysicalKey.Enter);
        Pump();
        Assert.Equal("2700.0 ft/s", m.Rows[2].Value);
        var after = Lines();
        var kept = before.Where(b => after.TryGetValue(b.Key, out var c) && ReferenceEquals(c, b.Value)).Select(b => b.Key).ToList();
        var others = m.Rows.Where(r => !(r.ChargeIndex == 0 && (r.IsShot && r.ShotIndex == 0 || r.IsStat)) && before.ContainsKey(r)).ToList();
        Assert.True(others.Count > 0, $"before {before.Count} after {after.Count} kept {kept.Count} rows {m.Rows.Count} same {m.Rows.Count(r => before.ContainsKey(r))}");
        Assert.All(others, r => Assert.Contains(r, kept));
    }

    [SampleAvaloniaFact]
    public void MeasurementCell_StatsRow_DoesNotOpen()
    {
        OpenMeasurement();
        Click(Cell("2641.1 ft/s"));
        Assert.Null(OpenBox);
    }

    [SampleAvaloniaFact]
    public void MeasurementClipboard_IsSharedByTheOpenLoads()
    {
        var second = AppendixFixture.Write(Samples.Load(Samples.Ladder), Path.Combine(_dir, "n.grtload"), MeasurementFixture.Xml);
        Open(MeasFixture(), second);
        var a = (MeasurementTabViewModel)_vm.Tabs[0].AppendixTabs[0];
        var b = (MeasurementTabViewModel)_vm.Tabs[1].AppendixTabs[0];
        a.CopyCommand.Execute(a.Rows[1]);
        Assert.True(b.MenuFor(b.Rows[1]).Single(i => AltText.Plain(i.Header) == "Paste").IsEnabled);
        b.PasteCommand.Execute(b.Rows.Last(r => r.IsCharge));
        Assert.Equal(["40.0 gr", "39.5 gr", "Charge 3", "40.0 gr"],
            ((MeasurementTab)LoadAppendix.Read(_vm.Tabs[1].Document)[0]).Charges.Select(c => c.Name));
    }

    [SampleAvaloniaFact]
    public void MeasurementMenu_HeaderSortsAndImports_ChargeHasEleven()
    {
        OpenMeasurement();
        var menu = _w.GetVisualDescendants<MeasurementTabView>().Single().FindControl<ContextMenu>("RowMenu")!;
        Click(Cell(Strings.Get("Appendix_Results")), MouseButton.Right);
        Assert.True(menu.IsOpen);
        Assert.Equal(["Sort ascending", "Sort descending", "Paste", "Import", "Chrono vs. simulation…"], menu.Items.OfType<MenuItem>().Select(i => AltText.Plain(i.Header)));
        menu.Close();
        Pump();
        Click(Cell("40.0 gr"), MouseButton.Right);
        Assert.Equal(11, menu.Items.OfType<MenuItem>().Count());   // with Show Tracking Diagram and Import; Show shots / summary are the content button
        Assert.True(menu.Items.OfType<MenuItem>().First().IsChecked);
        menu.Close();
    }

    [SampleAvaloniaFact]
    public void MeasurementMenu_ImportOnEveryRow_ASubmenuOfDevices_AndOnThePlusTab()
    {
        OpenMeasurement();
        var view = _w.GetVisualDescendants<MeasurementTabView>().Single();
        var menu = view.FindControl<ContextMenu>("RowMenu")!;
        foreach (var label in new[] { Strings.Get("Appendix_Results"), "40.0 gr" })
        {
            Click(Cell(label), MouseButton.Right);
            Assert.True(menu.IsOpen);
            var items = menu.Items.OfType<MenuItem>().ToList();
            var import = items[^2];
            Assert.Equal("Import", AltText.Plain(import.Header));
            Assert.True(import.IsEnabled);
            var devices = import.Items.OfType<MenuItem>().ToList();
            Assert.Equal(12, devices.Count);   // eleven devices and a separator
            Assert.Equal(Strings.Get("Tab_AddCaldwell"), devices[0].Header);
            Assert.Equal(["Browse…", "Open a file from the gallery"], devices[0].Items.OfType<MenuItem>().Select(i => (string)i.Header!));
            Assert.Equal("Chrono vs. simulation…", AltText.Plain(items.Last().Header));
            menu.Close();
            Pump();
        }
        // the "+" tab still offers every import
        ResultTabs.SelectedItem = Plus;
        Pump();
        var add = Plus.ContextMenu!;
        Assert.Contains(add.Items.OfType<MenuItem>(), i => (string?)i.Header == Strings.Get("Tab_AddCaldwell"));
        add.Close();
    }

    [SampleAvaloniaFact]
    public void MeasurementMenu_APopupASliverShort_GrowsSoTheLastItemShows()
    {
        Open(Fixture());
        Show(2);
        ResultTabs.SelectedItem = Plus;
        Pump();
        var add = Plus.ContextMenu!;
        var addMeasurement = add.Items.OfType<MenuItem>().Where(i => i.IsEnabled).ToList()[4];
        add.Close();
        addMeasurement.Command!.Execute(null);   // Add measurement results (universal)
        Pump();
        var menu = _w.GetVisualDescendants<MeasurementTabView>().Single(v => v.IsEffectivelyVisible).FindControl<ContextMenu>("RowMenu")!;
        void RightClickTitle()
        {
            Click(Cell(Strings.Get("Appendix_Results")), MouseButton.Right);
            Assert.True(menu.IsOpen);
            Pump();
        }
        RightClickTitle();
        Assert.Equal(["Sort ascending", "Sort descending", "Paste", "Import", "Chrono vs. simulation…"],
            menu.Items.OfType<MenuItem>().Select(i => AltText.Plain(i.Header)));
        var scroller = menu.GetVisualDescendants().OfType<ScrollViewer>().First();
        Assert.True(scroller.Extent.Height <= scroller.Viewport.Height);
        Assert.False(scroller.IsSet(Layoutable.MinHeightProperty));   // a menu that fits is left alone
        var natural = scroller.Bounds.Height;
        menu.Close();
        Pump();
        // Windows at a scaled DPI: the popup comes out a pixel or two under the items, the scroll-down arrow covered Import
        scroller.Height = natural - 1.5;
        RightClickTitle();
        Assert.True(scroller.Extent.Height <= scroller.Viewport.Height, $"extent {scroller.Extent} viewport {scroller.Viewport}");
        Assert.True(scroller.Bounds.Height >= natural);
        Assert.DoesNotContain(scroller.GetVisualDescendants().OfType<RepeatButton>(), b => b.IsEffectivelyVisible);   // no scroll arrow over the last item
        var last = menu.Items.OfType<MenuItem>().Last();   // Import then, Chrono vs. simulation… since (Import back before it)
        Assert.True(last.TranslatePoint(new Point(0, last.Bounds.Height), scroller)!.Value.Y <= scroller.Viewport.Height + 0.01);
        menu.Close();
    }

    [SampleAvaloniaFact]
    public void MeasurementMenu_RightClickOnAnOpenBox_ShowsTheRowMenu()
    {
        OpenMeasurement();
        var menu = _w.GetVisualDescendants<MeasurementTabView>().Single().FindControl<ContextMenu>("RowMenu")!;
        Edit("2624.7 ft/s");
        var box = OpenBox!;
        Click(box, MouseButton.Right);
        Assert.True(menu.IsOpen);
        Assert.Contains("Leave out of the summary", menu.Items.OfType<MenuItem>().Select(i => AltText.Plain(i.Header)));
        Assert.False(box.ContextFlyout?.IsOpen ?? false);
        menu.Close();
    }

    [SampleAvaloniaFact]
    public void MeasurementAddCharge_Button()
    {
        OpenMeasurement();
        var m = (MeasurementTabViewModel)_vm.Selected!.AppendixTabs[0];
        var add = _w.GetVisualDescendants<Button>().Single(b => b.IsEffectivelyVisible && b.Command == m.AddChargeCommand);
        Assert.True(add.IsEnabled);
        Click(add);
        Assert.Contains("Charge 4", Texts);
        Assert.Equal(4, Stored.Charges.Count);
    }

    /// <summary>The table icon left of a charge's name is its content button: a click cycles Both → Shots only →
    /// Summary only → Both, its tip says what's shown and what a click shows next.</summary>
    [SampleAvaloniaFact]
    public void MeasurementContentButton_CyclesTheCharge()
    {
        OpenMeasurement();
        var m = (MeasurementTabViewModel)_vm.Selected!.AppendixTabs[0];
        var view = _w.GetVisualDescendants<MeasurementTabView>().Single();
        Button Content() => view.GetVisualDescendants<Button>().First(b => b.IsEffectivelyVisible && b.Command == m.CycleContentCommand
            && b.DataContext is MeasurementRow { IsCharge: true, ChargeIndex: 0 });
        Assert.Equal("Shots and summary shown. Click: shots only", ToolTip.GetTip(Content()));
        // the tooltip opens to the right of the button, so near the window's bottom it never covers it
        Assert.Equal(PlacementMode.Right, ToolTip.GetPlacement(Content()));
        Assert.True(ToolTip.GetHorizontalOffset(Content()) > 0);
        var toggle = view.GetVisualDescendants<Button>().First(b => b.IsEffectivelyVisible && b.Command == m.ToggleCommand);
        Assert.Equal(PlacementMode.Right, ToolTip.GetPlacement(toggle));
        Click(Content());
        Assert.Equal(ChargeContent.ShotsOnly, m.Rows[1].Content);
        Assert.Equal("Shots only. Click: summary only", ToolTip.GetTip(Content()));
        Assert.Contains(Content().GetVisualDescendants<Border>(), b => b.Classes.Contains("shotmark") && b.IsEffectivelyVisible);
        Click(Content());
        Assert.Equal(ChargeContent.SummaryOnly, m.Rows[1].Content);
        Assert.Contains(Content().GetVisualDescendants<TextBlock>(), t => t.Text == "Σ" && t.IsEffectivelyVisible);
        Click(Content());
        Assert.Equal(ChargeContent.Both, m.Rows[1].Content);
    }

    // GRT's table look: icons, edit marks, rulers, the "..." note editor and the list bands
    [SampleAvaloniaFact]
    public void MeasurementTable_LooksLikeGrt()
    {
        OpenMeasurement();
        var m = (MeasurementTabViewModel)_vm.Selected!.AppendixTabs[0];
        var view = _w.GetVisualDescendants<MeasurementTabView>().Single();
        Control RowOf(MeasurementRow r) => view.GetVisualDescendants<Grid>().First(g => g.Classes.Contains("row") && Equals(g.DataContext, r));
        IEnumerable<Image> Images(Control c, string name) =>
            c.GetVisualDescendants<Image>().Where(i => i.IsEffectivelyVisible && i.Source != null && i.Classes.Contains(name));

        var charge = RowOf(m.Rows[1]);
        Assert.Single(Images(charge, "table"));
        Assert.Single(Images(charge, "up"));     // an open charge: its arrow points up, the way Collapse goes
        Assert.Empty(Images(charge, "down"));
        Assert.Equal(3, Images(charge, "pen").Count());   // name, mass, note
        var shot = RowOf(m.Rows[2]);
        Assert.Equal(3, Images(shot, "pen").Count());     // velocity, pressure, note
        Assert.Contains(shot.GetVisualDescendants<Border>(), b => b.Classes.Contains("shotmark") && b.IsEffectivelyVisible);
        Assert.Empty(Images(RowOf(m.Rows.First(r => r.IsStat)), "pen"));
        Assert.Single(Images(view, "plus"), i => i.FindAncestorOfType<Button>()?.Command == m.AddChargeCommand);
        Assert.Contains("Charge", Texts);

        // bands from the colour preset
        var look = ViewLook.Current.Colours;
        Assert.Equal(look.Hex("color_listbox_folder_bg_alt"), Hex(((Grid)charge).Background));
        Assert.Equal(look.Hex("color_listbox_bg"), Hex(((Grid)shot).Background));
        Assert.Equal(look.Hex("color_listbox_bg_alt"), Hex(((Grid)RowOf(m.Rows[3])).Background));
        Assert.Equal(look.Hex("color_listbox_folder1_bg"), Hex(((Grid)RowOf(m.Rows.First(r => r.IsStat))).Background));

        Border Mark(MeasurementRow r) => RowOf(r).GetVisualDescendants<Border>().Single(b => b.Classes.Contains("shotmark"));
        Assert.Equal(look.Hex("color_shotgroup_group_default"), Hex(Mark(m.Rows[2]).Background));
        Assert.Equal(look.Hex("color_shotgroup_group_flyer"), Hex(Mark(m.Rows[4]).Background));   // excluded

        // the ruler on a shot's velocity: ft/s to m/s, no undo step
        var ruler = shot.GetVisualDescendants<Button>().First(b => b.Classes.Contains("ruler") && b.IsEffectivelyVisible);
        Click(ruler);
        Assert.Contains("800.0 m/s", Texts);
        Assert.False(_vm.Selected.Document.CanUndo);

        // the blue "..." opens the text editor on the note
        _dialogs.OnEditText = _ => "two\nlines";
        var dots = RowOf(m.Rows[1]).GetVisualDescendants<Button>().Single(b => b.Command == m.EditNoteCommand);
        Click(dots);
        Assert.Equal("Edit value: 40.0 gr", _dialogs.TextEdits.Single().Title);
        Assert.Equal("two\nlines", Stored.Charges[0].Note);
    }

    static string Hex(Avalonia.Media.IBrush? b) => b is Avalonia.Media.ISolidColorBrush s ? $"#{s.Color.R:x2}{s.Color.G:x2}{s.Color.B:x2}" : "";

    [SampleAvaloniaFact]
    public void MeasurementMenu_EmptySpaceBelowTheRows_SortsAndImports()
    {
        OpenMeasurement();
        var view = _w.GetVisualDescendants<MeasurementTabView>().Single();
        var menu = view.FindControl<ContextMenu>("RowMenu")!;
        var scroller = view.FindControl<ScrollViewer>("Scroller")!;
        var table = view.FindControl<ItemsControl>("Table")!;
        var last = table.ItemsPanelRoot!.Children.Where(c => c.IsVisible).MaxBy(c => c.Bounds.Bottom)!;
        Assert.True(last.Bounds.Bottom + 10 < scroller.Bounds.Height, $"last row ends {last.Bounds.Bottom} in scroller {scroller.Bounds.Height}");
        var p = scroller.TranslatePoint(new Point(scroller.Bounds.Width / 2, scroller.Bounds.Height - 5), _w)!.Value;
        _w.MouseDown(p, MouseButton.Right);
        _w.MouseUp(p, MouseButton.Right);
        Pump();
        Assert.True(menu.IsOpen);
        Assert.Equal(["Sort ascending", "Sort descending", "Paste", "Import", "Chrono vs. simulation…"], menu.Items.OfType<MenuItem>().Select(i => AltText.Plain(i.Header)));
        menu.Close();
    }

    [SampleAvaloniaFact]
    public void Measurement_ManyShots_BuildsOnlyTheRowsInView()   // a 15 x 10 shot tab took ~1 s to show and per cell edit
    {
        var xml = new System.Text.StringBuilder("<appendix><Measurement index=\"1\" hasfocus=\"false\" showinreport=\"true\" title=\"Big\">");
        for (var c = 0; c < 15; c++)
        {
            xml.Append($"<charge name=\"{40 + c}%20gr\" showinreport=\"true\" expanded=\"true\" note=\"\" value=\"{0.0026 + c * 0.00001:R}\">");
            for (var s = 0; s < 10; s++) xml.Append($"<shot name=\"\" velocity=\"{800 + c * 3 + s}\" pressure=\"0\" note=\"\" />");
            xml.Append("</charge>");
        }
        Open(AppendixFixture.Write(Samples.Load(Samples.Ladder), Path.Combine(_dir, "big.grtload"), xml.Append("</Measurement></appendix>").ToString()));
        ResultTabs.SelectedIndex = 1;
        Pump();
        var tab = (MeasurementTabViewModel)Doc.AppendixTabs[0];
        var table = _w.GetVisualDescendants<MeasurementTabView>().Single().FindControl<ItemsControl>("Table")!;
        Assert.True(tab.Rows.Count > 200, $"rows {tab.Rows.Count}");
        Assert.True(table.ItemsPanelRoot!.Children.Count < 60, $"{table.ItemsPanelRoot.Children.Count} row controls for {tab.Rows.Count} rows");
    }

    [SampleAvaloniaFact]
    public void MeasurementCell_DataContextChangedUnderOpenBox_ClosesItWithoutWriting()
    {
        OpenMeasurement();
        var m = (MeasurementTabViewModel)_vm.Selected!.AppendixTabs[0];
        var before = Stored;
        var cell = Cell("2624.7 ft/s");
        Click(cell);
        Click(cell);
        OpenBox!.Text = "typed";
        cell.DataContext = m.Rows[1];
        Pump();
        Assert.Null(OpenBox);
        Assert.False(_vm.Selected!.Document.CanUndo);
        Assert.Equal(before.Charges[0].Shots[0].VelocityMs, Stored.Charges[0].Shots[0].VelocityMs, 9);
    }

    [SampleAvaloniaFact]
    public void MeasurementView_LockedDocument_DisablesEverything()
    {
        OpenMeasurement();
        var m = (MeasurementTabViewModel)_vm.Selected!.AppendixTabs[0];
        _vm.Selected!.Document.Locked = true;
        m.Refresh();
        Pump();
        Click(Cell("2624.7 ft/s"));
        Assert.Null(OpenBox);
        var buttons = _w.GetVisualDescendants<Button>().Where(b => b.IsEffectivelyVisible
            && (b.Command == m.AddChargeCommand || b.Command == m.AddShotCommand || b.Command == m.EditNoteCommand)).ToList();
        Assert.NotEmpty(buttons);
        Assert.All(buttons, b => Assert.False(b.IsEnabled));
        var menu = _w.GetVisualDescendants<MeasurementTabView>().Single().FindControl<ContextMenu>("RowMenu")!;
        Click(Cell("40.0 gr"), MouseButton.Right);
        Assert.True(menu.IsOpen);
        var edits = menu.Items.OfType<MenuItem>().Where(i => !(AltText.Plain(i.Header)).Contains("Show") && AltText.Plain(i.Header) is not ("Copy" or "Chrono vs. simulation…")).ToList();
        Assert.NotEmpty(edits);
        Assert.All(edits, i => Assert.False(i.IsEnabled));
        menu.Close();
        Assert.False(_vm.Selected.Document.CanUndo);
    }

    [SampleAvaloniaFact]
    public void MeasurementView_LabradarSeries_PickerAndTracks()
    {
        const string xml = """
            <appendix><Measurement index="1" title="M">
              <charge name="Series 1" value="0" expanded="true" menu="V0;V20" menuvalue="V20" menuunit="yard">
                <shot name="Shot0001" velocity="800" pressure="0" V0="800" V20="790.5">
                  <track time="0" velo="800" dist="0" /><track time="1.25" velo="795" dist="0.9144" />
                </shot>
              </charge>
            </Measurement></appendix>
            """;
        Open(AppendixFixture.Write(Samples.Load(Samples.Ladder), Path.Combine(_dir, "l.grtload"), xml));
        Show(1);
        var picker = _w.GetVisualDescendants<ComboBox>().Single(b => b.IsEffectivelyVisible && b.DataContext is MeasurementRow);
        Assert.Equal("V20", picker.SelectedItem);
        Assert.DoesNotContain(_w.GetVisualDescendants<Button>(), b => b.IsEffectivelyVisible && b.Command is { } c
            && c == ((MeasurementTabViewModel)_vm.Selected!.AppendixTabs[0]).AddShotCommand);
        Cell("790.5 m/s");
        picker.SelectedItem = "V0";
        Pump();
        var m = (MeasurementTabViewModel)_vm.Selected!.AppendixTabs[0];
        Assert.Equal("V0", Stored.Charges[0].MenuValue);
        Cell("800.0 m/s");
        var shotRow = m.Rows.Single(r => r.IsShot);
        var fold = _w.GetVisualDescendants<Button>().Where(b => b.IsEffectivelyVisible && b.Command == m.ToggleCommand)
            .Single(b => Equals(b.CommandParameter, shotRow));
        Click(fold);
        Pump();
        Cell("1.00 yd");
        Cell("1.2500 ms");
    }

    [SampleAvaloniaFact]
    public void MeasurementView_LabradarSeries_TrackingDiagram()
    {
        const string xml = """
            <appendix><Measurement index="1" title="M">
              <charge name="Series 1" value="0" expanded="true" menu="V0;V20" menuvalue="V20" menuunit="yard">
                <shot name="Shot0001" velocity="800" pressure="0" V0="800" V20="790.5">
                  <track time="0" velo="800" dist="0" /><track time="1.25" velo="795" dist="0.9144" />
                  <track time="2.5" velo="790" dist="18.3" />
                </shot>
              </charge>
            </Measurement></appendix>
            """;
        Open(AppendixFixture.Write(Samples.Load(Samples.Ladder), Path.Combine(_dir, "l.grtload"), xml));
        Show(1);
        var diagram = _w.GetVisualDescendants<TrackDiagram>().Single(d => d.IsEffectivelyVisible);
        Assert.Equal(300, diagram.Bounds.Height);
        Assert.True(diagram.Bounds.Width > 300);
        Assert.Equal(-1, diagram.Picture!.Highlight);
        Assert.Equal(3, diagram.Picture.Tracks[0].Count);
        // the other rows' diagrams are hidden
        Assert.All(_w.GetVisualDescendants<TrackDiagram>().Where(d => d != diagram), d => Assert.False(d.IsEffectivelyVisible));

        var m = (MeasurementTabViewModel)_vm.Selected!.AppendixTabs[0];
        var shotRow = m.Rows.Single(r => r.IsShot);
        Click(_w.GetVisualDescendants<Button>().Where(b => b.IsEffectivelyVisible && b.Command == m.ToggleCommand)
            .Single(b => Equals(b.CommandParameter, shotRow)));
        Pump();
        diagram = _w.GetVisualDescendants<TrackDiagram>().Single(d => d.IsEffectivelyVisible);
        Assert.Equal(0, diagram.Picture!.Highlight);

        // hovering the plot picks the nearest point
        // raised on the control: the window's hit testing waits for a composited frame; the position is the window's
        var at = diagram.TranslatePoint(new Point(diagram.Bounds.Width * 0.85, diagram.Bounds.Height * 0.75), _w)!.Value;
        diagram.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, diagram, new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true),
            _w, at, 0, new PointerPointProperties(), KeyModifiers.None));
        Assert.Equal((0, 2), diagram.Hover is { } h ? (h.Shot, h.Point) : (-1, -1));
        Assert.NotNull(_w.CaptureRenderedFrame());
        if (Environment.GetEnvironmentVariable("GRT_CAPTURE_DIR") is { Length: > 0 } dir)
            _w.CaptureRenderedFrame()!.Save(Path.Combine(dir, "measurement-track-diagram.png"), PngBitmapEncoderOptions.Default);
    }

    [SampleAvaloniaFact]
    public void MeasurementChart_TabIsEnabled_ModeButtonSetsTheMode()
    {
        OpenMeasurement();
        var sub = _w.GetVisualDescendants<TabControl>().Single(t => t.Name == "SubTabs");
        Assert.True(((TabItem)sub.Items[1]!).IsEnabled);
        sub.SelectedIndex = 1;
        Pump();
        Click(_w.GetVisualDescendants<ToggleButton>().Single(b => b.Content as string == "v"));
        Assert.Equal(ChartMode.V, ((MeasurementTabViewModel)_vm.Selected!.AppendixTabs[0]).Mode);
        Assert.Equal(ChartMode.V, _w.GetVisualDescendants<MeasurementChart>().Single().Picture!.Mode);
    }

    [SampleAvaloniaFact]
    public void MeasurementChart_MenuExportsTheDataAndThePicture()
    {
        OpenMeasurement();
        _w.GetVisualDescendants<TabControl>().Single(t => t.Name == "SubTabs").SelectedIndex = 1;
        Pump();
        var chart = _w.GetVisualDescendants<MeasurementChart>().Single();
        var items = chart.ContextMenu!.Items.OfType<MenuItem>().ToList();
        Assert.Equal(["Export chart data (JSON)…", "Export chart picture…"], items.Select(i => AltText.Plain(i.Header)));

        var json = Path.Combine(_dir, "chart.json");
        _dialogs.DataSaves.Enqueue(json);
        items[0].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        // the view writes the JSON with File.WriteAllTextAsync: under load it is still empty after a few dispatcher runs
        Pump(() => ReadJson(json) != null);
        Assert.Equal(chart.Picture!.Title, (string?)ReadJson(json)!["title"]);

        var png = Path.Combine(_dir, "chart.png");
        _dialogs.PictureSaves.Enqueue(png);
        items[1].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Pump();
        Assert.True(File.Exists(png));
    }

    /// <summary>Visual check against GRT's screenshots: with GRT_CAPTURE_DIR set, writes the Measurement table and
    /// chart of the fixture.</summary>
    [AvaloniaFact]
    public void MeasurementTab_Capture()
    {
        var dir = Environment.GetEnvironmentVariable("GRT_CAPTURE_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        OpenMeasurement();
        _w.CaptureRenderedFrame()!.Save(Path.Combine(dir, "measurement-table.png"), PngBitmapEncoderOptions.Default);
        _w.GetVisualDescendants<TabControl>().Single(t => t.Name == "SubTabs").SelectedIndex = 1;
        Pump();
        _w.CaptureRenderedFrame()!.Save(Path.Combine(dir, "measurement-chart.png"), PngBitmapEncoderOptions.Default);
    }

    /// <summary>With GRT_CAPTURE_DIR set, writes the Import submenu and the table after importing a tester's real
    /// exports.</summary>
    [AvaloniaFact]
    public void MeasurementImport_Capture()
    {
        var dir = Environment.GetEnvironmentVariable("GRT_CAPTURE_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        OpenMeasurement();
        var chrono = Path.Combine(Samples.Root, "validation", "chrono");
        var m = (MeasurementTabViewModel)_vm.Selected!.AppendixTabs[0];
        _dialogs.ImportFiles.Enqueue([Path.Combine(chrono, "09-28-2023.CSV")]);
        _ = m.ImportAsync(ImportDevice.MagnetoSpeed);
        _dialogs.ImportFiles.Enqueue([Path.Combine(chrono, "ProChrono_.308_Win.csv")]);
        _dialogs.Units.Enqueue(false);
        _ = m.ImportAsync(ImportDevice.ProChrono);
        _dialogs.Folders.Enqueue(chrono);
        _ = m.ImportAsync(ImportDevice.LabradarFolder);
        Pump();
        _w.CaptureRenderedFrame()!.Save(Path.Combine(dir, "measurement-imported.png"), PngBitmapEncoderOptions.Default);
    }

    [SampleAvaloniaFact]
    public void MeasurementCell_ClickingTheNextCell_StoresTheFirstAndOpensTheSecond()
    {
        OpenMeasurement();
        var m = (MeasurementTabViewModel)_vm.Selected!.AppendixTabs[0];
        var secondShot = m.Rows[3];
        Edit("2624.7 ft/s");
        OpenBox!.Text = "2700";
        // another line: the first click stores the open box and selects that line, the second opens the cell
        Click(Cell(secondShot.Value));
        Assert.Equal(822.96, Stored.Charges[0].Shots[0].VelocityMs, 9);
        Assert.Null(OpenBox);
        Assert.True(m.IsSelected(secondShot));
        Click(Cell(secondShot.Value));
        Assert.Equal(MeasurementTabViewModel.EditText(secondShot, MeasurementField.Value), OpenBox?.Text);
    }

    // Ctrl+click adds a shot line to the selection (both blue) and takes it out again; a plain click then
    // selects that line alone and opens nothing
    [SampleAvaloniaFact]
    public void MeasurementLine_CtrlClick_SelectsSeveralShots()
    {
        OpenMeasurement();
        var m = (MeasurementTabViewModel)_vm.Selected!.AppendixTabs[0];
        var view = _w.GetVisualDescendants<MeasurementTabView>().Single();
        bool Blue(MeasurementRow row) => view.GetVisualDescendants<Grid>()
            .First(g => g.Classes.Contains("row") && g.DataContext is MeasurementRow r && MeasurementTabViewModel.Key(r) == MeasurementTabViewModel.Key(row))
            .Classes.Contains("selected");
        void CtrlClick(Control c)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            var p = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), _w)!.Value;
            _w.MouseDown(p, MouseButton.Left, RawInputModifiers.Control);
            _w.MouseUp(p, MouseButton.Left, RawInputModifiers.Control);
            Pump();
        }
        MeasurementRow first = m.Rows[2], second = m.Rows[3], third = m.Rows[4];

        Click(Cell(first.Value));
        CtrlClick(Cell(third.Value));
        Assert.Null(OpenBox);
        Assert.True(Blue(first));
        Assert.False(Blue(second));
        Assert.True(Blue(third));
        CtrlClick(Cell(second.Value));
        Assert.Equal(3, m.Selection.Count);
        CtrlClick(Cell(first.Value));   // out again
        Assert.False(Blue(first));
        Assert.True(Blue(second) && Blue(third));

        Click(Cell(second.Value));
        Assert.Null(OpenBox);
        Assert.True(Blue(second));
        Assert.False(Blue(third));
        Click(Cell(second.Value));
        Assert.NotNull(OpenBox);
    }

    [SampleAvaloniaFact]
    public void MeasurementLine_ShiftClick_SelectsTheRange_OneButtonExpandsOrCollapsesAll()
    {
        OpenMeasurement();
        var m = (MeasurementTabViewModel)_vm.Selected!.AppendixTabs[0];
        var view = _w.GetVisualDescendants<MeasurementTabView>().Single();
        void ShiftClick(Control c)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            var p = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), _w)!.Value;
            _w.MouseDown(p, MouseButton.Left, RawInputModifiers.Shift);
            _w.MouseUp(p, MouseButton.Left, RawInputModifiers.Shift);
            Pump();
        }
        MeasurementRow first = m.Rows[2], third = m.Rows[4];

        ShiftClick(Cell(third.Value));   // no start yet: a plain click
        Assert.Equal([MeasurementTabViewModel.Key(third)], m.Selection);
        Click(Cell(first.Value));
        ShiftClick(Cell(third.Value));
        Assert.Null(OpenBox);
        Assert.Equal(3, m.Selection.Count);

        // one Expand/Collapse button: collapses all while any charge is open, then expands them all
        var all = view.FindControl<Button>("ToggleAllButton")!;
        bool Arrow(string name) => all.GetVisualDescendants<Image>().Any(i => i.IsEffectivelyVisible && i.Classes.Contains(name));
        Assert.Equal(Strings.Get("Meas_CollapseAll"), ToolTip.GetTip(all));
        Assert.True(Arrow("up"));
        Click(all);
        Pump();
        Assert.All(m.Rows.Skip(1), r => Assert.True(r.IsCharge && !r.IsExpanded));
        Assert.Equal(Strings.Get("Meas_ExpandAll"), ToolTip.GetTip(all));
        Assert.False(Arrow("up"));
        var charge = view.GetVisualDescendants<Grid>().First(g => g.Classes.Contains("row") && Equals(g.DataContext, m.Rows[1]));
        Assert.Single(charge.GetVisualDescendants<Image>(), i => i.IsEffectivelyVisible && i.Classes.Contains("down"));
        Click(all);
        Pump();
        Assert.Contains(m.Rows, r => r.IsShot);
        Assert.Equal(Strings.Get("Meas_CollapseAll"), ToolTip.GetTip(all));
    }

    // (a screenshot of GRT): the first click selects the whole line (blue), the second opens the cell (the
    // line grey); Tab goes right past the "..." button and on to the next line, Enter down the column; past the last
    // editable cell the box closes and the bottom line is blue
    [SampleAvaloniaFact]
    public void MeasurementCell_FirstClickSelectsTheLine_SecondEdits_TabAndEnterMoveOn()
    {
        OpenMeasurement();
        var m = (MeasurementTabViewModel)_vm.Selected!.AppendixTabs[0];
        var view = _w.GetVisualDescendants<MeasurementTabView>().Single();
        var look = ViewLook.Current.Colours;
        Grid Line(Func<MeasurementRow, bool> which) =>
            view.GetVisualDescendants<Grid>().First(g => g.Classes.Contains("row") && g.DataContext is MeasurementRow r && which(r));
        var charge = m.Rows[1];

        Click(Cell(charge.Property));
        Assert.Null(OpenBox);
        Assert.Contains("selected", Line(r => r == charge).Classes);
        Assert.Equal(look.Hex("color_listbox_selected_focus"), Hex(Line(r => r == charge).Background));
        Assert.DoesNotContain("selected", Line(r => r == m.Rows[2]).Classes);

        Click(Cell(charge.Property));
        Assert.Equal(MeasurementTabViewModel.EditText(charge, MeasurementField.Name), OpenBox?.Text);
        Assert.Equal(look.Hex("color_listbox_selected_bg"), Hex(Line(r => r.IsCharge && r.ChargeIndex == 0).Background));

        Key(PhysicalKey.Tab);
        Assert.Equal(MeasurementTabViewModel.EditText(charge, MeasurementField.Value), OpenBox?.Text);
        Key(PhysicalKey.Tab);
        Assert.Equal("hot day", OpenBox?.Text);
        OpenBox!.Text = "cold day";
        Key(PhysicalKey.Tab);   // stores the note, on to the first shot's velocity
        Assert.Equal("cold day", Stored.Charges[0].Note);
        Assert.Equal("2624.7", OpenBox?.Text);
        Assert.True(m.IsSelected(m.Rows[2]));
        Key(PhysicalKey.Enter);   // down: the second shot's velocity
        Assert.Equal(MeasurementTabViewModel.EditText(m.Rows[3], MeasurementField.Value), OpenBox?.Text);
        Assert.True(m.IsSelected(m.Rows[3]));
        Key(PhysicalKey.Escape);

        // the last line: Enter ends the edit there and the line turns blue
        Edit("Charge 3");
        Assert.Equal("Charge 3", OpenBox?.Text);
        Key(PhysicalKey.Enter);
        Assert.Null(OpenBox);
        Assert.False(m.IsEditing);
        Assert.Equal(look.Hex("color_listbox_selected_focus"), Hex(Line(r => r.Property == "Charge 3").Background));
        // and Tab past its note does the same
        Click(Cell("Charge 3"));
        Key(PhysicalKey.Tab);
        Key(PhysicalKey.Tab);
        Assert.NotNull(OpenBox);
        Key(PhysicalKey.Tab);
        Assert.Null(OpenBox);
        Assert.True(m.IsSelected(m.Rows.Last(r => r.IsCharge)));
    }

    [SampleAvaloniaFact]
    public void MeasurementCell_ClickingAnotherCellOfTheSameRow_StoresTheFirstAndOpensTheSecond()
    {
        OpenMeasurement();
        var m = (MeasurementTabViewModel)_vm.Selected!.AppendixTabs[0];
        var charge = m.Rows.First(r => r.Kind == MeasurementRowKind.Charge);
        Edit(charge.Property);
        OpenBox!.Text = "Renamed";
        Click(Cell(charge.Value));
        Assert.Equal("Renamed", Stored.Charges[0].Name);
        Assert.Equal(MeasurementTabViewModel.EditText(charge, MeasurementField.Value), OpenBox?.Text);
    }

    [SampleAvaloniaFact]
    public void CloseButton_Yes_ClosesTheTab()
    {
        Open(Fixture());
        _dialogs.Confirms.Enqueue(true);
        Click(Shown[3].GetVisualDescendants<Button>().Single(b => b.Content as string == "✕"));   // Pictures
        Assert.Equal(["Pictures"], _dialogs.Asked);
        Assert.Equal(5, Shown.Count);
        Assert.DoesNotContain(Shown.Skip(1), t => ((AppendixHeader)t.Header!).Title == "Pictures");
    }

    [SampleAvaloniaFact]
    public void TabRightClick_ShowsClose()
    {
        Open(Fixture());
        var menu = Shown[1].ContextMenu!;
        Click(Shown[1].GetVisualDescendants<TextBlock>().First(t => t.Text == "My N.."), MouseButton.Right);
        Assert.True(menu.IsOpen);
        var close = Assert.Single(menu.Items.OfType<MenuItem>());
        Assert.Equal("Close", close.Header);
        Assert.True(close.IsEnabled);
        menu.Close();
        Assert.Null(Shown[0].ContextMenu);   // Results can't be closed
    }

    [SampleAvaloniaFact]
    public void ClosingTheSelectedTab_SelectsTheOneToItsLeft()
    {
        Open(Fixture());
        Show(3);
        _dialogs.Confirms.Enqueue(true);
        Doc.CloseTabCommand.Execute(Doc.AppendixTabs[2]);
        Pump();
        Assert.Equal(2, ResultTabs.SelectedIndex);
        Assert.Equal(2, Doc.SelectedTab);
    }

    [SampleAvaloniaFact]
    public void Plus_IsNeverSelected_OpensTheAddMenu_AddSelectsTheNewTab()
    {
        Open(Fixture());
        Assert.Same(Plus, ResultTabs.Items.OfType<TabItem>().Last());
        Show(2);
        ResultTabs.SelectedItem = Plus;
        Pump();
        Assert.Equal(2, ResultTabs.SelectedIndex);
        var menu = Plus.ContextMenu!;
        Assert.True(menu.IsOpen);
        Assert.Equal(16, menu.Items.OfType<MenuItem>().Count());
        Assert.Equal(3, menu.Items.OfType<Separator>().Count());
        var enabled = menu.Items.OfType<MenuItem>().Where(i => i.IsEnabled).ToList();
        Assert.Equal(16, enabled.Count);   // every item
        menu.Close();
        enabled[4].Command!.Execute(null);   // Add measurement results (universal)
        Pump();
        Assert.Equal(7, Shown.Count);
        Assert.Equal(6, ResultTabs.SelectedIndex);
        Assert.Equal("Meas..", ((AppendixHeader)Shown[6].Header!).ShortTitle);
        enabled[3].Command!.Execute(null);   // Add shot group (calculator)..
        Pump();
        Assert.Equal(8, Shown.Count);
        Assert.Equal(7, ResultTabs.SelectedIndex);
        Assert.Single(_w.GetVisualDescendants<ShotGroupTabView>());
        Assert.Same(Plus, ResultTabs.Items.OfType<TabItem>().Last());
    }

    [SampleAvaloniaFact]
    public void UndoOfAClose_PutsTheTabItemBack_TheOthersStay()
    {
        Open(Fixture());
        var measurement = Shown[2];
        _dialogs.Confirms.Enqueue(true);
        Doc.CloseTabCommand.Execute(Doc.AppendixTabs[0]);   // My Note
        Pump();
        Doc.Document.Undo();
        Pump();
        Assert.Equal(6, Shown.Count);
        Assert.Same(measurement, Shown[2]);
        Assert.Equal("My Note", ((AppendixHeader)Shown[1].Header!).Title);
    }

    TextBox TitleBox => _w.GetVisualDescendants<MeasurementTabView>().Single().FindControl<TextBox>("TitleBox")!;

    [SampleAvaloniaFact]
    public void TitleBox_EnterRenames_TheTabLabelFollows()
    {
        OpenMeasurement();
        TitleBox.Focus();
        TitleBox.SelectAll();
        _w.KeyTextInput("Load A");
        Key(PhysicalKey.Enter);
        Assert.Equal("Load A", Stored.Title);
        Assert.Contains(Shown[1].GetVisualDescendants<TextBlock>(), t => t.Text == "Load..");
    }

    [SampleAvaloniaFact]
    public void TitleBox_EscPutsTheOldTitleBack_LeavingWritesNothing()
    {
        OpenMeasurement();
        TitleBox.Focus();
        TitleBox.SelectAll();
        _w.KeyTextInput("Other");
        Key(PhysicalKey.Escape);
        Assert.Equal("Imported Sessions", TitleBox.Text);
        Show(0);   // focus leaves the box
        Assert.False(Doc.Document.CanUndo);
    }

    [SampleAvaloniaFact]
    public void ShotGroupTitleBox_EnterRenames_TheTabLabelFollows_UndoPutsItBack()
    {
        Open(Fixture());
        Show(4);   // Group 1
        var box = _w.GetVisualDescendants<ShotGroupTabView>().Single().FindControl<TextBox>("TitleBox")!;
        Assert.Equal("Group 1", box.Text);
        box.Focus();
        box.SelectAll();
        _w.KeyTextInput("Bench 100 m");
        Key(PhysicalKey.Enter);
        Assert.Equal("Bench 100 m", LoadAppendix.Read(_vm.Selected!.Document).OfType<ShotGroupTab>().Single().Title);
        Assert.Contains(Shown[4].GetVisualDescendants<TextBlock>(), t => t.Text == "Benc..");
        _vm.Selected!.Document.Undo();
        Pump();
        Assert.Equal("Group 1", box.Text);
    }

    // GRT's column borders: drag one to size that column in the header and every row; text is cut, not wrapped
    void Drag(Control c, double dx)
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        var p = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), _w)!.Value;
        _w.MouseDown(p, MouseButton.Left);
        _w.MouseMove(p + new Point(dx / 2, 0));
        _w.MouseMove(p + new Point(dx, 0));
        _w.MouseUp(p + new Point(dx, 0), MouseButton.Left);
        Pump();
    }

    MeasurementTabView MeasView => _w.GetVisualDescendants<MeasurementTabView>().Single();
    List<Border> Borders => MeasView.GetVisualDescendants<Border>().Where(t => t.Classes.Contains("colborder")).ToList();
    List<Grid> RowGrids => MeasView.GetVisualDescendants<Grid>().Where(g => g.Classes.Contains("row") && g.IsEffectivelyVisible).ToList();
    Grid HeaderGrid => MeasView.GetVisualDescendants<Grid>().Single(g => g.Name == "TableHeader");

    [SampleAvaloniaFact]
    public void MeasurementTable_DraggingAColumnBorder_SizesTheHeaderAndEveryRow()
    {
        OpenMeasurement();
        Assert.Equal(4, Borders.Count);
        var before = HeaderGrid.ColumnDefinitions[0].ActualWidth;
        Drag(Borders[0], 60);
        Assert.Equal(before + 60, HeaderGrid.ColumnDefinitions[0].ActualWidth, 1);
        Assert.All(RowGrids, g => Assert.Equal(before + 60, g.ColumnDefinitions[0].ActualWidth, 1));
        Drag(Borders[1], -1000);   // never narrower than a usable column
        Assert.Equal(TableColumns.MinWidth, HeaderGrid.ColumnDefinitions[1].ActualWidth, 1);
        Assert.All(RowGrids, g => Assert.Equal(TableColumns.MinWidth, g.ColumnDefinitions[1].ActualWidth, 1));
    }

    [SampleAvaloniaFact]
    public void MeasurementTable_WiderThanTheWindow_ScrollsSideways_AndTheHeaderFollows()
    {
        OpenMeasurement();
        var scroller = MeasView.FindControl<ScrollViewer>("Scroller")!;
        Assert.True(scroller.Extent.Width <= scroller.Viewport.Width + 1, "no sideways scroll while the columns fit");
        Drag(Borders[2], 2000);
        Assert.Equal(ScrollBarVisibility.Auto, scroller.HorizontalScrollBarVisibility);
        Assert.True(scroller.Extent.Width > scroller.Viewport.Width + 1000, $"extent {scroller.Extent.Width} viewport {scroller.Viewport.Width}");
        scroller.Offset = new Vector(300, 0);
        Pump();
        var header = MeasView.FindControl<ScrollViewer>("HeaderScroller")!;
        Assert.Equal(300, header.Offset.X, 1);
    }

    [SampleAvaloniaFact]
    public void MeasurementTable_NoteColumn_FillsTheRestOfTheWidth()
    {
        OpenMeasurement();
        var scroller = MeasView.FindControl<ScrollViewer>("Scroller")!;
        var cols = HeaderGrid.ColumnDefinitions;
        Assert.Equal(scroller.Viewport.Width, cols.Sum(c => c.ActualWidth), 1);
    }

    [SampleAvaloniaFact]
    public void MeasurementTable_NoteButton_StaysLeftOfTheVerticalScrollbar()
    {
        OpenMeasurement();
        _w.Height = 300;   // more rows than fit, so the vertical scrollbar shows
        Pump();
        var scroller = MeasView.FindControl<ScrollViewer>("Scroller")!;
        Assert.True(scroller.Extent.Height > scroller.Viewport.Height + 1, $"extent {scroller.Extent.Height} viewport {scroller.Viewport.Height}");
        var bar = scroller.GetVisualDescendants<ScrollBar>().Single(b => b.Orientation == Avalonia.Layout.Orientation.Vertical && b.IsVisible);
        var barLeft = bar.TranslatePoint(new Point(0, 0), scroller)!.Value.X;
        var buttons = MeasView.GetVisualDescendants<Button>().Where(b => b.IsEffectivelyVisible && b.GetVisualDescendants<Image>().Any(i => i.Classes.Contains("dots"))).ToList();
        Assert.NotEmpty(buttons);
        Assert.All(buttons, b => Assert.True(b.TranslatePoint(new Point(b.Bounds.Width, 0), scroller)!.Value.X <= barLeft + 0.5,
            $"button right {b.TranslatePoint(new Point(b.Bounds.Width, 0), scroller)!.Value.X} bar left {barLeft}"));
    }

    [SampleAvaloniaFact]
    public void MeasurementTable_DrawsALineAtEveryColumnBorder()
    {
        OpenMeasurement();
        foreach (var g in RowGrids.Append(HeaderGrid))
        {
            var lines = g.Children.OfType<Avalonia.Controls.Shapes.Rectangle>().Where(r => r.Width == 1 && r.Fill != null).ToList();
            Assert.Equal([0, 1, 2, 3], lines.Select(Grid.GetColumn).Order());
        }
    }
}
