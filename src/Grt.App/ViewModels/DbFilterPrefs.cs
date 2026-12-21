// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using CommunityToolkit.Mvvm.ComponentModel;

namespace Grt.App.ViewModels;

/// <summary>The database filters as the user left them, for the run of GMP. A database window opened
/// again, or the same database opened from another place (Extras, a load's picker, the gun editor's caliber), starts with
/// the same groups unticked; a new start has every filter at All, unless "Remember my settings" (<see cref="Remember"/>,
/// one tick for every database filter, off at first) is ticked: then the session keeps them for the next start.</summary>
/// <remarks>Kept per window and filter ("projectile.Db_Col_Maker") as the unticked groups, not the ticked ones, so a group
/// new to the list (another database, a new user entry) comes in ticked. One for the app, shared by every main window.</remarks>
public sealed partial class DbFilterPrefs : ObservableObject
{
    readonly Dictionary<string, HashSet<string>> _off = new(StringComparer.Ordinal);

    /// <summary>"Remember my settings": the next start gets the filters back. Unticked, the next start is All again; this
    /// run keeps its filters.</summary>
    [ObservableProperty]
    bool _remember;

    partial void OnRememberChanged(bool value) => Changed?.Invoke();

    /// <summary>Something the session keeps changed: the tick, or a filter while it is ticked.</summary>
    public event Action? Changed;

    /// <summary>The filter's unticked groups; empty for one at All.</summary>
    public IReadOnlyCollection<string> Get(string key) => _off.TryGetValue(key, out var off) ? off.ToList() : [];

    public void Set(string key, IEnumerable<string> off)
    {
        var now = off.ToHashSet(StringComparer.Ordinal);
        if (_off.TryGetValue(key, out var was) && was.SetEquals(now)) return;
        if (now.Count == 0) _off.Remove(key);
        else _off[key] = now;
        if (Remember) Changed?.Invoke();
    }

    /// <summary>The start: the session's filters when it kept any (only with Remember, or through GMP's own restart);
    /// none → every filter at All.</summary>
    public void Load(bool? remember, IReadOnlyDictionary<string, IReadOnlyList<string>>? saved)
    {
        _off.Clear();
        foreach (var (key, off) in saved ?? new Dictionary<string, IReadOnlyList<string>>())
            if (key.Length > 0 && off?.Where(k => k != null).ToHashSet(StringComparer.Ordinal) is { Count: > 0 } set)
                _off[key] = set;
        Remember = remember == true;
    }

    /// <summary>For the session: the unticked groups, sorted; null at All, or when they are not to be kept
    /// (<paramref name="keep"/>: Remember, or GMP restarting itself).</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>>? Saved(bool keep) =>
        !keep || _off.Count == 0 ? null
        : _off.OrderBy(p => p.Key, StringComparer.Ordinal)
            .ToDictionary(p => p.Key, p => (IReadOnlyList<string>)p.Value.Order(StringComparer.Ordinal).ToList());
}
