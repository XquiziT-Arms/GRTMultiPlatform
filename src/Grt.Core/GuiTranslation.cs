// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core;

/// <summary>View ▸ Change GUI language: our UI texts in a language, by our key. A translation is used as written when it
/// keeps the English's placeholders, [ ] groups, ; and | splits and lines (our texts are filled in and split by them),
/// and isn't blank; anything else stays English.</summary>
public sealed class GuiTranslation
{
    readonly Dictionary<string, (string English, string Text)> _texts;

    GuiTranslation(Dictionary<string, (string, string)> texts, string? code)
    {
        _texts = texts;
        Code = code;
    }

    /// <summary>The language's code ("de", "pt-br"), or null when not known: the number rules of the UI follow it.</summary>
    public string? Code { get; }

    /// <param name="english">our key → our English</param>
    /// <param name="target">our key → its translation (keys without English are left out)</param>
    /// <param name="code">the language's code</param>
    public static GuiTranslation Build(IReadOnlyDictionary<string, string> english, IReadOnlyDictionary<string, string> target,
        string? code = null)
    {
        var texts = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
        foreach (var (key, text) in target)
            if (text.Trim().Length > 0 && english.TryGetValue(key, out var en) && Fits(en, text)) texts[key] = (en, text);
        return new GuiTranslation(texts, code);
    }

    static readonly char[] Marks = ['{', '}', ';', '|', '\n', '[', ']'];

    /// <summary>A translation can stand in for <paramref name="en"/>: the same {…} placeholders, and as many
    /// [, ], ;, | and lines.</summary>
    public static bool Fits(string en, string text) =>
        Marks.All(m => en.Count(c => c == m) == text.Count(c => c == m)) && Placeholders(en).SequenceEqual(Placeholders(text));

    static IEnumerable<string> Placeholders(string s) =>
        System.Text.RegularExpressions.Regex.Matches(s, "{[^{}]*}").Select(m => m.Value).Order(StringComparer.Ordinal);

    /// <summary>The number of keys with a usable translation.</summary>
    public int Count => _texts.Count;

    /// <summary>Our text <paramref name="english"/> (key <paramref name="key"/>): its translation, else the English. A
    /// translation that doesn't fit this English (it changed since) is not used.</summary>
    public string Translate(string key, string english) =>
        _texts.TryGetValue(key, out var t) && (t.English == english || Fits(english, t.Text)) ? t.Text : english;
}
