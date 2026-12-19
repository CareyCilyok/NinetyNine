using NinetyNine.Model;

namespace NinetyNine.Web.Services;

/// <summary>
/// The frame a player is entering on a scoring screen: break bonus, break
/// scratch, and the balls tapped so far. One implementation of the entry rules
/// for every screen that scores a frame — the solo screen and the match screen
/// once had separate copies, and they drifted (a match frame could score the
/// break bonus with no ball; the solo one could not).
/// </summary>
public sealed class FrameEntryBuffer
{
    /// <summary>The most the break bar (editing a finished frame) counts to. It means this many or more.</summary>
    public const int MostOnBreak = 3;

    private HashSet<int> _balls = new();
    private int? _onBreak;

    public bool BreakBonus { get; private set; }

    /// <summary>
    /// The break has been taken (feedback 003): the balls tapped before it are the
    /// balls made on the break, so their number is known exactly. Until then the
    /// screen asks only for those balls and whether it was a scratch.
    /// </summary>
    public bool BreakDone { get; private set; }

    // Somebody said none went down on the break, scratch or not.
    private bool _saidNone;

    // A scratch called before the break is taken.
    private bool _scratchCalled;

    /// <summary>Scratch is showing: called before the break, or recorded with it.</summary>
    public bool ScratchCalled => BreakDone ? BreakScratch : _scratchCalled;

    /// <summary>Before the break: says it was, or was not, a scratch.</summary>
    public void CallScratch() => _scratchCalled = !_scratchCalled;

    /// <summary>What taking the break would record, for the Break button.</summary>
    public string BreakText(bool isEfren) => (_balls.Count, _scratchCalled) switch
    {
        (_, true) when isEfren => "frame over · 0",
        (0, true) => "scratch",
        (var n, true) => $"{n} down, scratch · no bonus",
        (0, _) => "dry",
        (var n, _) => $"{n} down · +1",
    };
    public bool BreakScratch { get; private set; }
    public IReadOnlySet<int> Balls => _balls;

    /// <summary>Balls made on the break. No bonus and no scratch is a dry break; otherwise null is "nobody said".</summary>
    public int? BallsOnBreak => _onBreak ?? (_saidNone || !(BreakBonus || BreakScratch) ? 0 : null);

    /// <summary>The entry as it stands.</summary>
    public FrameEntry Entry => new(BreakBonus, _balls.ToArray(), BreakScratch, BallsOnBreak);

    public bool HasInput => BreakBonus || BreakScratch || _balls.Count > 0;

    /// <summary>
    /// Takes the break: every ball tapped so far went down on it. The bonus is 1
    /// for any ball and no scratch. The balls stay tapped, because they still score.
    /// </summary>
    /// <returns><c>true</c> when it was an Efren scratch, which ends the frame at 0/0/0.</returns>
    public bool TakeBreak(bool isEfren)
    {
        var scratch = _scratchCalled;
        _scratchCalled = false;
        var made = _balls.Count;
        _onBreak = made > 0 ? made : null;
        _saidNone = made == 0;
        BreakScratch = scratch;
        BreakBonus = made > 0 && !scratch;
        BreakDone = true;
        if (!(scratch && isEfren)) return false;

        _balls = new();
        return true;
    }

    public void ToggleBall(int ball, bool isEfren)
    {
        // An Efren scratch frame is 0/0/0. Tapping a ball on one (reopened by
        // Undo or an edit) means "it was not a scratch after all".
        if (isEfren) NotAScratch();
        if (!_balls.Add(ball)) _balls.Remove(ball);
    }

    /// <summary>
    /// The break bar: one tap for each ball made on the break, and after
    /// <see cref="MostOnBreak"/> back to none. The bonus is 1 however many.
    /// </summary>
    public void ToggleBreak(bool isEfren)
    {
        if (BreakScratch)
        {
            if (!isEfren) return;   // standard: a scratch forfeits the bonus
            NotAScratch();          // Efren: see ToggleBall
            if (BreakBonus) return;
        }

        var next = BreakBonus ? (_onBreak ?? 1) + 1 : 1;
        _onBreak = next > MostOnBreak ? null : next;
        BreakBonus = _onBreak is not null;
    }

    /// <summary>It was not a scratch after all, so balls made on the break earn their bonus again.</summary>
    private void NotAScratch()
    {
        if (!BreakScratch) return;
        BreakScratch = false;
        BreakBonus = _onBreak > 0;
    }

    /// <summary>All nine balls. The break bonus is a separate fact and is left as it is.</summary>
    public void AllNine(bool isEfren)
    {
        if (isEfren) NotAScratch();
        _balls = new HashSet<int> { 1, 2, 3, 4, 5, 6, 7, 8, 9 };
    }

    public void Clear()
    {
        _balls = new();
        _onBreak = null;
        BreakBonus = false;
        BreakScratch = false;
        BreakDone = false;
        _saidNone = false;
        _scratchCalled = false;
    }

    /// <summary>
    /// Scratch on the break. Standard game: a toggle — the bonus is forfeited,
    /// the balls are kept, the inning continues. Efren game: the frame is over
    /// at 0/0/0; a scratch already showing is switched off instead.
    /// </summary>
    /// <returns>
    /// <c>true</c> when the frame is now a fresh Efren scratch, which the
    /// caller should commit at once (unless it is editing a finished frame).
    /// </returns>
    public bool ToggleScratch(bool isEfren)
    {
        if (BreakScratch)
        {
            NotAScratch();
            return false;
        }

        if (!isEfren)
        {
            BreakScratch = true;
            BreakBonus = false;
            return false;
        }

        BreakBonus = false;
        _balls = new();
        BreakScratch = true;
        return true;
    }

    public void Apply(FrameEntry entry)
    {
        BreakBonus = entry.BreakBonus;
        BreakScratch = entry.BreakScratch;
        _onBreak = entry.BallsOnBreak > 0 ? entry.BallsOnBreak : null;
        _balls = new HashSet<int>(entry.BallsPocketed);
        _saidNone = entry.BallsOnBreak == 0;
        BreakDone = true;
    }

    /// <summary>Puts a restored entry back before its break, as it was saved.</summary>
    private void BeforeTheBreak()
    {
        _scratchCalled = BreakScratch;
        BreakDone = false;
        BreakBonus = false;
        BreakScratch = false;
        _onBreak = null;
        _saidNone = false;
    }

    /// <summary>
    /// Loads a finished frame for editing. A frame recorded as a bare count has
    /// no ball set: the bonus is kept and the balls must be entered again.
    /// </summary>
    /// <returns><c>true</c> when the frame had no ball set on record.</returns>
    public bool ApplyFrame(Frame frame)
    {
        if (Of(frame) is { } stored)
        {
            Apply(stored);
            return false;
        }

        Clear();
        BreakBonus = frame.BreakBonus == 1;
        return true;
    }

    /// <summary>The entry a finished frame was recorded with, or null when it predates stored ball sets.</summary>
    public static FrameEntry? Of(Frame frame) =>
        frame.BallsPocketed is null
            ? null
            : new FrameEntry(frame.BreakBonus == 1, frame.BallsPocketed.ToArray(), frame.BreakScratch, frame.BallsOnBreak);

    // Storage form "b|s|1,4,9|2": break bonus, break scratch, balls, balls on
    // the break. The last part is missing in an entry saved before it existed.
    // A fifth part says whether the break had been taken; an entry without one had.
    // Before the break, the scratch part is the scratch called so far.
    public string Serialize() =>
        $"{(BreakBonus ? 1 : 0)}|{(ScratchCalled ? 1 : 0)}|{string.Join(',', _balls.Order())}|{_onBreak}|{(BreakDone ? 1 : 0)}";

    /// <summary>
    /// Puts back an entry from <see cref="Serialize"/>, before or after its break as it
    /// was. Nothing happens to a value that does not parse.
    /// </summary>
    /// <param name="onlyIfStarted">Leave a frame alone that had nothing in it yet.</param>
    /// <returns><c>true</c> when the entry was put back.</returns>
    public bool Restore(string? saved, bool onlyIfStarted = false)
    {
        if (!TryParse(saved, out var entry)) return false;

        var parts = saved!.Split('|');
        var afterBreak = parts is not [_, _, _, _, "0"];
        var started = entry.BreakBonus || entry.BreakScratch || entry.BallsPocketed.Count > 0
            || afterBreak && parts.Length == 5;
        if (onlyIfStarted && !started) return false;

        Apply(entry);
        if (!afterBreak) BeforeTheBreak();
        return true;
    }

    public static bool TryParse(string? value, out FrameEntry entry)
    {
        entry = FrameEntry.Empty;
        var parts = value?.Split('|');
        if (parts is not { Length: 3 or 4 or 5 }) return false;

        var balls = new List<int>();
        foreach (var token in parts[2].Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(token, out var b) || b is < 1 or > 9 || balls.Contains(b)) return false;
            balls.Add(b);
        }

        int? onBreak = null;
        if (parts is [_, _, _, { Length: > 0 } last, ..])
        {
            if (!int.TryParse(last, out var n) || n is < 1 or > 9) return false;
            onBreak = n;
        }

        entry = new FrameEntry(parts[0] == "1", balls, parts[1] == "1", onBreak);
        return true;
    }
}
