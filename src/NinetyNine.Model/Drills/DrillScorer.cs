namespace NinetyNine.Model;

/// <summary>Results at one position of a ladder, or at one target.</summary>
public sealed record DrillStep(string Label, int Tries, int Made, int MissedPot, int MissedPosition);

/// <summary>Everything that follows from the shots so far.</summary>
/// <param name="Step">Index into <paramref name="Steps"/> of the next shot, or of the last one when it is over.</param>
/// <param name="Score">The score, at most <see cref="Drill.MaxScore"/>. On a ladder it can still go down.</param>
/// <param name="OpenScore">A ladder's score with no ceiling, up to 14.</param>
/// <param name="IsOver">Every shot has been taken.</param>
/// <param name="IsSettled">No remaining shot can change the score, and the drill lets you stop.</param>
public sealed record DrillState(
    int ShotsTaken, int ShotsLeft, int Made, int Step, IReadOnlyList<DrillStep> Steps,
    int Score, int OpenScore, bool IsOver, bool IsSettled);

/// <summary>Works out a drill from its shots.</summary>
public static class DrillScorer
{
    public const int LadderPositions = 7;
    public const int LadderStart = 4;
    public const int LadderCap = 10;

    public static DrillState Score(Drill drill, int plannedShots, IReadOnlyList<DrillShot> shots)
    {
        ArgumentNullException.ThrowIfNull(drill);
        ArgumentNullException.ThrowIfNull(shots);

        var labels = drill.Kind == DrillKind.Ladder
            ? [.. Enumerable.Range(1, LadderPositions).Select(n => $"Position {n}")]
            : drill.Targets.Count > 0 ? drill.Targets : ["All shots"];
        var tries = new int[labels.Count];
        var made = new int[labels.Count];
        var pot = new int[labels.Count];
        var position = new int[labels.Count];

        var left = Math.Max(0, plannedShots - shots.Count);
        var at = drill.Kind == DrillKind.Ladder ? LadderStart - 1 : 0;
        var extra = 0;
        for (var i = 0; i < shots.Count; i++)
        {
            var shot = shots[i];
            if (drill.Kind == DrillKind.Count) at = TargetOf(i);
            tries[at]++;
            if (shot.Made) made[at]++;
            else if (shot.Miss == DrillMiss.Position) position[at]++;
            else pot[at]++;

            if (drill.Kind != DrillKind.Ladder) continue;
            if (shot.Made && at == LadderPositions - 1) extra++;
            at = Math.Clamp(at + (shot.Made ? 1 : -1), 0, LadderPositions - 1);
        }

        if (drill.Kind == DrillKind.Count && left > 0) at = TargetOf(shots.Count);

        var total = made.Sum();
        var open = drill.Kind == DrillKind.Ladder ? at + 1 + extra : total;
        var worst = Math.Max(1, at + 1 - left) + extra;
        return new DrillState(
            shots.Count, left, total, at,
            [.. labels.Select((label, i) => new DrillStep(label, tries[i], made[i], pot[i], position[i]))],
            drill.Kind == DrillKind.Ladder ? Math.Min(LadderCap, open) : open,
            open,
            IsOver: left == 0,
            IsSettled: drill.CanStopEarly && left > 0 && worst >= LadderCap);

        int TargetOf(int shot) => Math.Min(labels.Count - 1, shot * labels.Count / Math.Max(1, plannedShots));
    }
}
