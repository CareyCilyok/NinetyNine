using NinetyNine.Model;
using NinetyNine.Services.Models;

namespace NinetyNine.Web.Services;

/// <summary>The words the break page uses.</summary>
public static class BreakText
{
    /// <summary>Below this many, a count is more honest than a percentage.</summary>
    public const int EnoughForPercent = 20;

    /// <summary>"58%", or "7 of 12" where there are too few for a percentage to mean much.</summary>
    public static string Share(int part, int whole) =>
        whole < EnoughForPercent ? $"{part} of {whole}" : RaceText.Percent(part, whole);

    /// <summary>"The last 100 breaks", "12 breaks".</summary>
    public static string Breaks(int n) =>
        n == 1 ? "1 break" : n >= BreakRecord.Window ? $"The last {n} breaks" : $"{n} breaks";

    /// <summary>What followed a good break against what followed the others, or null with nothing to compare.</summary>
    public static string? After(BreakRecord r)
    {
        // Two or three racks on one side would say nothing.
        if (r.AfterMade.Count < 5 || r.AfterOther.Count < 5) return null;

        var (made, other) = (Percent(r.AfterMade.Rate), Percent(r.AfterOther.Rate));
        return RuleSet.Find(r.Game) is null
            ? $"After making a ball you ran {made} of the balls left. After other breaks, {other}."
            : $"After making a ball you won {made} of the games. After other breaks, {other}.";
    }

    /// <summary>"Up from 52% over the 100 before", or null until there are that many.</summary>
    public static string? Trend(BreakRecord r)
    {
        if (r.MadeBefore is not { } before) return null;
        var (was, now) = (Percent(before), Percent((double)r.Made / r.Breaks));
        var word = now == was ? "Same as" : (double)r.Made / r.Breaks > before ? "Up from" : "Down from";
        return $"{word} {was} over the {BreakRecord.Window} before";
    }

    private static string Percent(double rate) => $"{Math.Round(100 * rate)}%";
}
