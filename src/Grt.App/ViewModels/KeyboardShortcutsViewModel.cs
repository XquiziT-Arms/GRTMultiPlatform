// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using Grt.Core.Report;

namespace Grt.App.ViewModels;

/// <summary>A line of the Keyboard shortcuts list: a group's heading or one shortcut.</summary>
public abstract record ShortcutLine(string AccessibleName);

/// <summary>A group's heading ("File", "In this window: Gun database").</summary>
public sealed record ShortcutHeading(string Title) : ShortcutLine(Title);

/// <summary>One shortcut: the action as its menu or button names it, and its keys.</summary>
public sealed record ShortcutItem(string Action, string Keys, string Group) : ShortcutLine($"{Action}: {Keys}")
{
    /// <summary>The keys one by one, a "," after each but the last, so the list wraps between keys and never
    /// inside one ("Ctrl+Y," / "Ctrl+Shift+Z"). Worked out from <see cref="Keys"/>, so it takes no part in equality.</summary>
    public IReadOnlyList<string> KeyParts
    {
        get
        {
            var parts = Keys.Split(", ");
            return parts.Select((k, n) => n < parts.Length - 1 ? k + "," : k).ToList();
        }
    }
}

/// <summary>Help ▸ Keyboard shortcuts. The list is <see cref="Shortcuts.All"/> in the user's language, with the
/// macOS keys on a Mac; the filter keeps the shortcuts whose action or keys hold every word typed (a group keeps its
/// heading while one of its shortcuts shows).</summary>
public sealed partial class KeyboardShortcutsViewModel : ObservableObject
{
    readonly IReadOnlyList<(string Title, IReadOnlyList<(ShortcutItem Item, string Match)> Items)> _groups;

    public KeyboardShortcutsViewModel(bool bnp1, bool mac)
    {
        Mac = mac;
        _groups = Shortcuts.All(bnp1).Select(s =>
        {
            var title = Shortcuts.Title(s);
            IReadOnlyList<(ShortcutItem, string)> items = s.Rows.Select(r =>
            {
                var item = new ShortcutItem(Strings.Plain(r.Key), Shortcuts.KeysText(r, mac), title);
                // the key words match too on a Mac ("cmd", "shift"), as the gestures are written
                var words = string.Join(" ", r.Keys.Select(k => k.On(mac).Replace('+', ' ')));
                return (item, $"{item.Action} {item.Keys} {words}");
            }).ToList();
            return (title, items);
        }).ToList();
        Lines = Build();
    }

    public bool Mac { get; }

    public string Title => Strings.Get("Keys_Title");

    /// <summary>Words to look for in the actions and keys; empty shows every shortcut.</summary>
    [ObservableProperty] string _filter = "";

    public IReadOnlyList<ShortcutLine> Lines { get; private set; }

    public bool IsEmpty => !Lines.OfType<ShortcutItem>().Any();

    partial void OnFilterChanged(string value)
    {
        Lines = Build();
        OnPropertyChanged(nameof(Lines));
        OnPropertyChanged(nameof(IsEmpty));
    }

    IReadOnlyList<ShortcutLine> Build()
    {
        var words = (Filter ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var lines = new List<ShortcutLine>();
        foreach (var (title, items) in _groups)
        {
            var shown = items.Where(i => words.All(w => i.Match.Contains(w, StringComparison.CurrentCultureIgnoreCase))).Select(i => i.Item).ToList();
            if (shown.Count == 0) continue;
            lines.Add(new ShortcutHeading(title));
            lines.AddRange(shown);
        }
        return lines;
    }

    /// <summary>The shown list as plain text (Copy): each heading, then "action<tab>keys" lines, a blank line between
    /// groups.</summary>
    public string PlainText()
    {
        var sb = new StringBuilder();
        foreach (var line in Lines)
        {
            if (line is ShortcutHeading h)
            {
                if (sb.Length > 0) sb.AppendLine();
                sb.AppendLine(h.Title);
            }
            else if (line is ShortcutItem i) sb.Append(i.Action).Append('\t').AppendLine(i.Keys);
        }
        return sb.ToString();
    }

    /// <summary>The shown list as a printable page (Print): the title, then per group a heading and a two-column table.</summary>
    public IReadOnlyList<DokuBlock> Blocks()
    {
        var blocks = new List<DokuBlock> { new DokuHeading(1, [new DokuText(Title, InlineStyle.None)]) };
        var rows = new List<ShortcutItem>();
        void Flush()
        {
            if (rows.Count == 0) return;
            var cells = rows.SelectMany((r, n) => new[]
            {
                new DokuTableCell(n, 0, 1, 1, false, DokuAlign.Left, [new DokuText(r.Action, InlineStyle.None)]),
                new DokuTableCell(n, 1, 1, 1, false, DokuAlign.Left, [new DokuText(r.Keys, InlineStyle.Bold)]),
            }).ToList();
            blocks.Add(new DokuTable(rows.Count, 2, true, cells) { ColumnWidths = [60, 40] });
            rows.Clear();
        }
        foreach (var line in Lines)
        {
            if (line is ShortcutHeading h)
            {
                Flush();
                blocks.Add(new DokuHeading(3, [new DokuText(h.Title, InlineStyle.None)]));
            }
            else if (line is ShortcutItem i) rows.Add(i);
        }
        Flush();
        return blocks;
    }
}
