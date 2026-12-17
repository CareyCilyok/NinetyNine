using NinetyNine.Model;
using NinetyNine.Repository.Repositories;
using NinetyNine.Services.Models;

namespace NinetyNine.Services;

/// <summary>How a player breaks, at every game where the break is meant to open the rack.</summary>
public interface IBreakService
{
    /// <summary>The caller's own breaks. Nobody else's can be asked for.</summary>
    Task<IReadOnlyList<BreakRecord>> GetBreaksAsync(Guid callerId, CancellationToken ct = default);
}

/// <inheritdoc cref="IBreakService"/>
public sealed class BreakService(
    IGameRepository games, IPlaySessionRepository sessions, IRackRepository racks) : IBreakService
{
    /// <summary>The newest sessions that are looked at.</summary>
    private const int SessionWindow = 500;

    public async Task<IReadOnlyList<BreakRecord>> GetBreaksAsync(Guid callerId, CancellationToken ct = default)
    {
        var facts = (await games.GetByPlayerAsync(callerId, skip: 0, limit: int.MaxValue, ct))
            .SelectMany(Of).ToList();

        var mine = (await sessions.GetForPlayerAsync(callerId, 0, SessionWindow, ct))
            .Where(s => IsOpenBreak(s.Parts[0].Discipline)).ToList();
        var bySession = (await racks.GetBySessionsAsync([.. mine.Select(s => s.SessionId)], ct))
            .ToLookup(r => r.SessionId);
        foreach (var session in mine)
            facts.AddRange(Of(session, [.. bySession[session.SessionId]], PlaySessionService.SeatOf(session, callerId)));

        return BreakRecord.From(facts);
    }

    /// <summary>One Pocket and straight pool open with a safety, so making a ball is no measure of it.</summary>
    private static bool IsOpenBreak(GameDiscipline game) =>
        game is not (GameDiscipline.OnePocket or GameDiscipline.StraightPool);

    /// <summary>
    /// The breaks in a game of 99. Frames scored as a bare number cannot tell a
    /// dry break from a scratch, so only those recorded ball by ball count.
    /// </summary>
    internal static IEnumerable<BreakFact> Of(Game game) => game.Frames
        .Where(f => f is { IsCompleted: true, BallsPocketed: not null })
        .Select(f =>
        {
            var result = f.BreakScratch ? BreakResult.Fouled : f.BreakBonus == 1 ? BreakResult.Made : BreakResult.Dry;

            // Dry is known without being told. One made, or a scratch, is not.
            var balls = f.BallsOnBreak ?? (result == BreakResult.Dry ? 0 : null);

            // The balls made on the break are left out on both sides. Counting
            // them would make a good break look good because it was good.
            double? after = game.IsEfrenVariant && f.BreakScratch ? 0
                : balls is < 9 and var n ? (f.BallsPocketed!.Count - n) / (9.0 - n)
                : null;
            return new BreakFact(
                game.IsEfrenVariant ? GameDiscipline.Efren99 : GameDiscipline.Standard99,
                game.TableSize, false, f.CompletedAt ?? game.WhenPlayed, result,
                // Stored only since balls on the break are counted: an old dry
                // break beside an old uncounted one would drag the average down.
                f.BallsOnBreak, after);
        });

    /// <summary>The breaks one seat took in a session, including any that had to be taken again.</summary>
    internal static IEnumerable<BreakFact> Of(PlaySession session, IReadOnlyList<Rack> racks, int seat)
    {
        foreach (var rack in racks)
        {
            var taken = rack.Events.Select((e, i) => (e, i)).Where(x => x.e.Kind == TableEventKind.Break).ToList();
            foreach (var (shot, index) in taken)
            {
                // An event does not say who shot. With one break it is the seat
                // whose break stood; otherwise the engine works it out.
                var breaker = taken.Count == 1
                    ? rack.BreakingSeat
                    : RackEngine.Replay(
                        SessionScorer.SetupFor(session, session.Parts[0], rack.RackNumber, racks),
                        rack.Events[..index]).State.SeatToAct;
                if (breaker != seat) continue;

                var balls = shot.Balls.Count + shot.Count;
                var result = shot.Break != BreakOutcome.Legal ? BreakResult.Fouled
                    : balls > 0 ? BreakResult.Made : BreakResult.Dry;

                // Only the break that stood had anything to do with who won.
                var stood = index == taken[^1].i;
                yield return new BreakFact(
                    rack.Discipline, session.Table.Size, session.GhostSeat is not null, shot.At, result, balls,
                    stood && rack.WinningSeat is { } winner ? (winner == seat ? 1 : 0) : null);
            }
        }
    }
}
