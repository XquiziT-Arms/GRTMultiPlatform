// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Services;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>What Find/Replace works on: a text box or the note (GRT's UniversalSyntaxField). Replace is one step of
/// the thing's own undo and selects the new text.</summary>
public interface IFindTarget
{
    string Text { get; }
    int SelectionStart { get; }
    int SelectionEnd { get; }
    bool IsReadOnly { get; }
    /// <summary>False once the control has left its window (tab closed, window gone).</summary>
    bool IsAlive { get; }
    void Select(int start, int length);
    void Replace(int start, int length, string text);
}

/// <summary>GRT's find: case-insensitive (Xojo's default), plain text or a regular expression.</summary>
public static class TextSearch
{
    static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

    /// <summary>Throws ArgumentException for a bad regular expression.</summary>
    public static Regex Pattern(string find, bool regex) =>
        new(regex ? find : Regex.Escape(find),
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline, Timeout);

    /// <summary>The first non-empty match starting at or after <paramref name="from"/> inside [lo, hi).</summary>
    public static (int Start, int Length)? Next(string text, string find, bool regex, int from, int lo, int hi) =>
        Match(Pattern(find, regex), text, from, lo, hi) is { } m ? (m.Index, m.Length) : null;

    internal static Match? Match(Regex pattern, string text, int from, int lo, int hi)
    {
        hi = Math.Clamp(hi, 0, text.Length);
        from = Math.Clamp(Math.Max(from, lo), 0, hi);
        for (var m = pattern.Match(text[..hi], from); m.Success; m = m.NextMatch())
            if (m.Length > 0) return m;
        return null;
    }
}

/// <summary>Edit ▸ Find/Replace's settings, kept in the session (GRT's FindText / ReplaceText / FindRegEx /
/// FindFromCursor / ReplaceAll prefs).</summary>
public sealed class FindPrefs
{
    public const int MaxLength = 1000;

    public string FindText { get; set; } = "";
    public string ReplaceText { get; set; } = "";
    public bool Regex { get; set; }
    public bool FromCursor { get; set; }
    public bool DoReplace { get; set; }

    /// <summary>From the session; a missing or too long text is empty, a missing switch off.</summary>
    public void Load(LastOpen session)
    {
        FindText = Text(session.FindText);
        ReplaceText = Text(session.FindReplaceText);
        Regex = session.FindRegEx == true;
        FromCursor = session.FindFromCursor == true;
        DoReplace = session.FindDoReplace == true;
    }

    /// <summary>A text as Load will take it back: cut to <see cref="MaxLength"/>.</summary>
    public string Saved(string s) => Cut(s);

    /// <summary>A text cut to <see cref="MaxLength"/> (not inside a surrogate pair).</summary>
    public static string Cut(string s)
    {
        if (s.Length <= MaxLength) return s;
        return s[..(char.IsHighSurrogate(s[MaxLength - 1]) ? MaxLength - 1 : MaxLength)];
    }

    static string Text(string? s) => s is { Length: <= MaxLength } ? s : "";
}

/// <summary>GRT's UniversalSyntaxFieldFindReplaceWin: find text, replace text,
/// "Replace", "only in the selection", regular expression, from the cursor; Find next / Replace / Replace all.
/// The search wraps once to the start of the range; nothing found is GRT's kAlertNoSearchResults.</summary>
public sealed partial class FindReplaceViewModel : ObservableObject
{
    readonly IDialogs _dialogs;
    readonly FindPrefs _prefs;
    IFindTarget? _target;
    (int Start, int End) _range;   // the selection when the target was set (for "only in the selection")
    bool _started;                 // a find ran on this target: go on after the selection

    public FindReplaceViewModel(IDialogs dialogs, FindPrefs prefs)
    {
        _dialogs = dialogs;
        _prefs = prefs;
        _findText = prefs.FindText;
        _replaceText = prefs.ReplaceText;
        _useRegex = prefs.Regex;
        _fromCursor = prefs.FromCursor;
        _doReplace = prefs.DoReplace;
    }

    public IFindTarget? Target => _target;

    /// <summary>Takes the shared prefs again (another window may have changed them since this one was made).</summary>
    public void Reload()
    {
        FindText = _prefs.FindText;
        ReplaceText = _prefs.ReplaceText;
        UseRegex = _prefs.Regex;
        FromCursor = _prefs.FromCursor;
        DoReplace = _prefs.DoReplace;
    }

    /// <summary>The text Find/Replace now works on; its selection is the range for "only in the selection".</summary>
    public void SetTarget(IFindTarget target)
    {
        _target = target;
        _range = (Math.Min(target.SelectionStart, target.SelectionEnd), Math.Max(target.SelectionStart, target.SelectionEnd));
        _started = false;
        CanInSelection = _range.Start < _range.End;
        if (!CanInSelection) InSelection = false;
        OnPropertyChanged(nameof(CanReplace));
        Status = "";
    }

    [ObservableProperty] string _findText;
    [ObservableProperty] string _replaceText;
    [ObservableProperty] bool _useRegex;
    [ObservableProperty] bool _fromCursor;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanReplace))] bool _doReplace;
    [ObservableProperty] bool _inSelection;
    [ObservableProperty] bool _canInSelection;
    [ObservableProperty] string _status = "";

    /// <summary>Replace and Replace all: "Replace" ticked and the target can be edited.</summary>
    public bool CanReplace => DoReplace && _target is { IsReadOnly: false };

    partial void OnFindTextChanged(string value) => _prefs.FindText = value;
    partial void OnReplaceTextChanged(string value) => _prefs.ReplaceText = value;
    partial void OnUseRegexChanged(bool value) => _prefs.Regex = value;
    partial void OnFromCursorChanged(bool value) => _prefs.FromCursor = value;
    partial void OnDoReplaceChanged(bool value) => _prefs.DoReplace = value;

    /// <summary>The range to search, kept inside the text (it may have got shorter since the target was set).</summary>
    (int Lo, int Hi) Range(IFindTarget t)
    {
        var len = t.Text.Length;
        if (!InSelection) return (0, len);
        var lo = Math.Min(_range.Start, len);
        return (lo, Math.Clamp(_range.End, lo, len));
    }

    Regex? _pattern;

    async Task<IFindTarget?> ReadyAsync()
    {
        if (_target is not { IsAlive: true } t || string.IsNullOrEmpty(FindText)) return null;
        try
        {
            _pattern = TextSearch.Pattern(FindText, UseRegex);
            return t;
        }
        catch (ArgumentException e)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Find_BadRegex", e.Message));
            return null;
        }
    }

    /// <summary>Find next: after the selection (at the top of the range for the first find unless "from the cursor"),
    /// wrapping once to the top.</summary>
    [RelayCommand]
    public async Task FindNextAsync()
    {
        if (await ReadyAsync() is not { } t) return;
        await FindFromAsync(t, _started || FromCursor ? Math.Max(t.SelectionStart, t.SelectionEnd) : 0);
    }

    /// <summary>Continue search (F3): the next match after the selection, wrapping once.</summary>
    public async Task FindNextFromSelectionAsync()
    {
        if (await ReadyAsync() is not { } t) return;
        await FindFromAsync(t, Math.Max(t.SelectionStart, t.SelectionEnd));
    }

    async Task FindFromAsync(IFindTarget t, int from)
    {
        Status = "";
        _started = true;
        var (lo, hi) = Range(t);
        try
        {
            var m = TextSearch.Match(_pattern!, t.Text, from, lo, hi) ?? TextSearch.Match(_pattern!, t.Text, lo, lo, hi);
            if (m == null) await _dialogs.ShowInfoAsync(Strings.Get("Find_NoResults"));
            else t.Select(m.Index, m.Length);
        }
        catch (RegexMatchTimeoutException)
        {
            await _dialogs.ShowErrorAsync(Strings.Get("Find_Timeout"));
        }
    }

    /// <summary>Replace: the selection when it is a match, then the next match is selected.</summary>
    [RelayCommand]
    public async Task ReplaceAsync()
    {
        if (!CanReplace || await ReadyAsync() is not { } t) return;
        var (s, e) = (Math.Min(t.SelectionStart, t.SelectionEnd), Math.Max(t.SelectionStart, t.SelectionEnd));
        Match? m;
        try { m = s < e ? TextSearch.Match(_pattern!, t.Text, s, s, t.Text.Length) : null; }
        catch (RegexMatchTimeoutException)
        {
            await _dialogs.ShowErrorAsync(Strings.Get("Find_Timeout"));
            return;
        }
        var inRange = !InSelection || (s >= _range.Start && e <= _range.End);
        if (m == null || m.Index != s || m.Length != e - s || !inRange)
        {
            await FindFromAsync(t, _started || FromCursor ? e : 0);
            return;
        }
        var with = UseRegex ? m.Result(ReplaceText) : ReplaceText;
        t.Replace(s, e - s, with);
        if (InSelection) _range.End += with.Length - (e - s);
        await FindFromAsync(t, s + with.Length);
    }

    /// <summary>Replace all in the range, as one step.</summary>
    [RelayCommand]
    public async Task ReplaceAllAsync()
    {
        if (!CanReplace || await ReadyAsync() is not { } t) return;
        var (lo, hi) = Range(t);
        var text = t.Text;
        var count = 0;
        var parts = new System.Text.StringBuilder();
        var at = lo;
        try
        {
            for (var m = TextSearch.Match(_pattern!, text, lo, lo, hi); m != null; m = TextSearch.Match(_pattern!, text, m.Index + m.Length, lo, hi))
            {
                parts.Append(text, at, m.Index - at).Append(UseRegex ? m.Result(ReplaceText) : ReplaceText);
                at = m.Index + m.Length;
                count++;
            }
        }
        catch (RegexMatchTimeoutException)
        {
            await _dialogs.ShowErrorAsync(Strings.Get("Find_Timeout"));
            return;
        }
        if (count == 0)
        {
            await _dialogs.ShowInfoAsync(Strings.Get("Find_NoResults"));
            return;
        }
        parts.Append(text, at, hi - at);
        var with = parts.ToString();
        t.Replace(lo, hi - lo, with);
        if (InSelection) _range.End = lo + with.Length;
        Status = Strings.Format("Find_Replaced", count);
    }
}
