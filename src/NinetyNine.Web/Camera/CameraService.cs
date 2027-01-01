using System.Text.Json;
using Microsoft.Extensions.Options;
using NinetyNine.Services;
using NinetyNine.Web.Services;

namespace NinetyNine.Web.Camera;

public sealed record CameraWatch(Guid WatchId, string OfferSdp);

/// <summary>A camera that started: Cloudflare's answer, the id that stops it, the table, and how many are playing.</summary>
public sealed record CameraStarted(string AnswerSdp, Guid StartId, Guid TableId, int Playing);

/// <summary>
/// A player's camera, and friends watching it. Who may do either is the sweat rules, asked again on every change of
/// score and every half minute, so turning off "friends can sweat", unfriending or blocking stops the video within
/// that time, and the end of the game stops it too. Video never passes through this server: it goes from the
/// player's browser to Cloudflare and from there to each friend. This keeps who is connected to what, in memory,
/// like the <see cref="Rail"/>; a restart ends every camera, as it ends every page.
/// </summary>
public sealed class CameraService : IAsyncDisposable
{
    public const string CameraOff = "CameraOff";
    public const string NotYourTable = "NotYourTable";
    public const string CameraInUse = "CameraInUse";
    public const string NotAvailable = "CameraNotAvailable";
    private const string Picture = "camera";
    private const string Sound = "sound";

    private readonly IRealtimeClient _cloudflare;
    private readonly ICameraTables _tables;
    private readonly ILogger<CameraService> _log;
    private readonly bool _configured;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<Guid, Sender> _senders = [];     // by table
    private readonly Dictionary<Guid, Watcher> _watchers = [];   // by watch id
    private readonly List<(string SessionId, IReadOnlyList<string> Mids)> _unclosed = [];   // closes Cloudflare didn't confirm
    private readonly Rail _rail;
    private readonly Timer _timer;

    private sealed record Sender(Guid PlayerId, CameraTable Table, IReadOnlyCollection<Guid> PlayerIds, string SessionId,
        IReadOnlyList<string> Mids, bool HasSound, Guid StartId);
    private sealed record Watcher(Guid ViewerId, Guid TableId, CameraTable Table, string SessionId, IReadOnlyList<string> Mids);

    public CameraService(IRealtimeClient cloudflare, ICameraTables tables, Rail rail, IOptions<RealtimeOptions> options,
        ILogger<CameraService> log, TimeSpan? recheckEvery = null)
    {
        _cloudflare = cloudflare;
        _tables = tables;
        _rail = rail;
        _log = log;
        _configured = options.Value.IsConfigured;
        _rail.ScoreChanged += OnScoreChanged;
        var every = recheckEvery ?? TimeSpan.FromSeconds(30);
        _timer = new Timer(_ => _ = RecheckAsync(), null, every, every);
    }

    /// <summary>Whether this site can carry video at all. False: no camera button anywhere.</summary>
    public bool IsAvailable => _configured;

    /// <summary>A camera started or stopped on this table (its rail id).</summary>
    public event Action<Guid>? Changed;

    public bool IsOn(Guid tableId)
    {
        lock (_senders) return _senders.ContainsKey(tableId);
    }

    /// <summary>Whether the camera on this table carries the room's sound (the player's Sound switch).</summary>
    public bool HasSound(Guid tableId)
    {
        lock (_senders) return _senders.TryGetValue(tableId, out var s) && s.HasSound;
    }

    public Task<JsonElement> IceServersAsync(CancellationToken ct = default) => _cloudflare.IceServersAsync(ct);

    /// <summary>
    /// A player in an unfinished game starts their camera. One camera a table: someone else's already on is
    /// <see cref="CameraInUse"/>; the same player's (another tab) is replaced. Returns the answer for the browser and
    /// an id the page gives back to stop it.
    /// </summary>
    public async Task<ServiceResult<CameraStarted>> StartAsync(
        Guid playerId, CameraTable table, string offerSdp, string mid, string? soundMid = null, CancellationToken ct = default)
    {
        if (!_configured) return ServiceResult<CameraStarted>.Fail(NotAvailable, "This site has no video.");
        var access = await _tables.AccessAsync(playerId, table, ct);
        if (access is null || access.IsOver || !access.PlayerIds.Contains(playerId))
            return ServiceResult<CameraStarted>.Fail(NotYourTable, "Only somebody playing can show this game.");

        await _gate.WaitAsync(ct);
        try
        {
            if (_senders.TryGetValue(access.TableId, out var old) && old.PlayerId != playerId)
                return ServiceResult<CameraStarted>.Fail(CameraInUse, "Somebody else's camera is on this game.");

            var session = await _cloudflare.NewSessionAsync(ct);
            List<(string, string)> tracks = [(mid, Picture)];
            if (soundMid is not null) tracks.Add((soundMid, Sound));
            var answer = await _cloudflare.PublishAsync(session, offerSdp, tracks, ct);
            var sender = new Sender(playerId, table, access.PlayerIds, session,
                soundMid is null ? [mid] : [mid, soundMid], soundMid is not null, Guid.NewGuid());
            if (old is not null) await StopLockedAsync(access.TableId, old, ct);
            lock (_senders) _senders[access.TableId] = sender;
            _log.LogInformation("Camera on for table {TableId}", access.TableId);
            Raise(access.TableId);
            return ServiceResult<CameraStarted>.Ok(new CameraStarted(answer, sender.StartId, access.TableId, access.PlayerIds.Count));
        }
        finally { _gate.Release(); }
    }

    /// <summary>Stops a camera this page started. Anything else, including an older start, is left alone.</summary>
    public async Task StopAsync(Guid startId, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var entry = _senders.FirstOrDefault(s => s.Value.StartId == startId);
            if (entry.Value is not null) await StopLockedAsync(entry.Key, entry.Value, ct);
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// A friend starts watching. They must be allowed to sweat the table, or be playing in it (a
    /// player streams from a phone and sees The Rail on a laptop: owner, 2027-01-01), and its camera must be
    /// on. Returns Cloudflare's offer for their browser to answer with <see cref="AnswerAsync"/>.
    /// </summary>
    public async Task<ServiceResult<CameraWatch>> WatchAsync(Guid viewerId, CameraTable table, CancellationToken ct = default)
    {
        if (!_configured) return ServiceResult<CameraWatch>.Fail(NotAvailable, "This site has no video.");
        var access = await _tables.AccessAsync(viewerId, table, ct);
        if (access is null || access.IsOver)
            return ServiceResult<CameraWatch>.Fail(NotYourTable, "That game isn't one you can sweat.");

        await _gate.WaitAsync(ct);
        try
        {
            if (!_senders.TryGetValue(access.TableId, out var sender))
                return ServiceResult<CameraWatch>.Fail(CameraOff, "The camera is off.");
            var session = await _cloudflare.NewSessionAsync(ct);
            var (offer, mids) = await _cloudflare.PullAsync(session, sender.SessionId, sender.HasSound ? [Picture, Sound] : [Picture], ct);
            var watchId = Guid.NewGuid();
            lock (_watchers) _watchers[watchId] = new Watcher(viewerId, access.TableId, table, session, mids);
            return ServiceResult<CameraWatch>.Ok(new CameraWatch(watchId, offer));
        }
        finally { _gate.Release(); }
    }

    /// <summary>The viewer's browser answers. Only the viewer the watch id was given to.</summary>
    public async Task<ServiceResult> AnswerAsync(Guid viewerId, Guid watchId, string answerSdp, CancellationToken ct = default)
    {
        Watcher? watcher;
        lock (_watchers) _watchers.TryGetValue(watchId, out watcher);
        if (watcher is null || watcher.ViewerId != viewerId) return ServiceResult.Fail(CameraOff, "The camera is off.");
        await _cloudflare.RenegotiateAsync(watcher.SessionId, answerSdp, ct);
        return ServiceResult.Ok();
    }

    /// <summary>A viewer's page closed, or lost the game.</summary>
    public async Task LeaveAsync(Guid watchId, CancellationToken ct = default)
    {
        Watcher? watcher;
        lock (_watchers) _watchers.Remove(watchId, out watcher);
        if (watcher is not null) await CloseQuietlyAsync(watcher.SessionId, watcher.Mids, ct);
    }

    /// <summary>Asks the sweat rules again about everyone connected, and stops whatever they no longer allow.</summary>
    public async Task RecheckAsync(CancellationToken ct = default)
    {
        // Each on its own: one that fails, or times out, must not spare the others.
        List<(string SessionId, IReadOnlyList<string> Mids)> unclosed;
        lock (_unclosed) { unclosed = [.. _unclosed]; _unclosed.Clear(); }
        foreach (var (sessionId, mids) in unclosed) await CloseQuietlyAsync(sessionId, mids, ct);

        List<KeyValuePair<Guid, Sender>> senders;
        lock (_senders) senders = [.. _senders];
        foreach (var (tableId, sender) in senders)
        {
            try
            {
                var access = await _tables.AccessAsync(sender.PlayerId, sender.Table, ct);
                if (access is null || access.IsOver || !access.PlayerIds.Contains(sender.PlayerId))
                {
                    await _gate.WaitAsync(ct);
                    try
                    {
                        if (_senders.TryGetValue(tableId, out var now) && now.StartId == sender.StartId)
                            await StopLockedAsync(tableId, sender, ct);
                    }
                    finally { _gate.Release(); }
                }
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                _log.LogWarning(e, "Camera recheck failed for a table; it runs again shortly");
            }
        }

        List<KeyValuePair<Guid, Watcher>> watchers;
        lock (_watchers) watchers = [.. _watchers];
        foreach (var (watchId, watcher) in watchers)
        {
            try
            {
                var access = await _tables.AccessAsync(watcher.ViewerId, watcher.Table, ct);
                if (access is null || access.IsOver || !IsOn(watcher.TableId))
                    await LeaveAsync(watchId, ct);
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                _log.LogWarning(e, "Camera recheck failed for a viewer; it runs again shortly");
            }
        }
    }

    private async Task StopLockedAsync(Guid tableId, Sender sender, CancellationToken ct)
    {
        lock (_senders) _senders.Remove(tableId);
        try
        {
            // The camera's own track first: with it closed, nothing reaches anybody, whatever happens to the rest.
            await CloseQuietlyAsync(sender.SessionId, sender.Mids, ct);
            List<KeyValuePair<Guid, Watcher>> watching;
            lock (_watchers) watching = [.. _watchers.Where(w => w.Value.TableId == tableId)];
            foreach (var (watchId, _) in watching) await LeaveAsync(watchId, ct);
            _log.LogInformation("Camera off for table {TableId}", tableId);
        }
        finally { Raise(tableId); }
    }

    /// <summary>A close Cloudflare doesn't confirm, timeouts included, is tried again at every recheck.</summary>
    private async Task CloseQuietlyAsync(string sessionId, IReadOnlyList<string> mids, CancellationToken ct)
    {
        try { await _cloudflare.CloseAsync(sessionId, mids, ct); }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            _log.LogWarning(e, "Cloudflare did not close a track; trying again at the next recheck");
            lock (_unclosed) _unclosed.Add((sessionId, mids));
        }
    }

    private void OnScoreChanged(IReadOnlyCollection<Guid> playerIds)
    {
        bool affected;
        lock (_senders) affected = _senders.Values.Any(s => s.PlayerIds.Any(playerIds.Contains));
        lock (_watchers) affected |= _watchers.Values.Any(w => playerIds.Contains(w.ViewerId));
        if (affected) _ = RecheckAsync();
    }

    private void Raise(Guid tableId)
    {
        foreach (var handler in Changed?.GetInvocationList() ?? [])
        {
            try { ((Action<Guid>)handler)(tableId); }
            catch (ObjectDisposedException) { /* that page has just closed */ }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _rail.ScoreChanged -= OnScoreChanged;
        await _timer.DisposeAsync();
    }
}
