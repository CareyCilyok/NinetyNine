using Bunit;
using NinetyNine.Model;
using NinetyNine.Web.Components.Pages.Races;
using static NinetyNine.Model.TableEvent;

namespace NinetyNine.Web.Tests.Components;

/// <summary>The straight pool buttons, and what each one records.</summary>
public class RunEntryTests : BunitContext
{
    private readonly List<TableEvent[]> _sent = [];

    private IRenderedComponent<RunEntry> Show(int? needs = 100, bool alone = false, params TableEvent[] events)
    {
        var setup = new RackSetup { Discipline = GameDiscipline.StraightPool, Seats = alone ? 1 : 2 };
        return Render<RunEntry>(p => p
            .Add(x => x.State, RackEngine.Replay(setup, events).State)
            .Add(x => x.Needs, needs)
            .Add(x => x.Alone, alone)
            .Add(x => x.ThreeFouls, !alone)
            .Add(x => x.OnRecord, e => _sent.Add(e)));
    }

    private static string Big(IRenderedComponent<RunEntry> cut) => cut.Find(".nn-play__finish").TextContent.Trim();

    private static IEnumerable<string> Row(IRenderedComponent<RunEntry> cut) =>
        cut.FindAll(".nn-run__row button").Select(b => b.TextContent.Trim());

    private static void Tap(IRenderedComponent<RunEntry> cut, int balls) => cut.FindAll(".nn-run__count")[balls - 1].Click();

    [Fact]
    public void OneTapSaysHowMany_AndTheNextHowTheInningEnded()
    {
        var cut = Show(events: [BreakCount(0)]);
        Big(cut).Should().Be("Missed");
        Tap(cut, 8);
        Big(cut).Should().Be("Made 8, still shooting");
        cut.FindAll(".nn-run__count--made").Should().HaveCount(8);

        cut.FindAll(".nn-run__row button").Single(b => b.TextContent.Contains("then missed")).Click();
        _sent.Should().ContainSingle().Which.Select(e => (e.Kind, e.Count)).Should()
            .Equal((TableEventKind.Balls, 8), (TableEventKind.Miss, 0));
        Big(cut).Should().Be("Missed", "the count starts again");

        Tap(cut, 8);
        Tap(cut, 8);
        Big(cut).Should().Be("Missed", "a second tap takes it back");
    }

    [Fact]
    public void ItSaysWhenToRackAgain_AndWhenTheGameIsWon()
    {
        var cut = Show(events: [BreakCount(0)]);
        Tap(cut, 14);
        Big(cut).Should().Be("Made 14, rack again");
        cut.FindAll(".nn-run__count").Should().HaveCount(14, "the fifteenth stays up to break the next rack");

        // The one time it doesn't: the last two on one shot.
        Row(cut).Should().Equal("The last ball fell too (15), rack all 15");
        cut.Find(".nn-run__row button").Click();
        _sent.Should().ContainSingle().Which.Select(e => (e.Kind, e.Count)).Should().Equal((TableEventKind.Balls, 15));

        var close = Show(needs: 5, events: [BreakCount(0)]);
        Tap(close, 5);
        Big(close).Should().Be("Made 5, and the game");
        Row(close).Should().BeEmpty();
    }

    [Fact]
    public void BallsThatAreDown_CannotBeMadeAgain()
    {
        var cut = Show(events: [BreakCount(0), PocketedCount(11)]);
        cut.FindAll(".nn-run__count").Count(b => !b.HasAttribute("disabled")).Should().Be(3, "four are up and one stays");
    }

    [Fact]
    public void FoulsSayWhatTheyCost()
    {
        Row(Show()).Should().Equal("Scratched (−1)", "Breaking foul (−2)");
        Row(Show(events: [BreakCount(0)])).Should().Equal("Safety", "Fouled (−1)", "Scratched (−1)");
        Row(Show(events: [BreakCount(0), Fouled(), Safe(), Fouled(), Safe()]))
            .Should().Equal("Safety", "Fouled (third, −16)", "Scratched (third, −16)");
        Row(Show(alone: true, events: [BreakCount(0)])).Should().Equal("Rack again", "Fouled (−1)", "Scratched (−1)");
    }
}
