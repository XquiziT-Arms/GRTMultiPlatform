// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Help ▸ Keyboard shortcuts, a window listing every shortcut, made from the menus and one table
/// of the keys set in code, so it never goes out of date.</summary>
[Collection("IconSet")]   // ViewLook.Current is app-wide
public sealed partial class ShortcutsWindowTests : IDisposable
{
    static readonly string Views = Path.Combine(Samples.Root, "src", "Grt.App", "Views");
    static readonly string Translations = Path.Combine(Samples.Root, "src", "Grt.App", "Translations");
    static bool Mac => OperatingSystem.IsMacOS();

    public void Dispose()
    {
        ViewLook.Current.Colours = PresetColours.DefaultDark;
        ViewLook.Current.Sizes = ViewSizes.Standard;
    }

    static IEnumerable<ShortcutKey> KeysOf(IEnumerable<ShortcutSection> sections) => sections.SelectMany(s => s.Rows).SelectMany(r => r.Keys);

    static KeyGesture Parse(ShortcutKey k, bool mac) => KeyGesture.Parse(k.On(mac));

    /// <summary>Every menu gesture is listed once, under its own menu; the toolbar's other HotKeys and the keys-only
    /// bindings are on the row of the same action.</summary>
    [Fact]
    public void EveryMenuGesture_AppearsOnce_UnderItsMenu()
    {
        var menus = Shortcuts.Menus(bnp1: true);
        foreach (var menu in MenuModel.Main)
            foreach (var e in menu.Items.SelectMany(i => i.Flatten()).Where(e => e.Gesture != null))
            {
                var section = Assert.Single(menus, s => s.Key == menu.Key);
                var row = Assert.Single(section.Rows, r => r.Key == e.Key);
                Assert.Contains(row.Keys, k => k.Gesture == e.Gesture && k.MacGesture == e.MacGesture);
                Assert.Single(menus.SelectMany(s => s.Rows), r => r.Key == e.Key);
            }
        foreach (var e in MenuModel.Toolbar.Concat(MenuModel.KeysOnly).Where(e => e.Gesture != null))
            Assert.Contains(menus.SelectMany(s => s.Rows), r => r.Key == e.Key && r.Keys.Any(k => k.Gesture == e.Gesture));
        // grouped as the menus, in their order, then the Model panel's
        Assert.Equal(["Menu_File", "Menu_Edit", "Menu_LoadData", "Menu_Extras", "Menu_Help", "Model_Panel"], menus.Select(s => s.Key));
        Assert.Contains(menus[0].Rows, r => r.Key == "Cmd_Refresh" && r.Keys.Select(k => k.Gesture).SequenceEqual(["Ctrl+R", "F5"]));
        Assert.Contains(menus[1].Rows, r => r.Key == "Cmd_Redo" && r.Keys.Select(k => k.Gesture).SequenceEqual(["Ctrl+Shift+Z", "Ctrl+Y"]));
        // Kolbe's items only while the model is offered
        Assert.DoesNotContain(Shortcuts.Menus(bnp1: false).SelectMany(s => s.Rows), r => r.Key == "Cmd_Bnp1Model");
        Assert.DoesNotContain(Shortcuts.All(bnp1: false), s => s.Key is "Bnp1List_Title" or "Model_Panel");
    }

    /// <summary>Help ▸ Keyboard shortcuts has its own key, Ctrl+/ (Cmd+/ on macOS), shown in the menu and bound by the window.</summary>
    [AvaloniaFact]
    public void HelpMenu_HasTheItem_WithItsKey_AndOpensOneWindow()
    {
        var entry = MenuModel.Main.Single(m => m.Key == "Menu_Help").Items.Single(e => e.Key == Shortcuts.ListKey);
        Assert.Equal(("Ctrl+OemQuestion", "Cmd+OemQuestion"), (entry.Gesture, entry.MacGesture));
        Assert.Equal("Ctrl+/", Shortcuts.Format(entry.Gesture!, mac: false));
        Assert.Equal("⌘/", Shortcuts.Format(entry.MacGesture!, mac: true));
        var w = new MainWindow();
        try
        {
            var item = w.Part<MenuItem>("KeyboardShortcutsItem");
            Assert.Equal(KeyGesture.Parse(entry.MacGesture is { } m && Mac ? m : entry.Gesture!), item.InputGesture);
            Assert.Contains(w.KeyBindings, b => b.Gesture.Equals(item.InputGesture));
            // the menu draws the key as "/", not its name
            var shown = item.InputGesture!.ToString("p", null);
            Assert.True(shown.EndsWith('/') && !shown.Contains("Oem", StringComparison.Ordinal), shown);
            w.Show();
            w.OpenKeyboardShortcuts();
            var open = MainWindow.KeyboardShortcuts;
            Assert.NotNull(open);
            w.OpenKeyboardShortcuts();
            Assert.Same(open, MainWindow.KeyboardShortcuts);
            open!.Close();
            Assert.Null(MainWindow.KeyboardShortcuts);
        }
        finally { w.Close(); }
    }

    /// <summary>Every key the main window binds (its menus' bound gestures, Quit, Find, Continue search, the list itself)
    /// and the keys it handles itself (Undo, Redo, the project keys) are in the list, as this computer shows them.</summary>
    [AvaloniaFact]
    public void EveryMainWindowKey_IsListed()
    {
        var listed = KeysOf(Shortcuts.Menus(bnp1: true)).Select(k => Parse(k, Mac)).ToList();
        var w = new MainWindow();
        try
        {
            Assert.NotEmpty(w.KeyBindings);
            foreach (var b in w.KeyBindings) Assert.True(listed.Contains(b.Gesture), $"bound but not listed: {b.Gesture}");
        }
        finally { w.Close(); }
        foreach (var g in MainWindow.RedoGestures) Assert.Contains(g, listed);
        Assert.Contains(KeyGesture.Parse("Ctrl+Y"), MainWindow.RedoGestures);
        foreach (var key in new[] { "Cmd_Undo", "Cmd_OpenProject", "Cmd_SaveProject", "Cmd_SaveAsProject", "Cmd_Exit", "Cmd_FindReplace", "Cmd_ContinueSearch" })
            foreach (var g in MenuBuilder.MainWindowGestures(key)) Assert.Contains(g, listed);
    }

    [GeneratedRegex(@"<KeyBinding\s+Gesture=""(?:\{OnPlatform Default=(?<d>[^,]+), macOS=(?<m>[^}]+)\}|(?<p>[^""{]+))""")]
    private static partial Regex KeyBindingAttr();

    /// <summary>Each window's .axaml key bindings are in that window's group with the same keys on both platforms, and
    /// every .axaml with key bindings has a group.</summary>
    [Fact]
    public void EveryWindowKeyBinding_IsListedUnderItsWindow()
    {
        var withBindings = Directory.GetFiles(Views, "*.axaml").Where(f => File.ReadAllText(f).Contains("<KeyBinding", StringComparison.Ordinal))
            .Select(Path.GetFileName).ToList();
        Assert.True(withBindings.Count >= 10, string.Join(", ", withBindings));
        foreach (var file in withBindings)
        {
            var section = Shortcuts.Windows.SingleOrDefault(s => s.Source == file);
            Assert.True(section != null, $"{file} binds keys but has no group in Shortcuts.Windows");
            var keys = section!.Rows.SelectMany(r => r.Keys).ToList();
            foreach (Match m in KeyBindingAttr().Matches(File.ReadAllText(Path.Combine(Views, file!))))
            {
                var (gesture, mac) = m.Groups["p"].Success ? (m.Groups["p"].Value, m.Groups["p"].Value) : (m.Groups["d"].Value, m.Groups["m"].Value);
                Assert.True(keys.Any(k => k.Gesture == gesture && k.MacGesture == mac), $"{file}: {gesture} / {mac} not listed");
            }
        }
        foreach (var s in Shortcuts.Windows.Where(s => s.Source != null))
            Assert.True(File.Exists(Path.Combine(Views, s.Source!)), s.Source);
    }

    /// <summary>The code-made keys of the Pictures tab and the Keyboard shortcuts window itself are listed too.</summary>
    [AvaloniaFact]
    public void CodeMadeWindowKeys_AreListed()
    {
        var pictures = KeysOf(Shortcuts.Windows.Where(s => s.Key == "Keys_Pictures")).Select(k => Parse(k, Mac)).ToList();
        foreach (var g in new[] { GalleryTabView.CutGesture, GalleryTabView.CopyGesture, GalleryTabView.PasteGesture, GalleryTabView.SelectAllGesture })
            Assert.Contains(g, pictures);
        var own = KeysOf(Shortcuts.Windows.Where(s => s.Source == "KeyboardShortcutsWindow.axaml")).Select(k => Parse(k, Mac)).ToList();
        var w = new KeyboardShortcutsWindow { DataContext = new KeyboardShortcutsViewModel(true, Mac) };
        Assert.Equal(2, w.KeyBindings.Count);
        foreach (var b in w.KeyBindings) Assert.Contains(b.Gesture, own);
    }

    /// <summary>On a Mac the keys show as ⌘ ⇧ ⌥ ⌃, MacGesture where the menu sets one; elsewhere Ctrl/Shift/Alt.</summary>
    [Fact]
    public void MacRendering_UsesTheSymbols_AndTheMacKeys()
    {
        Assert.Equal("⇧⌘N", Shortcuts.Format("Cmd+Shift+N", mac: true));
        Assert.Equal("Ctrl+Shift+N", Shortcuts.Format("Ctrl+Shift+N", mac: false));
        Assert.Equal("⌥⌘G", Shortcuts.Format("Cmd+Alt+G", mac: true));
        Assert.Equal("Shift+Alt+S", Shortcuts.Format("Shift+Alt+S", mac: false));
        Assert.Equal("Ctrl+Shift+1", Shortcuts.Format("Ctrl+Shift+D1", mac: false));
        Assert.Equal("Page Up", Shortcuts.Format("PageUp", mac: false));
        var mac = new KeyboardShortcutsViewModel(bnp1: true, mac: true).Lines.OfType<ShortcutItem>().ToList();
        var pc = new KeyboardShortcutsViewModel(bnp1: true, mac: false).Lines.OfType<ShortcutItem>().ToList();
        string KeysFor(List<ShortcutItem> items, string key) => items.First(i => i.Action == Strings.Plain(key)).Keys;
        Assert.Equal("⌘S", KeysFor(mac, "Cmd_Save"));
        Assert.Equal("Ctrl+S", KeysFor(pc, "Cmd_Save"));
        Assert.Equal("⌘`", KeysFor(mac, "Cmd_ChangeWindow"));
        Assert.Equal("Ctrl+W", KeysFor(pc, "Cmd_ChangeWindow"));
        Assert.Equal("⌥⌘G", KeysFor(mac, "Cmd_GunDb"));
        Assert.Equal("⇧⌘Z, ⌃Y", KeysFor(mac, "Cmd_Redo"));
        Assert.Equal("Ctrl+R, F5", KeysFor(pc, "Cmd_Refresh"));
        Assert.Equal("⇧⌘H", KeysFor(mac, "Menu_Bnp1HeatLoss"));
        Assert.All(mac, i => Assert.DoesNotContain("Ctrl+", i.Keys));
        Assert.All(pc, i => Assert.DoesNotContain("⌘", i.Keys));
    }

    /// <summary>No key does two things in one place, unless both rows say so (Enter in a database window).</summary>
    [Fact]
    public void NoKey_TwiceInOneScope_UnlessBothAreShared()
    {
        foreach (var mac in new[] { false, true })
        {
            // the main window: all its menus are one place
            var main = Shortcuts.Menus(bnp1: true).SelectMany(s => s.Rows).SelectMany(r => r.Keys.Select(k => (Key: k.On(mac), r)))
                .GroupBy(x => x.Key).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            Assert.True(main.Count == 0, "main window: " + string.Join(", ", main));
            foreach (var s in Shortcuts.Windows)
            {
                var twice = s.Rows.SelectMany(r => r.Keys.Select(k => (Key: k.On(mac), Row: r))).GroupBy(x => x.Key)
                    .Where(g => g.Count() > 1 && !g.All(x => x.Row.Shared)).Select(g => g.Key).ToList();
                Assert.True(twice.Count == 0, $"{s.Key}: " + string.Join(", ", twice));
            }
        }
    }

    /// <summary>The filter keeps the shortcuts whose action or keys hold every word typed, and the headings of their groups.</summary>
    [Fact]
    public void Filter_Narrows_ByActionOrKey()
    {
        var vm = new KeyboardShortcutsViewModel(bnp1: true, mac: false);
        var all = vm.Lines.OfType<ShortcutItem>().Count();
        Assert.True(all > 60, $"{all} shortcuts");
        Assert.False(vm.IsEmpty);
        vm.Filter = Strings.Plain("Cmd_Redo").ToUpperInvariant();
        Assert.Equal([Strings.Plain("Menu_Edit"), Strings.Plain("Cmd_Redo")],
            vm.Lines.Select(l => l is ShortcutHeading h ? h.Title : ((ShortcutItem)l).Action));
        vm.Filter = "ctrl+shift+n";
        var keys = vm.Lines.OfType<ShortcutItem>().ToList();
        Assert.Contains(keys, i => i.Action == Strings.Plain("Cmd_NewWindow"));
        Assert.Contains(keys, i => i.Action == Strings.Plain("GunDb_Copy"));
        Assert.All(keys, i => Assert.Contains("Ctrl+Shift+N", i.Keys));
        vm.Filter = "F5";
        Assert.Contains(vm.Lines.OfType<ShortcutItem>(), i => i.Action == Strings.Plain("Cmd_Refresh"));
        vm.Filter = "no such action";
        Assert.True(vm.IsEmpty);
        Assert.Empty(vm.Lines);
        vm.Filter = "";
        Assert.Equal(all, vm.Lines.OfType<ShortcutItem>().Count());
        // the groups, menus first, then the windows ("In this window: …")
        var headings = vm.Lines.OfType<ShortcutHeading>().Select(h => h.Title).ToList();
        Assert.Equal(Strings.Plain("Menu_File"), headings[0]);
        Assert.Contains(Strings.Format("Keys_InWindow", Strings.Plain("GunDb_Title")), headings);
        Assert.Contains(Strings.Format("Keys_InWindow", "Cartridge Designer"), headings);
        Assert.Contains(Strings.Plain("Keys_Lists"), headings);
    }

    /// <summary>Copy gives plain text (heading, then action, a tab, the keys); Print a page with a table per group.</summary>
    [Fact]
    public void Copy_AndPrint_HoldTheShownList()
    {
        var vm = new KeyboardShortcutsViewModel(bnp1: true, mac: false) { Filter = "Ctrl+Z" };
        var text = vm.PlainText();
        Assert.StartsWith(Strings.Plain("Menu_Edit") + Environment.NewLine + Strings.Plain("Cmd_Undo") + "\tCtrl+Z" + Environment.NewLine, text);
        Assert.Contains(Strings.Format("Keys_InWindow", "Cartridge Designer"), text);
        var blocks = vm.Blocks();
        Assert.IsType<Grt.Core.Report.DokuHeading>(blocks[0]);
        var tables = blocks.OfType<Grt.Core.Report.DokuTable>().ToList();
        Assert.Equal(vm.Lines.OfType<ShortcutHeading>().Count(), tables.Count);
        Assert.Equal(vm.Lines.OfType<ShortcutItem>().Count(), tables.Sum(t => t.Rows));
    }

    /// <summary>Every text the list uses is one of ours, and every new one has a first translation in each language.</summary>
    [Fact]
    public void EveryText_Exists_InEveryLanguage()
    {
        var english = Strings.English();
        var keys = Shortcuts.All(bnp1: true).SelectMany(s => s.Rows.Select(r => r.Key).Append(s.Key))
            .Concat(["Keys_Title", "Keys_InWindow", "Keys_Filter", "Keys_Action", "Keys_Keys", "Keys_Empty", "Preview_Print", "Portable_Copy", "GunDb_Close"])
            .Distinct().ToList();
        Assert.All(keys, k => Assert.True(english.ContainsKey(k), k));
        var ours = english.Keys.Where(k => k.StartsWith("Keys_", StringComparison.Ordinal) || k == Shortcuts.ListKey).ToList();
        Assert.True(ours.Count >= 20);
        foreach (var f in Directory.GetFiles(Translations, "gmp.*.locale"))
        {
            var texts = LocaleFile.Load(f).Texts();
            foreach (var k in ours) Assert.True(texts.GetValueOrDefault(GmpTexts.Id(k)) is { Length: > 0 }, $"{Path.GetFileName(f)}: {k}");
        }
    }

    KeyboardShortcutsWindow Open(bool mac = false)
    {
        var w = new KeyboardShortcutsWindow { DataContext = new KeyboardShortcutsViewModel(true, mac) };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        w.UpdateLayout();
        return w;
    }

    /// <summary>Keyboard only and screen reader: the list and its rows have names, the filter has focus and Down goes to the
    /// list, Ctrl+F comes back to the filter, Esc closes.</summary>
    [AvaloniaFact]
    public void Window_KeyboardAndScreenReader()
    {
        var w = Open();
        try
        {
            Assert.Equal(Strings.Get("Keys_Title"), w.Title);
            var list = w.FindControl<ListBox>("List")!;
            var filter = w.FindControl<TextBox>("FilterBox")!;
            Assert.Equal(Strings.Get("Keys_Title"), Avalonia.Automation.AutomationProperties.GetName(list));
            Assert.Equal(Strings.Get("Keys_Filter"), Avalonia.Automation.AutomationProperties.GetName(filter));
            var vm = (KeyboardShortcutsViewModel)w.DataContext!;
            var undo = vm.Lines.OfType<ShortcutItem>().First(i => i.Action == Strings.Plain("Cmd_Undo"));
            Assert.Equal($"{Strings.Plain("Cmd_Undo")}: Ctrl+Z", undo.AccessibleName);
            list.ScrollIntoView(undo);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(undo.AccessibleName, Avalonia.Automation.AutomationProperties.GetName(list.ContainerFromItem(undo)!));
            filter.Focus();
            filter.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Down, Source = filter });
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(0, list.SelectedIndex);
            Assert.False(filter.IsFocused);
            var ctrlF = w.KeyBindings.Single(b => b.Gesture.Key == Key.F);
            ctrlF.Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(filter.IsFocused);
            w.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape, Source = w });
            Dispatcher.UIThread.RunJobs();
            Assert.False(w.IsVisible);
        }
        finally { w.Close(); }
    }

    static Func<string, string> TextsOf(string file)
    {
        var english = Strings.English();
        if (file == "en") return k => english[k];
        var have = LocaleFile.Load(Path.Combine(Translations, file)).Texts();
        return k => have.GetValueOrDefault(GmpTexts.Id(k)) ?? english[k];
    }

    /// <summary>The three buttons and the column heads fit the window's width in every language, at text size 100, 125 and
    /// 150 %, in the dark and the light theme; the list wraps long actions rather than cutting them.</summary>
    [AvaloniaFact]
    public void EveryLanguage_Fits_AtEachTextSize_InBothThemes()
    {
        var files = Directory.GetFiles(Translations, "gmp.*.locale").Order(StringComparer.Ordinal).Select(Path.GetFileName).Prepend("en").ToList();
        var problems = new List<string>();
        foreach (var light in new[] { false, true })
            foreach (var size in new[] { 1.0, 1.25, 1.5 })
            {
                ViewLook.Current.Colours = light ? PresetColours.Default : PresetColours.DefaultDark;
                ViewLook.Current.Sizes = new ViewSizes(size, 1, size);
                var w = Open();
                try
                {
                    var buttons = new[] { ("PrintButton", "Preview_Print"), ("CopyButton", "Portable_Copy"), ("CloseButton", "GunDb_Close") };
                    var row = (StackPanel)w.FindControl<Button>("PrintButton")!.Parent!;
                    var room = w.Bounds.Width - 16;
                    foreach (var file in files)
                    {
                        var text = TextsOf(file!);
                        var need = row.Spacing * (buttons.Length - 1);
                        foreach (var (name, key) in buttons)
                        {
                            var b = w.FindControl<Button>(name)!;
                            var probe = new TextBlock { Text = Strings.WithoutAccessKey(text(key)), FontFamily = b.FontFamily, FontSize = b.FontSize, FontWeight = b.FontWeight };
                            probe.Measure(Size.Infinity);
                            need += Math.Max(b.MinWidth, probe.DesiredSize.Width + b.Padding.Left + b.Padding.Right + b.BorderThickness.Left + b.BorderThickness.Right);
                        }
                        if (need > room + 0.5)
                            problems.Add($"{(light ? "light" : "dark")} {size:P0} {file}: buttons need {need:0}, have {room:0}");
                        var heads = new TextBlock { Text = text("Keys_Action") + "    " + text("Keys_Keys"), FontWeight = Avalonia.Media.FontWeight.SemiBold, FontSize = w.FontSize };
                        heads.Measure(Size.Infinity);
                        if (heads.DesiredSize.Width > room)
                            problems.Add($"{size:P0} {file}: column heads need {heads.DesiredSize.Width:0}");
                    }
                    var item = w.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.TextWrapping == Avalonia.Media.TextWrapping.Wrap && t.Text is { Length: > 0 });
                    Assert.NotNull(item);
                }
                finally { w.Close(); }
            }
        Assert.True(problems.Count == 0, string.Join("\n", problems.Distinct().Take(40)));
    }
}
