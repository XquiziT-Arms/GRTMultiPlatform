// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;

namespace Grt.App.ViewModels;

/// <summary>The database lists' column widths (GRT's WinListColumnWidths prefs), per table
/// ("caliber", "projectile"), written like a Grid's ColumnDefinitions ("4,70,*,150,..."): app-wide, kept in the session.
/// A list that doesn't parse is dropped; the window also ignores one with the wrong column count.</summary>
public static class DbColumnPrefs
{
    static readonly Dictionary<string, string> Widths = new();

    public static string? Get(string table) => Widths.GetValueOrDefault(table);

    public static void Set(string table, string widths)
    {
        if (Parses(widths)) Widths[table] = widths;
    }

    /// <summary>The session's lists replace the current ones (none → defaults).</summary>
    public static void Load(IReadOnlyDictionary<string, string>? saved)
    {
        Widths.Clear();
        foreach (var (table, widths) in saved ?? new Dictionary<string, string>()) Set(table, widths);
    }

    /// <summary>For the session; null when every list is at its default.</summary>
    public static IReadOnlyDictionary<string, string>? All => Widths.Count == 0 ? null : new Dictionary<string, string>(Widths);

    public static void Clear() => Widths.Clear();

    static bool Parses(string widths)
    {
        try { return GridLength.ParseLengths(widths).ToList().Count > 0; }   // read to the end: the tokenizer checks that
        catch (Exception e) when (e is FormatException or ArgumentException) { return false; }   // a bad or negative number
    }
}
