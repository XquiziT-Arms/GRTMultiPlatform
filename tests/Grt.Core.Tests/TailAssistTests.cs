// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

public class TailAssistTests
{
    [Theory]
    [InlineData(2, 7.2, 5.8, TailCard.Boattail)]
    [InlineData(2, 0, 0, TailCard.Boattail)]
    [InlineData(1, 5.0, 4.0, TailCard.Hollowbase)]
    [InlineData(1, 5.0, 0, TailCard.HollowbaseRound)]
    [InlineData(1, 0, 4.0, TailCard.HollowbaseRound)]
    [InlineData(1, 0, 0, TailCard.Hollowbase)]
    [InlineData(0, 5.0, 4.0, TailCard.Flatbase)]
    [InlineData(5, 5.0, 4.0, TailCard.Flatbase)]
    [InlineData(-1, 0, 0, TailCard.Flatbase)]
    public void CardFor_IsGrtsOpeningRule(int code, double a, double b, TailCard expected) =>
        Assert.Equal(expected, TailAssist.CardFor(code, a, b));

    [Fact]
    public void Values_AreWhatGrtSaves()
    {
        Assert.Equal(new TailValues(0, 0, 0, 0), TailAssist.Values(TailCard.Flatbase, 6.2, 7.2, 5.8));
        Assert.Equal(new TailValues(1, 6.2, 7.2, 5.8), TailAssist.Values(TailCard.Hollowbase, 6.2, 7.2, 5.8));
        Assert.Equal(new TailValues(1, 6.2, 7.2, 0), TailAssist.Values(TailCard.HollowbaseRound, 6.2, 7.2, 5.8));
        Assert.Equal(new TailValues(2, 6.2, 7.2, 5.8), TailAssist.Values(TailCard.Boattail, 6.2, 7.2, 5.8));
    }

    [Theory]
    [InlineData(TailCard.Flatbase, false, false, false)]
    [InlineData(TailCard.Hollowbase, true, true, true)]
    [InlineData(TailCard.HollowbaseRound, true, true, false)]
    [InlineData(TailCard.Boattail, true, true, true)]
    public void Uses_ArePerCard(TailCard card, bool l, bool a, bool b)
    {
        Assert.Equal(l, TailAssist.UsesL(card));
        Assert.Equal(a, TailAssist.UsesA(card));
        Assert.Equal(b, TailAssist.UsesB(card));
    }
}
