// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Delta;
using TestSupport;

public class DeltaComputerTests
{
    private static string Tmp() => Path.Combine(Path.GetTempPath(), $"grtd_{Guid.NewGuid():N}.db");

    [Fact]
    public void DetectsInsertsUpdatesAndSoftDeletes()
    {
        string baseDb = Tmp(), curDb = Tmp();
        try
        {
            SqliteFixtures.CreateProjectileDb(baseDb, new[]
            {
                (1, "A", "308", 10.0, "2026-01-01", 0),
                (2, "B", "308", 11.0, "2026-01-01", 0),
                (3, "C", "223", 12.0, "2026-01-01", 0),
            });
            SqliteFixtures.CreateProjectileDb(curDb, new[]
            {
                (1, "A",  "308", 10.0, "2026-01-01", 0),   // unchanged
                (2, "B2", "308", 11.5, "2026-02-01", 0),   // updated (newer mdate)
                (3, "C",  "223", 12.0, "2026-01-01", 1),   // soft-deleted
                (4, "D",  "6.5", 13.0, "2026-02-02", 0),   // inserted
            });

            var spec = TableSpec.Projectile;
            DeltaSet delta = DeltaComputer.Compute(baseDb, curDb, new[] { spec });

            var pj = delta.ForTable("projectile");
            Assert.Equal(2, pj.Upserts.Count);                 // id 2 (update) + id 4 (insert)
            Assert.Contains(pj.Upserts, r => (long)r["id"]! == 2 && (string)r["pname"]! == "B2");
            Assert.Contains(pj.Upserts, r => (long)r["id"]! == 4 && (string)r["pname"]! == "D");
            Assert.Single(pj.SoftDeletes);                     // id 3
            Assert.Contains(3L, pj.SoftDeletes);
            Assert.DoesNotContain(pj.Upserts, r => (long)r["id"]! == 1); // unchanged excluded
        }
        finally
        {
            if (File.Exists(baseDb)) File.Delete(baseDb);
            if (File.Exists(curDb)) File.Delete(curDb);
        }
    }

    private static void CreateNullableMdateDb(string path, string inserts)
    {
        using var c = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path};Pooling=False");
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "CREATE TABLE projectile(id INTEGER PRIMARY KEY, pname TEXT, mdate TEXT, geloescht INTEGER NOT NULL);" + inserts;
        cmd.ExecuteNonQuery();
    }

    [Fact]
    public void NullMdateIsTreatedAsEmptyInsteadOfCrashing()
    {
        string baseDb = Tmp(), curDb = Tmp();
        try
        {
            CreateNullableMdateDb(baseDb, "INSERT INTO projectile VALUES(1,'A',NULL,0);");
            CreateNullableMdateDb(curDb,
                "INSERT INTO projectile VALUES(1,'A',NULL,0);" +            // unchanged
                "INSERT INTO projectile VALUES(2,'B',NULL,0);" +            // new, no mdate
                "INSERT INTO projectile VALUES(3,'C','2026-02-01',0);");    // new

            var pj = DeltaComputer.Compute(baseDb, curDb, new[] { TableSpec.Projectile }).ForTable("projectile");

            Assert.Equal(new long[] { 2, 3 }, pj.Upserts.Select(r => (long)r["id"]!).OrderBy(x => x));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(baseDb)) File.Delete(baseDb);
            if (File.Exists(curDb)) File.Delete(curDb);
        }
    }

    /// <summary>A NULL geloescht counts as 0 on the baseline side too (GetInt64 threw on it).</summary>
    [Fact]
    public void ANullGeloeschtInTheBaselineCountsAsNotDeleted()
    {
        string baseDb = Tmp(), curDb = Tmp();
        const string schema = "CREATE TABLE projectile(id INTEGER PRIMARY KEY, pname TEXT, mdate TEXT, geloescht INTEGER);";
        try
        {
            SqliteFixtures.CreateDb(baseDb, schema + "INSERT INTO projectile VALUES(1,'A','2026-01-01',NULL),(2,'B','2026-01-01',NULL);");
            SqliteFixtures.CreateDb(curDb, schema + "INSERT INTO projectile VALUES(1,'A','2026-01-01',NULL),(2,'B','2026-01-01',1);");
            var pj = DeltaComputer.Compute(baseDb, curDb, new[] { TableSpec.Projectile }).ForTable("projectile");
            Assert.Empty(pj.Upserts);
            Assert.Equal(new[] { 2L }, pj.SoftDeletes);
            File.Delete(baseDb);   // Not pooled, so nothing holds the files after Compute
            File.Delete(curDb);
        }
        finally
        {
            if (File.Exists(baseDb)) File.Delete(baseDb);
            if (File.Exists(curDb)) File.Delete(curDb);
        }
    }
}
