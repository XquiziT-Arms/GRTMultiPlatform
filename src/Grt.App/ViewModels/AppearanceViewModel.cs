// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Services;
using Grt.Core;
using Grt.PluginHost;

namespace Grt.App.ViewModels;

/// <summary>One color of the picked preset: its key and "#rrggbb" value, read-only for a shipped preset; Marked when
/// the last pick found it.</summary>
public sealed partial class ColourRow(string key, string hex, bool readOnly, bool marked = false) : ObservableObject
{
    public string Key { get; } = key;
    [ObservableProperty] string _hex = hex;
    [ObservableProperty] bool _readOnly = readOnly;
    [ObservableProperty] bool _marked = marked;
}

/// <summary>A color a spot in a window shows: its GRT key and the switch it follows.</summary>
public sealed record PickedColour(string Key, ChromePart Part);

/// <summary>GRT's SetAppearanceWin: the color preset picker and its editor. Apply
/// (and OK) makes the picked preset the app's; Standard picks the standard preset (DefaultDark) without applying
/// it; Cancel only closes. The two shipped presets are read-only; the user's own are made with New.. (the standard
/// preset's colors) or New with copy from current preset.., renamed, deleted, given the standard colors they lack
/// (Append nonexisting standard colors) or reset to them, and edited color by color ("#RRGGBB"). Edits are kept at
/// once (the session saves them), like New, Rename and Delete, and an edit to the preset in use is shown at once by
/// the charts as by the plugins; Cancel drops only a pick not yet applied. The picker follows the shared preset list,
/// so two editors (from sibling main windows) stay in step; Dispose (the window closing) stops that.</summary>
public sealed partial class AppearanceViewModel : ObservableObject, IDisposable
{
    readonly ColorPresets _presets;
    readonly Action<int> _apply;
    readonly IDialogs? _dialogs;
    readonly string _themeFolder;

    /// <param name="themeFolder">Where Export.. and Import.. start; the app's own folder when null.</param>
    public AppearanceViewModel(ColorPresets presets, Action<int> apply, IDialogs? dialogs = null, string? themeFolder = null)
    {
        _presets = presets;
        _apply = apply;
        _dialogs = dialogs;
        _themeFolder = themeFolder ?? UserDb.DefaultFolder();
        Presets = new(presets.All.Select(p => p.Name));
        _preset = presets.CurrentId;
        LoadColours();
        presets.ListChanged += Sync;
    }

    public void Dispose() => _presets.ListChanged -= Sync;

    // the list changed (here or in another editor): the picker takes its names, keeping the picked preset by name
    // (else its place), and the colors are read again
    void Sync()
    {
        var picked = Preset >= 0 && Preset < Presets.Count ? Presets[Preset] : null;
        var names = _presets.All.Select(p => p.Name).ToList();
        var id = names.IndexOf(picked ?? "");
        if (id < 0) id = Math.Clamp(Preset, 0, names.Count - 1);
        for (int i = 0; i < names.Count; i++)
            if (i == Presets.Count) Presets.Add(names[i]);
            else if (Presets[i] != names[i]) Presets[i] = names[i];
        while (Presets.Count > names.Count) Presets.RemoveAt(Presets.Count - 1);
        if (Preset != id) Preset = id;   // the combo box drops its pick (to -1) when its item is replaced
        else LoadColours();
    }

    public ObservableCollection<string> Presets { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUserPreset))]
    [NotifyCanExecuteChangedFor(nameof(RenameCommand), nameof(DeleteCommand), nameof(AppendStandardCommand),
        nameof(ResetColoursCommand))]
    int _preset;

    /// <summary>The picked preset's colors, in its own order.</summary>
    public ObservableCollection<ColourRow> Colours { get; } = new();

    /// <summary>The last refused name or color, for the window to show; null when the last step went through.</summary>
    [ObservableProperty] string? _error;

    /// <summary>What the last pick found when it marked nothing to edit, or a switch it needs; null otherwise.</summary>
    [ObservableProperty] string? _note;

    readonly HashSet<string> _marked = new(StringComparer.Ordinal);

    /// <summary>GRT's three switches of the picked preset; a shipped preset's stay as they are.</summary>
    public bool ColoredWindowBg
    {
        get => Picked?.ColoredWindowBg ?? false;
        set => SetSwitch(p => p.ColoredWindowBg == value, p => p with { ColoredWindowBg = value });
    }

    public bool ColoredTabPanel
    {
        get => Picked?.ColoredTabPanel ?? false;
        set => SetSwitch(p => p.ColoredTabPanel == value, p => p with { ColoredTabPanel = value });
    }

    public bool ColoredScrollbars
    {
        get => Picked?.ColoredScrollbars ?? false;
        set => SetSwitch(p => p.ColoredScrollbars == value, p => p with { ColoredScrollbars = value });
    }

    void SetSwitch(Func<ColorPreset, bool> same, Func<ColorPreset, ColorPreset> change)
    {
        if (Picked is { } p && IsUserPreset && !same(p)) Store(change(p));
        else OnPropertyChanged(string.Empty);   // a refused change: the boxes show the kept switches again
    }

    /// <summary>Pick mode: the colors a spot clicked in another window shows. The preset in use is
    /// picked, its rows for those colors marked, and the first marked one given back for the window to show; Note
    /// says when there is none (the spot isn't drawn in a preset color, or the preset lacks the color) or when a
    /// switch that is off keeps it from showing.</summary>
    public ColourRow? Pick(IReadOnlyList<PickedColour> picked)
    {
        if (Preset != _presets.CurrentId) Preset = _presets.CurrentId;
        _marked.Clear();
        _marked.UnionWith(picked.Select(c => c.Key));
        LoadColours();
        var first = picked.Select(c => Colours.FirstOrDefault(r => r.Key == c.Key)).FirstOrDefault(r => r != null);
        var colours = PresetColours.Of(_presets.Current);
        var off = picked.FirstOrDefault(c => !colours.Shows(c.Part));
        Note = picked.Count == 0 ? Strings.Get("Look_PickNone")
            : first == null ? Strings.Get("Look_PickMissing")
            : off != null ? Strings.Format("Look_PickOff", Strings.Get(SwitchName(off.Part)))
            : null;
        return first;
    }

    static string SwitchName(ChromePart part) => part switch
    {
        ChromePart.Tabs => "Look_ColoredTabs",
        ChromePart.Scrollbars => "Look_ColoredScrollbars",
        _ => "Look_ColoredWindowBg",
    };

    /// <summary>The picked preset is the user's own, so it can be edited.</summary>
    public bool IsUserPreset => Picked is { } p && !_presets.IsShipped(p.Id);

    ColorPreset? Picked => _presets.Find(Preset);

    partial void OnPresetChanged(int value)
    {
        Error = null;
        Note = null;
        _marked.Clear();
        LoadColours();
    }

    void LoadColours()
    {
        var readOnly = !IsUserPreset;
        var values = Picked?.Values ?? [];
        // the same keys: the rows are updated in place, so a color box whose Enter or focus loss stored the edit
        // isn't torn down while its own event runs (that crashed the app)
        if (Colours.Select(r => r.Key).SequenceEqual(values.Select(kv => kv.Key)))
            for (int i = 0; i < values.Count; i++)
            {
                var row = Colours[i];
                row.Hex = values[i].Value;
                row.ReadOnly = readOnly;
                row.Marked = _marked.Contains(row.Key);
            }
        else
        {
            Colours.Clear();
            foreach (var (key, value) in values) Colours.Add(new ColourRow(key, value, readOnly, _marked.Contains(key)));
        }
        OnPropertyChanged(nameof(ColoredWindowBg));
        OnPropertyChanged(nameof(ColoredTabPanel));
        OnPropertyChanged(nameof(ColoredScrollbars));
    }

    public void Standard() => Preset = Math.Min(ViewLook.StandardPreset, Presets.Count - 1);

    public void Apply()
    {
        if (Picked is { } p) _apply(p.Id);
    }

    // the shipped preset a user preset falls back to
    static PresetColours StandardOf(ColorPreset p) => PresetColours.IsLight(p) ? PresetColours.Default : PresetColours.DefaultDark;

    static ColorPreset Shipped(PresetColours c) =>
        ColorPresets.Default().All.First(p => p.Name == c.Name);

    /// <summary>GRT's Preset ▸ New..: a preset with the standard preset's colors under a name asked for.</summary>
    [RelayCommand]
    Task New() => Create(Shipped(PresetColours.DefaultDark));

    /// <summary>GRT's Preset ▸ New with copy from current preset..: the picked preset's colors and flags.</summary>
    [RelayCommand]
    Task NewWithCopy() => Picked is { } p ? Create(p) : Task.CompletedTask;

    async Task Create(ColorPreset from)
    {
        if (await AskName("") is not { } name) return;
        var p = _presets.Add(name, from.ColoredTabPanel, from.ColoredScrollbars, from.ColoredWindowBg,
            UserColorPresets.CleanValues(from.Values), PresetColours.IsLight(from));
        Preset = p.Id;
    }

    /// <summary>GRT's Preset ▸ Rename..</summary>
    [RelayCommand(CanExecute = nameof(IsUserPreset))]
    async Task Rename()
    {
        if (Picked is not { } p || !IsUserPreset || await AskName(p.Name, p.Id) is not { } name) return;
        if (Picked is not { } q || q.Name != p.Name) return;   // changed in another editor meanwhile
        var id = q.Id;
        _presets.Replace(q with { Name = name });
        Preset = id;
    }

    /// <summary>GRT's Preset ▸ Delete (kAlertDeleteEntry). Deleting the preset in use applies the standard first.</summary>
    [RelayCommand(CanExecute = nameof(IsUserPreset))]
    async Task Delete()
    {
        if (Picked is not { } p || !IsUserPreset) return;
        if (_dialogs != null && !await _dialogs.ConfirmAsync(Strings.Format("Look_DeleteConfirm", p.Name), Strings.Get("Look_Delete"))) return;
        if (Picked is not { } q || q.Name != p.Name || !IsUserPreset) return;   // changed in another editor meanwhile
        if (_presets.CurrentId == q.Id) _apply(Math.Min(ViewLook.StandardPreset, _presets.ShippedCount - 1));
        _presets.Remove(q.Id);   // Sync picks the preset now in its place
    }

    /// <summary>GRT's Preset ▸ Append nonexisting standard colors: the standard's keys the preset lacks, at the end.</summary>
    [RelayCommand(CanExecute = nameof(IsUserPreset))]
    void AppendStandard()
    {
        if (Picked is not { } p || !IsUserPreset) return;
        var have = p.Values.Select(kv => kv.Key).ToHashSet(StringComparer.Ordinal);
        var add = UserColorPresets.CleanValues(Shipped(StandardOf(p)).Values).Where(kv => !have.Contains(kv.Key));
        Store(p with { Values = p.Values.Concat(add).ToList() });
    }

    /// <summary>GRT's kAlertResetColorPreset: every color back to the standard preset's value.</summary>
    [RelayCommand(CanExecute = nameof(IsUserPreset))]
    async Task ResetColours()
    {
        if (Picked is not { } p || !IsUserPreset) return;
        if (_dialogs != null && !await _dialogs.ConfirmAsync(Strings.Get("Look_ResetConfirm"), Strings.Get("Look_Reset"))) return;
        if (Picked is not { } q || q.Name != p.Name) return;   // changed in another editor meanwhile
        p = q;
        var standard = StandardOf(p);
        Store(p with { Values = p.Values.Select(kv => new KeyValuePair<string, string>(kv.Key, standard.Hex(kv.Key))).ToList() });
    }

    /// <summary>GRT's File ▸ Export: the picked preset, shipped ones too, as a .colortheme file.</summary>
    [RelayCommand]
    async Task Export()
    {
        if (_dialogs == null || Picked is not { } p) return;
        var path = await _dialogs.SaveColorThemeAsync(p.Name + UserColorPresets.ThemeExtension, _themeFolder);
        if (path == null) return;
        try
        {
            AtomicFile.WriteAllText(path, UserColorPresets.ThemeText(p), new System.Text.UTF8Encoding(false));
            Error = null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Error = Strings.Format("Look_ThemeIoError", e.Message);
        }
    }

    /// <summary>GRT's File ▸ Import: a .colortheme file as a new user preset, picked but not applied. A name
    /// already taken is asked for again, the theme's own given as a start.</summary>
    [RelayCommand]
    async Task Import()
    {
        if (_dialogs == null || await _dialogs.OpenColorThemeAsync(_themeFolder) is not { } path) return;
        ColorPreset? theme;
        try
        {
            theme = new FileInfo(path).Length > UserColorPresets.MaxThemeBytes ? null
                : UserColorPresets.ParseTheme(File.ReadAllText(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Error = Strings.Format("Look_ThemeIoError", e.Message);
            return;
        }
        if (theme == null) { Error = Strings.Get("Look_BadTheme"); return; }
        var name = theme.Name;
        if (!UserColorPresets.IsValidName(name, _presets.All.Select(q => q.Name)))
        {
            if (await AskName(name, allowSame: true) is not { } asked) return;
            name = asked;
        }
        var p = _presets.Add(name, theme.ColoredTabPanel, theme.ColoredScrollbars, theme.ColoredWindowBg, theme.Values, theme.Light);
        Error = null;
        Preset = p.Id;
    }

    /// <summary>One color of the picked user preset; false (and Error set) for a shipped preset or a value not
    /// "#RRGGBB".</summary>
    public bool SetColour(string key, string hex)
    {
        hex = hex.Trim();
        if (Picked is not { } p || !IsUserPreset) { Error = Strings.Get("Look_ReadOnly"); return false; }
        if (!PresetColours.IsHex(hex)) { Error = Strings.Get("Look_BadColour"); return false; }
        var values = p.Values.Select(kv => kv.Key == key ? new KeyValuePair<string, string>(key, hex.ToLowerInvariant()) : kv).ToList();
        if (!values.Any(kv => kv.Key == key)) return false;
        Error = null;
        Store(p with { Values = values });
        return true;
    }

    /// <summary>GRT's double click on a color: "Select Color.." starting at the row's color; a shipped preset's
    /// colors can't be changed, so nothing is asked.</summary>
    [RelayCommand]
    async Task PickColour(ColourRow? row)
    {
        if (row == null || _dialogs == null) return;
        if (!IsUserPreset) { Error = Strings.Get("Look_ReadOnly"); return; }
        if (await _dialogs.PickColourAsync(row.Hex) is { } hex) SetColour(row.Key, hex);
    }

    // the edit is kept (Sync reads the colors again); one to the preset in use reaches the charts at once
    void Store(ColorPreset p)
    {
        _presets.Replace(p);
        if (_presets.CurrentId == p.Id) _apply(p.Id);
    }

    // a new name for the preset with this id (none: a new preset); its own name, in any case, isn't taken. The
    // current name given back means no change, unless allowSame (it is only a suggestion then)
    async Task<string?> AskName(string current, int id = -1, bool allowSame = false)
    {
        if (_dialogs == null) return null;
        var name = (await _dialogs.AskTextAsync(Strings.Get("Look_NameTitle"), current))?.Trim();
        if (name == null || (name == current && !allowSame)) return null;
        if (!UserColorPresets.IsValidName(name, _presets.All.Where(q => q.Id != id).Select(q => q.Name)))
        {
            Error = Strings.Get("Look_BadName");
            return null;
        }
        Error = null;
        return name;
    }
}
