// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Services;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>A row of the search results: "Group.kName" and the value (one line).</summary>
public sealed partial class TranslateSearchResult(string group, string name, string value) : ObservableObject
{
    public string Group { get; } = group;
    public string Name { get; } = name;
    public string Id => Group + "." + Name;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Line))] string _value = value;
    public string Line => Value.Replace("\n", " ⏎ ");
}

/// <summary>GRT's EditTranslationSearchWin: search all in the source or the
/// destination, plain or regular expression, case sensitive or not; Replace all in the destination's results with one
/// undo. Changing the editor's languages clears the results and the undo.</summary>
public sealed partial class TranslateSearchViewModel : ObservableObject
{
    static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

    readonly IDialogs _dialogs;
    readonly GuiLanguages _languages;
    readonly TranslatePrefs _prefs;
    LocaleFile? _searched;                                         // the language the results are from
    (LocaleFile File, List<LocaleEntryState> Before, bool HasChanges, int Saves)? _undo;

    public TranslateSearchViewModel(IDialogs dialogs, TranslateViewModel editor, GuiLanguages languages, TranslatePrefs prefs)
    {
        (_dialogs, Editor, _languages, _prefs) = (dialogs, editor, languages, prefs);
        (_findText, _replaceText, _useRegex, _caseSensitive) = (prefs.FindText, prefs.ReplaceText, prefs.FindRegEx, prefs.FindCaseSensitive);
        editor.PropertyChanged += OnEditorChanged;
    }

    public TranslateViewModel Editor { get; }
    public string Title => Strings.Get("Tr_SearchTitle");

    /// <summary>"Source Language (code)", and "Destination Language (code)" once the editor has one.</summary>
    public IReadOnlyList<string> SearchInItems =>
        Editor.Destination is { } d
            ? [Label("Tr_Source", Editor.Source), Label("Tr_Destination", d)]
            : [Label("Tr_Source", Editor.Source)];

    static string Label(string key, LocaleFile f) => $"{Strings.Get(key)} ({f.Code})";

    public string SourceLabel => SearchInItems[0];
    public string DestinationLabel => Editor.Destination is { } d ? Label("Tr_Destination", d) : Strings.Get("Tr_Destination");
    public bool HasDestination => Editor.Destination != null;

    /// <summary>0 = the source, 1 = the destination.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanReplace), nameof(InSource), nameof(InDestination)),
     NotifyCanExecuteChangedFor(nameof(ReplaceAllCommand))]
    int _searchIn;

    /// <summary>The radio buttons: SearchIn as two switches.</summary>
    public bool InSource
    {
        get => SearchIn == 0;
        set { if (value) SearchIn = 0; }
    }

    public bool InDestination
    {
        get => SearchIn == 1;
        set { if (value && HasDestination) SearchIn = 1; }
    }
    [ObservableProperty] string _findText;
    [ObservableProperty] string _replaceText;
    [ObservableProperty] bool _useRegex;
    [ObservableProperty] bool _caseSensitive;
    [ObservableProperty] string _searchCaption = Strings.Get("Tr_SearchAll");
    [ObservableProperty] TranslateSearchResult? _selectedResult;

    public ObservableCollection<TranslateSearchResult> Results { get; } = [];

    LocaleFile? Chosen => SearchIn == 1 ? Editor.Destination : Editor.Source;

    /// <summary>Replace all: the results are the destination's and the destination is chosen.</summary>
    public bool CanReplace => SearchIn == 1 && Editor.Destination is { } d && _searched == d && Results.Count > 0;
    public bool CanUndo => _undo is { } u && u.File == Editor.Destination;

    partial void OnFindTextChanged(string value) => _prefs.FindText = value;
    partial void OnReplaceTextChanged(string value) => _prefs.ReplaceText = value;
    partial void OnUseRegexChanged(bool value) => _prefs.FindRegEx = value;
    partial void OnCaseSensitiveChanged(bool value) => _prefs.FindCaseSensitive = value;

    partial void OnSelectedResultChanged(TranslateSearchResult? value)
    {
        if (value != null) Editor.Select(value.Group, value.Name);
    }

    /// <summary>Another source or destination (or a file opened over one): the results and the undo are for the old one.</summary>
    void OnEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(TranslateViewModel.Source) or nameof(TranslateViewModel.Destination))) return;
        if (Chosen != _searched || (_undo is { } u && u.File != Editor.Destination)) Clear();
        foreach (var name in new[] { nameof(SearchInItems), nameof(SourceLabel), nameof(DestinationLabel), nameof(HasDestination) })
            OnPropertyChanged(name);
    }

    void Clear()
    {
        Results.Clear();
        _searched = null;
        _undo = null;
        SearchCaption = Strings.Get("Tr_SearchAll");
        Notify();
    }

    void Notify()
    {
        OnPropertyChanged(nameof(CanReplace));
        OnPropertyChanged(nameof(CanUndo));
        ReplaceAllCommand.NotifyCanExecuteChanged();
        UndoCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The pattern for the find text (trimmed; plain text is escaped), or null after GRT's regex error alert.</summary>
    async Task<Regex?> PatternAsync(string find)
    {
        var options = RegexOptions.CultureInvariant | RegexOptions.Multiline | (CaseSensitive ? 0 : RegexOptions.IgnoreCase);
        try { return new Regex(UseRegex ? find : Regex.Escape(find), options, Timeout); }
        catch (ArgumentException e)
        {
            await RegexErrorAsync(find, e.Message);
            return null;
        }
    }

    Task RegexErrorAsync(string find, string error)
    {
        var a = _languages.Alert(_languages.Running, "Alert_ErrorRegEx");
        string Fill(string s) => s.Replace("{expr}", find).Replace("{err}", error);
        a = a with { Message = Fill(a.Message), Info = Fill(a.Info) };
        return _dialogs.ShowAlertAsync(a.Title, a.Text, a.Button);
    }

    /// <summary>Search all: every entry of the chosen language whose value matches; none → the no-results alert.
    /// An empty find text does nothing. With an undo record, the reset-undo alert asks first:
    /// Back keeps it and doesn't search.</summary>
    [RelayCommand]
    async Task SearchAllAsync()
    {
        var find = FindText.Trim();
        if (find.Length == 0 || Chosen is not { } f) return;
        if (_undo != null)
        {
            var q = _languages.Alert(_languages.Running, "Alert_NewSearchResetUndo");
            if (!await _dialogs.AskAlertAsync(q.Title, q.Text, q.Buttons[0], q.Buttons.Count > 1 ? q.Buttons[1] : Strings.Get("Cancel")))
                return;
        }
        Clear();
        if (await PatternAsync(find) is not { } pattern) return;
        var hits = new List<TranslateSearchResult>();
        try
        {
            foreach (var e in f.Groups.SelectMany(g => g.Entries))
                if (pattern.IsMatch(e.Value)) hits.Add(new TranslateSearchResult(e.Group, e.Name, e.Value));
        }
        catch (RegexMatchTimeoutException e)
        {
            await RegexErrorAsync(find, e.Message);
            return;
        }
        if (hits.Count == 0)
        {
            var a = _languages.Alert(_languages.Running, "Alert_NoSearchResults");
            await _dialogs.ShowAlertAsync(a.Title, a.Text, a.Button);
            return;
        }
        foreach (var h in hits) Results.Add(h);
        _searched = f;
        SearchCaption = Strings.Get("Tr_NewSearch");
        Notify();
    }

    /// <summary>Replace all in the destination's results (plain = literal, regex with $n); one undo record, made before
    /// the first change. A bad pattern or a timeout changes nothing.</summary>
    [RelayCommand(CanExecute = nameof(CanReplace))]
    async Task ReplaceAllAsync()
    {
        if (!CanReplace || Editor.Destination is not { } d) return;
        var find = FindText.Trim();
        if (find.Length == 0 || await PatternAsync(find) is not { } pattern) return;
        var with = UseRegex ? ReplaceText : ReplaceText.Replace("$", "$$");
        var changes = new List<(TranslateSearchResult Row, string Value)>();
        try
        {
            foreach (var r in Results)
                if (d.Find(r.Id) is { } e && pattern.Replace(e.Value, with) is var v && v != e.Value) changes.Add((r, v));
        }
        catch (Exception e) when (e is RegexMatchTimeoutException or ArgumentException)
        {
            await RegexErrorAsync(find, e.Message);
            return;
        }
        if (changes.Count == 0) return;
        _undo = (d, changes.Select(c => d.State(c.Row.Id)!.Value).ToList(), d.HasChanges, d.SaveCount);
        foreach (var (row, value) in changes)
        {
            d.Set(row.Group, row.Name, value);
            row.Value = d.Find(row.Id)!.Value;
        }
        Editor.EntriesChanged();
        Notify();
    }

    /// <summary>Undo: the values and flags before the last Replace all, and the destination's HasChanges (still set when
    /// another entry was changed since, and the restored entries count as changed when the file was saved since).</summary>
    [RelayCommand(CanExecute = nameof(CanUndo))]
    void Undo()
    {
        if (_undo is not { } u || u.File != Editor.Destination) return;
        if (u.File.SaveCount == u.Saves) u.File.Restore(u.Before, u.HasChanges);
        else u.File.Restore(u.Before.Select(b => b with { Changed = true }), true);   // saved since: the file has the replace
        _undo = null;
        foreach (var r in Results)
            if (u.File.Find(r.Id) is { } e) r.Value = e.Value;
        Editor.EntriesChanged();
        Notify();
    }
}
