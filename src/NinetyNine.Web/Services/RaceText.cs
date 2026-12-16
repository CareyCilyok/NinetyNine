using NinetyNine.Model;
using NinetyNine.Services;

namespace NinetyNine.Web.Services;

/// <summary>The words the race screens use.</summary>
public static class RaceText
{
    /// <summary>The games the race screen scores.</summary>
    public static IReadOnlyList<GameDiscipline> Games { get; } =
        [GameDiscipline.NineBall, GameDiscipline.TenBall, GameDiscipline.EightBall];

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

    /// <summary>"42%", over the racks played.</summary>
    public static string Percent(int part, int whole) =>
        whole == 0 ? "–" : $"{Math.Round(100.0 * part / whole)}%";
}
