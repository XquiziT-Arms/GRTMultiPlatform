// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text;
using Grt.Engine;

namespace Grt.Core;

/// <summary>A User line as the file holds it or as it comes in: its powder and its entry.</summary>
public sealed record Bnp1UserLine(PowderName Powder, Bnp1Entry Entry);

/// <summary>A User line an import would add or, with <see cref="Old"/>, put in place of the user's own one of that name.</summary>
public sealed record Bnp1UserLineChange(PowderName Powder, Bnp1Entry Entry, Bnp1Entry? Old)
{
    /// <summary>Ticked at first: not when the user's own line is newer than the file's, nor when it would replace a
    /// note the user wrote since.</summary>
    public bool Suggested => Old is null || Old.Date <= Entry.Date
        && (Old.Note is null || Old.Note == Entry.Note || Old.Changed <= Entry.Date);
}

/// <summary>The user's own Kolbe lines as a CSV file beside the defaults' check file (<see cref="Bnp1BaseCheck"/>): a backup, or
/// a way to another copy of GMP, that a spreadsheet can trim. Reading it only ever adds or changes User lines; a check file
/// never has the <see cref="LineHead"/> column, which tells the two apart.</summary>
public static class Bnp1UserLinesFile
{
    public const string LineHead = "User line", FittedHead = "Calibrated from", HeatLossHead = "Heat loss %",
        CovolumeHead = "Covolume", DateHead = "Date";

    const string Fitted = "fitted", User = "user", On = "on", Off = "off", DateForm = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    static readonly string[] Heads = [Bnp1BaseCheck.MakerHead, Bnp1BaseCheck.PowderHead, LineHead, Bnp1BaseCheck.BaseHead,
        Bnp1BaseCheck.BaHead, Bnp1BaseCheck.SourceHead, FittedHead, HeatLossHead, CovolumeHead, DateHead,
        Bnp1BaseCheck.NoteHead];

    /// <summary>The file's text: one row per line, Ba in the book's unit (per bar) with every digit it needs.</summary>
    public static string Export(IEnumerable<Bnp1UserLine> lines)
    {
        var b = new StringBuilder();
        void Row(IEnumerable<string> fields) => b.Append(string.Join(',', fields.Select(CsvText.Quote))).Append("\r\n");
        Row(Heads);
        foreach (var (p, e) in lines)
            Row([p.Maker, p.Name, e.Name ?? "", e.Base == Bnp1Base.Double ? "Double" : "Single", ExactBa(e.Ba), e.Source, e.FittedFrom ?? "",
                e.HeatLoss is { } h ? (h * 100).ToString("0.######", CultureInfo.InvariantCulture) : "",
                e.Covolume switch { true => On, false => Off, _ => "" },
                e.Date.ToUniversalTime().ToString(DateForm, CultureInfo.InvariantCulture), e.Note ?? ""]);
        return b.ToString();
    }

    /// <summary>Saves <see cref="Export"/> as UTF-8 with a BOM, as the check file is.</summary>
    /// <exception cref="IOException">The file could not be written.</exception>
    public static void Write(string path, IEnumerable<Bnp1UserLine> lines) =>
        AtomicFile.WriteAllText(path, Export(lines), Bnp1BaseCheck.Encoding);

    /// <summary>Whether the text is a User lines file: its first row has the <see cref="LineHead"/> column.</summary>
    public static bool Is(string text) =>
        CsvText.Records(text, Separator(text)).FirstOrDefault(f => f.Any(x => x.Trim().Length > 0)) is { } heads
        && heads.Any(h => Bnp1BaseTable.Norm(h) == Bnp1BaseTable.Norm(LineHead));

    /// <summary>The file's lines, in its order. Columns may be moved or left out, but for the powder, the base and Ba.</summary>
    /// <exception cref="FormatException">A column is missing, or a row has no powder, base or positive Ba (says which).</exception>
    public static IReadOnlyList<Bnp1UserLine> Read(string text)
    {
        var lines = new List<Bnp1UserLine>();
        Dictionary<string, int>? col = null;
        int line = 0;
        foreach (var f in CsvText.Records(text, Separator(text)))
        {
            line++;
            if (f.All(x => x.Trim().Length == 0)) continue;
            if (col is null)
            {
                col = new();
                for (int i = 0; i < f.Count; i++) col.TryAdd(Bnp1BaseTable.Norm(f[i]), i);
                if (new[] { Bnp1BaseCheck.MakerHead, Bnp1BaseCheck.PowderHead, LineHead, Bnp1BaseCheck.BaseHead, Bnp1BaseCheck.BaHead }
                    .FirstOrDefault(h => !col.ContainsKey(Bnp1BaseTable.Norm(h))) is { } missing)
                    throw new FormatException($"no {missing} column");
                continue;
            }
            string Get(string head) => col.TryGetValue(Bnp1BaseTable.Norm(head), out int i) && i < f.Count ? f[i].Trim() : "";
            var powder = new PowderName(Get(Bnp1BaseCheck.MakerHead), Get(Bnp1BaseCheck.PowderHead));
            if (powder.Name.Length == 0) throw new FormatException($"line {line}: no powder");
            var b = Get(Bnp1BaseCheck.BaseHead);
            var ba = Get(Bnp1BaseCheck.BaHead);
            var kolbe = Bnp1BaseTable.ParseBase(b) ?? throw new FormatException($"line {line}: base \"{b}\" is not single or double");
            if (!CsvText.TryNumber(ba, out double bookBa) || !double.IsFinite(bookBa) || bookBa <= 0)
                throw new FormatException($"line {line}: Ba \"{ba}\" is not a positive number");
            bool fitted = Get(Bnp1BaseCheck.SourceHead).Equals(Fitted, StringComparison.OrdinalIgnoreCase);
            lines.Add(new(powder, new Bnp1Entry(kolbe, Bnp1Book.FromBookBa(bookBa), fitted ? Fitted : User,
                Get(FittedHead) is { Length: > 0 } from ? from : null, ReadDate(Get(DateHead)))
            {
                Name = Get(LineHead) is { Length: > 0 } n ? n : null,
                HeatLoss = CsvText.TryNumber(Get(HeatLossHead), out double h) && h is >= 0 and <= 1000 ? h / 100 : null,
                Covolume = Get(CovolumeHead).ToLowerInvariant() switch { On or "yes" or "true" or "1" => true, Off or "no" or "false" or "0" => false, _ => null },
                Note = Get(Bnp1BaseCheck.NoteHead) is { Length: > 0 } note ? note : null,
            }));
        }
        if (col is null) throw new FormatException("the file is empty");
        return lines;
    }

    /// <summary>What importing <paramref name="read"/> would do: a line of a name the powder doesn't have is new, one that
    /// differs from the user's of that name takes its place (its id), and one that says the same is left out. A row without a
    /// note (an older file has none) keeps the note of the line it replaces. The store is only read; <see cref="Apply"/> brings the chosen ones in.</summary>
    public static IReadOnlyList<Bnp1UserLineChange> Changes(IEnumerable<Bnp1UserLine> read, Bnp1PowderStore store)
    {
        var changes = new List<Bnp1UserLineChange>();
        var own = new Dictionary<string, List<Bnp1Entry>>();      // the user's lines no row has matched yet
        var taken = new Dictionary<string, HashSet<string>>();    // every name the powder has or gets
        foreach (var (p, e) in read)
        {
            var key = Bnp1PowderStore.KeyOf(p);
            if (!own.TryGetValue(key, out var mine))
            {
                own[key] = mine = [.. store.Lines(p)];
                taken[key] = mine.Where(x => x.Name is not null).Select(x => x.Name!).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
            }
            if (mine.FirstOrDefault(x => string.Equals(x.Name, e.Name, StringComparison.CurrentCultureIgnoreCase)) is { } old)
            {
                mine.Remove(old);
                var line = e with { Id = old.Id, Name = old.Name, NameDate = old.NameDate, Note = e.Note ?? old.Note };
                if (!Same(old, line)) changes.Add(new(p, line, old));
                continue;
            }
            var name = e.Name;
            if (name is not null)
            {
                for (int i = 2; !taken[key].Add(name); i++) name = $"{e.Name} {i}";
            }
            changes.Add(new(p, e with { Id = Guid.NewGuid().ToString("N")[..12], Name = name }, null));
        }
        return changes;
    }

    /// <summary>Brings the chosen changes into the store in one save. Kolbe's defaults and the other User lines stay.</summary>
    /// <exception cref="IOException">The store could not be written.</exception>
    public static int Apply(Bnp1PowderStore store, IEnumerable<Bnp1UserLineChange> chosen) =>
        store.BringIn([.. chosen.Select(c => (Bnp1PowderStore.KeyOf(c.Powder), c.Entry))]);

    /// <summary>The same base, note, Ba as the list shows it, and calibration settings: a spreadsheet may have cut Ba's last digits.</summary>
    static bool Same(Bnp1Entry a, Bnp1Entry b) =>
        a.Base == b.Base && a.Note == b.Note &&Bnp1BaseCheck.ShowBa(Bnp1Book.ToBookBa(a.Ba)) == Bnp1BaseCheck.ShowBa(Bnp1Book.ToBookBa(b.Ba))
        && a.Covolume == b.Covolume && (a.HeatLoss is null == b.HeatLoss is null) && Math.Abs((a.HeatLoss ?? 0) - (b.HeatLoss ?? 0)) < 1e-6;

    /// <summary>Ba per bar as short as it can be while <see cref="Bnp1Book.FromBookBa"/> gives the stored value back (a few
    /// values have no such number: those come back with the last of their 17 digits changed).</summary>
    static string ExactBa(double ba)
    {
        double book = Bnp1Book.ToBookBa(ba);
        var shown = Bnp1BaseCheck.ShowBa(book);
        if (double.TryParse(shown, NumberStyles.Float, CultureInfo.InvariantCulture, out double s) && Bnp1Book.FromBookBa(s) == ba) return shown;
        foreach (var x in new[] { book, Math.BitIncrement(book), Math.BitDecrement(book) })
            if (Bnp1Book.FromBookBa(x) == ba) { book = x; break; }
        return book.ToString("R", CultureInfo.InvariantCulture);
    }

    /// <summary>The date as written, or as a spreadsheet in the user's language saved it; now when it is neither.</summary>
    static DateTime ReadDate(string s)
    {
        const DateTimeStyles Utc = DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal;
        return DateTime.TryParseExact(s, DateForm, CultureInfo.InvariantCulture, Utc, out var d)
            || DateTime.TryParse(s, CultureInfo.CurrentCulture, Utc, out d) || DateTime.TryParse(s, CultureInfo.InvariantCulture, Utc, out d)
            ? d : DateTime.UtcNow;
    }

    /// <summary>A spreadsheet in another language saves with semicolons.</summary>
    static char Separator(string text)
    {
        var first = text.TrimStart('﻿', '\r', '\n').Split('\n')[0];
        return first.Contains(';') && !first.Contains(',') ? ';' : ',';
    }
}
