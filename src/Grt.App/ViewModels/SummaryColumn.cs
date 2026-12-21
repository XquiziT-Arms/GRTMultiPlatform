// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using CommunityToolkit.Mvvm.ComponentModel;

namespace Grt.App.ViewModels;

/// <summary>One of the results' value lists (<see cref="DocumentViewModel.SummaryColumns"/>). The column stays from
/// one compute to the next and only its <see cref="Rows"/> change, so the Results pane updates its labels and values
/// in place instead of rebuilding every list on each edit.</summary>
public sealed partial class SummaryColumn(IReadOnlyList<SummaryRow> rows) : ObservableObject
{
    [ObservableProperty] IReadOnlyList<SummaryRow> _rows = rows;
}
