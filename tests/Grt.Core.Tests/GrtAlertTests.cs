// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

public class GrtAlertTests
{
    [Fact]
    public void Parse_SplitsTitleMessageInfoAndButton()
    {
        var a = GrtAlert.Parse("[1][Neustart notwendig][Sprache erfolgreich geändert auf:|{lang}][GRT muss neugestartet werden.][  &OK  ][][]");
        Assert.NotNull(a);
        Assert.Equal("Neustart notwendig", a.Title);
        Assert.Equal("Sprache erfolgreich geändert auf:\n{lang}", a.Message);
        Assert.Equal("GRT muss neugestartet werden.", a.Info);
        Assert.Equal("OK", a.Button);
    }

    [Fact]
    public void Parse_SpacesBetweenSegments_AsInItalian()
    {
        var a = GrtAlert.Parse("[1] [Riavvio necessario] [Lingua modificata con successo in: | {lang}] [Riavvia GRT.] [&OK] [] []");
        Assert.NotNull(a);
        Assert.Equal("Riavvio necessario", a.Title);
        Assert.Equal("Lingua modificata con successo in:\n{lang}", a.Message);
        Assert.Equal("OK", a.Button);
    }

    [Fact]
    public void Parse_Buttons_AreTheNonEmptyOnesInOrder()
    {
        var a = GrtAlert.Parse("[4][Content changed][You have made changes. A new search|resets the possibility for the \"Undo\" function.][Do you want to continue?][     &Yes     ][    &Back    ][]")!;
        Assert.Equal(["Yes", "Back"], a.Buttons);
        Assert.Equal("Yes", a.Button);
        Assert.Equal(["OK"], GrtAlert.Parse("[1][t][m][][&OK][][]")!.Buttons);
    }

    [Theory]
    [InlineData("Caliber")]
    [InlineData("[1][only a title]")]
    [InlineData("")]
    public void Parse_NotAnAlert_IsNull(string text) => Assert.Null(GrtAlert.Parse(text));

    [Fact]
    public void Text_IsMessageThenInfo() =>
        Assert.Equal("a\nb\n\nc", new GrtAlert("t", "a\nb", "c", "OK").Text);
}
