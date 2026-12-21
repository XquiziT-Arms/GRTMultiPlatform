// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.App.ViewModels;

/// <summary>Which of GRT's two toolbar picture sets every window shows: colored (default) or mono. App-wide like
/// GRT's ViewMonoIcons pref; set from View → Mono icons.</summary>
public static class IconSet
{
    static bool _mono;

    public static event Action? Changed;

    public static bool Mono
    {
        get => _mono;
        set
        {
            if (_mono == value) return;
            _mono = value;
            Changed?.Invoke();
        }
    }
}
