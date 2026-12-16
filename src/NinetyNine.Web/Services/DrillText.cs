using System.Globalization;
using NinetyNine.Model;
using NinetyNine.Services;

namespace NinetyNine.Web.Services;

/// <summary>The words the drill pages use.</summary>
public static class DrillText
{
    public static string Name(Drill drill, string? shotName) => shotName ?? drill.Name;

    /// <summary>"7", or "62%" for a player's own shot.</summary>
    public static string Result(Drill drill, double value) => drill.IsOwnShot
        ? $"{Math.Round(value).ToString(CultureInfo.InvariantCulture)}%"
        : value.ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>What the next shot is for, and what it can do.</summary>
    public static string Next(DrillView view)
    {
        var state = view.State;
        if (view.Drill.Kind != DrillKind.Ladder)
            return view.Drill.Targets.Count > 0 ? state.Steps[state.Step].Label : $"{state.Made} made so far";

        var at = state.Step + 1;
        var up = at == DrillScorer.LadderPositions ? "Make it for an extra point" : $"Make it and go to {at + 1}";
        var down = at == 1 ? "miss and stay here" : $"miss and go to {at - 1}";
        return $"Position {at}. {up}, {down}.";
    }

    /// <summary>The score at the end, such as "7 out of 10".</summary>
    public static string Score(DrillView view)
    {
        var state = view.State;
        if (view.Drill.IsOwnShot) return $"{state.Made} of {state.ShotsTaken} made";
        return view.IsPartial
            ? $"Stopped after {state.ShotsTaken} of {view.Session.PlannedShots}"
            : $"{state.Score} out of {view.Drill.MaxScore}";
    }

    /// <summary>"3 missed, 2 out of position", or null when nothing was missed.</summary>
    public static string? Misses(Drill drill, DrillStep step)
    {
        if (!drill.NeedsPosition || step.Tries == step.Made) return null;
        var parts = new List<string>();
        if (step.MissedPot > 0) parts.Add($"{step.MissedPot} missed");
        if (step.MissedPosition > 0) parts.Add($"{step.MissedPosition} out of position");
        return string.Join(", ", parts);
    }
}
