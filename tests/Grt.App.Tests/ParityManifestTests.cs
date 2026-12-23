// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.CodeDom.Compiler;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Resources;
using System.Text.Json;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>tools/parity/parity-manifest.py parses Grt.App without building it, so the web sync can run
/// it on an extract. These tests hold its static parse to the built app: the commands to reflection (the toolkit's
/// generated properties and the hand-made ones), the windows to the Window subclasses, the Cmd_/Menu_ keys to the
/// resources, and the main window's menu, toolbar and key bindings (MenuModel) to the window built from
/// them. A parser miss fails here.</summary>
public sealed class ParityManifestTests
{
    static readonly Lazy<(JsonElement[] Entries, string? Skip)> Manifest = new(Run);

    static (JsonElement[], string?) Run()
    {
        var script = Path.Combine(Samples.Root, "tools", "parity", "parity-manifest.py");
        Process p;
        try
        {
            var psi = new ProcessStartInfo("python3") { RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var a in new[] { "-I", script, Samples.Root }) psi.ArgumentList.Add(a);
            p = Process.Start(psi)!;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or FileNotFoundException)
        {
            return ([], "needs python3 on the PATH for tools/parity/parity-manifest.py");
        }
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEnd();
        p.WaitForExit();
        Assert.True(p.ExitCode == 0, "parity-manifest.py failed: " + stderr);
        using var doc = JsonDocument.Parse(stdout.Result);
        Assert.Equal(1, doc.RootElement.GetProperty("schema").GetInt32());
        return (doc.RootElement.GetProperty("entries").EnumerateArray().Select(e => e.Clone()).ToArray(), null);
    }

    static JsonElement[] Entries(string kind)
    {
        if (Manifest.Value.Skip is { } why) Assert.Skip(why);
        return Manifest.Value.Entries.Where(e => e.GetProperty("kind").GetString() == kind).ToArray();
    }

    static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    static readonly Assembly App = typeof(MainWindowViewModel).Assembly;

    static void SameSet(IEnumerable<string> expected, IEnumerable<string> actual, string what)
    {
        var e = expected.ToHashSet();
        var a = actual.ToHashSet();
        var missing = e.Except(a).Order().ToList();
        var extra = a.Except(e).Order().ToList();
        Assert.True(missing.Count == 0 && extra.Count == 0,
            $"{what}: the manifest misses [{string.Join(", ", missing)}] and has extra [{string.Join(", ", extra)}]");
    }

    static IEnumerable<PropertyInfo> CommandProperties() =>
        App.GetTypes().Where(t => t.Namespace == "Grt.App.ViewModels")
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(p => typeof(ICommand).IsAssignableFrom(p.PropertyType) && p.Name.EndsWith("Command", StringComparison.Ordinal)
                // a menu entry's record (MeasurementMenuItem, TabMenuItem, TranslateLanguageItem) carries another command
                && p.Name != "Command");

    static bool Generated(PropertyInfo p) =>
        p.GetCustomAttribute<GeneratedCodeAttribute>()?.Tool?.Contains("RelayCommand", StringComparison.Ordinal) == true;

    [Fact]
    public void Commands_AreEveryRelayCommandAndHandMadeCommand()
    {
        var entries = Entries("command");
        SameSet(CommandProperties().Where(Generated).Select(p => $"{p.DeclaringType!.Name}.{p.Name}"),
            entries.Where(e => Str(e, "made") == "attribute").Select(e => $"{Str(e, "class")}.{Str(e, "command")}"), "[RelayCommand]");
        SameSet(CommandProperties().Where(p => !Generated(p)).Select(p => $"{p.DeclaringType!.Name}.{p.Name}"),
            entries.Where(e => Str(e, "made") == "hand").Select(e => $"{Str(e, "class")}.{Str(e, "command")}"), "hand-made commands");
    }

    [Fact]
    public void Windows_AreEveryWindowSubclass()
    {
        SameSet(App.GetTypes().Where(t => typeof(Window).IsAssignableFrom(t) && !t.IsAbstract).Select(t => t.Name),
            Entries("window").Select(e => Str(e, "id")!["window:".Length..]), "windows");
    }

    [Fact]
    public void Strings_AreEveryCmdAndMenuKey()
    {
        var set = new ResourceManager("Grt.App.Strings", App).GetResourceSet(CultureInfo.InvariantCulture, true, false)!;
        var keys = set.Cast<System.Collections.DictionaryEntry>().Select(d => (string)d.Key)
            .Where(k => k.StartsWith("Cmd_", StringComparison.Ordinal) || k.StartsWith("Menu_", StringComparison.Ordinal));
        SameSet(keys, Entries("string").Select(e => Str(e, "key")!), "Cmd_/Menu_ keys");
    }

    [Fact]
    public void BoundCommands_ExistOnTheMainWindowsViewModels()
    {
        var names = CommandProperties().Where(p => p.DeclaringType!.Name is "MainWindowViewModel" or "DocumentViewModel")
            .Select(p => (p.DeclaringType!.Name == "DocumentViewModel" ? "Selected." : "") + p.Name).ToHashSet();
        var bad = Manifest.Value.Entries.Where(e => Str(e, "kind") is "menu" or "toolbar" or "key" or "tab")
            .Select(e => Str(e, "command")).OfType<string>().Where(c => !names.Contains(c)).ToList();
        Assert.True(bad.Count == 0, "bound commands not found: " + string.Join(", ", bad));
    }

    static string Platform(JsonElement e) =>
        e.TryGetProperty("gesture", out var g) && g.ValueKind == JsonValueKind.Object
            ? (OperatingSystem.IsMacOS() && g.TryGetProperty("macOS", out var mac) ? mac.GetString()! : g.GetProperty("default").GetString()!)
            : "";

    [AvaloniaFact]
    public void MainWindow_MenuToolbarAndKeys_MatchTheBuiltWindow()
    {
        var entries = Entries("menu");
        var tmp = Directory.CreateTempSubdirectory("grtparity-").FullName;
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(tmp, "no-such.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => a());
        var w = new MainWindow(vm, host: null);
        try
        {
            // Every MenuItem object in the menu (items made from an ItemsSource are data, not MenuItems): one manifest
            // entry each, at the same path of headers and the same place among its menu's items ("at", which
            // tools/pages/test.mjs in GMP Web holds the page's menus to).
            var live = new List<string>();
            void Walk(ItemsControl c, string path)
            {
                foreach (var (mi, at) in c.Items.OfType<MenuItem>().Select((m, i) => (m, i)))
                {
                    var p = path + "/" + (mi.Header as string ?? mi.Name);
                    live.Add(p.TrimStart('/') + "@" + at);
                    Walk(mi, p);
                }
            }
            Walk(w.FindControl<Menu>("MainMenu")!, "");
            string Text(string k) => Strings.Get(k) is { Length: > 0 } s && s != k ? s : k;
            SameSet(live, entries.Select(e => string.Join("/", e.GetProperty("path").EnumerateArray()
                .Select(k => Text(k.GetString()!))) + "@" + e.GetProperty("at").GetInt32()), "menu items");

            var bar = w.GetLogicalDescendants().OfType<WrapPanel>().First(p => p.Classes.Contains("toolbar"));
            var buttons = bar.Children.Count(c => c is Button) + bar.Children.OfType<ItemsControl>().Count();
            Assert.Equal(buttons, Entries("toolbar").Length);
            // in the bar's order: a button with a tip key at its place among the buttons (a tip bound to a path, as the
            // Model button's, names the state and has no key)
            var tipPaths = Entries("toolbar").Where(e => e.TryGetProperty("tipPath", out _)).Select(e => e.GetProperty("at").GetInt32()).ToHashSet();
            var tips = bar.Children.Where(c => c is Button or ItemsControl).Select((c, i) => (c, i))
                .Where(x => x.c is Button && ToolTip.GetTip(x.c) is string && !tipPaths.Contains(x.i)).Select(x => $"{ToolTip.GetTip(x.c)}@{x.i}");
            SameSet(tips, Entries("toolbar").Where(e => Str(e, "key") is not null && !e.TryGetProperty("tipPath", out _))
                // a tip shows its text without the menu's Alt letter (Strings.Plain)
                .Select(e => $"{Strings.WithoutAccessKey(Text(Str(e, "key")!))}@{e.GetProperty("at").GetInt32()}"), "toolbar buttons");

            var keys = Entries("key").Select(Platform).Select(KeyGesture.Parse).ToList();
            var bound = w.KeyBindings.Select(k => k.Gesture).ToList();
            Assert.All(keys, k => Assert.Contains(k, bound));
            // The rest are the toolbar's HotKeys (Avalonia's HotKeyManager binds them on the window) and three made in code
            // (MainWindow.Find.cs: find and continue; MainWindow.axaml.cs: quit Help ▸ Keyboard shortcuts).
            var hot = Entries("toolbar").Where(e => e.TryGetProperty("gesture", out _)).Select(Platform).Select(KeyGesture.Parse).ToList();
            Assert.All(hot, k => Assert.Contains(k, bound));
            Assert.Equal(4, bound.Count - keys.Count - hot.Count);
        }
        finally { w.Close(); Directory.Delete(tmp, true); }
    }
}
