using System.Globalization;
using NinetyNine.Model;
using NinetyNine.Services;

namespace NinetyNine.Web.Services;

/// <summary>The words the drill pages use.</summary>
public static class DrillText
{
    /// <summary>"Line of balls, 7", where the length matters.</summary>
    public static string Name(Drill drill, string? shotName) =>
        shotName ?? (drill.Lengths.Count > 0 ? $"{drill.Name}, {drill.BallsEach}" : drill.Name);

    /// <summary>"7", or "62%" for a player's own shot.</summary>
    public static string Result(Drill drill, double value) => drill.IsOwnShot
        ? $"{Math.Round(value).ToString(CultureInfo.InvariantCulture)}%"
        : Number(value);

    public static string Number(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>"4 of 10 racks", or shots.</summary>
    public static string Progress(DrillView view) => view.Drill.Kind == DrillKind.Runout
        ? $"Level {view.State.Score}"
        : $"{view.State.ShotsTaken} of {view.Session.PlannedShots} {Units(view.Drill)}";

    /// <summary>Each entry is a rack or an inning with a score of its own.</summary>
    public static bool ScoresRacks(Drill drill) => drill.Kind is DrillKind.Switch or DrillKind.Tally;

    /// <summary>What one entry is: a shot, a rack or an inning.</summary>
    public static string Unit(Drill drill) => drill.Kind switch
    {
        DrillKind.Runout or DrillKind.Switch => "rack",
        DrillKind.Tally => drill.Turn,
        _ => "shot",
    };

    public static string Units(Drill drill) => $"{Unit(drill)}s";

    /// <summary>What the next shot is for, and what it can do.</summary>
    public static string Next(DrillView view)
    {
        var state = view.State;
        if (view.Drill.Kind == DrillKind.Runout) return NextRack(view);
        if (view.Drill.IsRuns) return state.ShotsTaken == 0 ? "First run" : $"{Number(view.Result)} a run so far";
        if (ScoresRacks(view.Drill)) return $"{state.Score} so far";
        if (view.Drill.Grid is { } grid)
            return $"{Diamonds(state.Step / grid.Columns + 1)} away. {char.ToUpperInvariant(grid.Travel[0])}{grid.Travel[1..]} {Diamonds(state.Step % grid.Columns + 1)}.";
        if (view.Drill.Kind != DrillKind.Ladder)
            return view.Drill.Targets.Count > 0 ? state.Steps[state.Step].Label : $"{state.Made} made so far";

        var at = state.Step + 1;
        var up = at == DrillScorer.LadderPositions ? "Make it for an extra point" : $"Make it and go to {at + 1}";
        var down = at == 1 ? "miss and stay here" : $"miss and go to {at - 1}";
        return $"Position {at}. {up}, {down}.";
    }

    private static string Diamonds(int n) => n == 1 ? "1 diamond" : $"{n} diamonds";

    /// <summary>What moved, and what the next rack can do.</summary>
    private static string NextRack(DrillView view)
    {
        var state = view.State;
        var level = state.Step + 1;
        var here = state.AtThisLevel ?? [];
        var news = state.Moved switch { > 0 => $"Up to level {level}. ", < 0 => $"Down to level {level}. ", _ => "" };

        // Asking the scorer keeps these words and the rule from drifting apart.
        int After(bool made) => DrillScorer.Score(view.Drill, view.Session.PlannedShots + 1,
            [.. view.Session.Shots, new DrillShot { Made = made }], view.Session.StartLevel ?? 1).Moved;
        if (After(true) > 0) return $"{news}Run this one and go up.";
        if (After(false) < 0) return $"{news}Miss this one and go down.";
        if (here.Count == 0 && news.Length > 0) return news.TrimEnd();
        return level == view.Drill.Levels.Count ? "This is the top level." : "Run two out of three to go up.";
    }

    /// <summary>"The rack, the order" of a level, in a line.</summary>
    public static string Level(RunoutLevel level) =>
        $"{level.Rack}. {level.Order}{(level.ExtraBallInHand > 0 ? ", with a spare ball in hand" : "")}.";

    /// <summary>The score at the end, such as "7 out of 10".</summary>
    public static string Score(DrillView view)
    {
        var state = view.State;
        if (view.Drill.Kind == DrillKind.Runout) return $"Level {state.Score}, ran {state.Made} of {state.ShotsTaken}";
        if (view.Drill.IsOwnShot) return $"{state.Made} of {state.ShotsTaken} made";
        if (view.Drill.IsRuns && !view.IsPartial)
            return $"{Number(view.Result)} a run, best {view.Session.Shots.Max(DrillScorer.RackPoints)}";
        return view.IsPartial
            ? $"Stopped after {state.ShotsTaken} of {view.Session.PlannedShots}" + (ScoresRacks(view.Drill) ? $" {Units(view.Drill)}, with {state.Score}" : "")
            : view.Drill.Grid is { } grid
                ? $"{state.Score} out of 100, made {state.Made} of {grid.Rows * grid.Columns * grid.ShotsEach}"
                : $"{state.Score} out of {view.Drill.MaxScore}";
    }

    /// <summary>What waiting to switch cost on the racks that were cleared, or null when it cost nothing.</summary>
    public static string? WaitingCost(IEnumerable<DrillShot> racks)
    {
        var cleared = racks.Where(r => r.Made).ToList();
        var cost = cleared.Sum(r => r.Points ?? 0);
        return cost == 0 ? null
            : $"On the {(cleared.Count == 1 ? "rack" : $"{cleared.Count} racks")} you cleared, switching straight away would have been worth {cost} more.";
    }

    /// <summary>"3 missed, 2 out of position", or null when nothing was missed.</summary>
    public static string? Misses(Drill drill, DrillStep step)
    {
        if (drill.Kind == DrillKind.Switch)
            return step.LeftCount == 0 ? null : $"switched after {Number((double)step.LeftTotal / step.LeftCount)} balls on average";
        if (drill.Kind == DrillKind.Tally)
            return step.LeftCount == 0 ? null : $"{Number((double)step.LeftTotal / step.LeftCount)} {(drill.Turn == "inning" ? "an" : "a")} {drill.Turn} on average";
        if (step.LeftCount > 0)
            return $"{((double)step.LeftTotal / step.LeftCount).ToString("0.#", CultureInfo.InvariantCulture)} left on average when you missed";
        if (!drill.NeedsPosition || step.Tries == step.Made) return null;
        var parts = new List<string>();
        if (step.MissedPot > 0) parts.Add($"{step.MissedPot} missed");
        if (step.MissedPosition > 0) parts.Add($"{step.MissedPosition} out of position");
        return string.Join(", ", parts);
    }
}
