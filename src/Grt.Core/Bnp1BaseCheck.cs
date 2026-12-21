// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text;
using Grt.Engine;

namespace Grt.Core;

/// <summary>One shipped powder as the check file shows it: its base and starting Ba (Kolbe's book unit, 1/(s·bar),
/// empty when seeded per load), where the base comes from, and the two columns Charlie fills.</summary>
public sealed record Bnp1CheckRow(PowderName Powder, Bnp1Base Base, double? Ba, string Source, string Note);

/// <summary>One change an imported check file makes. <paramref name="NewBase"/> null = the base stays;
/// <paramref name="NewBa"/> (per at, as stored) null = the Ba stays. <paramref name="Row"/> is the base table's new row
/// (null when only the Ba changes).</summary>
public sealed record Bnp1CheckChange(PowderName Powder, Bnp1Base OldBase, Bnp1Base? NewBase, double? OldBa, double? NewBa,
    Bnp1BaseRow? Row);

/// <summary>The Kolbe powders list's shipped powders as a UTF-8 CSV with a BOM, so Excel and LibreOffice
/// open it straight away, and that file read back: a filled "Charlie's base" (or a changed Base) changes the base, a changed
/// Ba the Ba, nothing else.</summary>
public static class Bnp1BaseCheck
{
    public const string MakerHead = "Maker", PowderHead = "Powder", BaseHead = "Base", BaHead = "Ba", SourceHead = "Source",
        NoteHead = "Note", CharlieBaseHead = "Charlie's base", CharlieNoteHead = "Charlie's note";

    /// <summary>The columns, in order.</summary>
    public static readonly IReadOnlyList<string> Header =
        [MakerHead, PowderHead, BaseHead, BaHead, SourceHead, NoteHead, CharlieBaseHead, CharlieNoteHead];

    /// <summary>The file's encoding: UTF-8 with a BOM.</summary>
    public static readonly Encoding Encoding = new UTF8Encoding(true);

    /// <summary>The shipped powders of the list (<see cref="Bnp1ListRow.IsShipped"/>), each once with its default values (not
    /// the user's own lines), by maker then powder.</summary>
    public static IReadOnlyList<Bnp1CheckRow> RowsOf(IEnumerable<Bnp1ListRow> rows) => rows.Where(r => r.IsShipped).DistinctBy(r => r.Key)
        .Select(r =>
        {
            var c = r.BaseChoice;
            var b = c?.Base ?? r.Starting?.Base ?? r.SeedBase;
            var (source, note) = c switch
            {
                { Row: { } row } => (row.Source, row.Note),
                { From: Bnp1BaseFrom.Parent, Parent: { } parent } => (Bnp1BaseTable.GmpSource, "as " + parent.Name),
                _ => (Bnp1BaseTable.GmpSource, Bnp1BaseTable.UnverifiedNote),
            };
            return new Bnp1CheckRow(r.Powder, b, r.Starting is { } s ? Bnp1Book.ToBookBa(s.Ba) : null, source, note);
        })
        .OrderBy(r => r.Powder.Maker, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Powder.Name, StringComparer.OrdinalIgnoreCase)
        .ToList();

    /// <summary>A Ba in the book unit as the file writes it (5 decimals at most, a dot).</summary>
    public static string ShowBa(double bookBa) => bookBa.ToString("0.#####", CultureInfo.InvariantCulture);

    static string ShowBase(Bnp1Base b) => b == Bnp1Base.Double ? "Double" : "Single";

    /// <summary>The check file's text (without the BOM: write it with <see cref="Encoding"/>).</summary>
    public static string Export(IEnumerable<Bnp1CheckRow> rows)
    {
        var b = new StringBuilder();
        b.Append(string.Join(',', Header.Select(CsvText.Quote))).Append("\r\n");
        foreach (var r in rows)
            b.Append(string.Join(',', CsvText.Quote(r.Powder.Maker), CsvText.Quote(r.Powder.Name), ShowBase(r.Base),
                r.Ba is { } ba ? ShowBa(ba) : "", CsvText.Quote(r.Source), CsvText.Quote(r.Note), "", "")).Append("\r\n");
        return b.ToString();
    }

    /// <summary>Writes the check file (UTF-8 with a BOM).</summary>
    public static void Write(string path, IEnumerable<Bnp1CheckRow> rows) =>
        AtomicFile.WriteAllText(path, Export(rows), Encoding);

    /// <summary>What <paramref name="text"/> (a check file, comma or, from a spreadsheet in another language, semicolon
    /// separated) changes against <paramref name="current"/>, in the file's order. A powder the list doesn't have, or a row
    /// that changes nothing, is skipped.</summary>
    /// <exception cref="FormatException">The file has no Maker, Powder and Base columns, or a base that is not single or
    /// double.</exception>
    public static IReadOnlyList<Bnp1CheckChange> Changes(string text, IEnumerable<Bnp1CheckRow> current)
    {
        var now = new Dictionary<string, Bnp1CheckRow>(StringComparer.Ordinal);
        foreach (var r in current) now.TryAdd(Bnp1BaseTable.Key(r.Powder), r);
        var firstLine = text.TrimStart('﻿').Split('\n')[0];
        char sep = firstLine.Contains(';', StringComparison.Ordinal) && !firstLine.Contains(',', StringComparison.Ordinal) ? ';' : ',';
        Dictionary<string, int>? col = null;
        var changes = new List<Bnp1CheckChange>();
        int line = 0;
        foreach (var f in CsvText.Records(text, sep))
        {
            line++;
            if (f.All(x => x.Trim().Length == 0)) continue;
            if (col is null)
            {
                col = new(StringComparer.Ordinal);
                for (int i = 0; i < f.Count; i++) col.TryAdd(Bnp1BaseTable.Norm(f[i]), i);
                if (!new[] { MakerHead, PowderHead, BaseHead }.All(h => col.ContainsKey(Bnp1BaseTable.Norm(h))))
                    throw new FormatException("no Maker, Powder and Base columns");
                continue;
            }
            string Get(string head) => col.TryGetValue(Bnp1BaseTable.Norm(head), out var i) && i < f.Count ? f[i].Trim() : "";
            var p = new PowderName(Get(MakerHead), Get(PowderHead));
            if (!now.TryGetValue(Bnp1BaseTable.Key(p), out var old)) continue;
            Bnp1Base? Parse(string head)
            {
                var s = Get(head);
                if (s.Length == 0) return null;
                return Bnp1BaseTable.ParseBase(s) ?? throw new FormatException($"line {line}: base \"{s}\" is not single or double");
            }
            var charlie = Parse(CharlieBaseHead);
            var written = Parse(BaseHead);
            var charlieNote = Get(CharlieNoteHead);
            Bnp1Base? newBase = charlie ?? (written is { } w && w != old.Base ? w : null);
            Bnp1BaseRow? row = null;
            if (newBase is { } nb && (nb != old.Base || charlie is not null && old.Source != Bnp1BaseTable.CharlieSource
                || charlieNote.Length > 0 && charlieNote != old.Note))
                row = new(old.Powder, nb, charlie is not null ? Bnp1BaseTable.CharlieSource : Bnp1BaseTable.EditedSource,
                    charlieNote.Length > 0 ? charlieNote : charlie is not null && old.Note == Bnp1BaseTable.UnverifiedNote ? "" : old.Note);
            else if (newBase is null && charlieNote.Length > 0 && charlieNote != old.Note)
                row = new(old.Powder, old.Base, old.Source, charlieNote);
            double? newBa = null;
            var baText = Get(BaHead);
            if (baText.Length > 0 && CsvText.TryNumber(baText, out var ba) && ba > 0 && double.IsFinite(ba)
                && (old.Ba is not { } ob || Math.Abs(ba - double.Parse(ShowBa(ob), CultureInfo.InvariantCulture)) > 1e-6))
                newBa = Bnp1Book.FromBookBa(ba);
            if (row is null && newBa is null) continue;
            changes.Add(new(old.Powder, old.Base, row?.Base is { } rb && rb != old.Base ? rb : null,
                old.Ba is { } o ? Bnp1Book.FromBookBa(o) : null, newBa, row));
        }
        if (col is null) throw new FormatException("no Maker, Powder and Base columns");
        return changes;
    }

    /// <summary>A change as one line of the preview: "Hodgdon H110: Single → Double", "…: Ba 0.5 → 0.6", "…: ✓ Charlie"
    /// (the same base, now checked) or "…: note …". <paramref name="baseWord"/> gives Single/Double in the user's language.</summary>
    public static string Describe(Bnp1CheckChange c, Func<Bnp1Base, string> baseWord)
    {
        var parts = new List<string>();
        if (c.NewBase is { } nb) parts.Add($"{baseWord(c.OldBase)} → {baseWord(nb)}");
        else if (c.Row is { } r) parts.Add(r.Source == Bnp1BaseTable.CharlieSource ? $"{baseWord(r.Base)} ✓ {r.Source}" : baseWord(r.Base));
        if (c.Row is { Note.Length: > 0 } withNote) parts.Add("“" + withNote.Note + "”");
        if (c.NewBa is { } ba)
            parts.Add($"Ba {(c.OldBa is { } o ? ShowBa(Bnp1Book.ToBookBa(o)) : "–")} → {ShowBa(Bnp1Book.ToBookBa(ba))}");
        return $"{c.Powder.Maker} {c.Powder.Name}: {string.Join(", ", parts)}";
    }
}
