// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>("I do not see a list of default Kolbe Ba values at all"): the Kolbe powders list
/// shows every powder's Ba and where it comes from, your own beside the starting value, and Back to starting value.</summary>
[Collection("IconSet")]   // ViewLook.Current is app-wide
public sealed class KolbePowdersWindowTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grt-test-").FullName;
    readonly List<IDisposable> _own = [];

    public void Dispose()
    {
        foreach (var o in Enumerable.Reverse(_own)) o.Dispose();
        ViewLook.Current.Colours = PresetColours.DefaultDark;
        ViewLook.Current.Sizes = ViewSizes.Standard;
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    static readonly PowderName N170 = new("Vihtavuori", "N170");
    static readonly PowderName N140 = new("Vihtavuori", "N140");
    static readonly PowderName H4350 = new("Hodgdon", "H4350");
    static readonly PowderName NoBook = new("Nobody", "Powder X");
    static readonly IReadOnlyList<(PowderName, double)> Powders = [(N170, 3800), (N140, 3800), (H4350, 3800), (NoBook, 4200)];

    string StorePath => Path.Combine(_dir, "bnp1-powders.json");

    Bnp1PowderStore Store(string? json = null)
    {
        if (json != null) File.WriteAllText(StorePath, json);
        return Bnp1PowderStore.Load(StorePath);
    }

    /// <summary>Your N170 typed as 0.458 per bar, a fitted N140, an old seeded line.</summary>
    const string Mixed = """
        { "Version": 1, "Powders": {
          "vihtavuori|n170": { "Base": "Single", "Ba": 0.44914457, "Source": "user", "FittedFrom": null, "Date": "2026-12-09T10:00:00Z" },
          "vihtavuori|n140": { "Base": "Single", "Ba": 0.5, "Source": "fitted", "FittedFrom": "load.grtload", "Date": "2026-12-08T10:00:00Z" },
          "nobody|old seed": { "Base": "Double", "Ba": 0.3, "Source": "seeded from GRT", "FittedFrom": null, "Date": "2026-11-01T10:00:00Z" }
        } }
        """;

    static Bnp1PowdersViewModel List(Bnp1PowderStore store, FakeDialogs? dialogs = null, DbEditMode? edit = null) =>
        new(() => Powders, store, dialogs ?? new FakeDialogs()) { Edit = edit };

    /// <summary>A powder's default row (or its seeded-per-load one).</summary>
    static Bnp1PowderRowViewModel Row(Bnp1PowdersViewModel vm, PowderName p) => vm.AllRows.Single(r => r.Row.Powder.Equals(p) && !r.IsOwn);

    /// <summary>A powder's one User line.</summary>
    static Bnp1PowderRowViewModel Own(Bnp1PowdersViewModel vm, PowderName p) => vm.AllRows.Single(r => r.Row.Powder.Equals(p) && r.IsOwn);

    static LoadDocument N170Load()
    {
        var doc = LoadDocument.CreateEmpty();
        foreach (var (n, v) in new[]
                 {
                     ("mname", "Vihtavuori"), ("pname", "N170"), ("Ba", "0.43"), ("a0", "0.4"), ("a1", "0"),
                     ("z1", "0.5"), ("z2", "0.8"), ("tcc", "0"), ("tch", "0"), ("Qex", "3800"),
                 })
            doc.Set("propellant", n, v);
        doc.MarkSaved(Path.Combine(Path.GetTempPath(), "n170.grtload"));
        return doc;
    }

    [Fact]
    public void EverySource_ShowsItsWords()
    {
        Bnp1Entry E(string source) => new(Bnp1Base.Single, 0.4, source, null, DateTime.UtcNow);
        Assert.Equal("Yours", Bnp1PowdersViewModel.SourceWords(E("user")));
        Assert.Equal("Fitted", Bnp1PowdersViewModel.SourceWords(E("fitted")));
        Assert.Equal("Kolbe's book", Bnp1PowdersViewModel.SourceWords(E(Bnp1Entry.BookSource)));
        Assert.Equal("Kolbe's book less 3%", Bnp1PowdersViewModel.SourceWords(E(Bnp1Entry.BookLessSource)));
        foreach (var s in Bnp1Entry.LoadDataSources)
            Assert.Equal(s, Bnp1PowdersViewModel.SourceWords(E(s)));   // "Hodgdon load data" … "Vectan load data"
    }

    /// <summary>The list marks a default fitted for a powder Kolbe's book does not list; your own line and
    /// the book's powders carry no such remark.</summary>
    [Fact]
    public void Rows_SayWhenAPowderIsNotInTheBook()
    {
        var r902 = new PowderName("RWS-Rottweil", "R902");
        var store = Store();
        store.Set(r902, new Bnp1Entry(Bnp1Base.Single, 0.6, "user", null, DateTime.UtcNow));
        var vm = new Bnp1PowdersViewModel(() => [(N170, 3800), (r902, 3800)], store, new FakeDialogs());
        Assert.Equal("RWS load data: RWS-Rottweil R902\n" + Strings.Get("Bnp1_NotInBookTip"), Row(vm, r902).SourceTip);
        Assert.DoesNotContain(Strings.Get("Bnp1_NotInBookTip"), Own(vm, r902).SourceTip);
        Assert.DoesNotContain(Strings.Get("Bnp1_NotInBookTip"), Row(vm, N170).SourceTip);
    }

    /// <summary>The default stays as issued and your own Ba is a line beside it.</summary>
    [Fact]
    public void Rows_ShowTheDefaultAndYourLinesBesideIt()
    {
        var vm = List(Store(Mixed));
        var n170 = Own(vm, N170);
        Assert.Equal("0.458", n170.BaText);   // the book unit, up to 5 decimals, as the Ba box
        Assert.Equal("Yours", n170.SourceText);
        Assert.Equal("User", n170.LineText);   // a value from before lines had names
        Assert.Equal(Bnp1PowdersViewModel.Show(Bnp1Book.Get(N170)!.Ba), n170.StartingText);   // the default beside it
        Assert.Equal("Vihtavuori load data", n170.StartingTip);
        Assert.NotEqual("", n170.ChangedText);
        Assert.Equal("Single base", n170.BaseText);
        Assert.False(n170.IsLocked);

        var n170Default = Row(vm, N170);
        Assert.Equal(Bnp1PowdersViewModel.Show(Bnp1Book.Get(N170)!.Ba), n170Default.BaText);
        Assert.Equal("Kolbe default", n170Default.LineText);
        Assert.Equal("Vihtavuori load data", n170Default.SourceText);
        Assert.True(n170Default.IsLocked);

        var n140 = Own(vm, N140);
        Assert.Equal("Fitted", n140.SourceText);
        Assert.Equal("load.grtload", n140.LineText);   // named after the load it was fitted to
        Assert.Equal("0.50986", n140.BaText);   // 0.5 per at = 0.50986 per bar
        Assert.NotEqual("", n140.StartingText);

        var h4350 = Row(vm, H4350);
        Assert.Equal("Hodgdon load data", h4350.SourceText);
        Assert.Equal(Bnp1PowdersViewModel.Show(Bnp1Book.Get(H4350)!.Ba), h4350.BaText);
        Assert.Equal("", h4350.StartingText);
        Assert.Equal("", h4350.ChangedText);

        var none = Row(vm, NoBook);
        Assert.Equal("Seeded per load", none.SourceText);
        Assert.Equal("", none.LineText);
        Assert.Equal("", none.BaText);
        Assert.Equal(Strings.Get("Bnp1List_SeededTip"), none.SourceTip);
        Assert.Equal(Strings.Get("Bnp1List_SeededTip"), none.BaTip);
        Assert.Equal("Double base", none.BaseText);   // Qex 4200: the seed's double base

        Assert.Equal(6, vm.AllRows.Count);   // the old seeded line is not listed
        Assert.Equal(["H4350", "Powder X", "N140", "N140", "N170", "N170"], vm.Rows.Select(r => r.Name));
        Assert.Equal([false, true], vm.Rows.Where(r => r.Name == "N170").Select(r => r.IsOwn));   // the default first
    }

    [Fact]
    public void Filter_AndOnlyMine()
    {
        var vm = List(Store(Mixed));
        vm.Filter = "vihta";
        Assert.Equal(["N140", "N140", "N170", "N170"], vm.Rows.Select(r => r.Name));
        vm.Filter = "h43";
        Assert.Equal(["H4350"], vm.Rows.Select(r => r.Name));
        vm.Filter = "hodgdon 4350";
        Assert.Single(vm.Rows);
        vm.Filter = "load.grt";   // a User line's name
        Assert.Same(Own(vm, N140), Assert.Single(vm.Rows));
        vm.Filter = "zzz";
        Assert.True(vm.IsEmpty);
        vm.Filter = "";
        vm.OnlyMine = true;
        Assert.Equal([Own(vm, N140), Own(vm, N170)], vm.Rows);
        vm.Filter = "170";
        Assert.Equal([Own(vm, N170)], vm.Rows);
        vm.Filter = "";
        vm.KolbeDefaults = true;   // the other tick goes out
        Assert.False(vm.OnlyMine);
        Assert.DoesNotContain(vm.Rows, r => r.IsOwn);
    }

    /// <summary>A load keeps the Ba it was given: deleting or editing its line leaves it alone.</summary>
    [Fact]
    public void DeletingOrEditingALine_AsksOnce_AndNeverChangesAnOpenLoad()
    {
        var store = Store(Mixed);
        var doc = N170Load();
        Bnp1LoadBa.Set(doc, store.Saved("vihtavuori|n170")!);   // the open load keeps your Ba
        var panel = new Bnp1PowderViewModel(doc, () => store) { IsVisible = true };
        store.Changed += panel.Refresh;
        Assert.Equal("0.458", panel.BaText);
        var dialogs = new FakeDialogs();
        var vm = List(store, dialogs);
        Own(vm, N170).BaText = "0.47";
        Assert.Equal("0.458", panel.BaText);

        dialogs.Confirms.Enqueue(true);
        vm.Selected = [Own(vm, N170), Row(vm, N170), Row(vm, H4350)];   // defaults in the selection are left alone
        Assert.True(vm.DeleteLinesCommand.CanExecute(null));
        vm.DeleteLinesCommand.Execute(null);
        Assert.Equal(["Delete the User line Vihtavuori N170: User? Loads that use it keep their Ba."], dialogs.Asked);
        var saved = Bnp1PowderStore.Load(StorePath);
        Assert.Null(saved.Saved("vihtavuori|n170"));
        Assert.NotNull(saved.Saved("vihtavuori|n140"));
        Assert.DoesNotContain(vm.AllRows, r => r.IsOwn && r.Name == "N170");
        Assert.Equal(Bnp1PowdersViewModel.Show(Bnp1Book.Get(N170)!.Ba), Row(vm, N170).BaText);
        Assert.NotNull(Bnp1LoadBa.Read(doc.Snapshot()));
        Assert.Equal("0.458", panel.BaText);
    }

    [Fact]
    public void DeleteLines_Several_OneQuestion_OneSave_CancelKeepsThem()
    {
        var store = Store(Mixed);
        int changed = 0;
        store.Changed += () => changed++;
        var dialogs = new FakeDialogs();
        dialogs.Confirms.Enqueue(false);
        dialogs.Confirms.Enqueue(true);
        var vm = List(store, dialogs);
        vm.Selected = [Row(vm, H4350)];
        Assert.False(vm.DeleteLinesCommand.CanExecute(null));   // a default is never deleted
        vm.OnlyMine = true;
        vm.Selected = vm.Rows.ToList();
        vm.DeleteLinesCommand.Execute(null);
        Assert.Equal(0, changed);
        Assert.Equal(2, store.OwnEntries().Count);
        vm.Selected = vm.Rows.ToList();
        vm.DeleteLinesCommand.Execute(null);
        Assert.Equal(1, changed);
        Assert.Equal(2, dialogs.Asked.Count);
        Assert.Contains("Delete these 2 User lines?", dialogs.Asked[1]);
        Assert.Empty(Bnp1PowderStore.Load(StorePath).OwnEntries());
        Assert.True(vm.IsEmpty);   // Only mine: none left
    }

    [Fact]
    public void EditingADefault_NeedsThePassword_AndBackToStartingValueRestoresIt()
    {
        var store = Store(Mixed);
        var dialogs = new FakeDialogs();
        var edit = new DbEditMode();
        var vm = List(store, dialogs, edit);
        var issued = Bnp1PowdersViewModel.Show(Bnp1Book.Get(H4350)!.Ba);
        Row(vm, H4350).BaText = "0.458";   // locked: nothing happens
        Assert.Equal(issued, Row(vm, H4350).BaText);
        Assert.False(store.IsDefaultEdited(H4350));

        edit.On = true;
        Row(vm, H4350).BaText = "0.458";
        var again = Bnp1PowderStore.Load(StorePath);
        Assert.True(again.IsDefaultEdited(H4350));
        Assert.Equal(0.44914457, again.Default(H4350)!.Ba, 8);   // 0.458 per bar = 0.44914457 per at in the file
        Assert.Equal(Bnp1Book.Get(H4350)!.Base, again.Default(H4350)!.Base);
        Assert.Empty(again.Lines(H4350));   // not a User line
        Assert.Equal("0.458", Row(vm, H4350).BaText);
        Assert.NotEqual("", Row(vm, H4350).ChangedText);

        Own(vm, N170).BaText = "0.47";
        vm.Selected = [Own(vm, N170)];
        Assert.False(vm.BackToStartingCommand.CanExecute(null));   // a User line is not a default
        vm.Selected = [Row(vm, H4350), Own(vm, N170)];
        dialogs.Confirms.Enqueue(false);
        vm.BackToStartingCommand.Execute(null);
        Assert.True(store.IsDefaultEdited(H4350));
        dialogs.Confirms.Enqueue(true);
        vm.BackToStartingCommand.Execute(null);
        Assert.Equal("Put the Kolbe default of Hodgdon H4350 back to the value GMP came with?", dialogs.Asked[^1]);
        Assert.False(Bnp1PowderStore.Load(StorePath).IsDefaultEdited(H4350));
        Assert.Equal(issued, Row(vm, H4350).BaText);
        Assert.Equal("Hodgdon load data", Row(vm, H4350).SourceText);
        Assert.Equal("0.47", Own(vm, N170).BaText);

        edit.On = false;
        Assert.True(Row(vm, H4350).IsLocked);
        Assert.False(vm.BackToStartingCommand.CanExecute(null));   // as issued: nothing to put back
        store.SetDefault(H4350, Bnp1Base.Single, 0.5);   // an imported checked file edits defaults without the password
        vm.Reload();
        vm.Selected = [Row(vm, H4350)];
        Assert.True(vm.BackToStartingCommand.CanExecute(null));   // and so they go back without it
        dialogs.Confirms.Enqueue(true);
        vm.BackToStartingCommand.Execute(null);
        Assert.False(store.IsDefaultEdited(H4350));
    }

    [Fact]
    public void ALinesNameAndBa_CanBeTyped_TheDefaultStays()
    {
        var store = Store(Mixed);
        var vm = List(store);
        Own(vm, N170).LineText = "Krieger-1 284 Shehane";
        Own(vm, N170).BaText = "0,46";   // a comma is the decimal point, as in the Ba box
        var line = Assert.Single(Bnp1PowderStore.Load(StorePath).Lines(N170));
        Assert.Equal("Krieger-1 284 Shehane", line.Name);
        Assert.Equal(Bnp1Book.FromBookBa(0.46), line.Ba, 8);
        Assert.Equal(Bnp1Book.Get(N170)!.Ba, store.Default(N170)!.Ba);

        Own(vm, N170).LineText = " ";   // a line is never without a name again
        Assert.Equal("Krieger-1 284 Shehane", Own(vm, N170).LineText);
        Own(vm, N170).BaText = "";      // deleting is Delete User line…
        Assert.Equal("0.46", Own(vm, N170).BaText);
        Own(vm, N170).BaText = "abc";
        Assert.True(Own(vm, N170).IsInvalid);
        Own(vm, N170).BaText = "-1";
        Assert.Equal(Strings.Get("Bnp1_BaPositive"), Own(vm, N170).BaTip);
        Assert.Equal(Bnp1Book.FromBookBa(0.46), Bnp1PowderStore.Load(StorePath).Lines(N170)[0].Ba, 8);

        Row(vm, NoBook).BaText = "0.4";   // a powder without a default gets its first User line
        var first = Assert.Single(Bnp1PowderStore.Load(StorePath).Lines(NoBook));
        Assert.Equal("user", first.Source);
        Assert.Equal(Bnp1Base.Double, first.Base);
    }

    [Fact]
    public void AddLine_AsksNameAndBa_AndKeepsTheOthers()
    {
        var store = Store(Mixed);
        var dialogs = new FakeDialogs();
        var vm = List(store, dialogs);
        vm.Selected = [Row(vm, N170)];
        dialogs.TextAnswers.Enqueue("6.5 Creedmoor");
        dialogs.TextAnswers.Enqueue("0.45");
        vm.AddLineCommand.Execute(null);
        vm.Selected = [Row(vm, N170)];
        dialogs.TextAnswers.Enqueue("6.5 Creedmoor");   // the same name gets a number
        dialogs.TextAnswers.Enqueue("0.46");
        vm.AddLineCommand.Execute(null);
        vm.Selected = [Row(vm, N170)];
        vm.AddLineCommand.Execute(null);   // Cancel
        var lines = Bnp1PowderStore.Load(StorePath).Lines(N170);
        Assert.Equal(3, lines.Count);
        Assert.Equal(3, lines.Select(l => l.Name).Distinct().Count());
        Assert.Contains(lines, l => l.Name == "6.5 Creedmoor" && Bnp1PowdersViewModel.Show(l.Ba) == "0.45");
        Assert.Equal("0.46", vm.At!.BaText);   // the new line is shown
        Assert.Equal(Bnp1Book.Get(N170)!.Ba, store.Default(N170)!.Ba);

        dialogs.TextAnswers.Enqueue("x");
        dialogs.TextAnswers.Enqueue("-2");
        vm.AddLineCommand.Execute(null);
        Assert.Equal([Strings.Get("Bnp1_BaPositive")], dialogs.Errors);
        Assert.Equal(3, store.Lines(N170).Count);
    }

    [Fact]
    public void OldSeededEntries_AreHidden_AndRemovable()
    {
        var vm = List(Store(Mixed));
        Assert.True(vm.HasOldSeeded);
        Assert.Equal("Remove old seeded entries (1)", vm.RemoveSeededText);
        vm.RemoveOldSeededCommand.Execute(null);
        Assert.False(vm.HasOldSeeded);
        var text = File.ReadAllText(StorePath);
        Assert.DoesNotContain("seeded from GRT", text);
        Assert.Contains("vihtavuori|n170", text);
        Assert.Contains("vihtavuori|n140", text);
        Assert.False(List(Store()).HasOldSeeded);
    }

    [Fact]
    public void StoreChangedElsewhere_RefreshesTheList()
    {
        var store = Store();
        var vm = List(store);
        store.Set(H4350, new Bnp1Entry(Bnp1Base.Single, 0.4, "user", null, DateTime.UtcNow));
        Assert.Equal("Yours", Own(vm, H4350).SourceText);
        vm.Detach();
        store.Remove(H4350);
        Assert.Equal("Yours", Own(vm, H4350).SourceText);   // a closed window stops following
    }

    [AvaloniaFact]
    public void PanelButton_ShowsOnlyWhereKolbesModelIsAvailable()
    {
        Assert.True(Bnp1Startup.Available);

        var panel = new ModelPanel();
        Assert.Equal(Bnp1Startup.Available, panel.PowdersButton.IsVisible);
        Assert.Equal("Kolbe powders…", ((TextBlock)panel.PowdersButton.Content!).Text);
        Assert.DoesNotContain(panel.PowdersButton, panel.KolbeOptions.GetLogicalDescendants());   // not hidden under Gordon's

        using var noDb = ReloadingDb.Open(Path.Combine(_dir, "no-such.db"));
        var dialogs = new FakeDialogs();
        var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        _own.Add(ws);
        var vm = new MainWindowViewModel(ws, noDb, TestUserDb.Unused(), dialogs, a => a()) { Bnp1Store = Store(Mixed) };
        _own.Add(vm);
        panel.DataContext = vm;
        Assert.Same(vm.OpenBnp1PowdersCommand, panel.PowdersButton.Command);
        vm.OpenBnp1PowdersCommand.Execute(null);
        var list = Assert.Single(dialogs.Bnp1Powders);
        Assert.Equal(4, list.AllRows.Count);   // no database here: your two User lines, each under its powder's own row
    }

    static readonly string Dir = Path.Combine(Samples.Root, "src", "Grt.App", "Translations");

    static Func<string, string> TextsOf(string file)
    {
        var english = Strings.English();
        if (file == "en") return k => english[k];
        var have = LocaleFile.Load(Path.Combine(Dir, file)).Texts();
        return k => have.GetValueOrDefault(GmpTexts.Id(k)) ?? english[k];
    }

    static IEnumerable<string> LanguageFiles() =>
        Directory.GetFiles(Dir, "gmp.*.locale").Order(StringComparer.Ordinal).Select(f => Path.GetFileName(f)).Prepend("en");

    public static TheoryData<string> Languages()
    {
        var d = new TheoryData<string>();
        foreach (var f in LanguageFiles()) d.Add(f);
        return d;
    }

    /// <summary>The list's source words come from the Ba box's notes, which every language writes in brackets.</summary>
    [Theory, MemberData(nameof(Languages))]
    public void EveryLanguage_SourceNotes_LoseTheirBrackets(string file)
    {
        var text = TextsOf(file);
        foreach (var key in new[] { "Label_Bnp1SourceFitted", "Label_Bnp1SourceBook", "Label_Bnp1SourceBookLess", "Label_Bnp1SourceHodgdon",
                     "Label_Bnp1SourceVihtavuori", "Label_Bnp1SourceLyman", "Label_Bnp1SourceAlliant", "Label_Bnp1SourceWestern",
                     "Label_Bnp1SourceExplosia", "Label_Bnp1SourceAdi", "Label_Bnp1SourceReloadSwiss", "Label_Bnp1SourceVectan" })
        {
            var word = Bnp1PowdersViewModel.Unbracket(text(key));
            Assert.True(word.Length > 0 && !word.Contains('(') && !word.Contains(')') && !word.Contains('（') && !word.Contains('）'),
                $"{file} {key}: \"{word}\"");
        }
    }

    Bnp1PowdersWindow Open(Bnp1PowdersViewModel vm)
    {
        var w = new Bnp1PowdersWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        w.UpdateLayout();
        return w;
    }

    /// <summary>The header's words fit their columns in every language, at text size 100, 125 and 150 %, in the dark and the
    /// light theme: no word is wider than its column (a header wraps between words).</summary>
    [AvaloniaFact]
    public void EveryLanguage_HeaderFits_AtEachTextSize_InBothThemes()
    {
        string[] keys = ["Bnp1List_Maker", "BringBack_Powder", "Bnp1List_Line", "", "Bnp1List_StartingBa", "Bnp1List_Base", "Bnp1List_BaseFrom",
            "Bnp1List_Note", "Bnp1List_Source", "Db_Col_Changed"];   // Note
        var problems = new List<string>();
        foreach (var light in new[] { false, true })
            foreach (var size in new[] { 1.0, 1.25, 1.5 })
            {
                ViewLook.Current.Colours = light ? PresetColours.Default : PresetColours.DefaultDark;
                ViewLook.Current.Sizes = new ViewSizes(size, 1, size);
                var w = Open(List(Store(Mixed)));
                try
                {
                    var header = w.FindControl<StackPanel>("Header")!.Children.OfType<TextBlock>().ToList();
                    Assert.Equal(keys.Length, header.Count);
                    foreach (var file in LanguageFiles())
                    {
                        var text = TextsOf(file);
                        for (var i = 0; i < keys.Length; i++)
                        {
                            var t = header[i];
                            var words = (keys[i].Length == 0 ? "Ba" : text(keys[i])).Split(' ', StringSplitOptions.RemoveEmptyEntries);
                            foreach (var word in words)
                            {
                                var probe = new TextBlock { Text = word, FontFamily = t.FontFamily, FontSize = t.FontSize, FontWeight = t.FontWeight };
                                probe.Measure(Size.Infinity);
                                if (probe.DesiredSize.Width > t.Bounds.Width + 0.5)
                                    problems.Add($"{(light ? "light" : "dark")} {size:P0} {file}: \"{word}\" needs {probe.DesiredSize.Width:0}, has {t.Bounds.Width:0}");
                            }
                        }
                    }
                    // the rows' Ba box shows a whole 5-decimal value
                    var box = w.GetVisualDescendants().OfType<TextBox>().First(b => b.Name == "BaBox");
                    var probeBa = new TextBlock { Text = "0.458", FontFamily = box.FontFamily, FontSize = box.FontSize };
                    probeBa.Measure(Size.Infinity);
                    if (probeBa.DesiredSize.Width > box.Bounds.Width - box.Padding.Left - box.Padding.Right - box.BorderThickness.Left - box.BorderThickness.Right + 0.5)
                        problems.Add($"{size:P0}: Ba box {box.Bounds.Width:0} too narrow for {probeBa.DesiredSize.Width:0}");
                }
                finally { w.Close(); }
            }
        Assert.True(problems.Count == 0, string.Join("\n", problems.Distinct().Take(40)));
    }

    /// <summary>Keyboard and screen reader: each row reads maker, powder, Ba and source; the filter, Only mine and the
    /// buttons have names; Delete on the list is Delete User line…; Esc closes.</summary>
    [AvaloniaFact]
    public void Window_KeyboardAndScreenReader()
    {
        var store = Store(Mixed);
        var dialogs = new FakeDialogs();
        dialogs.Confirms.Enqueue(true);
        var vm = List(store, dialogs);
        var w = Open(vm);
        try
        {
            Assert.Equal("Kolbe powders", w.Title);
            Assert.Equal("Vihtavuori, N170, User, Ba 0.458, Yours", Own(vm, N170).AccessibleName);
            Assert.Equal(Strings.Get("Bnp1List_Filter"), Avalonia.Automation.AutomationProperties.GetName(w.FindControl<TextBox>("FilterBox")!));
            Assert.Equal(Strings.Get("Bnp1List_BaTip"), ToolTip.GetTip(w.FindControl<TextBlock>("BaHeader")!));
            Assert.True(w.FindControl<Button>("RemoveSeededButton")!.IsVisible);
            var list = w.FindControl<ListBox>("List")!;
            list.SelectedItem = Own(vm, N170);
            Dispatcher.UIThread.RunJobs();
            Assert.False(w.FindControl<Button>("ResetButton")!.IsEffectivelyEnabled);   // the defaults' only
            var item = list.ContainerFromItem(Own(vm, N170))!;
            item.Focus();
            item.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Avalonia.Input.Key.Delete, Source = item });
            Dispatcher.UIThread.RunJobs();
            Assert.Single(dialogs.Asked);
            Assert.Null(Bnp1PowderStore.Load(StorePath).Saved("vihtavuori|n170"));
            w.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Avalonia.Input.Key.Escape, Source = w });
            Dispatcher.UIThread.RunJobs();
            Assert.False(w.IsVisible);
        }
        finally { w.Close(); }
    }
}
