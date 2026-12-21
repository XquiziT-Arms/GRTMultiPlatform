// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Resources;
using Grt.Core;

namespace Grt.App;

/// <summary>All UI text. English lives in Strings.resx; a translation is a Strings.&lt;lang&gt;.resx next to it.</summary>
public static class Strings
{
    static readonly ResourceManager Rm = new("Grt.App.Strings", typeof(Strings).Assembly);

    /// <summary>View ▸ Change GUI language..'s language, set once at the start (null = English as written).</summary>
    public static GuiTranslation? Translation { get; set; }

    public static string Get(string key) =>
        Find(key) ?? throw new KeyNotFoundException($"no UI string '{key}'");

    /// <summary>The text for <paramref name="key"/>, or null when there is none (optional text, like a field's help).</summary>
    public static string? Find(string key)
    {
        var s = Rm.GetString(key, CultureInfo.CurrentUICulture);
        return s != null && Translation is { } t ? t.Translate(key, s) : s;
    }

    /// <summary>Every key with its English text (Strings.resx as written).</summary>
    public static IReadOnlyDictionary<string, string> English() =>
        Rm.GetResourceSet(CultureInfo.InvariantCulture, true, true)!.Cast<System.Collections.DictionaryEntry>()
            .Where(e => e.Value is string)
            .ToDictionary(e => (string)e.Key, e => (string)e.Value!, StringComparer.Ordinal);

    public static string Format(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, Get(key), args);

    /// <summary>The text without its Alt letter, for a reader other than a menu item or a button (a tooltip,
    /// a window title, a status line).</summary>
    public static string Plain(string key) => WithoutAccessKey(Get(key));

    /// <summary>The one "_" before a menu item's or a button's Alt letter, or a CJK "(_F)", taken out. A text with
    /// no Alt letter, or with other underscores (an icon name), is returned as it is.</summary>
    public static string WithoutAccessKey(string text)
    {
        var at = AccessKeyAt(text);
        if (at < 0) return text;
        return at > 0 && text[at - 1] == '(' && at + 2 < text.Length && text[at + 2] == ')'
            ? text.Remove(at - 1, 4)
            : text.Remove(at, 1);
    }

    /// <summary>Where the "_" before the Alt letter is, or -1: the text's only underscore, followed by a letter or
    /// digit.</summary>
    public static int AccessKeyAt(string text)
    {
        var at = text.IndexOf('_');
        return at >= 0 && at == text.LastIndexOf('_') && at + 1 < text.Length && char.IsLetterOrDigit(text[at + 1]) ? at : -1;
    }

    /// <summary>The Alt letter (upper case), or null.</summary>
    public static char? AccessKey(string text) => AccessKeyAt(text) is var at and >= 0 ? char.ToUpperInvariant(text[at + 1]) : null;
}
