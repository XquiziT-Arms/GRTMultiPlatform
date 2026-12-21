// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using CommunityToolkit.Mvvm.Input;
using Grt.Core;
using Grt.PluginHost;

namespace Grt.App.ViewModels;

/// <summary>View ▸ Text and Toolbar size.. and View ▸ Colors, Appearance...</summary>
public sealed partial class MainWindowViewModel
{
    /// <summary>GRT's color presets, shared with the plugin host (which tells the plugins of a change).</summary>
    public ColorPresets ColorPresets { get; init; } = ColorPresets.Default();

    [RelayCommand]
    Task OpenTextSize() =>
        _dialogs.ShowTextSizeAsync(new TextSizeViewModel(ViewLook.Current.Sizes, s => ViewLook.Current.Sizes = s));

    [RelayCommand]
    Task OpenAppearance() => _dialogs.ShowAppearanceAsync(new AppearanceViewModel(ColorPresets, SelectPreset, _dialogs));

    void SelectPreset(int id)
    {
        ColorPresets.Select(id);
        ViewLook.Current.Colours = PresetColours.Of(ColorPresets.Current);
    }

    /// <summary>The sizes, the user's presets and the preset from the last session (App start); bad or missing sizes
    /// are 1, bad user preset lines and colors are dropped, a bad or missing preset is the standard (DefaultDark).
    /// The preset is found by its name (an older session's id is its name's line), so a dropped line can't shift it.</summary>
    public void LoadViewLook(LastOpen session)
    {
        ViewLook.Current.Sizes = ViewSizes.Load(session.ViewGuiTextSize, session.ViewDiagramTextSize, session.ViewToolbarSize);
        var name = session.ColorPresetActiveName ?? NameOf(session.ColorPresetActive, session.ColorPresetsUser);
        ColorPresets.SetUser(UserColorPresets.Load(session.ColorPresetsUser));
        SelectPreset(ColorPresets.All.FirstOrDefault(p => p.Name == name)?.Id ?? ViewLook.StandardPreset);
    }

    // the saved id's name, read before the bad lines are dropped: a shipped id, or its user line's (unchecked) name
    string? NameOf(int? id, IReadOnlyList<string?>? userLines) =>
        id is not { } i || i < 0 ? null
        : ColorPresets.IsShipped(i) ? ColorPresets.All[i].Name
        : userLines is { } l && i - ColorPresets.ShippedCount < l.Count && l[i - ColorPresets.ShippedCount] is { } line
            ? ColorPresets.ParseLine(0, line).Name : null;
}
