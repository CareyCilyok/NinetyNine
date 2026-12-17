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

    /// <summary>
    /// Every distance against every other, a few shots at each. Each
    /// <see cref="DrillShot"/> is a whole cell, with how many were made.
    /// </summary>
    Grid = 3,

    /// <summary>Shot from the author's own sheets. Only the total is recorded.</summary>
    Paper = 4,

    /// <summary>
    /// Racks of fifteen. Any ball is worth 1 until the player switches to
    /// lowest ball first, and from then on a ball is worth 2. Each
    /// <see cref="DrillShot"/> is a whole rack.
    /// </summary>
    Switch = 5,

    /// <summary>
    /// Racks or innings worth a point a ball, up to <see cref="Drill.BallsEach"/>.
    /// Each <see cref="DrillShot"/> is a whole one.
    /// </summary>
    Tally = 6,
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

    /// <summary>
    /// Shots made in one cell of a grid, the total of a drill scored on paper,
    /// the balls made in any order in a <see cref="DrillKind.Switch"/> rack, or
    /// all of them in a <see cref="DrillKind.Tally"/> rack.
    /// </summary>
    public int? Points { get; init; }

    /// <summary>A <see cref="DrillKind.Switch"/> rack: the balls made lowest first, after switching.</summary>
    public int? InOrder { get; init; }

    public DateTime At { get; init; } = DateTime.UtcNow;
}

/// <summary>The two distances a grid sets against each other, in diamonds.</summary>
/// <param name="Rows">Distances between the cue ball and the object ball, from one diamond up.</param>
/// <param name="Columns">Distances the cue ball has to travel, from one diamond up.</param>
/// <param name="ShotsEach">Shots at every combination.</param>
/// <param name="Travel">What the cue ball does: "draw back" or "follow".</param>
public sealed record DrillGrid(int Rows, int Columns, int ShotsEach, string Travel);

/// <summary>One length of a drill that can be set up with more or fewer balls.</summary>
/// <param name="Balls">How many balls are set up.</param>
/// <param name="LayoutUrl">The sheet that shows where they go.</param>
public sealed record DrillLength(int Balls, string LayoutUrl);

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

    /// <summary>The distances of a <see cref="DrillKind.Grid"/>.</summary>
    public DrillGrid? Grid { get; init; }

    /// <summary>The most balls in each turn of a <see cref="DrillKind.Tally"/>.</summary>
    public int BallsEach { get; init; }

    /// <summary>What one turn of a <see cref="DrillKind.Tally"/> is called: a rack, an inning or a run.</summary>
    public string Turn { get; init; } = "rack";

    /// <summary>
    /// The lengths on offer, shortest first. Empty when there is only one. A
    /// session keeps the one it was shot at, and they are never compared.
    /// </summary>
    public IReadOnlyList<DrillLength> Lengths { get; init; } = [];

    /// <summary>A run drill: its result is the average run, not a total.</summary>
    public bool IsRuns => Kind == DrillKind.Tally && Turn == "run";

    /// <summary>Balls made on the break of a <see cref="DrillKind.Tally"/> count. Otherwise they go back up.</summary>
    public bool BreakCounts { get; init; }

    /// <summary>The highest total of a <see cref="DrillKind.Paper"/>.</summary>
    public int PaperMax { get; init; }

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
        DrillKind.Grid => 100,
        DrillKind.Paper => PaperMax,
        DrillKind.Switch => Shots * 2 * DrillScorer.SwitchBalls,
        DrillKind.Tally => Shots * BallsEach,
        _ => Shots,
    };
}

/// <summary>The drills on offer.</summary>
public static class DrillCatalog
{
    private const string Docs = "https://billiarduniversity.org/documents/";
    private const string Sheet = Docs + "BU_Exam-I_Fundamentals.pdf#page=";

    /// <summary>An exam we only keep the total of, because it needs its author's diagrams.</summary>
    private static Drill OnPaper(string id, string name, int max, string summary, string file) => new()
    {
        Id = id,
        Name = name,
        Kind = DrillKind.Paper,
        Shots = 1,
        PaperMax = max,
        Summary = summary,
        Success = "Score it the way the sheet says, then enter the total here.",
        LayoutUrl = Docs + file,
    };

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
            Id = "ten-shots", Name = "Ten shots to pot", Kind = DrillKind.Count, Shots = 10,
            Targets = [.. Enumerable.Range(1, 10).Select(n => $"Shot {n}")],
            Summary = "Ten different shots, one try at each: five from one cue ball spot, then five from another.",
            Success = "The ball goes in and the cue ball doesn't.",
            LayoutUrl = Sheet + "6",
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
            Id = "draw-grid", Name = "Draw grid", Kind = DrillKind.Grid, Shots = 16,
            Grid = new(4, 4, 3, "draw back"),
            Summary = "Draw the cue ball back one to four diamonds, from one to four diamonds away. Three shots at each of the sixteen.",
            Success = "The ball goes in, the cue ball stops within half a diamond of the distance, and it stays within a diamond of the side rail.",
            LayoutUrl = Docs + "BU_Exam-VII_Draw_Matrix_Drill.pdf",
        },
        new()
        {
            Id = "follow-grid", Name = "Follow grid", Kind = DrillKind.Grid, Shots = 25,
            Grid = new(5, 5, 3, "follow"),
            Summary = "Follow one to five diamonds, from one to five diamonds away. Three shots at each of the twenty-five. If the cue ball reaches the end rail, count the rest coming back.",
            Success = "The ball goes in, the cue ball stops within half a diamond of the distance, and it stays within a diamond of the side rail.",
            LayoutUrl = Docs + "BU_Exam-VIII_Follow_Matrix_Drill.pdf",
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
            // Mike Page's Fargo practice game, as Bob Jewett describes it. Not
            // called that here, because it reads as a FargoRate rating.
            Id = "random-rotation", Name = "Random to rotation", Kind = DrillKind.Switch, Shots = 10,
            Summary = "Run a rack of fifteen in any order, then switch to lowest ball first for double points. When you switch is up to you. Ten racks.",
            Success = "Call every ball. The rack ends when you miss, foul or clear the table.",
            IdeaUrl = "https://www.sfbilliards.com/articles/2000.pdf",
        },
        new()
        {
            // The 10-ball ghost, scored by balls. The rules come from the
            // thread; that an early 10 counts and the run goes on is ours.
            Id = "ten-ball-balls", Name = "10-ball by balls", Kind = DrillKind.Tally, Shots = 10, BallsEach = 10, BreakCounts = true,
            Summary = "Break a 10-ball rack, take ball in hand, and run as many as you can, lowest ball first. A point a ball, over ten racks.",
            Success = "Keep going until you miss, foul or run out.",
            IdeaUrl = "https://forums.azbilliards.com/threads/10-ball-ghost-speed-rating-system.35069/",
        },
        new()
        {
            // Jerry Briesath's game, by the rules Bob Jewett cites from the BCA book.
            Id = "equal-offense", Name = "Equal Offense", Kind = DrillKind.Tally, Shots = 10, BallsEach = 20, Turn = "inning",
            Summary = "Break fifteen balls open, then run up to twenty, any ball you like, racking again as you go. Ten innings.",
            Success = "Keep going until you miss, foul or make the twentieth.",
            IdeaUrl = "https://www.snooker.org/Doc/FAQ.shtml",
        },
        new()
        {
            // The sheets score the better of two tries. The number of runs,
            // and scoring their average, are ours.
            Id = "line-of-balls", Name = "Line of balls", Kind = DrillKind.Tally, Shots = 10, BallsEach = 10, Turn = "run",
            Summary = "Balls in a line up the middle of the table. Run them in number order, into any pocket. Ten runs.",
            Success = "Keep going until you miss, scratch or touch another ball.",
            LayoutUrl = Docs + "BU_Exam-II_Skills-Doctorate.pdf#page=1",
            Lengths =
            [
                new(4, Docs + "BU_Exam-II_Skills-Bachelors.pdf#page=1"),
                new(7, Docs + "BU_Exam-II_Skills-Masters.pdf#page=1"),
                new(10, Docs + "BU_Exam-II_Skills-Doctorate.pdf#page=1"),
            ],
        },
        new()
        {
            Id = "rail-cuts", Name = "Rail cuts", Kind = DrillKind.Tally, Shots = 5, BallsEach = 15, Turn = "run",
            Summary = "Balls spread along the rails. Clear them in any order, with no combinations. Five runs.",
            Success = "Keep going until you miss, scratch or touch another ball.",
            LayoutUrl = Docs + "BU_Exam-II_Skills-Doctorate.pdf#page=2",
            Lengths =
            [
                new(7, Docs + "BU_Exam-II_Skills-Bachelors.pdf#page=2"),
                new(11, Docs + "BU_Exam-II_Skills-Masters.pdf#page=2"),
                new(15, Docs + "BU_Exam-II_Skills-Doctorate.pdf#page=2"),
            ],
        },
        new()
        {
            Id = OwnShotId, Name = "Your own shot", Kind = DrillKind.Count, IsOwnShot = true,
            Summary = "The one that keeps beating you. Give it a name, set it up the same way each time, and count.",
            Success = "Whatever you decide, as long as it's the same every time.",
        },
        OnPaper("skills-1", "Skills exam, Bachelors level", 54,
            "Ten skills: running balls, patterns, safeties, kicks, banks, jumps and breaks. The easiest of three versions.",
            "BU_Exam-II_Skills-Bachelors.pdf"),
        OnPaper("skills-2", "Skills exam, Masters level", 77,
            "The same ten skills with harder layouts and more shots.", "BU_Exam-II_Skills-Masters.pdf"),
        OnPaper("skills-3", "Skills exam, Doctorate level", 100,
            "The same ten skills at their hardest. Meant for a nine-foot table.", "BU_Exam-II_Skills-Doctorate.pdf"),
        OnPaper("advanced-shots", "Advanced shots", 100,
            "Twenty-five shots, up to three tries each, with power draw, jumps and massés.", "BU_Exam-III_Advanced_Shots.pdf"),
        OnPaper("placement", "Placement pool", 100,
            "Eighteen set layouts to run from ball in hand. Start at 100 and take off a point for every ball left.",
            "BU_Exam-V_Placement_Pool_Challenge.pdf"),
        OnPaper("safeties", "Safety exam", 100,
            "Twenty safeties, two tries each. You judge whether the cue ball is hidden.", "BU_Exam-VI_Safety_Challenge.pdf"),
        OnPaper("all-in-one", "All in one pocket", 15,
            "Run a set number of balls into one pocket within a budget of strokes. Enter the level you finish at.",
            "BU_Exam-IX_All-in-One.pdf"),
        OnPaper("sidespin", "Sidespin exam", 100,
            "Twenty shots that need english to get to the 8, two tries each.", "BU_Exam-X_Sidespin_Challenge.pdf"),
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
