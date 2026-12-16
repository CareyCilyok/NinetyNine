using NinetyNine.Model;
using NinetyNine.Repository.Repositories;
using NinetyNine.Services.Feedback;

namespace NinetyNine.Services;

/// <inheritdoc cref="IDrillService"/>
public sealed class DrillService(IDrillSessionRepository sessions) : IDrillService
{
    public const int MaxShotName = 60;

    /// <summary>How far back progress looks, and how many sessions the positions are pooled over.</summary>
    private const int Window = 500;
    private const int StepsOver = 10;

    public async Task<ServiceResult<DrillView>> StartAsync(
        Guid callerId, StartDrillRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (DrillCatalog.Find(request.DrillId) is not { } drill)
            return Fail("DrillNotFound", "There is no drill by that name.");

        string? name = null;
        var shots = drill.Shots;
        if (drill.IsOwnShot)
        {
            name = FeedbackService.Clean(request.ShotName).ReplaceLineEndings(" ");
            if (name.Length is 0 or > MaxShotName)
                return Fail("BadShotName", $"Give the shot a name of up to {MaxShotName} characters.");
            shots = request.Shots ?? drill.Shots;
            if (shots is < 1 or > DrillSession.MaxOwnShots)
                return Fail("BadShotCount", $"Pick from 1 to {DrillSession.MaxOwnShots} shots.");
        }

        int? level = null;
        if (drill.Kind == DrillKind.Runout)
        {
            level = request.StartLevel ?? await LastLevelAsync(callerId, drill, request.Table.Size, ct) ?? 1;
            if (level < 1 || level > drill.Levels.Count)
                return Fail("BadLevel", $"Pick a level from 1 to {drill.Levels.Count}.");
        }

        var session = new DrillSession
        {
            PlayerId = callerId,
            DrillId = drill.Id,
            DrillVersion = drill.Version,
            ShotName = name,
            Table = request.Table,
            PlannedShots = shots,
            StartLevel = level,
        };
        await sessions.CreateAsync(session, ct);
        return ServiceResult<DrillView>.Ok(View(session)!);
    }

    public async Task<ServiceResult<DrillView>> GetAsync(
        Guid callerId, Guid sessionId, CancellationToken ct = default) =>
        await FindAsync(callerId, sessionId, ct) is { } view ? ServiceResult<DrillView>.Ok(view) : NotFound();

    public async Task<ServiceResult<DrillView>> RecordAsync(
        Guid callerId, Guid sessionId, long version, bool made, DrillMiss? miss = null, int? ballsLeft = null,
        CancellationToken ct = default)
    {
        if (await FindAsync(callerId, sessionId, ct) is not { } view) return NotFound();
        var session = view.Session;
        if (session.Status != SessionStatus.InProgress || session.Version != version) return MovedOn();

        if (made || view.Drill.Kind != DrillKind.Runout) ballsLeft = null;
        if (ballsLeft is { } left && (left < 1 || left > view.Drill.Levels[view.State.Step].Balls))
            return Fail("BadBallsLeft", "That is more balls than this level has.");

        session.Shots.Add(new DrillShot
        {
            Made = made,
            Miss = made || !view.Drill.NeedsPosition ? null : miss,
            BallsLeft = ballsLeft,
            At = DateTime.UtcNow,
        });
        if (session.Shots.Count >= session.PlannedShots) Complete(session);
        return await SaveAsync(session, ct);
    }

    public async Task<ServiceResult<DrillView>> UndoAsync(
        Guid callerId, Guid sessionId, long version, CancellationToken ct = default)
    {
        if (await FindAsync(callerId, sessionId, ct) is not { } view) return NotFound();
        var session = view.Session;
        if (session.Version != version) return MovedOn();
        if (session.Shots.Count == 0) return Fail("NothingToUndo", "Nothing has been recorded yet.");

        session.Shots.RemoveAt(session.Shots.Count - 1);
        session.Status = SessionStatus.InProgress;
        session.CompletedAt = null;
        return await SaveAsync(session, ct);
    }

    public async Task<ServiceResult> FinishAsync(Guid callerId, Guid sessionId, CancellationToken ct = default)
    {
        if (await FindAsync(callerId, sessionId, ct) is not { Session: var session })
            return ServiceResult.Fail("DrillNotFound", "Drill not found.");
        if (session.Status != SessionStatus.InProgress) return ServiceResult.Ok();
        if (session.Shots.Count == 0)
        {
            await sessions.DeleteAsync(sessionId, ct);
            return ServiceResult.Ok();
        }

        Complete(session);
        return await sessions.TryUpdateAsync(session, ct)
            ? ServiceResult.Ok()
            : ServiceResult.Fail("SessionMovedOn", "The drill has changed. Reload and try again.");
    }

    public async Task<ServiceResult> DeleteAsync(Guid callerId, Guid sessionId, CancellationToken ct = default)
    {
        if (await FindAsync(callerId, sessionId, ct) is null)
            return ServiceResult.Fail("DrillNotFound", "Drill not found.");
        await sessions.DeleteAsync(sessionId, ct);
        return ServiceResult.Ok();
    }

    public async Task<IReadOnlyList<DrillView>> ListInProgressAsync(Guid callerId, CancellationToken ct = default) =>
        [.. (await ViewsAsync(callerId, ct)).Where(v => v.Session.Status == SessionStatus.InProgress)];

    public async Task<IReadOnlyList<DrillProgress>> GetProgressAsync(Guid callerId, CancellationToken ct = default) =>
        [.. (await ViewsAsync(callerId, ct))
            .Where(v => v.Session.Status == SessionStatus.Completed)
            .GroupBy(v => (v.Drill.Id, v.Drill.Version, Name: v.Session.ShotName?.ToUpperInvariant(), v.Session.Table.Size))
            .Select(g => Progress([.. g]))];

    private static DrillProgress Progress(IReadOnlyList<DrillView> newestFirst)
    {
        var latest = newestFirst[0];
        var results = newestFirst.Where(v => !v.IsPartial).Select(v => v.Result).ToList();

        // A drill stopped half way has no score, but its shots still say how
        // each position went.
        var recent = newestFirst.Take(StepsOver).ToList();
        var steps = latest.State.Steps.Select((step, i) => new DrillStep(
            step.Label,
            recent.Sum(v => v.State.Steps[i].Tries),
            recent.Sum(v => v.State.Steps[i].Made),
            recent.Sum(v => v.State.Steps[i].MissedPot),
            recent.Sum(v => v.State.Steps[i].MissedPosition),
            recent.Sum(v => v.State.Steps[i].LeftTotal),
            recent.Sum(v => v.State.Steps[i].LeftCount)));

        return new DrillProgress(
            latest.Drill, latest.Session.ShotName, latest.Session.Table.Size, results,
            results.Count == 0 ? null : results.Max(),
            results.Count < IDrillService.AverageOver ? null : results.Take(IDrillService.AverageOver).Average(),
            [.. steps], latest.Session.StartedAt);
    }

    private async Task<int?> LastLevelAsync(Guid callerId, Drill drill, TableSize size, CancellationToken ct) =>
        (await ViewsAsync(callerId, ct)).FirstOrDefault(v =>
            v.Drill.Id == drill.Id && v.Drill.Version == drill.Version
            && v.Session.Table.Size == size && v.State.ShotsTaken > 0)?.State.Score;

    private static void Complete(DrillSession session)
    {
        session.Status = SessionStatus.Completed;
        session.CompletedAt = DateTime.UtcNow;
    }

    private async Task<ServiceResult<DrillView>> SaveAsync(DrillSession session, CancellationToken ct) =>
        await sessions.TryUpdateAsync(session, ct) ? ServiceResult<DrillView>.Ok(View(session)!) : MovedOn();

    private async Task<IReadOnlyList<DrillView>> ViewsAsync(Guid callerId, CancellationToken ct) =>
        [.. (await sessions.GetForPlayerAsync(callerId, Window, ct)).Select(View).OfType<DrillView>()];

    private async Task<DrillView?> FindAsync(Guid callerId, Guid sessionId, CancellationToken ct) =>
        await sessions.GetByIdAsync(sessionId, ct) is { } session && session.PlayerId == callerId ? View(session) : null;

    /// <summary>Null when the drill has left the catalog, which the catalog's rules forbid.</summary>
    private static DrillView? View(DrillSession session) =>
        DrillCatalog.Find(session.DrillId, session.DrillVersion) is { } drill
            ? new DrillView(session, drill, DrillScorer.Score(drill, session.PlannedShots, session.Shots, session.StartLevel ?? 1))
            : null;

    private static ServiceResult<DrillView> Fail(string code, string message) => ServiceResult<DrillView>.Fail(code, message);
    private static ServiceResult<DrillView> NotFound() => Fail("DrillNotFound", "Drill not found.");
    private static ServiceResult<DrillView> MovedOn() => Fail("SessionMovedOn", "The drill has moved on since this page was loaded.");
}
