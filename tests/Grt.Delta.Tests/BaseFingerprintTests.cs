// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Delta;
using Microsoft.Data.Sqlite;
using TestSupport;

/// <summary>The fingerprint the first package carries of the DB it was computed from.</summary>
public class BaseFingerprintTests
{
    const string Schema = "CREATE TABLE projectile(id INTEGER PRIMARY KEY, pname TEXT, gmass FLOAT, geloescht INTEGER);" +
                          "CREATE TABLE caliber(id INTEGER PRIMARY KEY, cipname TEXT, geloescht INTEGER);";

    static string Fingerprint(string sql)
    {
        string path = Path.Combine(Path.GetTempPath(), $"fp_{Guid.NewGuid():N}.db");
        SqliteFixtures.CreateDb(path, sql);
        try { return BaseFingerprint.Compute(path); }
        finally { SqliteConnection.ClearAllPools(); File.Delete(path); }
    }

    [Fact]
    public void SameRows_SameFingerprint_WhateverTheInsertOrderAndUnsyncedTables()
    {
        string a = Fingerprint(Schema + "INSERT INTO projectile VALUES(1,'A',10.0,0),(2,'B',11.5,0);");
        string b = Fingerprint(Schema + "CREATE TABLE gun(id INTEGER PRIMARY KEY, name TEXT); INSERT INTO gun VALUES(1,'x');" +
                               "INSERT INTO projectile VALUES(2,'B',11.5,0); INSERT INTO projectile VALUES(1,'A',10.0,0);");
        Assert.Equal(a, b);
        Assert.Equal(64, a.Length);
    }

    [Theory]
    [InlineData("INSERT INTO projectile VALUES(1,'A',10.5,0),(2,'B',11.5,0);")]     // a value
    [InlineData("INSERT INTO projectile VALUES(1,'A',10.0,1),(2,'B',11.5,0);")]     // deleted flag
    [InlineData("INSERT INTO projectile VALUES(1,'A',10.0,0);")]                    // a row missing
    [InlineData("INSERT INTO projectile VALUES(1,'A',10.0,0),(2,'B',11.5,0),(3,'C',1.0,0);")]
    [InlineData("INSERT INTO projectile VALUES(1,'A',10.0,0),(2,'B',11.5,0); INSERT INTO caliber VALUES(1,'308',0);")]
    [InlineData("INSERT INTO projectile VALUES(1,'a',10.0,0),(2,'B',11.5,0);")]     // case
    public void AnyDifferenceInTheSyncedTables_ChangesIt(string rows)
    {
        string baseline = Fingerprint(Schema + "INSERT INTO projectile VALUES(1,'A',10.0,0),(2,'B',11.5,0);");
        Assert.NotEqual(baseline, Fingerprint(Schema + rows));
    }

    [Fact]
    public void AnAbsentTable_DiffersFromAnEmptyOne()
    {
        Assert.NotEqual(
            Fingerprint("CREATE TABLE projectile(id INTEGER PRIMARY KEY, pname TEXT, gmass FLOAT, geloescht INTEGER);"),
            Fingerprint(Schema));
    }
}
