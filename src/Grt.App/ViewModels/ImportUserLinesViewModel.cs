// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.Core;
using Grt.Engine;

namespace Grt.App.ViewModels;

/// <summary>One User line of the file: its powder, name, base and Ba, whether it is new or what it replaces, and its tick.</summary>
public sealed partial class ImportUserLineRow(Bnp1UserLineChange change) : ObservableObject
{
    public Bnp1UserLineChange Item { get; } = change;

    [ObservableProperty] bool _bring = change.Suggested;

    public string Powder { get; } = change.Powder.ToString();
    public string Name { get; } = Bnp1PowderViewModel.LineName(change.Entry);
    public string Value { get; } = Words(change.Entry);

    public string Change { get; } = change.Old is { } old ? Strings.Format("Bnp1List_ImportReplaces", Words(old)) : Strings.Get("BringBack_New");

    /// <summary>The tick's spoken name: the whole row.</summary>
    public string Spoken => $"{Powder}, {Name}, {Value}, {Change}";

    /// <summary>Base and Ba, and the line's own note: a line that differs only in its note shows what changes.</summary>
    static string Words(Bnp1Entry e) =>
        Strings.Get(e.Base == Bnp1Base.Double ? "Label_Bnp1Double" : "Label_Bnp1Single") + ", Ba " + Bnp1PowdersViewModel.Show(e.Ba)
        + (e.Note is { } note ? ", " + note : "");
}

/// <summary>Kolbe powders ▸ Import… of a User lines file ("accept or reject each entry one at a time, or
/// import all at once"): the lines that are new or differ, each with a tick; Import brings the ticked ones in.</summary>
public sealed partial class ImportUserLinesViewModel : ObservableObject
{
    public ImportUserLinesViewModel(string file, IReadOnlyList<Bnp1UserLineChange> changes)
    {
        From = Strings.Format("BringBack_From", file);
        Rows = changes.Select(c => new ImportUserLineRow(c)).ToList();
        foreach (var r in Rows) r.PropertyChanged += (_, _) => OnPropertyChanged(nameof(CanImport));
    }

    public string From { get; }
    public IReadOnlyList<ImportUserLineRow> Rows { get; }
    public bool CanImport => Rows.Any(r => r.Bring);
    public IEnumerable<Bnp1UserLineChange> Chosen => Rows.Where(r => r.Bring).Select(r => r.Item);

    [RelayCommand]
    void All() { foreach (var r in Rows) r.Bring = true; }

    [RelayCommand]
    void None() { foreach (var r in Rows) r.Bring = false; }
}
