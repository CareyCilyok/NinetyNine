namespace NinetyNine.Model;

/// <summary>
/// Scores a rack of any supported game by replaying its events.
///
/// <para>
/// <see cref="Rack.Events"/> is the record. Everything else on a rack (turns,
/// scores, winner) is a summary this class writes, so undo is "drop the last
/// event" and a correction is "replace one and replay".
/// </para>
/// </summary>
public static class RackEngine
{
    /// <summary>Works out the state of a rack from its events.</summary>
    public static RackReplay Replay(RackSetup setup, IReadOnlyList<TableEvent> events)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(events);

        var scorer = RackScorer.Create(setup);
        for (var i = 0; i < events.Count; i++)
        {
            // A refused event may have been half applied, so the state to
            // return is a fresh replay of the events before it.
            try
            {
                scorer.Apply(events[i]);
            }
            catch (RackRuleException e)
            {
                var upTo = RackScorer.Create(setup);
                for (var j = 0; j < i; j++) upTo.Apply(events[j]);
                return new RackReplay(upTo.State, i, e.Problem);
            }
        }

        return new RackReplay(scorer.State);
    }

    /// <summary>Adds an event to a rack. The rack is unchanged if the rules refuse it.</summary>
    public static RackReplay Record(Rack rack, RackSetup setup, TableEvent tableEvent)
    {
        ArgumentNullException.ThrowIfNull(rack);
        ArgumentNullException.ThrowIfNull(tableEvent);
        return Commit(rack, setup, [.. rack.Events, tableEvent]);
    }

    /// <summary>Removes the last event. Does nothing to a rack that has none.</summary>
    public static RackReplay Undo(Rack rack, RackSetup setup)
    {
        ArgumentNullException.ThrowIfNull(rack);
        return Commit(rack, setup, rack.Events.Count == 0 ? [] : rack.Events[..^1]);
    }

    /// <summary>
    /// Replaces one event and replays. If a later event no longer makes sense
    /// the rack is left alone and <see cref="RackReplay.FailedAt"/> names it.
    /// </summary>
    public static RackReplay Replace(Rack rack, RackSetup setup, int index, TableEvent tableEvent)
    {
        ArgumentNullException.ThrowIfNull(rack);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, rack.Events.Count);

        List<TableEvent> events = [.. rack.Events];
        events[index] = tableEvent;
        return Commit(rack, setup, events);
    }

    private static RackReplay Commit(Rack rack, RackSetup setup, List<TableEvent> events)
    {
        var replay = Replay(setup, events);
        if (!replay.Succeeded) return replay;

        var state = replay.State;
        rack.Discipline = setup.Discipline;
        rack.Events = events;
        rack.Turns = state.Turns;
        foreach (var turn in rack.Turns) turn.RackId = rack.RackId;
        rack.SeatScores = [.. state.Scores];
        rack.BreakingSeat = state.BreakingSeat;
        rack.WinningSeat = state.WinningSeat;
        rack.EndReason = state.EndReason;
        rack.CompletedAt = state.IsOver ? events[^1].At : null;
        return replay;
    }
}

/// <summary>Carries a refusal out of a scorer. Never leaves <see cref="RackEngine"/>.</summary>
internal sealed class RackRuleException(string code, string message) : Exception(message)
{
    public RackProblem Problem { get; } = new(code, message);
}
