// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Delta;

public class ManifestTests
{
    [Theory]
    [InlineData(5, 3)]
    [InlineData(4, 4)]
    [InlineData(null, 0)]
    [InlineData(-1, 2)]
    public void CheckVersionsRefusesAnOrderNoUpdaterAccepts(int? from, int to) =>
        Assert.Throws<ArgumentException>(() => Manifest.CheckVersions(from, to));

    [Theory]
    [InlineData(null, 1)]
    [InlineData(0, 1)]
    [InlineData(3, 4)]
    public void CheckVersionsAcceptsAForwardStep(int? from, int to) => Manifest.CheckVersions(from, to);

    // BaseSha256 is optional both ways. A manifest written before it existed still reads (the new Updater
    // takes old packages), and a manifest with it plus a field this build does not know reads too: unknown
    // properties are skipped, the same options an older version reads with, so an old Updater takes new packages.
    [Fact]
    public void AManifestWithoutTheBaseFingerprint_Reads()
    {
        var m = ReadManifest("""
            {"PackageFormatVersion":1,"FromVersion":null,"ToVersion":1,"SchemaVersion":1,
             "CreatedUtc":"2026-11-01T00:00:00+00:00","PayloadSha256":"AB","Tables":{}}
            """);
        Assert.Null(m.FromVersion);
        Assert.Null(m.BaseSha256);
    }

    [Fact]
    public void AManifestWithFieldsThisBuildDoesNotKnow_Reads()
    {
        var m = ReadManifest("""
            {"PackageFormatVersion":1,"FromVersion":0,"ToVersion":1,"SchemaVersion":1,
             "CreatedUtc":"2026-11-01T00:00:00+00:00","PayloadSha256":"AB","Tables":{},
             "BaseSha256":"CD","SomethingLater":{"x":1}}
            """);
        Assert.Equal(0, m.FromVersion);
        Assert.Equal("CD", m.BaseSha256);
    }

    static Manifest ReadManifest(string json) =>
        GrtUpdPackage.Read(GrtUpdPackage.Write(System.Text.Encoding.UTF8.GetBytes(json), [1], new byte[GrtUpdPackage.SignatureBytes]))
            .Manifest;
}
