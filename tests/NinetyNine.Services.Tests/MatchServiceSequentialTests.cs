using NinetyNine.Model;
using NinetyNine.Services;

namespace NinetyNine.Services.Tests;

/// <summary>
/// Round-scoring tests for <see cref="MatchRotation.Sequential"/> head-to-head
/// matches.
///
/// <para>
/// These cover a real defect. <c>OnGameCompletedAsync</c> used to tally wins as
/// <c>wins[game.PlayerId]++</c> for every completed game — but a
/// <see cref="Game"/> in NinetyNine is one player's own nine frames and its
/// <see cref="Game.PlayerId"/> is the player who SHOT it, not the player who
/// won. Because breaks strictly alternate, that counted turns taken, so a
/// race-to-N always resolved in favour of whoever broke first no matter what
/// the scores were. The Sequential path had no creation UI, so no user ever
/// reached it.
/// </para>
///
/// <para>
/// A round is now a PAIR of games — one nine-frame run each — decided by the
/// higher total. These tests are pure; no Mongo container required.
/// </para>
/// </summary>
public class MatchServiceSequentialTests
{
    private static readonly Guid Alice = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Bob = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static Match TwoPlayerMatch(MatchFormat format = MatchFormat.RaceTo, int target = 3) =>
        new()
        {
            Rotation = MatchRotation.Sequential,
            Format = format,
            Target = target,
            PlayerIds = [Alice, Bob],
            Status = MatchStatus.InProgress,
        };

    /// <summary>A completed game owned by <paramref name="playerId"/> scoring <paramref name="total"/>.</summary>
    private static Game CompletedGame(Guid playerId, int total) => new()
    {
        PlayerId = playerId,
        GameState = GameState.Completed,
        Frames = BuildFramesTotalling(total),
    };

    private static Game InProgressGame(Guid playerId) => new()
    {
        PlayerId = playerId,
        GameState = GameState.InProgress,
    };

    /// <summary>
    /// Builds nine valid frames summing to <paramref name="total"/>.
    /// Each frame holds at most 11 (BreakBonus 1 + BallCount 10), so any
    /// total up to 99 is representable.
    /// </summary>
    private static List<Frame> BuildFramesTotalling(int total)
    {
        var frames = new List<Frame>(9);
        var remaining = total;
        var running = 0;

        for (int n = 1; n <= 9; n++)
        {
            var take = Math.Min(10, Math.Max(0, remaining));
            remaining -= take;
            running += take;

            frames.Add(new Frame
            {
                FrameNumber = n,
                BreakBonus = 0,
                BallCount = take,
                RunningTotal = running,
                IsCompleted = true,
                IsActive = false,
            });
        }

        return frames;
    }

    // ─── The core defect ──────────────────────────────────────────────────────

    [Fact]
    public void Tally_AwardsRoundToHigherScore_NotToWhoeverShotIt()
    {
        var match = TwoPlayerMatch();

        // One round: Alice broke and scored 40, Bob answered with 70.
        var gamesInOrder = new List<Game>
        {
            CompletedGame(Alice, 40),
            CompletedGame(Bob, 70),
        };

        var wins = MatchService.TallySequentialWins(match, gamesInOrder);

        wins[Bob].Should().Be(1, "Bob outscored Alice 70 to 40");
        wins[Alice].Should().Be(0,
            "shooting the first game of a round is not winning it");
    }

    [Fact]
    public void Tally_DoesNotFavourTheFirstBreaker()
    {
        // The regression this whole class exists for: with the old tally, five
        // completed games owned by Alice read as five wins, so Alice took a
        // race to 3 having lost every single round.
        var match = TwoPlayerMatch(MatchFormat.RaceTo, target: 3);

        var gamesInOrder = new List<Game>
        {
            CompletedGame(Alice, 10), CompletedGame(Bob, 90),   // Bob
            CompletedGame(Alice, 20), CompletedGame(Bob, 80),   // Bob
            CompletedGame(Alice, 30), CompletedGame(Bob, 70),   // Bob
        };

        var wins = MatchService.TallySequentialWins(match, gamesInOrder);

        wins[Bob].Should().Be(3, "Bob won every round on score");
        wins[Alice].Should().Be(0,
            "Alice broke first in every round and won none of them");
    }

    // ─── Round completeness ───────────────────────────────────────────────────

    [Fact]
    public void Tally_IgnoresRoundWhoseSecondGameIsStillInProgress()
    {
        var match = TwoPlayerMatch();

        var gamesInOrder = new List<Game>
        {
            CompletedGame(Alice, 55),
            InProgressGame(Bob),
        };

        var wins = MatchService.TallySequentialWins(match, gamesInOrder);

        wins[Alice].Should().Be(0);
        wins[Bob].Should().Be(0);
    }

    [Fact]
    public void Tally_IgnoresTrailingUnpairedGame()
    {
        var match = TwoPlayerMatch();

        var gamesInOrder = new List<Game>
        {
            CompletedGame(Alice, 40), CompletedGame(Bob, 30),   // Alice
            CompletedGame(Alice, 99),                            // no answer yet
        };

        var wins = MatchService.TallySequentialWins(match, gamesInOrder);

        wins[Alice].Should().Be(1, "only the first round is decided");
        wins[Bob].Should().Be(0);
    }

    [Fact]
    public void Tally_TiedRound_IsAPush_AndBanksForNeither()
    {
        var match = TwoPlayerMatch();

        var gamesInOrder = new List<Game>
        {
            CompletedGame(Alice, 62), CompletedGame(Bob, 62),
        };

        var wins = MatchService.TallySequentialWins(match, gamesInOrder);

        wins[Alice].Should().Be(0);
        wins[Bob].Should().Be(0);
    }

    [Fact]
    public void Tally_PushDoesNotBlockLaterRounds()
    {
        var match = TwoPlayerMatch();

        var gamesInOrder = new List<Game>
        {
            CompletedGame(Alice, 62), CompletedGame(Bob, 62),   // push
            CompletedGame(Alice, 71), CompletedGame(Bob, 44),   // Alice
        };

        var wins = MatchService.TallySequentialWins(match, gamesInOrder);

        wins[Alice].Should().Be(1);
        wins[Bob].Should().Be(0);
    }

    // ─── Shape ────────────────────────────────────────────────────────────────

    [Fact]
    public void Tally_NoGames_ReturnsZeroForEveryPlayer()
    {
        var match = TwoPlayerMatch();

        var wins = MatchService.TallySequentialWins(match, []);

        wins.Should().HaveCount(2);
        wins[Alice].Should().Be(0);
        wins[Bob].Should().Be(0);
    }

    [Fact]
    public void Tally_KeysEveryMatchPlayer_EvenWithNoDecidedRounds()
    {
        var match = TwoPlayerMatch();

        var wins = MatchService.TallySequentialWins(match, [InProgressGame(Alice)]);

        wins.Keys.Should().BeEquivalentTo([Alice, Bob],
            "the scoreboard renders a row per player and must not miss a key");
    }

    [Fact]
    public void Tally_MixedResults_CountsEachRoundIndependently()
    {
        var match = TwoPlayerMatch(MatchFormat.RaceTo, target: 4);

        var gamesInOrder = new List<Game>
        {
            CompletedGame(Alice, 80), CompletedGame(Bob, 20),   // Alice
            CompletedGame(Bob, 90),   CompletedGame(Alice, 10), // Bob (Bob broke)
            CompletedGame(Alice, 55), CompletedGame(Bob, 54),   // Alice
        };

        var wins = MatchService.TallySequentialWins(match, gamesInOrder);

        wins[Alice].Should().Be(2);
        wins[Bob].Should().Be(1);
    }
}
