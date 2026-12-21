// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Services;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>Help ▸ Translate Application..'s session values (LastOpen TranslateSource / TranslateDestination /
/// TranslateItem, and the search window's TranslateFindText / TranslateReplaceText / TranslateFindRegEx /
/// TranslateFindCaseSensitive), and the last file's folder for this run.</summary>
public sealed class TranslatePrefs
{
    public string? Source { get; set; }
    public string? Destination { get; set; }
    /// <summary>"Group.kName" of the selected entry.</summary>
    public string? Item { get; set; }
    /// <summary>The folder of the last file opened or saved (not kept).</summary>
    public string? Folder { get; set; }
    public string FindText { get; set; } = "";
    public string ReplaceText { get; set; } = "";
    public bool FindRegEx { get; set; }
    public bool FindCaseSensitive { get; set; }
}

/// <summary>A language in the source / destination menus ("code: Name"); Items for "Add new language".</summary>
public sealed record TranslateLanguageItem(string? Code, string Header, bool IsEnabled, ICommand? Command,
    IReadOnlyList<TranslateLanguageItem>? Items = null);

/// <summary>A row of the editor's tree.</summary>
public abstract partial class TranslateRow : ObservableObject
{
    [ObservableProperty] bool _isExpanded;
}

/// <summary>A folder: "Group (n)", n = the destination's entries not Edited; the pencil when n &gt; 0.</summary>
public sealed partial class TranslateGroupRow(string name) : TranslateRow
{
    public string Name { get; } = name;
    public List<TranslateEntryRow> Entries { get; } = [];
    [ObservableProperty] string _header = name;
    [ObservableProperty] bool _pencil;

    internal void Refresh(LocaleFile? destination)
    {
        var n = destination == null ? 0 : Entries.Count(e => e.Unedited);
        Header = destination == null ? Name : $"{Name} ({n})";
        Pencil = n > 0;
    }
}

/// <summary>An entry: its name, ✎ before it when the destination hasn't Edited it; Changed = edited this session.</summary>
public sealed partial class TranslateEntryRow(TranslateGroupRow parent, string name) : TranslateRow
{
    public TranslateGroupRow Parent { get; } = parent;
    public string Group => Parent.Name;
    public string Name { get; } = name;
    public string Id => Group + "." + Name;
    [ObservableProperty] string _text = name;
    [ObservableProperty] bool _unedited;
    [ObservableProperty] bool _changed;

    internal void Refresh(LocaleFile? destination)
    {
        var e = destination?.Find(Id);
        Unedited = destination != null && e is not { Edited: true };
        Changed = e?.Changed == true;
        Text = Unedited ? "✎ " + Name : Name;
    }
}

/// <summary>GRT's EditTranslationWin: every language loaded (English = en, the others
/// with English for what they lack), a source shown read-only and a destination edited entry by entry.</summary>
public sealed partial class TranslateViewModel : ObservableObject
{
    const string English = "en";

    readonly IDialogs _dialogs;
    readonly GuiLanguages _languages;
    readonly TranslatePrefs _prefs;
    readonly Dictionary<string, LocaleFile> _loaded = new(StringComparer.Ordinal);
    List<TranslateEntryRow> _entries = [];
    bool _filling;   // the window fills the translation box: not an edit
    LocaleFile _english;

    public TranslateViewModel(IDialogs dialogs, GuiLanguages languages, TranslatePrefs prefs)
    {
        (_dialogs, _languages, _prefs) = (dialogs, languages, prefs);
        foreach (var code in languages.Codes)
        {
            try
            {
                if (languages.LoadLocale(code) is { } f) _loaded[code] = f;
            }
            catch (LocaleLoadException e)
            {
                _loadErrors.Add((e.Path, e.InnerException!));   // shown once the window is open
            }
        }
        _english = _loaded.GetValueOrDefault(English) ?? LocaleFile.FromTexts(English, new Dictionary<string, string>());
        _loaded[English] = _english;
        foreach (var f in _loaded.Values) f.MergeDefaults(_english);
        Source = _loaded.GetValueOrDefault(prefs.Source ?? "") ?? _english;
        Destination = prefs.Destination is { } d ? _loaded.GetValueOrDefault(d) : null;
        Rebuild(null);
        if (prefs.Item is { } id && Find(id) is { } row) SelectedRow = row;
    }

    public string Title => Strings.Get("Tr_Title");

    /// <summary>The language shown read-only.</summary>
    public LocaleFile Source { get; private set; }
    /// <summary>The language edited, or null before one is chosen.</summary>
    public LocaleFile? Destination { get; private set; }

    public string SourceLabel => GuiLanguages.Label(Source.Code);
    public string DestinationLabel => Destination is { } d ? GuiLanguages.Label(d.Code) : Strings.Get("Tr_PleaseSelect");
    /// <summary>"File (dest.):": the destination's file, "-" when none.</summary>
    public string FileText => Destination?.Path ?? "-";

    public IReadOnlyList<TranslateLanguageItem> SourceItems =>
        _loaded.Keys.Order(StringComparer.Ordinal)
            .Select(c => new TranslateLanguageItem(c, GuiLanguages.Label(c), c != Source.Code, ChooseSourceCommand)).ToList();
    /// <summary>The loaded languages, English too (English to English edits the user's English, as in GRT).</summary>
    public IReadOnlyList<TranslateLanguageItem> DestinationItems =>
        _loaded.Keys.Order(StringComparer.Ordinal)
            .Select(c => new TranslateLanguageItem(c, GuiLanguages.Label(c), c != Destination?.Code, ChooseDestinationCommand)).ToList();
    /// <summary>Add new language: the languages not loaded yet.</summary>
    public IReadOnlyList<TranslateLanguageItem> AddItems =>
        LanguageNames.All.Where(l => l.Code != English && !_loaded.ContainsKey(l.Code))
            .Select(l => new TranslateLanguageItem(l.Code, GuiLanguages.Label(l.Code), true, AddLanguageCommand)).ToList();
    /// <summary>The destination button's menu: the languages, then Add new language.</summary>
    public IReadOnlyList<TranslateLanguageItem> DestinationMenu =>
        [.. DestinationItems, new TranslateLanguageItem(null, Strings.Get("Tr_AddLanguage"), true, null, AddItems)];

    [ObservableProperty] IReadOnlyList<TranslateGroupRow> _groups = [];
    /// <summary>The tree's selection: a folder or an entry.</summary>
    [ObservableProperty] TranslateRow? _selectedRow;
    /// <summary>The destination's text of the selected entry; a change is an edit.</summary>
    [ObservableProperty] string _translation = "";

    public TranslateEntryRow? Selected => SelectedRow as TranslateEntryRow;
    public string KeyName => Selected?.Id ?? "";
    public string SourceText => Selected is { } s ? Source.Find(s.Id)?.Value ?? "" : "";
    public bool CanEdit => Destination != null && Selected != null;
    /// <summary>Test: AlertBox is shown only for alerts (an English of the [n][title][msg]… form).</summary>
    public bool IsAlert => Selected is { } s && GrtAlert.Parse(_english.Find(s.Id)?.Value ?? "") != null;
    /// <summary>The selected text is a shipped first translation, not yet checked: the hint above the translation.</summary>
    public bool IsFirstTranslation => CanEdit && Selected!.Unedited && Destination!.Find(Selected.Id) is { FirstTranslation: true };
    /// <summary>The destination's Edited share, 0..1.</summary>
    public double Progress => Destination?.EditedShare ?? 0;
    public bool HasChanges => _loaded.Values.Any(f => f.HasChanges);

    /// <summary>Selects the entry <paramref name="group"/>.<paramref name="name"/>; false when the tree has none.</summary>
    public bool Select(string group, string name)
    {
        if (Find(group + "." + name) is not { } row) return false;
        SelectedRow = row;
        return true;
    }

    /// <summary>After values were changed without the box (a replace over many entries): the tree, the progress and the
    /// box show them.</summary>
    public void EntriesChanged()
    {
        foreach (var g in Groups)
        {
            foreach (var e in g.Entries) e.Refresh(Destination);
            g.Refresh(Destination);
        }
        Fill();
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(HasChanges));
        OnPropertyChanged(nameof(FileText));
        ConfirmCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(IsFirstTranslation));
    }

    partial void OnSelectedRowChanged(TranslateRow? value)
    {
        if (value is TranslateEntryRow e)
        {
            e.Parent.IsExpanded = true;
            _prefs.Item = e.Id;
            if (Destination != null) (Destination.LastEditGroup, Destination.LastEditName) = (e.Group, e.Name);
        }
        Fill();
        OnPropertyChanged(nameof(Selected));
        OnPropertyChanged(nameof(KeyName));
        OnPropertyChanged(nameof(SourceText));
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(IsAlert));
        TestCommand.NotifyCanExecuteChanged();
        ConfirmCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(IsFirstTranslation));
    }

    partial void OnTranslationChanged(string value)
    {
        if (_filling || Destination is not { } d || Selected is not { } e) return;
        d.Set(e.Group, e.Name, value);
        e.Refresh(d);
        e.Parent.Refresh(d);
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(HasChanges));
        ConfirmCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(IsFirstTranslation));
    }

    void Fill()
    {
        _filling = true;
        try { Translation = Selected is { } e ? Destination?.Find(e.Id)?.Value ?? "" : ""; }
        finally { _filling = false; }
    }

    TranslateEntryRow? Find(string id) => _entries.FirstOrDefault(e => e.Id == id);

    /// <summary>The tree again for the current languages (every id of the source and the destination); the selection
    /// and the open folders stay.</summary>
    void Rebuild(string? selected)
    {
        var open = Groups.Where(g => g.IsExpanded).Select(g => g.Name).ToHashSet(StringComparer.Ordinal);
        var ids = Source.Groups.SelectMany(g => g.Entries)
            .Concat(Destination?.Groups.SelectMany(g => g.Entries) ?? [])
            .Select(e => (e.Group, e.Name)).Distinct();
        var groups = ids.GroupBy(e => e.Group).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g =>
        {
            var row = new TranslateGroupRow(g.Key) { IsExpanded = open.Contains(g.Key) };
            row.Entries.AddRange(g.Select(e => e.Name).Order(StringComparer.Ordinal).Select(n => new TranslateEntryRow(row, n)));
            return row;
        }).ToList();
        _entries = groups.SelectMany(g => g.Entries).ToList();
        Groups = groups;
        SelectedRow = selected != null ? Find(selected) : null;
        EntriesChanged();
        OnSelectedRowChanged(SelectedRow);
        foreach (var name in new[] { nameof(Source), nameof(Destination), nameof(SourceLabel), nameof(DestinationLabel),
                     nameof(SourceItems), nameof(DestinationItems), nameof(AddItems), nameof(DestinationMenu) })
            OnPropertyChanged(name);
    }

    // ---- languages ---------------------------------------------------------------------------------------------------

    [RelayCommand]
    void ChooseSource(string code)
    {
        if (!_loaded.TryGetValue(code, out var f)) return;
        Source = f;
        _prefs.Source = code;
        Rebuild(Selected?.Id);
    }

    [RelayCommand]
    void ChooseDestination(string code)
    {
        if (!_loaded.TryGetValue(code, out var f)) return;
        Destination = f;
        _prefs.Destination = code;
        Rebuild(Selected?.Id);
    }

    /// <summary>Add new language (also File ▸ New): a copy of English, not Edited, as the destination.</summary>
    [RelayCommand]
    void AddLanguage(string code)
    {
        if (code != English && !_loaded.ContainsKey(code)) _loaded[code] = LocaleFile.CreateFrom(code, _english);
        ChooseDestination(code);
    }

    // ---- navigation --------------------------------------------------------------------------------------------------

    int Index => Selected is { } s ? _entries.IndexOf(s) : -1;

    [RelayCommand]
    void Previous()
    {
        if (Index > 0) SelectedRow = _entries[Index - 1];
    }

    [RelayCommand]
    void Next()
    {
        if (Index + 1 < _entries.Count) SelectedRow = _entries[Index + 1];
    }

    /// <summary>The first entry after the selection the destination hasn't Edited; none → nothing (no wrap).</summary>
    [RelayCommand]
    void NextUnprocessed()
    {
        if (Destination == null) return;
        if (_entries.Skip(Index + 1).FirstOrDefault(e => e.Unedited) is { } next) SelectedRow = next;
    }

    /// <summary>A shipped first translation not yet Edited (not the English shown in place of a missing text, nor a
    /// new language's copy of the English), or an entry corrected this session.</summary>
    bool CanConfirm => CanEdit && (Selected!.Changed
        || Selected.Unedited && Destination!.Find(Selected.Id) is { FirstTranslation: true } && Translation.Trim().Length > 0);

    /// <summary>Translation correct: a first translation shipped with GRTMultiPlatform is taken as it is (a corrected
    /// one is kept); then the next unprocessed item.</summary>
    [RelayCommand(CanExecute = nameof(CanConfirm))]
    void Confirm()
    {
        if (!CanConfirm || Destination is not { } d || Selected is not { } e) return;
        if (e.Unedited)
        {
            d.Set(e.Group, e.Name, Translation);
            e.Refresh(d);
            e.Parent.Refresh(d);
            OnPropertyChanged(nameof(Progress));
            OnPropertyChanged(nameof(HasChanges));
        }
        NextUnprocessed();
        ConfirmCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(IsFirstTranslation));
    }

    /// <summary>Ctrl+Enter (Cmd+Enter): Translation correct where it can, else Next unprocessed item.</summary>
    public void ConfirmOrNext()
    {
        if (CanConfirm) Confirm();
        else NextUnprocessed();
    }

    /// <summary>Test: AlertBox: the translation as GRT's alert; a text that isn't one is the plain message.</summary>
    [RelayCommand(CanExecute = nameof(CanEdit))]
    Task Test()
    {
        if (!CanEdit) return Task.CompletedTask;   // nothing to test without a destination
        if (GrtAlert.Parse(Translation) is { } a) return _dialogs.ShowAlertAsync(a.Title, a.Text, a.Button);
        return _dialogs.ShowAlertAsync(Strings.Get("AppTitle"), Translation, Strings.Get("Ok"));
    }

    TranslateSearchViewModel? _search;

    /// <summary>Edit ▸ Find/Replace..: this editor's search window (one; again = brought to front).</summary>
    [RelayCommand]
    void FindReplace() => _dialogs.ShowTranslateSearch(_search ??= new TranslateSearchViewModel(_dialogs, this, _languages, _prefs));

    // ---- files -------------------------------------------------------------------------------------------------------

    /// <summary>Saves the destination: asks where when it has no file of its own (none, or the shipped folder).</summary>
    [RelayCommand]
    async Task<bool> SaveAsync() => Destination is { } d && await SaveAsync(d, false);

    [RelayCommand]
    async Task<bool> SaveAsAsync() => Destination is { } d && await SaveAsync(d, true);

    async Task<bool> SaveAsync(LocaleFile f, bool askWhere)
    {
        var path = askWhere || !OwnFile(f.Path) ? await _dialogs.SaveLocaleAsync(f.Code + ".locale", SaveFolder(), false) : f.Path;
        if (path == null || await ShippedAsync(path)) return false;
        try { f.Save(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Error_SaveFailed", path, e.Message));
            return false;
        }
        _prefs.Folder = Path.GetDirectoryName(f.Path);
        _languages.Refresh();
        EntriesChanged();
        return true;
    }

    /// <summary>The file (as it will be named) is one the program ships: says so, and it isn't written.</summary>
    async Task<bool> ShippedAsync(string path)
    {
        path = LocaleFile.LocaleName(path);
        if (!_languages.IsShippedFile(path)) return false;
        await _dialogs.ShowErrorAsync(Strings.Format("Error_ShippedFile", path));
        return true;
    }

    /// <summary>A .locale outside the shipped folder: Save writes it again.</summary>
    bool OwnFile(string? path) =>
        path != null && !Shipped(Path.GetDirectoryName(path));

    bool Shipped(string? folder) => folder != null && GuiLanguages.SameFolder(folder, _languages.Folder);

    /// <summary>The last file's folder, else (and instead of the shipped folder) the user locales folder, made.</summary>
    string? SaveFolder() => Shipped(_prefs.Folder) ? UserFolder() : _prefs.Folder ?? UserFolder();

    string? UserFolder()
    {
        if (_languages.UserFolder is not { } u) return null;
        try { Directory.CreateDirectory(u); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return u;
    }

    /// <summary>A .locale: it replaces the loaded language of its code and becomes the destination (English: the
    /// source); ids that aren't ours are left out. A bad file shows the load error alert.</summary>
    [RelayCommand]
    async Task OpenAsync()
    {
        var path = await _dialogs.OpenLocaleAsync(_prefs.Folder ?? UserFolder());
        if (path == null || await LoadAsync(path) is not { } f) return;
        _prefs.Folder = Path.GetDirectoryName(path);
        if (_loaded.GetValueOrDefault(f.Code) is { HasChanges: true } old)
        {
            if (!await AskAsync(old)) return;
            if (await LoadAsync(path) is not { } again) return;   // read again: the save may have written this file
            f = again;
        }
        f.MergeDefaults(_english);
        _loaded[f.Code] = f;
        if (f.Code == English)
        {
            _english = f;
            Source = f;
            _prefs.Source = f.Code;
            if (Destination?.Code == English) Destination = f;
        }
        else
        {
            if (Source.Code == f.Code) Source = f;
            Destination = f;
            _prefs.Destination = f.Code;
        }
        Rebuild(Selected?.Id);
    }

    /// <summary>The file (our ids only), or null after the load error alert.</summary>
    async Task<LocaleFile?> LoadAsync(string path)
    {
        try
        {
            var f = LocaleFile.Load(path);
            f.Remove(id => !GmpTexts.IsGmp(id));
            return f;
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            await ShowLoadErrorAsync(path, e);
            return null;
        }
    }

    readonly List<(string Path, Exception Error)> _loadErrors = [];

    /// <summary>The files that could not be read while opening, one alert each (the window shows them once it is up).</summary>
    public async Task ShowLoadErrorsAsync()
    {
        foreach (var (path, e) in _loadErrors) await ShowLoadErrorAsync(path, e);
        _loadErrors.Clear();
    }

    /// <summary>The load error alert for a file that can't be read.</summary>
    Task ShowLoadErrorAsync(string path, Exception e)
    {
        var a = _languages.Alert(_languages.Running, "Alert_LoadXmlError");
        string Fill(string s) => s.Replace("{file}", path).Replace("{err}", e.Message);
        a = a with { Message = Fill(a.Message), Info = Fill(a.Info) };
        return _dialogs.ShowAlertAsync(a.Title, a.Text, a.Button);
    }

    /// <summary>The source language as a .locale file (whatever name was typed); the source keeps its own file.</summary>
    [RelayCommand]
    async Task ExportAsync()
    {
        var path = await _dialogs.SaveLocaleAsync(Source.Code + ".locale", SaveFolder(), true);
        if (path == null || await ShippedAsync(path)) return;
        path = LocaleFile.LocaleName(path);
        try { AtomicFile.WriteAllText(path, Source.ToXml(), new UTF8Encoding(false)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Error_SaveFailed", path, e.Message));
            return;
        }
        _prefs.Folder = Path.GetDirectoryName(path);
    }

    /// <summary>GRT's kAlertContentOfFileChanged for every language with unsaved changes, the destination first: Yes
    /// saves, Discard goes on, Back (or a save not done) keeps the window.</summary>
    public async Task<bool> CanCloseAsync()
    {
        var changed = _loaded.Values.Where(f => f.HasChanges)
            .OrderBy(f => f == Destination ? 0 : 1).ThenBy(f => f.Code, StringComparer.Ordinal).ToList();
        foreach (var f in changed)
            if (!await AskAsync(f)) return false;
        return true;
    }

    async Task<bool> AskAsync(LocaleFile f) =>
        await _dialogs.AskLocaleChangedAsync(LocaleFile.LocaleName(f.Path is { } p ? Path.GetFileName(p) : f.Code)) switch
        {
            SaveChoice.Save => await SaveAsync(f, false),
            SaveChoice.Discard => true,
            _ => false,
        };
}
