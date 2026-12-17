using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using NinetyNine.Model;
using static NinetyNine.Model.TableEvent;
using SessionOptions = NinetyNine.Model.SessionOptions;

namespace NinetyNine.Services.SeedData;

/// <summary>One side of a mock race: an account, a guest, or the ghost.</summary>
internal sealed record MockSeat(
    string? Player = null, string? Guest = null, int? Target = null, int? RackTarget = null,
    int OnTheWire = 0, bool HasTheBreaks = false, int[]? Spot = null);

/// <summary>A race for the Development seed. What happened in it is played out by <see cref="MockRaces"/>.</summary>
/// <param name="Key">Names the race for good: its id and its shots come from it.</param>
internal sealed record MockRaceTemplate(
    string Key, GameDiscipline Game, TableSize Table, string? Venue, int DaysAgo, MockSeat[] Seats)
{
    public SessionFormat Format { get; init; }
    public SessionOptions? Options { get; init; }
    public string? Note { get; init; }
    public int FirstBreakingSeat { get; init; }

    /// <summary>Leaves the race unfinished, part way through the rack after this many.</summary>
    public int? UnfinishedAfterRacks { get; init; }

    /// <summary>Straight pool practice: the player stops after this many innings.</summary>
    public int? StopAfterInnings { get; init; }

    public static MockSeat Ghost { get; } = new();
}

/// <summary>A mock race as it would be stored.</summary>
internal sealed record MockRace(MockRaceTemplate Template, PlaySession Session, IReadOnlyList<Rack> Racks);

/// <summary>
/// The mock races. Each is played out shot by shot through
/// <see cref="RackEngine"/>, so none can break a rule, and from a seed made of
/// its key, so it is the same race every time.
///
/// <para>
/// Every race has a mock account in it. That is what lets <c>--prune</c> find
/// it, also when a test player such as carey is on the other side. The mock
/// pros carry real people's names, so no result is made up for them.
/// </para>
/// </summary>
internal static class MockRaces
{
    private const string Bumpers = "Bumpers Billiards of Huntsville";
    private const string Steves = "Steve's Cue and Grill";
    private const string IronCity = "Iron City Billiards";

    public static readonly MockRaceTemplate[] Templates =
    [
        new("nine-ball-race", GameDiscipline.NineBall, TableSize.NineFoot, Bumpers, 2,
            [new("carey", Target: 5), new("b_doug", Target: 5)]),
        new("nine-ball-ghost", GameDiscipline.NineBall, TableSize.SevenFoot, null, 4,
            [new("a_sarah", Target: 7), MockRaceTemplate.Ghost with { Target = 7 }]),
        new("nine-ball-spot", GameDiscipline.NineBall, TableSize.NineFoot, IronCity, 9,
            [new("ap_dom", Target: 5), new("c_marie", Target: 5, OnTheWire: 1, HasTheBreaks: true, Spot: [7, 8])])
            { Note = "Rack your own" },
        new("ten-ball-race", GameDiscipline.TenBall, TableSize.NineFoot, IronCity, 6,
            [new("a_mike", Target: 4), new("ap_riley", Target: 5)])
            { Options = new SessionOptions { WinnerBreaks = true } },
        new("nine-ball-ahead", GameDiscipline.NineBall, TableSize.NineFoot, Steves, 13,
            [new("bp_kevin", Target: 3), new("bp_dale", Target: 3)]) { Format = SessionFormat.Ahead },
        new("eight-ball-race", GameDiscipline.EightBall, TableSize.SevenFoot, Steves, 3,
            [new("tom", Target: 3), new("c_jason", Target: 3)]),
        new("eight-ball-guest", GameDiscipline.EightBall, TableSize.EightFoot, null, 17,
            [new("c_ricky", Target: 3), new(Guest: "Walt", Target: 3)]) { FirstBreakingSeat = 1 },
        new("one-pocket-race", GameDiscipline.OnePocket, TableSize.NineFoot, Bumpers, 8,
            [new("a_jorge", Target: 2, RackTarget: 9), new("b_marco", Target: 2, RackTarget: 7)]),
        new("nine-ball-banks", GameDiscipline.NineBallBanks, TableSize.NineFoot, Bumpers, 11,
            [new("bp_anh", Target: 3), new("bp_sam", Target: 3)])
            { Options = new SessionOptions { OwedBallsCancel = true, OwedBallsLose = 5 } },
        new("full-rack-banks", GameDiscipline.BankPool, TableSize.NineFoot, null, 21,
            [new("a_quentin", Target: 2), new("elite_trent", Target: 2)]),
        new("straight-pool-game", GameDiscipline.StraightPool, TableSize.NineFoot, IronCity, 5,
            [new("carey", Target: 60), new("ap_riley", Target: 75)]),
        new("straight-pool-practice", GameDiscipline.StraightPool, TableSize.NineFoot, null, 7,
            [new("b_kaitlyn")])
            { StopAfterInnings = 8, Options = new SessionOptions { ThreeFouls = false } },
        new("rotation-race", GameDiscipline.Rotation, TableSize.NineFoot, Bumpers, 10,
            [new("george", Target: 3), new("bp_kevin", Target: 3, RackTarget: 50)]),
        new("american-rotation-game", GameDiscipline.AmericanRotation, TableSize.EightFoot, Steves, 14,
            [new("george", Target: 50), new("b_priya", Target: 40)]),
        new("nine-ball-unfinished", GameDiscipline.NineBall, TableSize.SevenFoot, Steves, 1,
            [new("george", Target: 5), new("bp_dale", Target: 5)]) { UnfinishedAfterRacks = 3 },
    ];

    /// <summary>How well a seat shoots, where nobody's rating is known.</summary>
    private const int UsualFargo = 520;

    /// <summary>Far more than any race here needs. Reaching it means a template never ends.</summary>
    private const int MostEvents = 5000;

    /// <summary>The same race always has the same id, so the seed can tell whether it is there.</summary>
    public static Guid IdOf(string key) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"ninetynine mock race: {key}")).AsSpan(0, 16));

    /// <summary>Plays a race out.</summary>
    /// <param name="template">The race.</param>
    /// <param name="playerId">The account behind a display name.</param>
    /// <param name="venueId">Where it was played, if that is on record.</param>
    /// <param name="now">What <see cref="MockRaceTemplate.DaysAgo"/> counts back from.</param>
    public static MockRace Play(MockRaceTemplate template, Func<string, Guid> playerId, Guid? venueId, DateTime now)
    {
        var rules = RuleSet.For(template.Game);
        var rng = new Random(BinaryPrimitives.ReadInt32LittleEndian(
            SHA256.HashData(Encoding.UTF8.GetBytes(template.Key))));
        var clock = now.AddDays(-template.DaysAgo);

        var session = new PlaySession
        {
            SessionId = IdOf(template.Key),
            VenueId = venueId,
            Table = new TableSpec { Size = template.Table },
            Options = template.Options ?? rules.DefaultOptions,
            Format = template.Format,
            HandicapNote = template.Note,
            StartedAt = clock,
            Seats = [.. template.Seats.Select(s => new Seat
            {
                Players = s.Player is not null ? [new SeatPlayer { PlayerId = playerId(s.Player) }]
                    : s.Guest is not null ? [new SeatPlayer { GuestName = s.Guest }] : [],
                IsGhost = s.Player is null && s.Guest is null,
                Target = s.Target,
                RackTarget = s.RackTarget,
                StartingScore = s.OnTheWire,
                HasTheBreaks = s.HasTheBreaks,
                Spot = s.Spot is null ? null : new SpotBalls { Balls = [.. s.Spot] },
            })],
            Parts = [new SessionPart { Discipline = template.Game, FirstBreakingSeat = template.FirstBreakingSeat }],
        };
        if (session.Validate() is { } problem)
            throw new InvalidOperationException($"Mock race '{template.Key}': {problem.Message}");

        var skill = template.Seats.Select(s => ChanceToPocket(template.Game, s.Player)).ToArray();
        var racks = new List<Rack>();
        var part = session.Parts[0];
        var events = 0;

        while (true)
        {
            var score = SessionScorer.Score(session, part, racks);
            if (score.WinningSeat is not null || racks.LastOrDefault()?.EndReason == RackEndReason.Stopped)
            {
                session.Status = SessionStatus.Completed;
                session.HasHadResult = true;
                session.WinningSeat = score.WinningSeat;
                session.CompletedAt = racks[^1].CompletedAt;
                break;
            }

            var setup = SessionScorer.SetupFor(session, part, score.NextRackNumber, racks);
            var rack = new Rack
            {
                SessionId = session.SessionId,
                PartKey = part.Key,
                RackNumber = score.NextRackNumber,
                Discipline = template.Game,
                BreakingSeat = score.NextBreakingSeat,
                StartedAt = clock,
            };
            var last = template.UnfinishedAfterRacks == racks.Count;
            racks.Add(rack);

            var state = RackEngine.Replay(setup, []).State;
            while (!state.IsOver && !(last && state.Turns.Count(t => t.IsComplete) >= 2))
            {
                var stop = template.StopAfterInnings <= state.Turns.Count(t => t.IsComplete && !t.IsBreak);
                foreach (var e in stop ? [Stopped()] : Next(setup, state, skill, rng))
                {
                    clock = clock.AddSeconds(rng.Next(25, 120));
                    var replay = RackEngine.Record(rack, setup, e with { At = clock });
                    if (replay.Problem is { } refused || ++events > MostEvents)
                        throw new InvalidOperationException($"Mock race '{template.Key}' cannot be played.");
                    state = replay.State;
                    if (state.IsOver) break; // The balls won it, so the miss after them never happened.
                }
            }

            if (last) break;
            clock = clock.AddMinutes(1);
        }

        return new MockRace(template, session, racks);
    }

    /// <summary>The chance of making the next ball. Banks and One Pocket go in far less often.</summary>
    private static double ChanceToPocket(GameDiscipline game, string? player)
    {
        var fargo = MockDataTemplates.Amateurs.FirstOrDefault(a => a.DisplayName == player)?.FargoRating ?? UsualFargo;
        var open = Math.Clamp(0.45 + (fargo - 300) / 1000.0, 0.45, 0.92);
        return RuleSet.For(game).NumbersMatter ? open
            : game == GameDiscipline.StraightPool ? Math.Min(0.93, open + 0.1)
            : open * 0.6;
    }

    /// <summary>What happens next at the table: a break, a choice, or a visit.</summary>
    private static IEnumerable<TableEvent> Next(RackSetup setup, RackState state, double[] skill, Random rng)
    {
        if (state.Phase == RackPhase.Choosing) return [Chose(state.Choices[0])];

        var rules = RuleSet.For(setup.Discipline);
        if (state.Phase == RackPhase.Break) return [Break(setup, rules, rng)];

        var run = 0;
        while (run < 60 && rng.NextDouble() < skill[state.SeatToAct]) run++;
        return rules.NumbersMatter ? Visit(setup, state, run, rng) : CountedVisit(setup, state, run, rng);
    }

    private static TableEvent Break(RackSetup setup, RuleSet rules, Random rng)
    {
        // Nobody breaks these open: the break is a safety.
        if (setup.Discipline is GameDiscipline.OnePocket or GameDiscipline.StraightPool) return BreakCount(0);
        if (!rules.NumbersMatter) return BreakCount(rng.Next(0, 2));

        if (rng.NextDouble() < 0.07) return BreakShot(BreakOutcome.Scratch);

        // Never the ball that wins or ends the rack: those have rules of their own.
        var money = setup.Discipline == GameDiscipline.EightBall ? 8 : rules.BallsRacked;
        var spots = setup.Spots.OfType<SpotBalls>().SelectMany(s => s.Balls);
        var open = Enumerable.Range(1, rules.BallsRacked).Where(b => b != money).Except(spots).ToArray();
        rng.Shuffle(open);
        return BreakShot(BreakOutcome.Legal, open[..rng.Next(0, 3)]);
    }

    private static IEnumerable<TableEvent> Visit(RackSetup setup, RackState state, int run, Random rng)
    {
        var needed = setup.Discipline == GameDiscipline.EightBall
            ? EightBallOrder(state, rng)
            : [.. state.BallsOnTable];
        if (run >= needed.Count) return [RanOut()];

        var made = needed[..Math.Min(run, BallsToWin(setup, state, needed))];
        var spot = made.FindIndex(b => setup.Spots.ElementAtOrDefault(state.SeatToAct)?.Balls.Contains(b) == true);
        if (spot >= 0) return [Pocketed([.. made[..(spot + 1)]])];

        var end = setup.GhostSeat is not null ? Missed() : HowItEnds(rng);
        return made.Count == 0 ? [end] : [Pocketed([.. made]), end];
    }

    /// <summary>Where balls have values, how many of these it takes to reach the target. Otherwise all of them.</summary>
    private static int BallsToWin(RackSetup setup, RackState state, List<int> balls)
    {
        var rules = RuleSet.For(setup.Discipline);
        if (!rules.BallsHaveValues) return balls.Count;

        var seat = state.SeatToAct;
        var need = rules.DefaultRackTarget is { } usual
            ? (setup.RackTargets[seat] ?? usual) - state.Scores[seat]
            : (setup.PointTargets[seat] ?? int.MaxValue) - setup.CarriedPoints[seat] - state.Scores[seat];
        var count = 0;
        for (var sum = 0; count < balls.Count && sum < need; count++) sum += rules.BallValue(balls[count]);
        return count;
    }

    private static IEnumerable<TableEvent> CountedVisit(RackSetup setup, RackState state, int run, Random rng)
    {
        var need = RuleSet.For(setup.Discipline).DefaultRackTarget is { } usual
            ? (setup.RackTargets[state.SeatToAct] ?? usual) - state.Scores[state.SeatToAct]
            : (setup.PointTargets[state.SeatToAct] - state.Scores[state.SeatToAct]) ?? int.MaxValue;
        run = Math.Min(run, need);

        // One press covers at most what is up, less the ball that stays for the next rack.
        var made = Math.Min(run, state.CountOnTable - 1);
        if (made == 0) return [HowItEnds(rng)];
        return made < run || made == need ? [PocketedCount(made)] : [PocketedCount(made), HowItEnds(rng)];
    }

    /// <summary>The shooter's own balls and then the 8. On an open table, the group with fewer left.</summary>
    private static List<int> EightBallOrder(RackState state, Random rng)
    {
        var solids = state.BallsOnTable.Where(b => b < 8).ToArray();
        var stripes = state.BallsOnTable.Where(b => b > 8).ToArray();
        var mine = state.Groups[state.SeatToAct] switch
        {
            BallGroup.Solids => solids,
            BallGroup.Stripes => stripes,
            _ => solids.Length <= stripes.Length ? solids : stripes,
        };
        rng.Shuffle(mine);
        return [.. mine, 8];
    }

    private static TableEvent HowItEnds(Random rng) => rng.NextDouble() switch
    {
        < 0.70 => Missed(),
        < 0.88 => Safe(),
        < 0.95 => Fouled(),
        _ => Fouled(FoulKind.Scratch),
    };
}
