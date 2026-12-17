namespace NinetyNine.Model;

/// <summary>
/// One go at one drill. It belongs to one player and nobody else can see it,
/// which is why it is not a <see cref="PlaySession"/>: those are shared, show
/// up in race results and can be sweated by friends.
/// </summary>
public sealed class DrillSession
{
    public const int MaxOwnShots = 100;

    public Guid DrillSessionId { get; set; } = Guid.NewGuid();
    public Guid PlayerId { get; set; }
    public string DrillId { get; set; } = "";
    public int DrillVersion { get; set; } = 1;

    /// <summary>What the player calls it, for <see cref="Drill.IsOwnShot"/>.</summary>
    public string? ShotName { get; set; }

    public TableSpec Table { get; set; } = new();

    /// <summary>How many shots this session is.</summary>
    public int PlannedShots { get; set; }

    /// <summary>How many balls were set up, for a drill with <see cref="Drill.Lengths"/>. Null elsewhere.</summary>
    public int? Balls { get; set; }

    /// <summary>The exam this is a part of, if it is one.</summary>
    public ExamRun? Exam { get; set; }

    /// <summary>Runout ladder: the level this session began at. Null elsewhere.</summary>
    public int? StartLevel { get; set; }

    public List<DrillShot> Shots { get; set; } = [];
    public SessionStatus Status { get; set; } = SessionStatus.InProgress;
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }

    /// <summary>Goes up with every save, so a stale page cannot overwrite a newer one.</summary>
    public long Version { get; set; }
}
