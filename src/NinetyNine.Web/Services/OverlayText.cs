using NinetyNine.Model;
using NinetyNine.Services;

namespace NinetyNine.Web.Services;

/// <summary>One side of the score footer: a player, or a seat in a set.</summary>
/// <param name="Up">At the table now.</param>
/// <param name="Note">What else the footer says about them: the frame, the run, the points in this rack.</param>
public sealed record FooterSide(string Name, string Score, bool Up, string? Note);

/// <summary>The score footer's contents. <see cref="OverlayText.For"/> writes it for any game the app scores.</summary>
/// <param name="Title">The game and its length: "9-ball · Race to 5", "99".</param>
/// <param name="Status">Where it stands: "Game 4", "Frame 6 of 9", "tom 2 up", "Final".</param>
public sealed record Footer(string Title, IReadOnlyList<FooterSide> Sides, string? Status);

/// <summary>
/// What the score footer for streaming says (<c>/overlay/{token}</c>). The rail's view only: finished frames, no
/// venue, no notes. Shared with the settings page's preview so both say the same thing.
/// </summary>
public static class OverlayText
{
    public static Footer? For(OverlayScore score) => score switch
    {
        { Game: { } game } => ForGame(game),
        { Set: { } set } => ForSet(set),
        _ => null,
    };

    private static Footer ForGame(SweatView view)
    {
        var first = view.Cards[0].Game;
        var title = first.IsEfrenVariant ? "99 · Efren" : "99";
        var sides = view.Cards.Select(card => new FooterSide(
            card.Name,
            card.Game.TotalScore.ToString(),
            card.PlayerId == view.ShooterId,
            card.Game.IsCompleted ? null : $"Frame {card.Game.CurrentFrameNumber}")).ToList();

        var status = view.IsOver ? "Final"
            : view.IsMatch ? null
            : $"Frame {first.CurrentFrameNumber} of 9";
        // One player: the frame is already in the status, and there is nobody else to be at the table.
        if (!view.IsMatch) sides = [sides[0] with { Note = null, Up = false }];
        return new Footer(title, sides, status);
    }

    private static Footer ForSet(SweatRace race)
    {
        var view = race.View;
        var game = view.Part.Discipline;
        var toPoints = RaceText.PlaysToPoints(game);
        var inRuns = RaceText.IsRuns(game);

        var sides = new List<FooterSide>();
        for (var seat = 0; seat < view.Session.Seats.Count; seat++)
        {
            string? note = inRuns ? RaceText.Run(view.Runs[seat])
                : RaceText.HasRackTarget(game) && view.State is not null ? RaceText.InTheRack(view, seat)
                : toPoints && view.State is { } rack ? $"{rack.Scores[seat]} this rack"
                : null;
            sides.Add(new FooterSide(
                RaceText.Name(view.Session.Seats[seat], race.Names),
                view.Totals[seat].ToString(),
                !race.IsOver && view.State?.SeatToAct == seat,
                note));
        }

        string? status = race.IsOver ? "Final"
            : RaceText.Standing(view, race.Names) is { } standing ? standing
            : inRuns || view.ActiveRack is not { } active ? null
            : $"{(toPoints ? "Rack" : "Game")} {active.RackNumber}";
        return new Footer($"{RaceText.Game(game)} · {RaceText.Race(view.Session)}", sides, status);
    }
}
