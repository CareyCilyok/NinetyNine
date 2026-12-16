namespace NinetyNine.Model;

/// <summary>
/// Several drills shot one after another for one total. Each part is an
/// ordinary <see cref="DrillSession"/> marked with the <see cref="ExamRun"/> it
/// belongs to, so it counts toward that drill's own history as well.
/// </summary>
public sealed record Exam
{
    public required string Id { get; init; }
    public int Version { get; init; } = 1;
    public required string Name { get; init; }
    public required string Summary { get; init; }

    /// <summary>The drills, in order.</summary>
    public required IReadOnlyList<Drill> Parts { get; init; }

    public required string SourceUrl { get; init; }

    public int MaxScore => Parts.Sum(p => p.MaxScore);
}

/// <summary>Which sitting of which exam a drill session is part of.</summary>
public sealed record ExamRun
{
    public Guid RunId { get; init; } = Guid.NewGuid();
    public string ExamId { get; init; } = "";
    public int ExamVersion { get; init; } = 1;
}

/// <summary>The exams on offer.</summary>
public static class ExamCatalog
{
    private static Drill Part(string id) => DrillCatalog.Find(id, 1)!;

    private static readonly Exam[] Everything =
    [
        new()
        {
            Id = "fundamentals",
            Name = "Fundamentals exam",
            Summary = "Eight drills in one sitting: five ladders, ten shots to pot, the wagon wheel and five targets. A hundred shots at most, and about an hour.",
            SourceUrl = "https://billiarduniversity.org/documents/BU_Exam-I_Fundamentals.pdf",
            Parts =
            [
                Part("cut-ladder"), Part("stop-ladder"), Part("follow-ladder"), Part("draw-ladder"), Part("stun-ladder"),
                Part("ten-shots"), Part("wagon-wheel"), Part("five-targets"),
            ],
        },
    ];

    /// <summary>The current version of every exam.</summary>
    public static IReadOnlyList<Exam> All { get; } =
        [.. Everything.GroupBy(e => e.Id).Select(g => g.MaxBy(e => e.Version)!)];

    public static Exam? Find(string id) => All.FirstOrDefault(e => e.Id == id);

    public static Exam? Find(string id, int version) =>
        Everything.FirstOrDefault(e => e.Id == id && e.Version == version);
}
