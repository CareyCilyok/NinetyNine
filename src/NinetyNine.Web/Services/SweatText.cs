using NinetyNine.Model;
using NinetyNine.Services;

namespace NinetyNine.Web.Services;

/// <summary>The words a score is described in on the rail.</summary>
public static class SweatText
{
    /// <summary>"Thru 4", the way a scoreboard says it.</summary>
    public static string Thru(Game game) => game.CompletedFrames switch
    {
        0 => "Just broke",
        9 => "Final",
        var n => $"Thru {n}",
    };

    /// <summary>Who leads a match and by how much.</summary>
    public static string Gap(SweatView view)
    {
        var ordered = view.Cards.OrderByDescending(c => c.Game.TotalScore).ToList();
        var gap = ordered[0].Game.TotalScore - ordered[1].Game.TotalScore;
        if (gap == 0) return view.IsOver ? "Finished level" : "Dead even";
        return view.IsOver ? $"{ordered[0].Name} won by {gap}" : $"{ordered[0].Name} leads by {gap}";
    }

    /// <summary>The line at the top of the page, also read out when it changes.</summary>
    public static string Headline(SweatView view)
    {
        if (view.IsMatch) return Gap(view);
        var card = view.Cards[0];
        return card.Game.CompletedFrames == 0
            ? $"{card.Name} is on the table"
            : $"{card.Name}: {card.Game.TotalScore} {Thru(card.Game).ToLowerInvariant()}";
    }
}
