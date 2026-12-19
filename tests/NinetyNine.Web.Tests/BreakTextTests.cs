using NinetyNine.Model;
using NinetyNine.Services.Models;
using NinetyNine.Web.Services;

namespace NinetyNine.Web.Tests;

public class BreakTextTests
{
    private static BreakRecord Record(GameDiscipline game, int breaks, int made, double? before = null,
        BreakOutcomeRate? afterMade = null, BreakOutcomeRate? afterOther = null) =>
        new(game, TableSize.NineFoot, false, breaks, made, breaks - made, 0, 1.2, before,
            afterMade ?? new(0, 0), afterOther ?? new(0, 0));

    [Fact]
    public void AFewBreaks_AreACount_NotAPercentage()
    {
        BreakText.Share(7, 12).Should().Be("7 of 12");
        BreakText.Share(58, 100).Should().Be("58%");
        BreakText.Breaks(1).Should().Be("1 break");
        BreakText.Breaks(12).Should().Be("12 breaks");
        BreakText.Breaks(100).Should().Be("The last 100 breaks");
    }

    [Fact]
    public void WhatFollowed_IsSaidForTheGame_AndOnlyWithEnoughOnBothSides()
    {
        BreakText.After(Record(GameDiscipline.NineBall, 30, 20, null, new(20, 0.6), new(10, 0.3)))
            .Should().Be("After making a ball you won 60% of the games. After other breaks, 30%.");
        BreakText.After(Record(GameDiscipline.Standard99, 30, 20, null, new(20, 0.5), new(10, 0.4)))
            .Should().Be("After making a ball you ran 50% of the balls left. After other breaks, 40%.");
        BreakText.After(Record(GameDiscipline.NineBall, 30, 26, null, new(26, 0.6), new(4, 0))).Should().BeNull();
    }

    [Fact]
    public void TheTrend_WaitsForAnotherHundred()
    {
        BreakText.Trend(Record(GameDiscipline.NineBall, 100, 58)).Should().BeNull();
        BreakText.Trend(Record(GameDiscipline.NineBall, 100, 58, 0.52)).Should().Be("Up from 52% over the 100 before");
        BreakText.Trend(Record(GameDiscipline.NineBall, 100, 50, 0.52)).Should().Be("Down from 52% over the 100 before");
        BreakText.Trend(Record(GameDiscipline.NineBall, 100, 52, 0.52)).Should().Be("Same as 52% over the 100 before");
    }
}
