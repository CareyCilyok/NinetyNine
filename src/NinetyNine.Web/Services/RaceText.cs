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

    /// <summary>"42%", over the racks played.</summary>
    public static string Percent(int part, int whole) =>
        whole == 0 ? "–" : $"{Math.Round(100.0 * part / whole)}%";
}
