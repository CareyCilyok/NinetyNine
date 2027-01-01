using NinetyNine.Model;
using NinetyNine.Services;
using NinetyNine.Web.Services;

namespace NinetyNine.Web.Tests;

/// <summary>What the score footer for streaming says.</summary>
public class OverlayTextTests
{
    private static SweatView Solo(int frames, bool efren = false)
    {
        var game = new Game { PlayerId = Guid.NewGuid(), IsEfrenVariant = efren };
        game.InitializeFrames();
        for (var i = 0; i < frames; i++) game.CompleteCurrentFrame(new FrameEntry(true, [1, 2, 9], false, 1));
        return new SweatView(game.GameId, game.GameId, [new SweatCard(game.PlayerId, "carey", game)],
            game.IsCompleted ? null : game.PlayerId, null);
    }

    [Fact]
    public void AGameOf99_SaysTheFrameAndTheTotal()
    {
        var footer = OverlayText.For(new OverlayScore(Solo(3), null))!;

        footer.Title.Should().Be("99");
        footer.Status.Should().Be("Frame 4 of 9");
        footer.Sides.Should().ContainSingle().Which.Should().Be(new FooterSide("carey", "15", false, null));
    }

    [Fact]
    public void AFinishedGame_SaysFinal_AndAnEfrenGameSaysSo()
    {
        var footer = OverlayText.For(new OverlayScore(Solo(9, efren: true), null))!;

        footer.Title.Should().Be("99 · Efren");
        footer.Status.Should().Be("Final");
        footer.Sides[0].Should().Be(new FooterSide("carey", "45", false, null));
    }

    [Fact]
    public void ASet_SaysTheGameItsLengthAndTheScore()
    {
        var session = new PlaySession
        {
            Seats =
            [
                new Seat { Players = [new SeatPlayer { GuestName = "Ann" }], Target = 5 },
                new Seat { Players = [new SeatPlayer { GuestName = "Bob" }], Target = 5 },
            ],
            Parts = [new SessionPart { Discipline = GameDiscipline.NineBall }],
        };
        var view = new SessionView(session, [], new SessionScore([3, 2], null, 6, 0), null, null);

        var footer = OverlayText.For(new OverlayScore(null, new SweatRace(view, new Dictionary<Guid, string>())))!;

        footer.Title.Should().Be("9-ball · Race to 5");
        footer.Sides.Select(s => (s.Name, s.Score)).Should().Equal(("Ann", "3"), ("Bob", "2"));
    }

    [Fact]
    public void NothingOnTheTable_ShowsNothing() =>
        OverlayText.For(OverlayScore.Nothing).Should().BeNull();
}
