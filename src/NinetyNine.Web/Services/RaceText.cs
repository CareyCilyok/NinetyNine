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
            GameDiscipline.OnePocket, GameDiscipline.NineBallBanks, GameDiscipline.BankPool];

    public static string Game(GameDiscipline game) => DisciplineRules.For(game).DisplayName;

    public const string Ghost = "The ghost";

    /// <summary>A seat's name, given the display names of the accounts in it.</summary>
    public static string Name(Seat seat, IReadOnlyDictionary<Guid, string> accounts) => seat.IsGhost
        ? Ghost
        : string.Join(" & ", seat.Players.Select(p =>
            p.PlayerId is { } id ? accounts.GetValueOrDefault(id, "Player") : p.GuestName));

    public static string Choice(TableChoice choice, string other) => choice switch
    {
        TableChoice.Play => "Play it from here",
        TableChoice.PassBack => $"Make {other} shoot",
        TableChoice.RebreakSelf => "Rack again and break",
        TableChoice.RebreakOther => $"Rack again, {other} breaks",
        TableChoice.SpotAndPlay => "Spot the 8 and play",
        TableChoice.LetStand => "Let it stand",
        _ => choice.ToString(),
    };

    public static string Balls(IEnumerable<int> balls) => string.Join(", ", balls);

    /// <summary>"Race to 5", "Race 7–5", or nothing for an open session.</summary>
    public static string Race(PlaySession session)
    {
        var targets = session.Seats.Select(s => s.Target).ToList();
        if (targets.Any(t => t is null)) return "No limit";
        return targets.Distinct().Count() == 1 ? $"Race to {targets[0]}" : $"Race {string.Join("–", targets)}";
    }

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
        var scores = string.Join("–", view.Score.Scores);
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

    /// <summary>Whether this game counts balls, so that a player can owe some.</summary>
    public static bool CountsBalls(GameDiscipline game) => !RuleSet.For(game).NumbersMatter;

    /// <summary>The balls a seat needs to win a rack.</summary>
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
