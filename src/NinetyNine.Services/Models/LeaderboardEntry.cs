namespace NinetyNine.Services.Models;

/// <summary>
/// A single entry in the global leaderboard.
/// </summary>
public record LeaderboardEntry(
    Guid PlayerId,
    string DisplayName,
    int GamesPlayed,
    double AverageScore,
    int BestScore);
