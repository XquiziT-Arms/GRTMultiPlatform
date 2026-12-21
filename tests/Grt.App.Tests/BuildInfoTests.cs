// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Reflection;
using Xunit;

namespace Grt.App.Tests;

public class BuildInfoTests
{
    [Theory]
    [InlineData("0.1.0+03777d2d45e026bcc6bde084ec93ea4900356269", "57", "0.1.0 build 57 (03777d2)")]
    [InlineData("0.1.0+03777d2d45e026bcc6bde084ec93ea4900356269", null, "0.1.0 (03777d2)")]
    [InlineData("0.1.0", "57", "0.1.0 build 57")]
    [InlineData("0.1.0", "", "0.1.0")]
    [InlineData(null, null, "?")]
    public void Describe_ShowsVersionBuildAndCommit(string? informational, string? build, string expected) =>
        Assert.Equal(expected, BuildInfo.Describe(informational, build));

    /// <summary>The plain version, as update.info's is compared to it.</summary>
    [Theory]
    [InlineData("0.1.47+03777d2d45e026bcc6bde084ec93ea4900356269", "0.1.47")]
    [InlineData("0.1.47", "0.1.47")]
    [InlineData(null, "?")]
    public void VersionOf_IsTheVersionWithoutTheCommit(string? informational, string expected) =>
        Assert.Equal(expected, BuildInfo.VersionOf(informational));

    [Fact]
    public void Version_ThisBuild_IsNumbers() => Assert.Matches(@"^\d+\.\d+\.\d+$", BuildInfo.Version);

    /// <summary>The test build comes from this git checkout, so it carries a real build number and commit.</summary>
    [SampleFact]
    public void Text_ThisBuild_HasBuildNumberAndCommit() =>
        Assert.Matches(@"^\d+\.\d+\.\d+ build \d+ \([0-9a-f]{7}\)$", BuildInfo.Text);

    [Fact]
    public void WindowTitle_IsAppNameAndBuild() => Assert.Equal("GRTMultiPlatform " + BuildInfo.Text, BuildInfo.WindowTitle);

    /// <summary>Windows shows these as the exe's file properties (Directory.Build.props, Grt.App.csproj).</summary>
    [Fact]
    public void Assembly_CarriesCopyrightCompanyAndProduct()
    {
        var a = typeof(BuildInfo).Assembly;
        Assert.Equal("Copyright © 2026 XquiziT Arms", a.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright);
        Assert.Equal("XquiziT Arms", a.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company);
        Assert.Equal("GRTMultiPlatform", a.GetCustomAttribute<AssemblyProductAttribute>()?.Product);
        Assert.Equal("Copyright © 2026 XquiziT Arms", typeof(Grt.Core.Workspace).Assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright);
    }
}
