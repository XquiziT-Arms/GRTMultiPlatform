// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Services;
using Xunit;

namespace Grt.App.Tests;

public class SafeFileNameTests
{
    [Theory]
    [InlineData("Run 1/2", "Run 1-2")]
    [InlineData("a:b*c?d\"e<f>g|h\\i", "a-b-c-d-e-f-g-h-i")]
    [InlineData("My load [6.5 CM] v1.2", "My load [6.5 CM] v1.2")]
    [InlineData("  ", "X")]
    [InlineData("...", "X")]
    public void Of_ReplacesIllegalCharacters_KeepsTheRest(string name, string expected) =>
        Assert.Equal(expected, SafeFileName.Of(name, "X"));
}
