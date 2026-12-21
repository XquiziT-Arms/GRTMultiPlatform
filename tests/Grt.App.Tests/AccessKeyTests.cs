// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The underlined Alt letters of the menus and the common dialog buttons, in English and in each
/// shipped language. The scopes are read from the menus as defined (the .axaml files, the main window's MenuModel and
/// the code menus' sources), the texts from Strings.resx and the gmp.*.locale files.</summary>
public sealed partial class AccessKeyTests
{
    static readonly string App = Path.Combine(Samples.Root, "src", "Grt.App");
    static readonly XNamespace Av = "https://github.com/avaloniaui";

    /// <summary>One menu level, one window's buttons and menu bar, or one question's buttons: no two keys alike.</summary>
    /// <param name="Every">true: each key must have an Alt letter (a menu defined in .axaml, the common buttons);
    /// false: only the keys that have one must differ (a code menu sharing texts with others).</param>
    /// <param name="Same">pairs of keys that may share a letter: buttons doing the same thing, one shown at a time.</param>
    public sealed record Scope(string Name, IReadOnlyList<string> Keys, bool Every, IReadOnlyList<(string, string)> Same);

    [GeneratedRegex(@"^\{l:Str (\w+)\}$")] private static partial Regex StrKey();

    static string? KeyOf(string? value) => value != null && StrKey().Match(value) is { Success: true } m ? m.Groups[1].Value : null;

    /// <summary>The common buttons of GMP's questions (PromptWindow), which no .axaml names together.</summary>
    static readonly string[][] Questions = [["Ok", "Cancel"], ["Db_Yes", "Db_No"], ["Prompt_Save", "Prompt_DontSave", "Cancel"]];

    /// <summary>PowderSynthesisWindow's sort flyout (BT ▲, BT ▼, BLT ▲ …): marks, not words, so no Alt letters.</summary>
    static bool NoKeys(string key) => key.StartsWith("Synth_Sort", StringComparison.Ordinal);

    public static IReadOnlyList<Scope> Scopes()
    {
        var scopes = new List<Scope>();
        foreach (var file in Directory.GetFiles(App, "*.axaml", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(file);
            var root = XDocument.Load(file).Root!;
            var bar = new List<string>();
            foreach (var menu in root.Descendants(Av + "Menu"))
            {
                bar.AddRange(Headers(menu));
                Levels(menu, name, scopes, top: true);
            }
            // The main window's menu bar and tab menu are data (MenuModel), made in code
            if (name == "MainWindow.axaml")
            {
                bar.AddRange(MenuModel.Main.Select(m => m.Key!));
                foreach (var menu in MenuModel.Main) ModelLevels(menu.Items, menu.Key!, name, scopes);
            }
            foreach (var menu in root.Descendants().Where(e => e.Name == Av + "ContextMenu" || e.Name == Av + "MenuFlyout"))
                Levels(menu, name, scopes, top: false);
            if (name == "MainWindow.axaml") ModelLevels(MenuModel.Tab, "ContextMenu", name, scopes);
            if (bar.Count > 0) scopes.Add(new(name + ": menu bar", bar, true, []));
            if (root.Name != Av + "Window") continue;
            var buttons = root.Descendants().Where(e => e.Name == Av + "Button" || e.Name == Av + "ToggleButton")
                .Select(e => (Key: KeyOf((string?)e.Attribute("Content")), Does: (string?)e.Attribute("Click") ?? (string?)e.Attribute("Command")))
                .Where(b => b.Key != null).ToList();
            var same = (from a in buttons from b in buttons
                        where a.Key != b.Key && a.Does != null && a.Does == b.Does select (a.Key!, b.Key!)).ToList();
            var keys = bar.Concat(buttons.Select(b => b.Key!)).Distinct().ToList();
            if (keys.Count > 0) scopes.Add(new(name + ": window", keys, false, same));
        }
        scopes.Add(new("MeasurementTabView: a row's menu", MeasurementMenuKeys(), true, []));
        scopes.Add(new("NoteTabView: the note's menu", CodeKeys("Views/NoteTabView.axaml.cs"), false, []));
        scopes.Add(new("ShotGroupTabView: the picture's menu", CodeKeys("Views/ShotGroupTabView.axaml.cs"), false, []));
        foreach (var q in Questions) scopes.Add(new("question: " + string.Join(" / ", q), q, true, []));
        return scopes;
    }

    static IEnumerable<string> Headers(XElement menu) =>
        menu.Elements(Av + "MenuItem").Select(i => KeyOf((string?)i.Attribute("Header"))).OfType<string>();

    static void Levels(XElement menu, string file, List<Scope> scopes, bool top)
    {
        var keys = Headers(menu).ToList();
        if (!top && keys.Count > 0 && !keys.Any(NoKeys))
            scopes.Add(new($"{file}: {KeyOf((string?)menu.Attribute("Header")) ?? menu.Name.LocalName}", keys, true, []));
        foreach (var item in menu.Elements(Av + "MenuItem").Where(i => i.Elements(Av + "MenuItem").Any()))
            Levels(item, file, scopes, top: false);
    }

    /// <summary>A MenuModel menu level and the levels below it, as <see cref="Levels"/> reads an .axaml's.</summary>
    static void ModelLevels(IReadOnlyList<MenuEntry> items, string header, string file, List<Scope> scopes)
    {
        var keys = items.Where(i => !i.IsSeparator).Select(i => i.Key!).ToList();
        if (keys.Count > 0 && !keys.Any(NoKeys)) scopes.Add(new($"{file}: {header}", keys, true, []));
        foreach (var item in items.Where(i => i.Items.Any(c => !c.IsSeparator)))
            ModelLevels(item.Items, item.Key!, file, scopes);
    }

    /// <summary>MeasurementTabViewModel.MenuFor and its Tail: the keys it builds the row's menu from.</summary>
    static List<string> MeasurementMenuKeys()
    {
        var source = File.ReadAllText(Path.Combine(App, "ViewModels", "MeasurementTabViewModel.cs"));
        var start = source.IndexOf("MeasurementMenuItem> MenuFor(", StringComparison.Ordinal);
        var tail = source.IndexOf("MeasurementMenuItem[] Tail()", start, StringComparison.Ordinal);
        Assert.True(start > 0 && tail > start, "MeasurementTabViewModel: MenuFor or Tail not found");
        var body = source[start..source.IndexOf("];", tail, StringComparison.Ordinal)];
        var keys = Regex.Matches(body, @"Strings\.(?:Get|Format)\(""(\w+)""").Select(m => m.Groups[1].Value).Distinct().ToList();
        Assert.True(keys.Count >= 10, "MenuFor: " + string.Join(", ", keys));
        return keys;
    }

    /// <summary>A code menu's keys: its Item("Key", …) calls.</summary>
    static List<string> CodeKeys(string relative)
    {
        var keys = Regex.Matches(File.ReadAllText(Path.Combine(App, relative)), @"\bItem\(""(\w+)""")
            .Select(m => m.Groups[1].Value).Distinct().ToList();
        Assert.True(keys.Count >= 5, relative + ": " + string.Join(", ", keys));
        return keys;
    }

    public static TheoryData<string> Languages()
    {
        var d = new TheoryData<string> { "en" };
        foreach (var f in Directory.GetFiles(Path.Combine(App, "Translations"), "gmp.*.locale").Order(StringComparer.Ordinal))
            d.Add(Path.GetFileName(f)["gmp.".Length..^".locale".Length]);
        return d;
    }

    /// <summary>Our texts by key in a language: English as written, else the language's first translations (an id
    /// it lacks shows the English).</summary>
    static Func<string, string> TextsOf(string code)
    {
        var english = Strings.English();
        if (code == "en") return k => english[k];
        var texts = LocaleFile.Load(Path.Combine(App, "Translations", $"gmp.{code}.locale")).Texts();
        return k => texts.GetValueOrDefault(GmpTexts.Id(k)) ?? english[k];
    }

    static bool IsCjk(string code) => code is "ja" or "ko" or "zh";

    [Theory, MemberData(nameof(Languages))]
    public void NoTwoItemsOfOneMenuOrOneDialog_ShareAnAltLetter(string code)
    {
        var text = TextsOf(code);
        var problems = new List<string>();
        foreach (var scope in Scopes())
        {
            var keyed = new List<(string Key, char Letter)>();
            foreach (var key in scope.Keys)
            {
                var t = text(key);
                if (Strings.AccessKey(t) is { } letter) keyed.Add((key, letter));
                else if (scope.Every) problems.Add($"{scope.Name}: {key} \"{t}\" has no Alt letter");
                if (IsCjk(code) && Strings.AccessKeyAt(t) is var at and >= 0 && !(at > 0 && t[at - 1] == '(' && t.IndexOf(')', at) == at + 2))
                    problems.Add($"{scope.Name}: {key} \"{t}\" is not written \"…(_X)\"");
            }
            foreach (var clash in keyed.GroupBy(k => k.Letter).Where(g => g.Count() > 1))
            {
                var keys = clash.Select(k => k.Key).ToList();
                if (keys.Count == 2 && scope.Same.Contains((keys[0], keys[1]))) continue;
                problems.Add($"{scope.Name}: {clash.Key} in " + string.Join(", ", keys.Select(k => $"{k} \"{text(k)}\"")));
            }
        }
        Assert.True(problems.Count == 0, $"{code}: {problems.Count} problems:\n" + string.Join("\n", problems.Distinct()));
    }

    /// <summary>The scopes are what the menus are: the main window's menus and their sub-menus, the Gun DB window's,
    /// the measurement tab's row menu and the common buttons are all among them.</summary>
    [Fact]
    public void TheScopes_CoverTheMenusAsked()
    {
        var scopes = Scopes();
        var names = scopes.Select(s => s.Name).ToList();
        Assert.Contains("MainWindow.axaml: menu bar", names);
        foreach (var menu in new[] { "Menu_File", "Menu_Edit", "Menu_View", "Menu_LoadData", "Menu_Extras", "Menu_Help", "Menu_ResultsDiagram",
                     "Menu_PropertyFields", "ContextMenu" })
            Assert.Contains("MainWindow.axaml: " + menu, names);
        Assert.Contains("GunDbWindow.axaml: GunDb_File", names);
        Assert.Contains("GunDbWindow.axaml: Menu_Edit", names);
        Assert.Contains("MeasurementTabView: a row's menu", names);
        var all = scopes.SelectMany(s => s.Keys).ToHashSet();
        foreach (var key in new[] { "Ok", "Cancel", "Editor_Save", "GunDb_Close", "Rv_Apply", "Obt_Back", "Db_Yes", "Db_No", "Meas_ChronoVsSim", "Cmd_Exit" })
            Assert.Contains(key, all);
        Assert.True(scopes.Count > 60, $"{scopes.Count} scopes");
    }

    /// <summary>The common dialog buttons all have their Alt letter, wherever they are.</summary>
    [Theory, MemberData(nameof(Languages))]
    public void TheCommonButtons_HaveAnAltLetter(string code)
    {
        var text = TextsOf(code);
        string[] common = ["Ok", "Cancel", "Db_Yes", "Db_No", "Prompt_Save", "Prompt_DontSave", "Editor_Save", "GunDb_Close", "GunDb_Apply",
            "Info_Close", "Look_Apply", "Rv_Apply", "Rv_Close", "Obt_Back", "Obt_Close", "Report_Back", "Preview_Close", "UnitConv_Close",
            "ExpDrw_Close", "ExpDrw_Save", "ExpRes_Close", "BlackPowder_Close", "ChronoVsSim_Close", "ChronoVsSim_Save", "Leak_Apply", "Assist_Mc_Apply"];
        var without = common.Where(k => Strings.AccessKey(text(k)) == null).ToList();
        Assert.True(without.Count == 0, $"{code}: no Alt letter in " + string.Join(", ", without.Select(k => $"{k} \"{text(k)}\"")));
    }

    [Theory]
    [InlineData("_Save", "Save")]
    [InlineData("Sav_e as…", "Save as…")]
    [InlineData("保存(_S)", "保存")]
    [InlineData("開く(_O)…", "開く…")]
    [InlineData("Save", "Save")]
    [InlineData("0:icn_bullet_type_jacketed_a:Standard", "0:icn_bullet_type_jacketed_a:Standard")]
    [InlineData("__init", "__init")]
    [InlineData("a_", "a_")]
    public void WithoutAccessKey_TakesOutOnlyTheAltMark(string text, string plain) =>
        Assert.Equal(plain, Strings.WithoutAccessKey(text));

    [Fact]
    public void Plain_IsTheTextWithoutItsAltLetter()
    {
        Assert.Equal("_Save", Strings.Get("Prompt_Save"));
        Assert.Equal("Save", Strings.Plain("Prompt_Save"));
        Assert.Equal('S', Strings.AccessKey(Strings.Get("Prompt_Save")));
    }

    /// <summary>{l:Str} keeps the mark only where Avalonia draws it as the underline: a menu item's header and a
    /// button's content. A toolbar button's tooltip shows the plain text.</summary>
    [AvaloniaFact]
    public void StrExtension_KeepsTheMarkForMenuHeadersAndButtonContentOnly()
    {
        Assert.True(StrExtension.KeepsAccessKey(new MenuItem(), MenuItem.HeaderProperty));
        Assert.True(StrExtension.KeepsAccessKey(new Button(), Button.ContentProperty));
        Assert.False(StrExtension.KeepsAccessKey(new Button(), ToolTip.TipProperty));
        Assert.False(StrExtension.KeepsAccessKey(new Window(), Window.TitleProperty));
        Assert.False(StrExtension.KeepsAccessKey(new TextBlock(), TextBlock.TextProperty));
        Assert.False(StrExtension.KeepsAccessKey(null, null));
    }

    [AvaloniaFact]
    public void TheMainWindowsToolbarTips_ShowNoUnderscore_AndItsMenusTheirAltLetters()
    {
        var w = new MainWindow();
        var tips = w.GetLogicalDescendants().OfType<Control>().Select(ToolTip.GetTip).OfType<string>().ToList();
        Assert.NotEmpty(tips);
        Assert.Contains(Strings.Plain("Cmd_Save"), tips);
        Assert.DoesNotContain(tips, t => Strings.AccessKeyAt(t) >= 0);
        var headers = w.GetLogicalDescendants().OfType<MenuItem>().Select(m => m.Header).OfType<string>().ToList();
        Assert.Contains(Strings.Get("Cmd_Save"), headers);
        Assert.Contains("_Save", headers);
    }

    [Theory]
    [InlineData(new[] { "_OK", "_Cancel" }, new[] { "_OK", "_Cancel" })]
    [InlineData(new[] { "Overwrite", "Keep both", "_Cancel" }, new[] { "_Overwrite", "_Keep both", "_Cancel" })]
    [InlineData(new[] { "Copy", "_Cancel" }, new[] { "C_opy", "_Cancel" })]
    [InlineData(new[] { "_Save", "_Show", "_Cancel" }, new[] { "_Save", "S_how", "_Cancel" })]
    [InlineData(new[] { "保存しない", "キャンセル(_C)" }, new[] { "保存しない", "キャンセル(_C)" })]
    [InlineData(new[] { "a__b", "No" }, new[] { "a__b", "_No" })]
    public void PromptButtons_EachGetAnAltLetterOfTheirOwn(string[] given, string[] shown) =>
        Assert.Equal(shown, PromptWindow.WithAccessKeys(given));

    [AvaloniaFact]
    public void APromptWindowsButtons_HaveDistinctAltLetters()
    {
        var w = new PromptWindow("t", "m", "Replace", "Rename", Strings.Get("Cancel"));
        var contents = w.GetLogicalDescendants().OfType<Button>().Select(b => (string)b.Content!).ToList();
        Assert.Equal(["_Replace", "R_ename", "_Cancel"], contents);
    }
}

/// <summary>What a menu item or a button shows, without the underscore of its Alt letter, for the tests that
/// find or check items by their text.</summary>
static class AltText
{
    public static string Plain(object? text) => text is string s ? Strings.WithoutAccessKey(s) : text?.ToString() ?? "";
}
