// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Delta;

public sealed class TableDelta
{
    public required string Table { get; init; }
    public List<IReadOnlyDictionary<string, object?>> Upserts { get; } = new();
    public List<long> SoftDeletes { get; } = new();
}

public sealed class DeltaSet
{
    public List<TableDelta> Tables { get; } = new();
    internal TableDelta ForTable(string name) =>
        Tables.FirstOrDefault(t => t.Table == name)
        ?? throw new KeyNotFoundException($"No delta for table '{name}'.");
}
