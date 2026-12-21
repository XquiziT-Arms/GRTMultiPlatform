// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Reflection;
using System.Text.Json;
using System.Windows.Input;
using Avalonia.Headless.XUnit;
using Grt.App.ViewModels;
using Grt.App.Views;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The main window's menus as data. Every path in MenuModel resolves on the view models (a typo
/// would only show as a dead binding), every key has its text, and the JSON GMP Web renders holds it all.</summary>
public sealed class MenuModelTests
{
    static IEnumerable<MenuEntry> All =>
        MenuModel.Main.Concat(MenuModel.Toolbar).Concat(MenuModel.Tab).SelectMany(e => e.Flatten());

    /// <summary>The type a binding path ends on, from MainWindowViewModel (an indexer "X[0]" gives its item's type).</summary>
    static Type? Resolve(string path)
    {
        Type? type = typeof(MainWindowViewModel);
        foreach (var raw in path.Split('.'))
        {
            var bracket = raw.IndexOf('[');
            var name = bracket < 0 ? raw : raw[..bracket];
            type = type?.GetProperty(name, BindingFlags.Public | BindingFlags.Instance)?.PropertyType;
            if (bracket >= 0)
                type = type?.GetProperties().FirstOrDefault(p => p.GetIndexParameters().Length == 1)?.PropertyType;
            if (type == null) return null;
        }
        return type;
    }

    static string PathOf(string condition) =>
        condition.Split([" != null", " has ", " == "], StringSplitOptions.None)[0];

    [Fact]
    public void EveryPath_ResolvesOnTheViewModels()
    {
        var bad = new List<string>();
        foreach (var e in All)
        {
            // the tab menu binds the window's commands too ("." is the tab)
            if (e.Command != null && !typeof(ICommand).IsAssignableFrom(Resolve(e.Command))) bad.Add($"{e.Key}: command {e.Command}");
            foreach (var c in new[] { e.Checked, e.Enabled, e.Visible }.OfType<string>())
                if (Resolve(PathOf(c)) == null) bad.Add($"{e.Key ?? e.Name}: condition {c}");
            foreach (var p in new[] { e.List, e.TipPath, e.TextPath, e.ParameterPath is "." ? null : e.ParameterPath }.OfType<string>())
                if (Resolve(p) == null) bad.Add($"{e.Key ?? e.Name}: path {p}");
            if (e.Checked != null && e.Toggle == MenuToggle.None) bad.Add($"{e.Key}: checked but no toggle");
            if (e.Toggle == MenuToggle.Radio && e.Group == null) bad.Add($"{e.Key}: a radio item without a group");
        }
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }

    [Fact]
    public void EveryKey_HasItsText_AndEveryNameIsOnce()
    {
        var english = Strings.English();
        var keys = All.SelectMany(e => new[] { e.Key, e.Tip }).OfType<string>().Distinct().ToList();
        Assert.All(keys, k => Assert.True(english.ContainsKey(k), k));
        var names = All.Select(e => e.Name).OfType<string>().ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        Assert.All(All.Where(e => !e.IsSeparator && e.Kind is MenuKind.Item), e => Assert.NotNull(e.Key));
    }

    [Fact]
    public void Gestures_ParseOnBothPlatforms_AndMacUsesCmd()
    {
        foreach (var e in All.Where(e => e.Gesture != null))
        {
            Avalonia.Input.KeyGesture.Parse(e.Gesture!);
            Avalonia.Input.KeyGesture.Parse(e.MacGesture!);
        }
        var save = MenuModel.Main[0].Items.First(e => e.Key == "Cmd_Save");
        Assert.Equal(("Ctrl+S", "Cmd+S"), (save.Gesture, save.MacGesture));
        var change = MenuModel.Main[0].Items.First(e => e.Key == "Cmd_ChangeWindow");
        Assert.Equal("Cmd+OemTilde", change.MacGesture);
        Assert.Equal("F3", MenuModel.Main[1].Items.First(e => e.Key == "Cmd_ContinueSearch").MacGesture);
    }

    [Fact]
    public void TheDesktopOnlyEntries_AreTheWindowQuitAndPluginOnes()
    {
        var desktop = All.Where(e => e.DesktopOnly).Select(e => e.Key ?? e.Kind.ToString()).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(["Cmd_ChangeWindow", "Cmd_CloseWindow", "Cmd_Exit", "Cmd_KeyboardShortcuts", "Cmd_NewWindow", "Menu_Plugins", "PluginButtons"], desktop);
    }

    [Fact]
    public void ToJson_HoldsTheThreeLists_WithTextsAndMacGestures()
    {
        using var doc = JsonDocument.Parse(MenuModel.ToJson(Strings.Get));
        var root = doc.RootElement;
        Assert.Equal(MenuModel.Main.Count, root.GetProperty("main").GetArrayLength());
        Assert.Equal(MenuModel.Toolbar.Count, root.GetProperty("toolbar").GetArrayLength());
        Assert.Equal(MenuModel.Tab.Count, root.GetProperty("tab").GetArrayLength());
        var file = root.GetProperty("main")[0];
        Assert.Equal("Menu_File", file.GetProperty("key").GetString());
        Assert.Equal(Strings.Get("Menu_File"), file.GetProperty("text").GetString());
        var save = file.GetProperty("items").EnumerateArray().First(i => i.TryGetProperty("key", out var k) && k.GetString() == "Cmd_Save");
        Assert.Equal("Cmd+S", save.GetProperty("macGesture").GetString());
        var exit = file.GetProperty("items").EnumerateArray().First(i => i.TryGetProperty("key", out var k) && k.GetString() == "Cmd_Exit");
        Assert.True(exit.GetProperty("desktopOnly").GetBoolean());
        Assert.Equal("separator", file.GetProperty("items")[2].GetProperty("kind").GetString());
        var panel = root.GetProperty("main")[2].GetProperty("items").EnumerateArray()
            .First(i => i.TryGetProperty("key", out var k) && k.GetString() == "Menu_PropertyFields").GetProperty("items")[0];
        Assert.Equal("Caliber", panel.GetProperty("parameter").GetString());
        Assert.False(JsonDocument.Parse(MenuModel.ToJson()).RootElement.GetProperty("main")[0].TryGetProperty("text", out _));
    }

    /// <summary>The window has a handler for each Click (the builder throws on an unknown one) and a part per Name.</summary>
    [AvaloniaFact]
    public void TheWindow_HasEveryClickAndPart()
    {
        var w = new MainWindow();
        foreach (var e in All.Where(e => e.Name != null))
            Assert.Equal(e.Name, w.Part<Avalonia.Controls.Control>(e.Name!).Name);
        w.Close();
    }
}
