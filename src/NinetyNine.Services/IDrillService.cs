using NinetyNine.Model;

namespace NinetyNine.Services;

/// <summary>What a new drill session is.</summary>
public sealed record StartDrillRequest
{
    public required string DrillId { get; init; }
    public required TableSpec Table { get; init; }

    /// <summary>For the player's own shot: what to call it, and how many.</summary>
    public string? ShotName { get; init; }
    public int? Shots { get; init; }

    /// <summary>
    /// Runout ladder: the level to begin at. Null carries on from the last
    /// session on this size of table, or begins at the bottom.
    /// </summary>
    public int? StartLevel { get; init; }

    /// <summary>For a drill with lengths: how many balls. Null is the longest.</summary>
    public int? Balls { get; init; }
}

/// <summary>A session with the drill it was shot under and where it stands.</summary>
public sealed record DrillView(DrillSession Session, Drill Drill, DrillState State)
{
    /// <summary>Stopped before the score meant anything, so it is left out of averages.</summary>
    public bool IsPartial => Drill.Kind != DrillKind.Runout && !State.IsOver && !State.IsSettled;

    /// <summary>
    /// The score, the average of a run drill, or the percentage made for a
    /// player's own shot, whose length can vary.
    /// </summary>
    public double Result => Drill.IsOwnShot
        ? State.ShotsTaken == 0 ? 0 : 100.0 * State.Made / State.ShotsTaken
        : Drill.IsRuns ? State.ShotsTaken == 0 ? 0 : (double)State.Score / State.ShotsTaken
        : State.Score;
}

/// <summary>
/// One drill on one size of table. Sizes, versions, lengths and differently
/// named shots are never mixed.
/// </summary>
/// <param name="Results">Finished results, newest first.</param>
/// <param name="Average">
/// Average of the last <see cref="IDrillService.AverageOver"/>, or null until
/// there are that many. One result says very little: the same player will
/// often score 5 one day and 8 the next.
/// </param>
/// <param name="Steps">Makes by position or target, over the latest sessions.</param>
/// <param name="MiddleRun">Run drills: the middle run over the same sessions.</param>
public sealed record DrillProgress(
    Drill Drill, string? ShotName, TableSize Size, IReadOnlyList<double> Results, double? Best, double? Average,
    IReadOnlyList<DrillStep> Steps, DateTime LastAt, double? MiddleRun = null);

/// <summary>One part of an exam: the drill, and how it went if it has been started.</summary>
public sealed record ExamPart(Drill Drill, DrillView? View)
{
    /// <summary>Finished with a score that counts.</summary>
    public bool IsDone => View is { IsPartial: false, Session.Status: SessionStatus.Completed };
}

/// <summary>One sitting of an exam.</summary>
public sealed record ExamView(
    Exam Exam, Guid RunId, TableSize Size, DateTime StartedAt, IReadOnlyList<ExamPart> Parts)
{
    public int Total => Parts.Where(p => p.IsDone).Sum(p => p.View!.State.Score);
    public int Done => Parts.Count(p => p.IsDone);
    public bool IsComplete => Done == Parts.Count;

    /// <summary>The part to shoot next, or null when it is finished.</summary>
    public ExamPart? Next => Parts.FirstOrDefault(p => !p.IsDone);
}

/// <summary>
/// Shot drills. A session belongs to the player who started it; anybody else
/// gets <c>DrillNotFound</c>, the same as one that does not exist.
/// </summary>
public interface IDrillService
{
    /// <summary>How many results an average needs before it is worth showing.</summary>
    public const int AverageOver = 5;

    Task<ServiceResult<DrillView>> StartAsync(Guid callerId, StartDrillRequest request, CancellationToken ct = default);
    Task<ServiceResult<DrillView>> GetAsync(Guid callerId, Guid sessionId, CancellationToken ct = default);

    /// <summary>
    /// Records a shot. <paramref name="version"/> is the one the caller was
    /// looking at: <c>SessionMovedOn</c> means it has changed since.
    /// </summary>
    Task<ServiceResult<DrillView>> RecordAsync(
        Guid callerId, Guid sessionId, long version, bool made, DrillMiss? miss = null, int? ballsLeft = null,
        int? points = null, int? inOrder = null, CancellationToken ct = default);

    /// <summary>Takes back the last shot, reopening a finished session.</summary>
    Task<ServiceResult<DrillView>> UndoAsync(Guid callerId, Guid sessionId, long version, CancellationToken ct = default);

    /// <summary>Stops here and keeps the shots. With none taken, the session is deleted.</summary>
    Task<ServiceResult> FinishAsync(Guid callerId, Guid sessionId, CancellationToken ct = default);

    Task<ServiceResult> DeleteAsync(Guid callerId, Guid sessionId, CancellationToken ct = default);

    /// <summary>Keeps the total of a drill shot from its author's sheets.</summary>
    Task<ServiceResult<DrillView>> LogPaperAsync(
        Guid callerId, string drillId, TableSpec table, int total, CancellationToken ct = default);

    /// <summary>Begins an exam. Nothing is stored until its first part is.</summary>
    Task<ServiceResult<DrillView>> StartExamAsync(
        Guid callerId, string examId, TableSpec table, CancellationToken ct = default);

    /// <summary>
    /// The part of an exam to shoot now: the one in hand, or the next one,
    /// started on the same table. <c>ExamOver</c> when there is none left.
    /// </summary>
    Task<ServiceResult<DrillView>> NextExamPartAsync(Guid callerId, Guid runId, CancellationToken ct = default);

    Task<ServiceResult<ExamView>> GetExamAsync(Guid callerId, Guid runId, CancellationToken ct = default);

    /// <summary>The caller's sittings of every exam, newest first.</summary>
    Task<IReadOnlyList<ExamView>> ListExamsAsync(Guid callerId, CancellationToken ct = default);

    /// <summary>Deletes a sitting and all its parts.</summary>
    Task<ServiceResult> DeleteExamAsync(Guid callerId, Guid runId, CancellationToken ct = default);

    Task<IReadOnlyList<DrillView>> ListInProgressAsync(Guid callerId, CancellationToken ct = default);

    /// <summary>Everything the caller has drilled, most recent first.</summary>
    Task<IReadOnlyList<DrillProgress>> GetProgressAsync(Guid callerId, CancellationToken ct = default);
}
