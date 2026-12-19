using NinetyNine.Model;
using NinetyNine.Services;
using SessionOptions = NinetyNine.Model.SessionOptions;

namespace NinetyNine.Web.Services;

/// <summary>The words the race screens use.</summary>
public static class RaceText
{
    /// <summary>The games the race screen scores.</summary>
    public static IReadOnlyList<GameDiscipline> Games { get; } =
        [GameDiscipline.NineBall, GameDiscipline.TenBall, GameDiscipline.EightBall,
            GameDiscipline.OnePocket, GameDiscipline.NineBallBanks, GameDiscipline.BankPool,
            GameDiscipline.StraightPool, GameDiscipline.Rotation, GameDiscipline.AmericanRotation];

    /// <summary>Whether points carry from rack to rack, so that no rack has a winner.</summary>
    public static bool PlaysToPoints(GameDiscipline game) => RuleSet.For(game).Scoring == SessionScoring.Points;

    /// <summary>Straight pool: one long game, told in runs.</summary>
    public static bool IsRuns(GameDiscipline game) => RuleSet.For(game).IsOneLongRack;

    /// <summary>One player at straight pool, shooting for a high run.</summary>
    public static bool IsPractice(PlaySession session) => session.Seats.Count == 1;

    /// <summary>"on 12 · high run 23" while a run lasts, otherwise "high run 23".</summary>
    public static string Run(SeatRuns runs) =>
        (runs.Now > 0 ? $"on {runs.Now} · " : "") + $"high run {runs.High}";

    /// <summary>"43 balls in 5 innings".</summary>
    public static string Innings(SeatRuns runs) =>
        $"{(runs.Balls == 1 ? "1 ball" : $"{runs.Balls} balls")} in {(runs.Innings == 1 ? "1 inning" : $"{runs.Innings} innings")}";

    /// <summary>"62–45", or "62 to -3" where a dash would hide the minus.</summary>
    public static string Score(IReadOnlyList<int> totals) =>
        string.Join(totals.Any(t => t < 0) ? " to " : "–", totals);

    public static string Game(GameDiscipline game) => DisciplineRules.For(game).DisplayName;

    public const string Ghost = "The ghost";

    /// <summary>A seat's name, given the display names of the accounts in it.</summary>
    public static string Name(Seat seat, IReadOnlyDictionary<Guid, string> accounts) => seat.IsGhost
        ? Ghost
        : string.Join(" & ", seat.Players.Select(p =>
            p.PlayerId is { } id ? accounts.GetValueOrDefault(id, "Player") : p.GuestName));

    /// <summary>Everyone playing, with their account if they have one. The ghost is nobody's picture.</summary>
    public static IEnumerable<(Guid? Id, string Name)> People(PlaySession session, IReadOnlyDictionary<Guid, string> accounts) =>
        session.Seats.SelectMany(s => s.Players).Select(p =>
            (p.PlayerId, p.PlayerId is { } id ? accounts.GetValueOrDefault(id, "Player") : p.GuestName ?? ""));

    /// <summary>What a choice is called. <paramref name="waiting"/> points go to whoever shoots next.</summary>
    public static string Choice(TableChoice choice, string other, int waiting = 0) => choice switch
    {
        TableChoice.Play when waiting > 0 => $"Take the shot, and the {Points(waiting)}",
        TableChoice.PassBack when waiting > 0 => $"Make {other} shoot, and give up the {Points(waiting)}",
        TableChoice.Play => "Play it from here",
        TableChoice.PassBack => $"Make {other} shoot",
        TableChoice.RebreakSelf => "Rack again and break",
        TableChoice.RebreakOther => $"Rack again, {other} breaks",
        TableChoice.SpotAndPlay => "Spot the 8 and play",
        TableChoice.LetStand => "Let it stand",
        _ => choice.ToString(),
    };

    public static string Points(int n) => n == 1 ? "1 point" : $"{n} points";

    /// <summary>What some balls are worth, where they have values.</summary>
    public static int Worth(GameDiscipline game, IEnumerable<int> balls) => balls.Sum(RuleSet.For(game).BallValue);

    public static string Balls(IEnumerable<int> balls) => string.Join(", ", balls);

    /// <summary>"Race to 5", "Race 7–5", "5 ahead", "Game to 100", or that it has no end.</summary>
    public static string Race(PlaySession session)
    {
        if (IsPractice(session)) return "Practice";
        var targets = session.Seats.Select(s => s.Target).ToList();
        if (targets.Any(t => t is null)) return "No limit";
        if (session.Format == SessionFormat.Ahead)
            return $"{string.Join("–", targets.Distinct().Count() == 1 ? targets.Take(1) : targets)} ahead";
        var runs = IsRuns(session.Parts[0].Discipline);
        var kind = runs ? "Game" : "Race";
        var race = targets.Distinct().Count() == 1 ? $"{kind} to {targets[0]}" : $"{kind} {string.Join("–", targets)}";
        if (runs) return race;
        return PlaysToPoints(session.Parts[0].Discipline) ? $"{race} points" : race;
    }

    /// <summary>"tom 2 up", "Even", or null where the lead does not decide it.</summary>
    public static string? Standing(SessionView view, IReadOnlyDictionary<Guid, string> accounts)
    {
        var session = view.Session;
        if (session.Format != SessionFormat.Ahead) return null;

        var scores = view.Score.Scores;
        var lead = scores[0] - scores[1];
        var text = lead == 0 ? "Even" : $"{Name(session.Seats[lead > 0 ? 0 : 1], accounts)} {Math.Abs(lead)} up";
        if (session.Status != SessionStatus.InProgress) return text;

        // Either side can be one away when they need different leads.
        for (var seat = 0; seat < 2; seat++)
            if (session.Seats[seat].Target - (seat == 0 ? lead : -lead) == 1)
                text += $" · {Name(session.Seats[seat], accounts)} needs one";
        return text;
    }

    /// <summary>"eli gets the 6 out and the breaks", or null when nobody was given anything.</summary>
    public static string? Handicap(SessionView view, IReadOnlyDictionary<Guid, string> accounts)
    {
        var given = view.Session.Seats
            .Select(seat => (seat, weight: Weight(seat, RuleSet.For(view.Part.Discipline).BallsRacked).ToList()))
            .Where(x => x.weight.Count > 0)
            .Select(x => $"{Name(x.seat, accounts)} gets {Join(x.weight)}")
            .ToList();
        return given.Count == 0 ? null : string.Join("; ", given);
    }

    /// <summary>What was given, then the players' notes on lines of their own. Empty when there is neither.</summary>
    public static string HandicapAndNotes(SessionView view, IReadOnlyDictionary<Guid, string> accounts) =>
        string.Join("\n", new[] { Handicap(view, accounts), view.Session.HandicapNote }.Where(t => !string.IsNullOrEmpty(t)));

    private static IEnumerable<string> Weight(Seat seat, int moneyBall)
    {
        if (seat.StartingScore > 0) yield return $"{seat.StartingScore} on the wire";
        if (seat.Spot is { } spot) yield return Spot(spot, moneyBall);
        if (seat.HasTheBreaks) yield return "the breaks";
    }

    private static string Join(IReadOnlyList<string> parts) =>
        parts.Count == 1 ? parts[0] : $"{string.Join(", ", parts.SkipLast(1))} and {parts[^1]}";

    /// <summary>A spot the way players say it: "the 6 out", "the 8", "the last 3".</summary>
    public static string Spot(SpotBalls spot, int moneyBall)
    {
        var parts = new List<string>();
        var balls = spot.Balls.Order().ToList();
        var unbroken = balls.Count > 1 && balls[^1] == moneyBall - 1 && balls[^1] - balls[0] == balls.Count - 1;
        if (balls.Count > 0) parts.Add(unbroken ? $"the {balls[0]} out" : $"the {Balls(balls)}");
        if (spot.Last is { } last) parts.Add($"the last {last}");
        return Join(parts);
    }

    /// <summary>The spots to offer at 9-ball and 10-ball, with what each one means. Empty for other games.</summary>
    public static IReadOnlyList<(string Label, SpotBalls Spot)> SpotsFor(GameDiscipline game)
    {
        if (game is not (GameDiscipline.NineBall or GameDiscipline.TenBall)) return [];
        var money = RuleSet.For(game).BallsRacked;
        var spots = new List<(string, SpotBalls)> { ($"The {money - 1} (wild)", new() { Balls = [money - 1] }) };
        for (var low = money - 2; low >= money - 4; low--)
        {
            var balls = Enumerable.Range(low, money - low).ToList();
            spots.Add(($"The {low} out ({Join([.. balls.Append(money).Select(b => b.ToString())])} win)", new() { Balls = balls }));
        }
        spots.Add(($"Just the {money - 2} (wild)", new() { Balls = [money - 2] }));
        spots.Add(("The last 2 (any ball wins once 2 are left)", new() { Last = 2 }));
        spots.Add(("The last 3 (any ball wins once 3 are left)", new() { Last = 3 }));
        return spots;
    }

    /// <summary>Things players agree that only they can apply, to drop into the notes.</summary>
    public static IReadOnlyList<string> NoteIdeas(GameDiscipline game)
    {
        string[] own = game switch
        {
            GameDiscipline.NineBall => ["Call 8: it wins only if it's called", "Ball in hand after the break"],
            GameDiscipline.TenBall => ["Call 9: it wins only if it's called", "Ball in hand after the break"],
            GameDiscipline.EightBall => ["Banks the 8", "Last-pocket 8", "One ball off", "Slop counts"],
            GameDiscipline.NineBallBanks or GameDiscipline.BankPool =>
                ["Kicks count", "Combos count", "Can shoot them straight in"],
            _ => [],
        };
        return [.. own, "Ball in hand once a game", "Rack your own", "No jump cues"];
    }

    /// <summary>The usual length. American Rotation is usually played to 50 or 100 points, straight pool to 100.</summary>
    public static int UsualRace(GameDiscipline game) => IsRuns(game) ? 100 : PlaysToPoints(game) ? 50 : 5;

    /// <summary>The usual length of an ahead set: shorter where one rack takes longer.</summary>
    public static int UsualLead(GameDiscipline game) => HasRackTarget(game) ? 3 : 5;

    /// <summary>What is happening at the table, in a line.</summary>
    public static string AtTheTable(SessionView view, IReadOnlyDictionary<Guid, string> accounts)
    {
        if (view.State is not { } state) return Result(view, accounts);
        var name = Name(view.Session.Seats[state.SeatToAct], accounts);
        return state.Phase switch
        {
            RackPhase.Choosing => $"{name} decides",
            RackPhase.Break => $"{name} to break",
            _ => $"{name} at the table" + state.BallInHand switch
            {
                BallInHand.Anywhere => ", ball in hand",
                BallInHand.BehindHeadString => ", ball in hand behind the line",
                _ => "",
            },
        };
    }

    /// <summary>"george won 5–3", or that it was stopped.</summary>
    public static string Result(SessionView view, IReadOnlyDictionary<Guid, string> accounts)
    {
        if (IsPractice(view.Session)) return $"High run {view.Runs[0].High}";
        var scores = Score(view.Totals);
        if (view.Session.Format == SessionFormat.Ahead)
            return view.Session.WinningSeat is { } ahead
                ? $"{Name(view.Session.Seats[ahead], accounts)} {(view.Session.Seats[ahead].IsGhost ? "wins" : "won")} {view.Session.Seats[ahead].Target} ahead, {scores}"
                : $"Stopped: {Standing(view, accounts)}, {scores}";
        return view.Session.WinningSeat is { } winner
            ? $"{Name(view.Session.Seats[winner], accounts)} {(view.Session.Seats[winner].IsGhost ? "wins" : "won")} {scores}"
            : $"Stopped at {scores}";
    }

    /// <summary>"solids" or "stripes", once an 8-ball table is no longer open.</summary>
    public static string? Group(RackState? state, int seat) => state?.Groups[seat] switch
    {
        BallGroup.Solids => "solids",
        BallGroup.Stripes => "stripes",
        _ => null,
    };

    /// <summary>Whether a rack is won by a number of balls, so that a player can owe some.</summary>
    public static bool CountsBalls(GameDiscipline game) => !RuleSet.For(game).NumbersMatter && !PlaysToPoints(game);

    /// <summary>Whether a rack is won by reaching a number, of balls or of points.</summary>
    public static bool HasRackTarget(GameDiscipline game) => RuleSet.For(game).DefaultRackTarget is not null;

    /// <summary>"47 of 61 points", or "5 of 8 balls", in the rack being played.</summary>
    public static string InTheRack(SessionView view, int seat) =>
        $"{Math.Max(0, view.State!.Scores[seat])} of {RackTarget(view, seat)} {(CountsBalls(view.Part.Discipline) ? "balls" : "points")}";

    /// <summary>The balls or points a seat needs to win a rack.</summary>
    public static int RackTarget(SessionView view, int seat) =>
        view.Session.Seats[seat].RackTarget ?? RuleSet.For(view.Part.Discipline).DefaultRackTarget!.Value;

    /// <summary>How owed balls are played, for the games that count balls.</summary>
    public static string OwedRule(SessionOptions options) => (options.OwedBallsCancel, options.OwedBallsLose) switch
    {
        (false, null) => "Owed balls: no limit",
        (true, null) => "Owed balls: cancel when both owe",
        (false, { } n) => $"Owed balls: owing {n} loses",
        (true, { } n) => $"Owed balls: cancel, and owing {n} loses",
    };

    /// <summary>The rule in play where it is not the usual one, or null. Owed balls are always named: see <see cref="OwedRule"/>.</summary>
    public static string? UnusualRule(SessionOptions options) =>
        options.EarlyTenWins ? "A called 10 wins any time" : null;

    /// <summary>
    /// What a seat owes, as its rule needs it said: "owes 2", or "owes 3 of 5"
    /// where reaching the limit loses the rack. Null when it owes nothing.
    /// </summary>
    public static string? Owes(SessionView view, int seat)
    {
        if (view.State is not { } state || state.Scores[seat] >= 0) return null;
        var owed = -state.Scores[seat];
        return view.Session.Options.OwedBallsLose is { } limit ? $"owes {owed} of {limit}" : $"owes {owed}";
    }

    /// <summary>Said once, after a foul that cancelled debts on both sides.</summary>
    public static string? Cancelled(RackState? state) => state?.JustCancelled switch
    {
        null or 0 => null,
        1 => "Both owed, so 1 ball each is cancelled",
        var n => $"Both owed, so {n} balls each are cancelled",
    };

    /// <summary>"42%", over the racks played.</summary>
    public static string Percent(int part, int whole) =>
        whole == 0 ? "–" : $"{Math.Round(100.0 * part / whole)}%";
}
