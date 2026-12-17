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
        if (drill.Kind == DrillKind.Paper)
            return Fail("PaperOnly", "This one is shot from its own sheets. Enter the total when you're done.");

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

        int? balls = null;
        if (drill.Lengths.Count > 0)
        {
            balls = request.Balls ?? drill.BallsEach;
            if (drill.Lengths.All(l => l.Balls != balls))
                return Fail("BadLength", $"Pick {string.Join(", ", drill.Lengths.Select(l => l.Balls))} balls.");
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
            Balls = balls,
        };
        await sessions.CreateAsync(session, ct);
        return ServiceResult<DrillView>.Ok(View(session)!);
    }

    public async Task<ServiceResult<DrillView>> GetAsync(
        Guid callerId, Guid sessionId, CancellationToken ct = default) =>
        await FindAsync(callerId, sessionId, ct) is { } view ? ServiceResult<DrillView>.Ok(view) : NotFound();

    public async Task<ServiceResult<DrillView>> RecordAsync(
        Guid callerId, Guid sessionId, long version, bool made, DrillMiss? miss = null, int? ballsLeft = null,
        int? points = null, int? inOrder = null, CancellationToken ct = default)
    {
        if (await FindAsync(callerId, sessionId, ct) is not { } view) return NotFound();
        var session = view.Session;
        if (session.Status != SessionStatus.InProgress || session.Version != version) return MovedOn();

        if (made || view.Drill.Kind != DrillKind.Runout) ballsLeft = null;
        if (ballsLeft is { } left && (left < 1 || left > view.Drill.Levels[view.State.Step].Balls))
            return Fail("BadBallsLeft", "That is more balls than this level has.");

        if (view.Drill.Grid is { } grid)
        {
            if (points is not { } cell || cell < 0 || cell > grid.ShotsEach)
                return Fail("BadPoints", $"Say how many of the {grid.ShotsEach} you made.");
            made = cell == grid.ShotsEach;
            inOrder = null;
        }
        else if (view.Drill.Kind == DrillKind.Switch)
        {
            if (points is not { } any || inOrder is not { } ordered || any < 0 || ordered < 0
                || any + ordered > DrillScorer.SwitchBalls)
                return Fail("BadPoints", $"The two add up to {DrillScorer.SwitchBalls} balls at most.");
            made = any + ordered == DrillScorer.SwitchBalls;
        }
        else if (view.Drill.Kind == DrillKind.Tally)
        {
            if (points is not { } balls || balls < 0 || balls > view.Drill.BallsEach)
                return Fail("BadPoints", $"Say how many of the {view.Drill.BallsEach} you made.");
            made = balls == view.Drill.BallsEach;
            inOrder = null;
        }
        else
        {
            points = inOrder = null;
        }

        session.Shots.Add(new DrillShot
        {
            Made = made,
            Miss = made || !view.Drill.NeedsPosition ? null : miss,
            BallsLeft = ballsLeft,
            Points = points,
            InOrder = inOrder,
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

    public async Task<ServiceResult<DrillView>> LogPaperAsync(
        Guid callerId, string drillId, TableSpec table, int total, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (DrillCatalog.Find(drillId) is not { Kind: DrillKind.Paper } drill)
            return Fail("DrillNotFound", "There is no drill by that name.");
        if (total < 0 || total > drill.PaperMax)
            return Fail("BadPoints", $"The total is from 0 to {drill.PaperMax}.");

        var session = new DrillSession
        {
            PlayerId = callerId,
            DrillId = drill.Id,
            DrillVersion = drill.Version,
            Table = table,
            PlannedShots = 1,
            Shots = [new DrillShot { Points = total }],
        };
        Complete(session);
        await sessions.CreateAsync(session, ct);
        return ServiceResult<DrillView>.Ok(View(session)!);
    }

    public async Task<ServiceResult<DrillView>> StartExamAsync(
        Guid callerId, string examId, TableSpec table, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(table);
        return ExamCatalog.Find(examId) is { } exam
            ? await StartPartAsync(callerId, exam.Parts[0], table,
                new ExamRun { ExamId = exam.Id, ExamVersion = exam.Version }, ct)
            : Fail("ExamNotFound", "There is no exam by that name.");
    }

    public async Task<ServiceResult<DrillView>> NextExamPartAsync(
        Guid callerId, Guid runId, CancellationToken ct = default)
    {
        if ((await GetExamAsync(callerId, runId, ct)).Value is not { } exam)
            return Fail("ExamNotFound", "Exam not found.");
        if (exam.Next is not { } next) return Fail("ExamOver", "That was the last part.");
        if (next.View is { Session.Status: SessionStatus.InProgress } open) return ServiceResult<DrillView>.Ok(open);

        // A part that was stopped too soon to score is shot again from the start.
        if (next.View is { } tooShort) await sessions.DeleteAsync(tooShort.Session.DrillSessionId, ct);

        var any = exam.Parts.First(p => p.View is not null).View!.Session;
        return await StartPartAsync(callerId, next.Drill, any.Table, any.Exam!, ct);
    }

    public async Task<ServiceResult<ExamView>> GetExamAsync(Guid callerId, Guid runId, CancellationToken ct = default) =>
        (await ListExamsAsync(callerId, ct)).FirstOrDefault(e => e.RunId == runId) is { } exam
            ? ServiceResult<ExamView>.Ok(exam)
            : ServiceResult<ExamView>.Fail("ExamNotFound", "Exam not found.");

    public async Task<IReadOnlyList<ExamView>> ListExamsAsync(Guid callerId, CancellationToken ct = default) =>
        [.. (await ViewsAsync(callerId, ct))
            .Where(v => v.Session.Exam is not null)
            .GroupBy(v => v.Session.Exam!.RunId)
            .Select(Sitting)
            .OfType<ExamView>()
            .OrderByDescending(e => e.StartedAt)];

    public async Task<ServiceResult> DeleteExamAsync(Guid callerId, Guid runId, CancellationToken ct = default)
    {
        var parts = (await ViewsAsync(callerId, ct)).Where(v => v.Session.Exam?.RunId == runId).ToList();
        if (parts.Count == 0) return ServiceResult.Fail("ExamNotFound", "Exam not found.");
        foreach (var part in parts) await sessions.DeleteAsync(part.Session.DrillSessionId, ct);
        return ServiceResult.Ok();
    }

    private static ExamView? Sitting(IGrouping<Guid, DrillView> run)
    {
        var first = run.MinBy(v => v.Session.StartedAt)!.Session;
        if (ExamCatalog.Find(first.Exam!.ExamId, first.Exam.ExamVersion) is not { } exam) return null;

        // Two open pages could have started the same part twice: the one with
        // more in it counts.
        return new ExamView(exam, run.Key, first.Table.Size, first.StartedAt,
            [.. exam.Parts.Select(drill => new ExamPart(drill, run
                .Where(v => v.Drill.Id == drill.Id)
                .OrderByDescending(v => v.State.ShotsTaken)
                .FirstOrDefault()))]);
    }

    private async Task<ServiceResult<DrillView>> StartPartAsync(
        Guid callerId, Drill drill, TableSpec table, ExamRun run, CancellationToken ct)
    {
        var session = new DrillSession
        {
            PlayerId = callerId,
            DrillId = drill.Id,
            DrillVersion = drill.Version,
            Table = table,
            PlannedShots = drill.Shots,
            Exam = run,
        };
        await sessions.CreateAsync(session, ct);
        return ServiceResult<DrillView>.Ok(View(session)!);
    }

    public async Task<IReadOnlyList<DrillView>> ListInProgressAsync(Guid callerId, CancellationToken ct = default) =>
        [.. (await ViewsAsync(callerId, ct)).Where(v => v.Session.Status == SessionStatus.InProgress)];

    public async Task<IReadOnlyList<DrillProgress>> GetProgressAsync(Guid callerId, CancellationToken ct = default) =>
        [.. (await ViewsAsync(callerId, ct))
            .Where(v => v.Session.Status == SessionStatus.Completed)
            .GroupBy(v => (v.Drill.Id, v.Drill.Version, Name: v.Session.ShotName?.ToUpperInvariant(), v.Session.Table.Size, v.Session.Balls))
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
            [.. steps], latest.Session.StartedAt,
            latest.Drill.IsRuns ? DrillScorer.MiddleRun(recent.SelectMany(v => v.Session.Shots)) : null);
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
    private static DrillView? View(DrillSession session)
    {
        if (DrillCatalog.Find(session.DrillId, session.DrillVersion) is not { } drill) return null;

        // The drill at the length this session was shot at.
        if (session.Balls is { } balls) drill = drill with { BallsEach = balls };
        return new DrillView(session, drill, DrillScorer.Score(drill, session.PlannedShots, session.Shots, session.StartLevel ?? 1));
    }

    private static ServiceResult<DrillView> Fail(string code, string message) => ServiceResult<DrillView>.Fail(code, message);
    private static ServiceResult<DrillView> NotFound() => Fail("DrillNotFound", "Drill not found.");
    private static ServiceResult<DrillView> MovedOn() => Fail("SessionMovedOn", "The drill has moved on since this page was loaded.");
}
