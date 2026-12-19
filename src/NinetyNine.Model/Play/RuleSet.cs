namespace NinetyNine.Model;

/// <summary>What a side collects to win a session.</summary>
public enum SessionScoring
{
    /// <summary>Racks won, to a race.</summary>
    RacksWon = 0,

    /// <summary>Points carried from rack to rack, to a total.</summary>
    Points = 1,
}

/// <summary>
/// How one game is racked and scored by <see cref="RackEngine"/>. Only games
/// played on a shared rack have one: 99 is scored by <see cref="Game"/>, and
/// snooker and three-cushion are declared but not supported.
///
/// <para>Sources and open points: docs/design/practice-games/04-game-rules-matrix.md.</para>
/// </summary>
public sealed record RuleSet(
    GameDiscipline Discipline,
    int BallsRacked,
    bool NumbersMatter,
    SessionScoring Scoring,
    int? DefaultRackTarget,
    bool AllowsGhost)
{
    /// <summary>The published defaults for this game.</summary>
    public SessionOptions DefaultOptions { get; init; } = new();

    /// <summary>
    /// The whole game is one <see cref="Rack"/>, racked again as the table
    /// empties, and is told in runs.
    /// </summary>
    public bool IsOneLongRack { get; init; }

    /// <summary>Whether balls are worth different amounts.</summary>
    public bool BallsHaveValues => NumbersMatter && RackValue != BallsRacked;

    /// <summary>What a whole rack is worth, where the number matters.</summary>
    public int RackValue => Enumerable.Range(1, BallsRacked).Sum(BallValue);

    /// <summary>Points for pocketing one ball, where the number matters.</summary>
    public Func<int, int> BallValue { get; init; } = static _ => 1;

    private static readonly IReadOnlyDictionary<GameDiscipline, RuleSet> All = new[]
    {
        // WPA section 4. There is no three-foul rule in 8-ball. The 8 on a legal break
        // wins, as rooms and leagues play it (owner, 2026-12-18); the WPA's choice to
        // spot it or break again is the option.
        new RuleSet(GameDiscipline.EightBall, 15, true, SessionScoring.RacksWon, null, AllowsGhost: true)
        {
            DefaultOptions = new SessionOptions { ThreeFouls = false, EightOnBreak = EightOnBreak.Wins },
        },

        // WPA section 5.
        new RuleSet(GameDiscipline.NineBall, 9, true, SessionScoring.RacksWon, null, AllowsGhost: true),

        // WPA section 6.
        new RuleSet(GameDiscipline.TenBall, 10, true, SessionScoring.RacksWon, null, AllowsGhost: true),

        // OnePocket.org rules, and WPA section 12 where they agree.
        new RuleSet(GameDiscipline.OnePocket, 15, false, SessionScoring.RacksWon, 8, AllowsGhost: false),

        // WPA section 13: nine balls to 5, fifteen balls to 8.
        new RuleSet(GameDiscipline.NineBallBanks, 9, false, SessionScoring.RacksWon, 5, AllowsGhost: false),
        new RuleSet(GameDiscipline.BankPool, 15, false, SessionScoring.RacksWon, 8, AllowsGhost: false),

        // WPA section 7. One game is one rack: the engine racks again as the
        // table empties, so a long run stays one turn.
        new RuleSet(GameDiscipline.StraightPool, 15, false, SessionScoring.Points, null, AllowsGhost: false)
        {
            IsOneLongRack = true,
        },

        // BCA rules, read from a secondary source.
        new RuleSet(GameDiscipline.Rotation, 15, true, SessionScoring.RacksWon, 61, AllowsGhost: false)
        {
            BallValue = static ball => ball,
        },

        // The inventor's rules, with his 2014 change to the break.
        new RuleSet(GameDiscipline.AmericanRotation, 15, true, SessionScoring.Points, null, AllowsGhost: false)
        {
            BallValue = static ball => ball <= 10 ? 1 : 2,
        },
    }.ToDictionary(r => r.Discipline);

    /// <summary>The rules for a game, or null when it is not scored by the rack.</summary>
    public static RuleSet? Find(GameDiscipline discipline) => All.GetValueOrDefault(discipline);

    /// <summary>The rules for a game the engine supports.</summary>
    public static RuleSet For(GameDiscipline discipline) =>
        Find(discipline) ?? throw new ArgumentOutOfRangeException(
            nameof(discipline), discipline, "This game is not scored by the rack engine.");

    /// <summary>Every game the engine can score.</summary>
    public static IReadOnlyCollection<RuleSet> Supported => All.Values.ToList();
}
