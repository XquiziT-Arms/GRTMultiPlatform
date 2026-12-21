// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.DbCodec;

public class GrtKeyTests
{
    [Fact]
    public void TakesTheFirst16Latin1Bytes()
    {
        byte[] key = GrtKey.Derive("0123456789abcdefXYZ");
        Assert.Equal("30313233343536373839616263646566", Convert.ToHexString(key).ToLowerInvariant());
    }

    [Fact]
    public void RepeatsShortPassphraseCyclically()
    {
        // "AB" -> A B A B ... for 16 bytes
        byte[] key = GrtKey.Derive("AB");
        Assert.Equal("41424142414241424142414241424142", Convert.ToHexString(key).ToLowerInvariant());
    }

    [Fact]
    public void Unpack_ReversesThenXorsEachPairWithTheSalt()
    {
        // "AB" with mask 10 20: pairs (41^10^A5, 10), (42^20^B2, 20), reversed
        Assert.Equal("AB"u8.ToArray(), GrtKey.Unpack([0x20, 0xD0, 0x10, 0xF4]));
    }

    [Fact]
    public void CompiledPassphrase_IsTheSecretFile()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Grt.sln"))) dir = dir.Parent;
        // the same file the build reads (GrtSecret.targets): GrtDbSecretFile if set, else the repo root's
        var file = Environment.GetEnvironmentVariable("GrtDbSecretFile")
                   ?? (dir is null ? null : Path.Combine(dir.FullName, "grt-db.secret"));
        if (file is null || !File.Exists(file))
        {
            Assert.False(GrtKey.HasGrtPassphrase);   // a build without the file has none
            return;
        }
        Assert.True(GrtKey.HasGrtPassphrase);
        // Bool compare, not Assert.Equal: a failure must not print the passphrase into test output or .trx files.
        Assert.True(string.Equals(File.ReadAllText(file, System.Text.Encoding.Latin1).TrimEnd('\r', '\n'),
                                  GrtKey.DefaultPassphrase, StringComparison.Ordinal),
                    "compiled passphrase does not match grt-db.secret");
    }
}
