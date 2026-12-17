namespace NinetyNine.Model;

/// <summary>Results at one position or level of a ladder, or at one target.</summary>
/// <param name="LeftTotal">
/// Runout ladder: balls left over all the misses that said. Random to
/// rotation: balls made before switching. Balls by the rack: all of them.
/// </param>
/// <param name="LeftCount">How many misses said, or how many racks it is over.</param>
public sealed record DrillStep(
    string Label, int Tries, int Made, int MissedPot, int MissedPosition, int LeftTotal = 0, int LeftCount = 0);

/// <summary>Everything that follows from the shots so far.</summary>
/// <param name="Step">Index into <paramref name="Steps"/> of the next shot, or of the last one when it is over.</param>
/// <param name="Score">The score, at most <see cref="Drill.MaxScore"/>. On a ladder it can still go down.</param>
/// <param name="OpenScore">A ladder's score with no ceiling, up to 14.</param>
/// <param name="IsOver">Every shot has been taken.</param>
/// <param name="IsSettled">No remaining shot can change the score, and the drill lets you stop.</param>
/// <param name="Moved">Runout ladder: what the last rack did to the level, +1, -1 or 0.</param>
/// <param name="AtThisLevel">Runout ladder: results since the level last changed, oldest first.</param>
public sealed record DrillState(
    int ShotsTaken, int ShotsLeft, int Made, int Step, IReadOnlyList<DrillStep> Steps,
    int Score, int OpenScore, bool IsOver, bool IsSettled,
    int Moved = 0, IReadOnlyList<bool>? AtThisLevel = null);

/// <summary>Works out a drill from its shots.</summary>
public static class DrillScorer
{
    /// <summary>Balls in a rack that starts in any order and ends lowest first.</summary>
    public const int SwitchBalls = 15;

    public const int LadderPositions = 7;
    public const int LadderStart = 4;
    public const int LadderCap = 10;

    /// <summary>Racks run out of the last <see cref="UpOutOf"/> that move a runout ladder up.</summary>
    public const int UpAfter = 2;
    public const int UpOutOf = 3;

    /// <summary>Misses in a row that move it down.</summary>
    public const int DownAfter = 3;

    public static DrillState Score(
        Drill drill, int plannedShots, IReadOnlyList<DrillShot> shots, int startLevel = 1)
    {
        ArgumentNullException.ThrowIfNull(drill);
        ArgumentNullException.ThrowIfNull(shots);

        if (drill.Kind == DrillKind.Runout) return Runout(drill, plannedShots, shots, startLevel);
        if (drill.Grid is { } grid) return Grid(grid, shots);
        if (drill.Kind == DrillKind.Paper) return Paper(shots);
        if (drill.Kind == DrillKind.Switch) return Switch(plannedShots, shots);
        if (drill.Kind == DrillKind.Tally) return Tally(drill, plannedShots, shots);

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

    /// <summary>One entry a cell, along each row in turn. The score is the share made, out of 100.</summary>
    private static DrillState Grid(DrillGrid grid, IReadOnlyList<DrillShot> cells)
    {
        var count = grid.Rows * grid.Columns;
        var made = cells.Sum(c => c.Points ?? 0);
        var score = (int)Math.Round(100.0 * made / (count * grid.ShotsEach), MidpointRounding.AwayFromZero);
        return new DrillState(
            cells.Count, Math.Max(0, count - cells.Count), made, Math.Min(cells.Count, count - 1),
            [.. Enumerable.Range(0, count).Select(i => new DrillStep(
                $"{i / grid.Columns + 1} away, {grid.Travel} {i % grid.Columns + 1}",
                i < cells.Count ? grid.ShotsEach : 0, i < cells.Count ? cells[i].Points ?? 0 : 0, 0, 0))],
            score, score, IsOver: cells.Count >= count, IsSettled: false);
    }

    private static DrillState Paper(IReadOnlyList<DrillShot> entries)
    {
        var total = entries.Count == 0 ? 0 : entries[0].Points ?? 0;
        return new DrillState(entries.Count, entries.Count == 0 ? 1 : 0, total, 0, [], total, total,
            IsOver: entries.Count > 0, IsSettled: false);
    }

    /// <summary>The points in one rack: a point a ball, and 2 for each made in order after a switch.</summary>
    public static int RackPoints(DrillShot rack) => (rack.Points ?? 0) + 2 * (rack.InOrder ?? 0);

    /// <summary>The run in the middle when they are put in order, or halfway between the middle two. Null with none.</summary>
    public static double? MiddleRun(IEnumerable<DrillShot> runs)
    {
        var sorted = runs.Select(RackPoints).Order().ToList();
        return sorted.Count == 0 ? null : (sorted[(sorted.Count - 1) / 2] + sorted[sorted.Count / 2]) / 2.0;
    }

    private static DrillState Tally(Drill drill, int plannedRacks, IReadOnlyList<DrillShot> racks)
    {
        var score = racks.Sum(RackPoints);
        var cleared = racks.Count(r => r.Made);
        var remaining = Math.Max(0, plannedRacks - racks.Count);
        var balls = racks.Count * drill.BallsEach;
        return new DrillState(racks.Count, remaining, cleared, 0,
            [
                new DrillStep(drill.Turn == "rack" ? "Racks run out" : $"{char.ToUpperInvariant(drill.Turn[0])}{drill.Turn[1..]}s of {drill.BallsEach}",
                    racks.Count, cleared, racks.Count - cleared, 0),
                new DrillStep("Balls made", balls, score, balls - score, 0, score, racks.Count),
            ],
            score, score, IsOver: remaining == 0, IsSettled: false);
    }

    private static DrillState Switch(int plannedRacks, IReadOnlyList<DrillShot> racks)
    {
        // A rack with nothing made in order was most likely missed before the
        // switch, so it says nothing about running them in order.
        var switched = racks.Where(r => r.InOrder > 0).ToList();
        var left = switched.Sum(r => SwitchBalls - (r.Points ?? 0));
        var inOrder = switched.Sum(r => r.InOrder!.Value);
        var cleared = racks.Count(r => r.Made);
        var score = racks.Sum(RackPoints);
        var remaining = Math.Max(0, plannedRacks - racks.Count);
        return new DrillState(racks.Count, remaining, cleared, 0,
            [
                new DrillStep("Racks cleared", racks.Count, cleared, racks.Count - cleared, 0),
                new DrillStep("Balls in order", left, inOrder, left - inOrder, 0,
                    switched.Sum(r => r.Points ?? 0), switched.Count),
            ],
            score, score, IsOver: remaining == 0, IsSettled: false);
    }

    private static DrillState Runout(Drill drill, int plannedRacks, IReadOnlyList<DrillShot> racks, int startLevel)
    {
        var top = drill.Levels.Count;
        var tries = new int[top];
        var run = new int[top];
        var leftTotal = new int[top];
        var leftCount = new int[top];
        var at = Math.Clamp(startLevel, 1, top) - 1;
        var moved = 0;

        // The count starts again at every level. "Two of the last three"
        // slides, so run, miss, run moves up, and so does miss, run, miss, run.
        var here = new List<bool>();
        foreach (var rack in racks)
        {
            tries[at]++;
            if (rack.Made) run[at]++;
            else if (rack.BallsLeft is { } balls)
            {
                leftTotal[at] += balls;
                leftCount[at]++;
            }
            here.Add(rack.Made);

            moved = 0;
            if (rack.Made && here.TakeLast(UpOutOf).Count(made => made) >= UpAfter) moved = 1;
            else if (here.Count >= DownAfter && here.TakeLast(DownAfter).All(made => !made)) moved = -1;
            if (moved == 0) continue;

            // At the top or the bottom the count still starts again.
            var next = Math.Clamp(at + moved, 0, top - 1);
            if (next == at) moved = 0;
            at = next;
            here.Clear();
        }

        var left = Math.Max(0, plannedRacks - racks.Count);
        return new DrillState(
            racks.Count, left, run.Sum(), at,
            [.. drill.Levels.Select((_, i) => new DrillStep($"Level {i + 1}", tries[i], run[i], tries[i] - run[i], 0, leftTotal[i], leftCount[i]))],
            at + 1, at + 1, IsOver: left == 0, IsSettled: false, moved, here);
    }
}
