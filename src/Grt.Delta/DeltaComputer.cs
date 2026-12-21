// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Microsoft.Data.Sqlite;

namespace Grt.Delta;

public static class DeltaComputer
{
    public static DeltaSet Compute(string baselineDbPath, string currentDbPath, IReadOnlyList<TableSpec> specs)
    {
        var result = new DeltaSet();
        using var baseC = Open(baselineDbPath);
        using var curC  = Open(currentDbPath);

        foreach (var spec in specs)
        {
            var cols = Columns(curC, spec.Name);
            foreach (var required in new[] { spec.KeyColumn, "mdate", "geloescht" })
                if (!cols.Contains(required))
                    throw new InvalidOperationException(
                        $"Table '{spec.Name}' is missing required column '{required}' for delta computation.");
            var td = new TableDelta { Table = spec.Name };

            // baseline snapshot: id -> (mdate, geloescht)
            var baseRows = new Dictionary<long, (string mdate, long gel)>();
            using (var bc = baseC.CreateCommand())
            {
                bc.CommandText = $"SELECT {spec.KeyColumn}, mdate, geloescht FROM {spec.Name};";
                using var r = bc.ExecuteReader();
                while (r.Read())
                    // a NULL geloescht counts as 0 on both sides (GetInt64 threw on it here)
                    baseRows[r.GetInt64(0)] = (r.IsDBNull(1) ? "" : r.GetString(1), r.IsDBNull(2) ? 0 : r.GetInt64(2));
            }

            using var cc = curC.CreateCommand();
            cc.CommandText = $"SELECT {string.Join(",", cols)} FROM {spec.Name};";
            using var cr = cc.ExecuteReader();
            while (cr.Read())
            {
                var row = new Dictionary<string, object?>(StringComparer.Ordinal);
                for (int i = 0; i < cols.Count; i++)
                    row[cols[i]] = cr.IsDBNull(i) ? null : cr.GetValue(i);

                long id = Convert.ToInt64(row[spec.KeyColumn]);
                // a NULL mdate counts as "" (oldest), so the row is only shipped if new or (un)deleted
                string mdate = Convert.ToString(row["mdate"], System.Globalization.CultureInfo.InvariantCulture) ?? "";
                long gel = Convert.ToInt64(row["geloescht"]);

                bool isNew = !baseRows.TryGetValue(id, out var prev);
                bool changed = isNew || string.CompareOrdinal(mdate, prev.mdate) > 0 || gel != prev.gel;
                if (!changed) continue;

                if (gel == 1 && (isNew || prev.gel == 0))
                    td.SoftDeletes.Add(id);
                else if (gel == 0)
                    td.Upserts.Add(row);
                // gel==1 && already deleted in baseline => nothing to ship
            }
            result.Tables.Add(td);
        }
        return result;
    }

    private static SqliteConnection Open(string path)
    {
        // not pooled, like every other connection, so no idle handle keeps the file open after Dispose
        var c = new SqliteConnection($"Data Source={path};Mode=ReadOnly;Pooling=False");
        c.Open();
        return c;
    }

    private static List<string> Columns(SqliteConnection c, string table)
    {
        var cols = new List<string>();
        using var cmd = c.CreateCommand();
        cmd.CommandText = $"PRAGMA table_info({table});";
        using var r = cmd.ExecuteReader();
        while (r.Read()) cols.Add(r.GetString(1));
        return cols;
    }
}
