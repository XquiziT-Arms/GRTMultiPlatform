// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using CommunityToolkit.Mvvm.ComponentModel;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>One group of a column filter ("SAAMI (24)"); ticked, its entries are listed.</summary>
public sealed class FilterChoice(ColumnFilterViewModel owner, string key, string name, int count) : ObservableObject
{
    /// <summary>The group whatever its upper or lower case; "" for the entries with nothing in the column.</summary>
    public string Key => key;
    public string Name => name;
    public string Text => $"{name} ({count})";

    public bool IsOn
    {
        get => owner.IsOn(key);
        set { if (value != IsOn) owner.Set(key, value); }
    }

    internal void Changed() => OnPropertyChanged(nameof(IsOn));
}

/// <summary>A filter on a column of the caliber list (Org., Type, Origin). Everything is listed until
/// a group is unticked; one or several can stay ticked. Spellings that differ only in case are one group.</summary>
public abstract class ColumnFilterViewModel(string header, Action changed) : ObservableObject
{
    // the unticked ones are kept, so a group that comes in later is listed
    readonly HashSet<string> _off = [];
    DbFilterPrefs? _prefs;
    string _key = "";

    /// <summary>The filter starts as the user left it in this run (or the last one, with "Remember my
    /// settings"), and every change is kept there under <paramref name="key"/>. Before the first Load.</summary>
    internal void Keep(DbFilterPrefs prefs, string key)
    {
        (_prefs, _key) = (prefs, key);
        _off.Clear();
        _off.UnionWith(prefs.Get(key));
    }

    public string Header => Strings.Get(header);

    public IReadOnlyList<FilterChoice> Choices { get; private protected set; } = [];

    /// <summary>The All tick: on with every group ticked, off with none, else neither.</summary>
    public bool? All
    {
        get => Choices.All(c => c.IsOn) ? true : Choices.Any(c => c.IsOn) ? null : false;
        set
        {
            if (value == All) return;
            foreach (var c in Choices)
                if (value == true) _off.Remove(c.Key);
                else _off.Add(c.Key);
            Notify();
        }
    }

    public bool IsActive => Choices.Any(c => !c.IsOn);

    /// <summary>The button: "Org.: All", the one group ticked ("Org.: SAAMI"), or how many of them ("Org.: 2 / 8").</summary>
    public string ButtonText
    {
        get
        {
            var on = Choices.Where(c => c.IsOn).ToList();
            return $"{Header}: " + (on.Count == Choices.Count ? Strings.Get("Db_FilterAll")
                : on.Count == 1 ? on[0].Name : $"{on.Count} / {Choices.Count}");
        }
    }

    internal bool IsOn(string key) => !_off.Contains(key);

    internal void Set(string key, bool on)
    {
        if (on) _off.Remove(key);
        else _off.Add(key);
        Notify();
    }

    void Notify()
    {
        _prefs?.Set(_key, _off);
        foreach (var c in Choices) c.Changed();
        Show();
        changed();
    }

    private protected void Show()
    {
        OnPropertyChanged(nameof(All));
        OnPropertyChanged(nameof(IsActive));
        OnPropertyChanged(nameof(ButtonText));
    }
}

/// <summary>The filter over a list of <typeparamref name="T"/>: the caliber list's columns, and the burn rate chart's
/// makers, and the projectile list's maker, caliber and weight and the propellant list's maker.
/// <paramref name="name"/>: the text a group shows (a number in the user's unit), else its commonest spelling;
/// <paramref name="order"/>: the groups ordered by this number (calibers, weights), else by name.</summary>
public sealed class ColumnFilterViewModel<T>(string header, Func<T, string> value, Action changed,
    Func<string, string>? name = null, Func<string, double>? order = null) : ColumnFilterViewModel(header, changed)
{
    public bool Accepts(T item) => IsOn(KeyOf(item));

    string KeyOf(T item) => value(item).Trim().ToUpperInvariant();

    /// <summary>The groups of the list, the commonest spelling as the name; the blank one last.</summary>
    internal void Load(IReadOnlyList<T> all)
    {
        var groups = all.GroupBy(KeyOf)
            .Select(g => new FilterChoice(this, g.Key, g.Key.Length == 0 ? Strings.Get("Db_FilterBlank")
                : name != null ? name(g.Key) : g.GroupBy(i => value(i).Trim()).MaxBy(s => s.Count())!.Key, g.Count()))
            .OrderBy(c => c.Key.Length == 0);
        Choices = (order != null ? groups.ThenBy(c => c.Key.Length == 0 ? 0 : order(c.Key))
                : groups.ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase))
            .ToList();
        OnPropertyChanged(nameof(Choices));
        Show();
    }
}
