namespace NinetyNine.Model;

/// <summary>How a drill moves on from shot to shot, and what its score is.</summary>
public enum DrillKind
{
    /// <summary>
    /// Seven positions, easy to hard, starting in the middle. A make moves up
    /// one and a miss moves back one.
    /// </summary>
    Ladder = 0,

    /// <summary>A fixed number of shots, one point for each one made.</summary>
    Count = 1,

    /// <summary>
    /// Racks to run, at a level that moves with the results and carries over
    /// to the next session. Each <see cref="DrillShot"/> is a whole rack.
    /// </summary>
    Runout = 2,
}

/// <summary>What went wrong. Stored by name: append, never rename.</summary>
public enum DrillMiss
{
    /// <summary>The object ball stayed up.</summary>
    Pot = 0,

    /// <summary>The ball went down, but the cue ball finished in the wrong place.</summary>
    Position = 1,
}

/// <summary>
/// One shot at a drill. It says only what happened: which position or target
/// it was for follows from the shots before it, so <see cref="DrillScorer"/>
/// works that out and nothing stores it.
/// </summary>
public sealed record DrillShot
{
    public bool Made { get; init; }

    /// <summary>Why it missed, in drills where the cue ball has a target too.</summary>
    public DrillMiss? Miss { get; init; }

    /// <summary>Runout ladder: how many balls were left when the run ended, if the player said.</summary>
    public int? BallsLeft { get; init; }

    public DateTime At { get; init; } = DateTime.UtcNow;
}

/// <summary>One level of a runout ladder.</summary>
/// <param name="Balls">How many balls have to be run.</param>
/// <param name="Rack">What to rack.</param>
/// <param name="Order">What order they go in.</param>
/// <param name="ExtraBallInHand">Times the cue ball may be picked up again, after the one that follows the break.</param>
public sealed record RunoutLevel(int Balls, string Rack, string Order, int ExtraBallInHand);

/// <summary>
/// A drill. Any change that affects a score needs a new
/// <see cref="Version"/>, with the old one kept in the catalog, because
/// results are only compared within a version.
/// </summary>
public sealed record Drill
{
    public required string Id { get; init; }
    public int Version { get; init; } = 1;
    public required string Name { get; init; }
    public required DrillKind Kind { get; init; }

    /// <summary>What the player does, in our own words.</summary>
    public required string Summary { get; init; }

    /// <summary>What counts as making it.</summary>
    public required string Success { get; init; }

    public int Shots { get; init; } = 10;

    /// <summary>Targets shot in order, the same number of times each. Empty when every shot is the same.</summary>
    public IReadOnlyList<string> Targets { get; init; } = [];

    /// <summary>The levels of a <see cref="DrillKind.Runout"/>, easiest first.</summary>
    public IReadOnlyList<RunoutLevel> Levels { get; init; } = [];

    /// <summary>The cue ball has to finish somewhere, so a miss has two kinds.</summary>
    public bool NeedsPosition { get; init; }

    /// <summary>The session may stop once the top score is certain.</summary>
    public bool CanStopEarly { get; init; }

    /// <summary>The target is a sheet of paper, which is a bigger target on a smaller table.</summary>
    public bool HasPaperTarget { get; init; }

    /// <summary>Where the exact layout is. We link to it and never copy it.</summary>
    public string? LayoutUrl { get; init; }

    /// <summary>Where the idea came from, when the drill itself is ours.</summary>
    public string? IdeaUrl { get; init; }

    /// <summary>The player names the shot and picks how many.</summary>
    public bool IsOwnShot { get; init; }

    public int MaxScore => Kind switch
    {
        DrillKind.Ladder => DrillScorer.LadderCap,
        DrillKind.Runout => Levels.Count,
        _ => Shots,
    };
}

/// <summary>The drills on offer.</summary>
public static class DrillCatalog
{
    private const string Sheet = "https://billiarduniversity.org/documents/BU_Exam-I_Fundamentals.pdf#page=";

    // Descriptions are ours. The layouts belong to Billiard University, which
    // publishes no reuse terms, so they are linked and not reproduced.
    private static readonly Drill[] Everything =
    [
        new()
        {
            Id = "cut-ladder", Name = "Cut shots, backing up", Kind = DrillKind.Ladder, CanStopEarly = true,
            Summary = "Cut a ball near the foot rail into the corner. Each time you make it, the cue ball goes farther back.",
            Success = "The ball goes in. A scratch doesn't matter.",
            LayoutUrl = Sheet + "1",
        },
        new()
        {
            Id = "stop-ladder", Name = "Stop shots", Kind = DrillKind.Ladder, CanStopEarly = true, NeedsPosition = true,
            Summary = "Shoot straight in along the rail and stop the cue ball dead, from farther and farther away.",
            Success = "The ball goes in and the cue ball stops where the object ball was struck.",
            LayoutUrl = Sheet + "2",
        },
        new()
        {
            Id = "follow-ladder", Name = "Follow to a target", Kind = DrillKind.Ladder, CanStopEarly = true,
            NeedsPosition = true, HasPaperTarget = true,
            Summary = "Straight in, following through to a sheet of paper, as both balls back away from the pocket.",
            Success = "The ball goes in and the cue ball finishes on the paper or touching it.",
            LayoutUrl = Sheet + "3",
        },
        new()
        {
            Id = "draw-ladder", Name = "Draw to a box", Kind = DrillKind.Ladder, CanStopEarly = true, NeedsPosition = true,
            Summary = "Straight in, drawing back to the same box every time, as the cue ball starts farther away.",
            Success = "The ball goes in and the middle of the cue ball finishes inside the box.",
            LayoutUrl = Sheet + "4",
        },
        new()
        {
            Id = "stun-ladder", Name = "Stun to a target", Kind = DrillKind.Ladder, NeedsPosition = true, HasPaperTarget = true,
            Summary = "With ball in hand, stun a ball near the middle of the table into the side and send the cue ball to a target that keeps moving away.",
            Success = "The ball goes in and the cue ball finishes on the target, by the path on the sheet.",
            LayoutUrl = Sheet + "5",
        },
        new()
        {
            Id = "wagon-wheel", Name = "Wagon wheel", Kind = DrillKind.Count, Shots = 20, NeedsPosition = true,
            Targets = [.. Enumerable.Range(1, 10).Select(n => $"Ball {n}")],
            Summary = "Make the same shot into the side every time, and send the cue ball to hit each of ten balls around the rails. Two tries at each.",
            Success = "The ball goes in and the cue ball hits the ball you're on before it touches another cushion.",
            LayoutUrl = Sheet + "7",
        },
        new()
        {
            Id = "five-targets", Name = "Five targets", Kind = DrillKind.Count, Shots = 20, NeedsPosition = true, HasPaperTarget = true,
            Targets = [.. Enumerable.Range(1, 5).Select(n => $"Target {n}")],
            Summary = "Make the same shot into the corner every time, and leave the cue ball on each of five targets. Four tries at each, any route you like.",
            Success = "The ball goes in and the cue ball finishes on the target or touching it.",
            LayoutUrl = Sheet + "8",
        },
        new()
        {
            // The idea is Billiard University's. The levels are not: the
            // poolplayer agent made them up from scratch on 2026-12-16, and
            // the order of 5 and 6, 9 and 10, and 12 and 13 is a guess.
            Id = "runout-ladder", Name = "Runout ladder", Kind = DrillKind.Runout, Shots = 100,
            Summary = "Break, take ball in hand, and run the balls for your level. Run two out of three and you move up. Miss three in a row and you move down.",
            Success = "Every ball for your level goes down without a miss or a foul.",
            IdeaUrl = "https://billiarduniversity.org/testing/exams/",
            Levels =
            [
                new(3, "1, 2 and 3 in a small triangle", "Any order", 1),
                new(3, "1, 2 and 3 in a small triangle", "Any order", 0),
                new(6, "1 to 6 in three rows", "Any order", 1),
                new(6, "1 to 6 in three rows", "Any order", 0),
                new(6, "1 to 6 in three rows", "Lowest ball first", 0),
                new(10, "1 to 10 in four rows", "Any order", 1),
                new(10, "1 to 10 in four rows", "Any order", 0),
                new(8, "A full 8-ball rack", "Solids or stripes, then the 8", 1),
                new(8, "A full 8-ball rack", "Solids or stripes, then the 8", 0),
                new(9, "A 9-ball rack", "Lowest ball first", 1),
                new(9, "A 9-ball rack", "Lowest ball first", 0),
                new(10, "A 10-ball rack", "Lowest ball first", 0),
                new(15, "All fifteen", "Any order", 0),
                new(15, "All fifteen", "Lowest ball first", 0),
            ],
        },
        new()
        {
            Id = OwnShotId, Name = "Your own shot", Kind = DrillKind.Count, IsOwnShot = true,
            Summary = "The one that keeps beating you. Give it a name, set it up the same way each time, and count.",
            Success = "Whatever you decide, as long as it's the same every time.",
        },
    ];

    public const string OwnShotId = "own-shot";

    /// <summary>The current version of every drill, in the order to show them.</summary>
    public static IReadOnlyList<Drill> All { get; } =
        [.. Everything.GroupBy(d => d.Id).Select(g => g.MaxBy(d => d.Version)!)];

    public static Drill? Find(string id) => All.FirstOrDefault(d => d.Id == id);

    /// <summary>The version a session was shot under.</summary>
    public static Drill? Find(string id, int version) =>
        Everything.FirstOrDefault(d => d.Id == id && d.Version == version);
}
