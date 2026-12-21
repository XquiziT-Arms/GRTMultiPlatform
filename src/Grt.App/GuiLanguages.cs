// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using Grt.Core;

namespace Grt.App;

/// <summary>One item of View ▸ Change GUI language..; Reset to default has no code.</summary>
public sealed partial class GuiLanguageItem(string? code, string header) : ObservableObject
{
    public string? Code { get; } = code;
    public string Header { get; } = header;
    [ObservableProperty] bool _isChecked;

    /// <summary>Ticks or unticks it, and sets the menu's tick again also when it doesn't change: a check menu item
    /// flips its own tick when clicked, and the binding only passes on a new value.</summary>
    public void Show(bool on)
    {
        if (IsChecked == on) IsChecked = !on;
        IsChecked = on;
    }
}

/// <summary>The language files: our texts by GMP id (<see cref="GmpTexts"/>). A language's texts
/// are the first translations shipped in locales/gmp.&lt;code&gt;.locale, with the edited texts of its other .locale files
/// laid over them: the shipped folder's, then the user folder's, each oldest first. A code with only those is a language
/// too. English is our own (Strings.resx); its edits show when English runs. Ids that aren't ours are left out. A new
/// choice is saved and applies after a restart. One for all windows.</summary>
public sealed partial class GuiLanguages
{
    const string English = "en";

    /// <param name="folder">the shipped locales folder (read only)</param>
    /// <param name="userFolder">the user's locales folder, or null for none</param>
    /// <param name="ownTexts">our keys and English texts; null for <see cref="Strings.English"/></param>
    public GuiLanguages(string folder, string? chosen, string? userFolder = null, IReadOnlyDictionary<string, string>? ownTexts = null)
    {
        Folder = folder;
        UserFolder = userFolder;
        _ownTexts = ownTexts ?? Strings.English();
        _ownById = _ownTexts.ToDictionary(e => GmpTexts.Id(e.Key), e => e.Value, StringComparer.Ordinal);
        Scan();
        Chosen = chosen != null && Codes.Contains(chosen) ? chosen : null;   // session.json may hold anything
    }

    public static string DefaultFolder() => Path.Combine(AppContext.BaseDirectory, "locales");

    /// <summary>The user's translations: the shipped folder is read-only on macOS.</summary>
    public static string DefaultUserFolder() => Path.Combine(UserDb.DefaultFolder(), "locales");

    /// <summary>The shipped locales folder.</summary>
    public string Folder { get; }

    /// <summary>The user's locales folder (may not exist yet), or null for none.</summary>
    public string? UserFolder { get; }

    /// <summary>The languages, sorted: English and every code with a .locale file.</summary>
    public IReadOnlyList<string> Codes { get; private set; } = [];

    // our keys → English, and the same by GMP id
    readonly IReadOnlyDictionary<string, string> _ownTexts;
    readonly IReadOnlyDictionary<string, string> _ownById;
    // isocode → its .locale files in the order they are laid over (the shipped first translations first); whether
    // each is in the user folder, and whether it is the shipped first translations
    Dictionary<string, List<(string Path, bool User, bool First)>> _locales = [];

    /// <summary>The same folder, also spelled differently (case on Windows and macOS, a trailing separator).</summary>
    public static bool SameFolder(string a, string b)
    {
        static string Full(string p) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p));
        var ignoreCase = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS();
        return string.Equals(Full(a), Full(b), ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    void Scan()
    {
        var locales = new Dictionary<string, List<(string, bool, bool)>>(StringComparer.Ordinal);
        var user = UserFolder != null && !SameFolder(UserFolder, Folder) ? UserFolder : null;
        foreach (var dir in new[] { Folder, user })
        {
            if (dir == null || !Directory.Exists(dir)) continue;
            IEnumerable<FileInfo> files;
            try { files = new DirectoryInfo(dir).GetFiles("*.locale").OrderBy(f => f.LastWriteTimeUtc).ThenBy(f => f.Name, StringComparer.Ordinal).ToList(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            foreach (var f in files)
            {
                // the shipped first translations by name (one that can't be read is reported when it is loaded)
                var first = dir == Folder && IsShippedFile(f.FullName);
                string code;
                if (first) code = f.Name[4..^".locale".Length].ToLowerInvariant();
                else
                {
                    try { code = LocaleFile.Load(f.FullName).Code; }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { continue; }
                    if (!CodeRx().IsMatch(code)) continue;
                }
                if (!locales.TryGetValue(code, out var list)) locales[code] = list = [];
                list.Add((f.FullName, dir == user, first));
            }
        }
        _locales = locales.ToDictionary(e => e.Key, e => e.Value.OrderBy(f => f.Item3 ? 0 : 1).ToList(), StringComparer.Ordinal);
        Codes = locales.Keys.Append(English).Distinct().OrderBy(c => c, StringComparer.Ordinal).ToList();
    }

    /// <summary>A file the program ships in its folder: first translations, gmp.&lt;code&gt;.locale (case ignored). An
    /// update replaces it, so the translation editor never writes one.</summary>
    public bool IsShippedFile(string path)
    {
        var dir = Path.GetDirectoryName(path);
        var name = Path.GetFileName(path).ToLowerInvariant();
        return !string.IsNullOrEmpty(dir) && SameFolder(dir, Folder) && name.StartsWith("gmp.", StringComparison.Ordinal)
            && name.EndsWith(".locale", StringComparison.Ordinal) && CodeRx().IsMatch(name[4..^".locale".Length]);
    }

    /// <summary>Reads the folders again (after the translation editor saved) and updates the menu items.</summary>
    public void Refresh()
    {
        Scan();
        if (_items == null) return;
        _items.Clear();
        foreach (var i in MakeItems()) _items.Add(i);
    }

    /// <summary>The language <paramref name="code"/> for the translation editor, our ids only: English is our English,
    /// another language its shipped first translations (not Edited) with the edited texts of its other .locale files
    /// laid over; Path = the newest of those in the user folder. Null when it has no file.</summary>
    /// <exception cref="LocaleLoadException">one of its files can't be read now</exception>
    public LocaleFile? LoadLocale(string code)
    {
        if (!CodeRx().IsMatch(code) || code != English && !_locales.ContainsKey(code)) return null;
        var f = LocaleFile.FromTexts(code, code == English ? _ownById : new Dictionary<string, string>());
        foreach (var (l, user, first) in ReadFiles(code))
        {
            if (first) f.Prefill(l, _ => true);
            f.Overlay(l);
            if (user) f.Path = l.Path;
        }
        return f;
    }

    /// <summary>The language's files, read again, without ids that aren't ours.</summary>
    /// <exception cref="LocaleLoadException">one can't be read</exception>
    List<(LocaleFile File, bool User, bool First)> ReadFiles(string code)
    {
        var files = new List<(LocaleFile, bool, bool)>();
        foreach (var (path, user, first) in _locales.GetValueOrDefault(code) ?? [])
        {
            LocaleFile l;
            try { l = LocaleFile.Load(path); }
            catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                throw new LocaleLoadException(path, e);
            }
            if (l.Code != code && !first) continue;   // changed since the scan
            l.Remove(id => !GmpTexts.IsGmp(id));
            files.Add((l, user, first));
        }
        return files;
    }

    /// <summary>The language's texts by GMP id: the shipped first translations, with the other files' edited texts over
    /// them (an edit that is just our English, confirmed by mistake, doesn't count). English: only its edits.</summary>
    /// <exception cref="LocaleLoadException">a file can't be read</exception>
    Dictionary<string, string> Texts(string code)
    {
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (l, _, first) in ReadFiles(code))
            foreach (var (id, text) in l.Texts(editedOnly: !first))
                if (text.Trim().Length > 0 && _ownById.GetValueOrDefault(id) != text) texts[id] = text;
        return texts;
    }

    /// <summary>The saved choice (null = the default, English, also for a code that isn't one of the languages);
    /// it applies at the next start.</summary>
    public string? Chosen { get; private set; }

    /// <summary>The language shown since the start.</summary>
    public string Running { get; private set; } = English;

    /// <summary>The languages, then Reset to default; the saved choice is ticked. Made when first shown, so Reset to
    /// default is in the language started with.</summary>
    public ObservableCollection<GuiLanguageItem> Items => _items ??= new(MakeItems());

    ObservableCollection<GuiLanguageItem>? _items;

    List<GuiLanguageItem> MakeItems()
    {
        var items = Codes.Select(c => new GuiLanguageItem(c, Label(c)))
            .Append(new GuiLanguageItem(null, Strings.Get("Cmd_ResetToDefault"))).ToList();
        Tick(items);
        return items;
    }

    /// <summary>"de: Deutsch".</summary>
    public static string Label(string code) => LanguageNames.Label(code);

    /// <summary>At the start: the chosen language's translation, or null for plain English (English without edits,
    /// or a file missing or that can't be read).</summary>
    public GuiTranslation? Start()
    {
        var code = Chosen ?? English;
        if (TryLoad(code) is not { } t) return null;
        Running = code;
        return t;
    }

    /// <summary>The translation into <paramref name="code"/>, or null when it has no file or one can't be read.
    /// English: only its edited texts (the rest keep our own wording), null when there are none.</summary>
    public GuiTranslation? TryLoad(string code)
    {
        if (!CodeRx().IsMatch(code) || code != English && !_locales.ContainsKey(code)) return null;
        try
        {
            var texts = Texts(code);
            if (code == English && texts.Count == 0) return null;
            var target = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var key in _ownTexts.Keys)
                if (texts.TryGetValue(GmpTexts.Id(key), out var t)) target[key] = t;
            return GuiTranslation.Build(_ownTexts, target, code);
        }
        catch (LocaleLoadException) { return null; }
    }

    /// <summary>A new choice: saved and ticked, shown after a restart.</summary>
    public void Choose(string? code)
    {
        Chosen = code;
        ShowChoice();
    }

    /// <summary>The menu ticks the saved choice again (after a click that didn't change it).</summary>
    public void ShowChoice()
    {
        if (_items != null) Tick(_items);
    }

    /// <summary>Our alert text <paramref name="key"/> (GRT's alert format) in <paramref name="code"/>, or in English when
    /// the language has none, or one without buttons. "GRT" in it is our name.</summary>
    public GrtAlert Alert(string code, string key)
    {
        var a = GrtAlert.Parse(Own(code, key)) is { Buttons.Count: > 0 } t ? t : GrtAlert.Parse(EnglishOf(key))!;
        string Ours(string s) => Grt().Replace(s, Strings.Get("AppTitle"));
        return a with { Title = Ours(a.Title), Message = Ours(a.Message), Info = Ours(a.Info) };
    }

    /// <summary>Our text <paramref name="key"/> in <paramref name="code"/> (its translation when it fits, else our
    /// English).</summary>
    public string Own(string code, string key)
    {
        var en = EnglishOf(key);
        try
        {
            if (CodeRx().IsMatch(code) && Texts(code).GetValueOrDefault(GmpTexts.Id(key)) is { } t && GuiTranslation.Fits(en, t)) return t;
        }
        catch (LocaleLoadException) { }
        return en;
    }

    string EnglishOf(string key) => _ownTexts.GetValueOrDefault(key) ?? Strings.English()[key];

    void Tick(IEnumerable<GuiLanguageItem> items)
    {
        var on = Chosen ?? English;
        foreach (var i in items) i.Show(i.Code == on);
    }

    /// <summary>An ISO 639 code, optionally with a region: no path characters.</summary>
    [GeneratedRegex("^[a-z]{2,3}([_-][A-Za-z0-9]{2,8})?$")]
    private static partial Regex CodeRx();

    [GeneratedRegex(@"\bGRT\b")]
    private static partial Regex Grt();
}

/// <summary>A language file that can't be read: <see cref="Path"/> names it, the inner exception says why.</summary>
public sealed class LocaleLoadException(string path, Exception inner) : IOException(inner.Message, inner)
{
    public string Path { get; } = path;
}
