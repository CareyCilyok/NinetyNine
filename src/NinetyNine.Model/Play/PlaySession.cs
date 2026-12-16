namespace NinetyNine.Model;

/// <summary>Where a session stands. Stored by name: append, never rename.</summary>
public enum SessionStatus
{
    InProgress = 0,
    Completed = 1,
    Abandoned = 2,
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
    /// <see cref="RuleSet.Scoring"/>. Null plays on until somebody stops.
    /// </summary>
    public int? Target { get; init; }

    /// <summary>Balls or points that win one rack, such as 9 in a 9-7 game of One Pocket.</summary>
    public int? RackTarget { get; init; }

    /// <summary>Racks or points this side starts with.</summary>
    public int StartingScore { get; init; }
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
        if (Seats.Any(s => s.StartingScore >= s.Target))
            return new("BadTarget", "A side cannot start at its target.");

        if (Parts.Count == 0 || Parts.Select(p => p.Key).Distinct().Count() != Parts.Count)
            return new("BadParts", "A session needs at least one part, each with its own key.");
        foreach (var part in Parts)
        {
            if (RuleSet.Find(part.Discipline) is not { } rules)
                return new("GameNotSupported", "This game cannot be scored by the rack.");
            if (GhostSeat is not null && !rules.AllowsGhost)
                return new("NoGhost", "This game has no ghost version.");
            if (part.FirstBreakingSeat < 0 || part.FirstBreakingSeat >= Seats.Count
                || part.FirstBreakingSeat == GhostSeat)
                return new("BadBreaker", "The first break belongs to a side that is playing.");
        }

        return null;
    }
}
