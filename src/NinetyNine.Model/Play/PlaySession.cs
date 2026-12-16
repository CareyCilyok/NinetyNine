namespace NinetyNine.Model;

/// <summary>Where a session stands. Stored by name: append, never rename.</summary>
public enum SessionStatus
{
    InProgress = 0,
    Completed = 1,
    Abandoned = 2,
}

/// <summary>What wins a session. Stored by name: append, never rename.</summary>
public enum SessionFormat
{
    /// <summary>The first side to reach its <see cref="Seat.Target"/>.</summary>
    Race = 0,

    /// <summary>
    /// An ahead set: the first side to lead by its <see cref="Seat.Target"/>,
    /// however many racks that takes.
    /// </summary>
    Ahead = 1,
}

/// <summary>The table a session was played on. Never limits what may be played.</summary>
public sealed record TableSpec
{
    public TableSize Size { get; init; } = TableSize.Unknown;

    /// <summary>How forgiving the pockets are, if anyone said.</summary>
    public PocketClass? Pockets { get; init; }

    /// <summary>What the table is, for <see cref="TableSize.Other"/>.</summary>
    public string? Description { get; init; }
}

/// <summary>Someone playing in a seat: an account, or a guest with a name.</summary>
public sealed record SeatPlayer
{
    public Guid? PlayerId { get; init; }
    public string? GuestName { get; init; }
}

/// <summary>
/// A 9-ball or 10-ball spot: balls that win the rack for the player who was
/// given it, besides the 9 or the 10. Any legal pot counts, called or not.
/// </summary>
public sealed record SpotBalls
{
    /// <summary>Balls that win: 6, 7 and 8 for "the 6 out" at 9-ball.</summary>
    public List<int> Balls { get; init; } = [];

    /// <summary>"The last 3": any ball wins once this many are left.</summary>
    public int? Last { get; init; }
}

/// <summary>
/// One side. Usually one person; a doubles pair or a team shares a seat, and
/// so shares a score.
/// </summary>
public sealed record Seat
{
    /// <summary>Who plays in this seat. Empty for the ghost.</summary>
    public List<SeatPlayer> Players { get; init; } = [];

    /// <summary>The ghost never shoots and wins every rack the player does not run.</summary>
    public bool IsGhost { get; init; }

    /// <summary>
    /// Racks or points that win the session, by the game's
    /// <see cref="RuleSet.Scoring"/>, or the lead that wins an ahead set.
    /// Null plays on until somebody stops.
    /// </summary>
    public int? Target { get; init; }

    /// <summary>Balls or points that win one rack, such as 9 in a 9-7 game of One Pocket.</summary>
    public int? RackTarget { get; init; }

    /// <summary>Racks or points this side starts with: games on the wire.</summary>
    public int StartingScore { get; init; }

    /// <summary>This side was given the breaks: it breaks every rack.</summary>
    public bool HasTheBreaks { get; init; }

    /// <summary>Extra winning balls this side was given, at 9-ball and 10-ball.</summary>
    public SpotBalls? Spot { get; init; }
}

/// <summary>
/// One activity within a session. A match has one part; an exam has one per
/// drill. Drill definitions arrive with the drill screens, so today a part is
/// always a game.
/// </summary>
public sealed record SessionPart
{
    /// <summary>Key of the only part of a session that has just one.</summary>
    public const string Main = "main";

    public string Key { get; init; } = Main;
    public GameDiscipline Discipline { get; init; }

    /// <summary>The seat that breaks the first rack.</summary>
    public int FirstBreakingSeat { get; init; }
}

/// <summary>
/// A sitting at the table: a match on shared racks, or solo play against the
/// ghost. NinetyNine games are not sessions; they stay in <see cref="Game"/>
/// and <see cref="Match"/>.
///
/// <para>The racks are separate <see cref="Rack"/> documents.</para>
/// </summary>
public sealed class PlaySession
{
    public Guid SessionId { get; set; } = Guid.NewGuid();

    /// <summary>Optional: plenty of play happens at a table with no venue on record.</summary>
    public Guid? VenueId { get; set; }

    public TableSpec Table { get; set; } = new();
    public SessionOptions Options { get; set; } = new();
    public SessionFormat Format { get; set; } = SessionFormat.Race;

    /// <summary>
    /// What the players agreed that the settings cannot say, in their words.
    /// Plain text, shown to whoever may see the session. Nothing is scored
    /// from it.
    /// </summary>
    public string? HandicapNote { get; set; }
    public List<Seat> Seats { get; set; } = [];
    public List<SessionPart> Parts { get; set; } = [];
    public SessionStatus Status { get; set; } = SessionStatus.InProgress;
    public int? WinningSeat { get; set; }
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }

    /// <summary>
    /// It has had a result at some point. An undo can reopen it, but from then
    /// on it is part of the other player's record and cannot be deleted.
    /// </summary>
    public bool HasHadResult { get; set; }

    /// <summary>Goes up with every save, so a stale page cannot overwrite a newer one.</summary>
    public long Version { get; set; }

    /// <summary>Account holders with a seat.</summary>
    public IEnumerable<Guid> PlayerIds =>
        Seats.SelectMany(s => s.Players).Select(p => p.PlayerId).OfType<Guid>().Distinct();

    /// <summary>The seat of the ghost, if it is playing.</summary>
    public int? GhostSeat
    {
        get
        {
            var index = Seats.FindIndex(s => s.IsGhost);
            return index < 0 ? null : index;
        }
    }

    /// <summary>Whether a score wins the session for a seat.</summary>
    public bool HasWon(int seat, IReadOnlyList<int> scores)
    {
        ArgumentNullException.ThrowIfNull(scores);
        var counted = Format == SessionFormat.Ahead ? scores[seat] - scores[(seat + 1) % scores.Count] : scores[seat];
        return counted >= Seats[seat].Target;
    }

    /// <summary>Says what is wrong with this session, or null when it can be played.</summary>
    public RackProblem? Validate()
    {
        if (Seats.Count is < 1 or > 2)
            return new("BadSeats", "A session has one side or two.");
        if (Seats.All(s => s.IsGhost) || Seats.Count(s => s.IsGhost) > 1)
            return new("BadSeats", "Someone has to play.");
        if (Seats.Any(s => s.IsGhost != (s.Players.Count == 0)))
            return new("BadSeats", "Every side needs a player, except the ghost.");
        if (Seats.SelectMany(s => s.Players)
            .Any(p => p.PlayerId is null == string.IsNullOrWhiteSpace(p.GuestName)))
            return new("BadPlayer", "A player is either an account or a named guest.");

        var accounts = Seats.SelectMany(s => s.Players).Select(p => p.PlayerId).OfType<Guid>().ToList();
        if (accounts.Count == 0)
            return new("BadPlayer", "At least one player needs an account.");
        if (accounts.Distinct().Count() != accounts.Count)
            return new("BadPlayer", "The same player cannot take two seats.");

        if (Seats.Any(s => s.Target is < 1 || s.RackTarget is < 1))
            return new("BadTarget", "A target has to be at least 1.");
        if (Seats.Any(s => s.StartingScore < 0))
            return new("BadTarget", "Games on the wire cannot be negative.");
        if (Format == SessionFormat.Ahead)
        {
            if (Seats.Count != 2 || Seats.Any(s => s.Target is null))
                return new("BadTarget", "An ahead set needs two sides and how many ahead wins it.");
            if (Parts.Any(p => RuleSet.Find(p.Discipline)?.Scoring == SessionScoring.Points))
                return new("BadFormat", "An ahead set is counted in racks, and this game is played to points.");
        }
        if (Enumerable.Range(0, Seats.Count).Any(i => HasWon(i, [.. Seats.Select(s => s.StartingScore)])))
            return new("BadTarget", "A side cannot start with the set already won.");
        if (Seats.Count(s => s.HasTheBreaks) > 1 || Seats.Any(s => s.HasTheBreaks && s.IsGhost))
            return new("BadBreaker", "Only one side can have the breaks, and the ghost never breaks.");

        if (Parts.Count == 0 || Parts.Select(p => p.Key).Distinct().Count() != Parts.Count)
            return new("BadParts", "A session needs at least one part, each with its own key.");
        if (Seats.Any(s => s.IsGhost && s.Spot is not null))
            return new("BadSpot", "The ghost never shoots, so a spot is no use to it.");
        foreach (var part in Parts)
        {
            if (RuleSet.Find(part.Discipline) is not { } rules)
                return new("GameNotSupported", "This game cannot be scored by the rack.");
            if (GhostSeat is not null && !rules.AllowsGhost)
                return new("NoGhost", "This game has no ghost version.");
            foreach (var spot in Seats.Select(s => s.Spot).OfType<SpotBalls>())
            {
                if (part.Discipline is not (GameDiscipline.NineBall or GameDiscipline.TenBall))
                    return new("BadSpot", "Only 9-ball and 10-ball have balls to spot.");
                if (spot.Balls.Any(b => b < 1 || b >= rules.BallsRacked)
                    || spot.Balls.Distinct().Count() != spot.Balls.Count
                    || spot.Last is < 2 || spot.Last >= rules.BallsRacked)
                    return new("BadSpot", "That is not a spot this game has.");
            }
            if (part.FirstBreakingSeat < 0 || part.FirstBreakingSeat >= Seats.Count
                || part.FirstBreakingSeat == GhostSeat)
                return new("BadBreaker", "The first break belongs to a side that is playing.");
        }

        return null;
    }
}
