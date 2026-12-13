using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NinetyNine.Model;
using NinetyNine.Repository.Repositories;

namespace NinetyNine.Services.Feedback;

/// <inheritdoc cref="IFeedbackService"/>
public sealed partial class FeedbackService(
    IFeedbackRepository items,
    IFeedbackNoteRepository notes,
    IPlayerRepository players,
    IFriendshipRepository friendships,
    INotificationService notifications,
    IOptions<FeedbackOptions> options,
    BuildStamp build,
    ILogger<FeedbackService> logger) : IFeedbackService
{
    private readonly FeedbackOptions _options = options.Value;

    private static ServiceResult NotFound() =>
        ServiceResult.Fail("FeedbackNotFound", "That feedback item was not found.");

    public bool IsTriager(Guid playerId) =>
        playerId != Guid.Empty && _options.TriagerPlayerIds.Contains(playerId);

    // ── Submit ────────────────────────────────────────────────────────────────

    public async Task<ServiceResult<FeedbackItem>> SubmitAsync(
        Guid playerId, SubmitFeedback request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!Enum.IsDefined(request.Category))
            return ServiceResult<FeedbackItem>.Fail("FeedbackInvalidCategory", "Choose what kind of feedback this is.");

        var body = Clean(request.Body);
        if (body.Length > FeedbackItem.MaxBodyLength)
            return ServiceResult<FeedbackItem>.Fail("FeedbackTooLong",
                $"Keep it under {FeedbackItem.MaxBodyLength} characters.");

        var triager = IsTriager(playerId);
        if (!triager)
        {
            var now = DateTime.UtcNow;
            if (await items.CountBySubmitterSinceAsync(playerId, now.AddHours(-1), ct) >= _options.MaxSubmissionsPerHour
                || await items.CountBySubmitterSinceAsync(playerId, now.AddDays(-1), ct) >= _options.MaxSubmissionsPerDay)
            {
                return ServiceResult<FeedbackItem>.Fail("FeedbackRateLimited",
                    "That's a lot of feedback in a short time. Try again later.");
            }

            if (await items.CountOpenBySubmitterAsync(playerId, ct) >= _options.MaxOpenPerPlayer)
            {
                return ServiceResult<FeedbackItem>.Fail("FeedbackQuotaExceeded",
                    "You have many open items already. Wait for some to be answered.");
            }
        }

        var (route, gameId, matchId) = CleanRoute(request.Route);
        var item = new FeedbackItem
        {
            Category = request.Category,
            Body = body,
            SubmitterId = playerId,
            Quarantined = !triager && !await IsKnownToATriagerAsync(playerId, ct),
            Context = new FeedbackContext
            {
                Route = route,
                GameId = gameId,
                MatchId = matchId,
                AppVersion = build.Describe(),
                Viewport = request.Viewport is { } v && ViewportPattern().IsMatch(v) ? v : null,
                FormFactor = request.FormFactor is "Phone" or "Desktop" ? request.FormFactor : null,
            },
        };

        await items.CreateAsync(item, ct);
        logger.LogInformation(
            "Feedback {Number} submitted by {PlayerId} ({Category}, quarantined: {Quarantined})",
            item.Number, playerId, item.Category, item.Quarantined);

        // A quarantined item raises no notification: a stranger must not be
        // able to make the owner's phone buzz at will.
        if (!item.Quarantined)
        {
            await NotifyTriagersAsync(item, exceptPlayerId: playerId,
                $"New {FeedbackLabels.Name(item.Number).ToLowerInvariant()}: {FeedbackLabels.For(item.Category)}.", ct);
        }

        return ServiceResult<FeedbackItem>.Ok(item);
    }

    private async Task<bool> IsKnownToATriagerAsync(Guid playerId, CancellationToken ct)
    {
        // With nobody triaging there is nobody to protect from noise.
        if (_options.TriagerPlayerIds.Count == 0) return true;

        foreach (var triagerId in _options.TriagerPlayerIds)
        {
            if (await friendships.GetByPairAsync(triagerId, playerId, ct) is not null) return true;
        }
        return false;
    }

    // ── Read ──────────────────────────────────────────────────────────────────

    public Task<IReadOnlyList<FeedbackItem>> ListMineAsync(Guid playerId, CancellationToken ct = default) =>
        items.ListBySubmitterAsync(playerId, ct);

    public async Task<ServiceResult<IReadOnlyList<FeedbackItem>>> ListAllAsync(
        FeedbackActor actor, bool includeClosed, CancellationToken ct = default)
    {
        if (!ActsAsTriager(actor))
            return ServiceResult<IReadOnlyList<FeedbackItem>>.Fail("FeedbackForbidden", "Only a triager can list all feedback.");

        return ServiceResult<IReadOnlyList<FeedbackItem>>.Ok(await items.ListAllAsync(includeClosed, ct: ct));
    }

    public async Task<ServiceResult<FeedbackView>> GetAsync(FeedbackActor actor, int number, CancellationToken ct = default)
    {
        var (item, kind) = await LoadForAsync(actor, number, ct);
        if (item is null || kind is null)
            return ServiceResult<FeedbackView>.Fail("FeedbackNotFound", "That feedback item was not found.");

        var all = await notes.ListAsync(item.FeedbackId, ct);
        var visible = kind == FeedbackActorKind.Triager
            ? all
            : all.Where(n => n.Visibility == FeedbackNoteVisibility.Published).ToList();

        var submitter = item.SubmitterId == Guid.Empty ? null : await players.GetByIdAsync(item.SubmitterId, ct);

        return ServiceResult<FeedbackView>.Ok(new FeedbackView(
            item, visible, submitter?.DisplayName,
            ReaderIsTriager: kind == FeedbackActorKind.Triager,
            ReaderIsSubmitter: actor.PlayerId is { } id && id == item.SubmitterId));
    }

    // ── Notes ─────────────────────────────────────────────────────────────────

    public async Task<ServiceResult> AddNoteAsync(
        FeedbackActor actor, int number, string? body, FeedbackNoteVisibility visibility, CancellationToken ct = default)
    {
        var (item, kind) = await LoadForAsync(actor, number, ct);
        if (item is null || kind is null) return NotFound();

        var text = Clean(body);
        if (text.Length == 0) return ServiceResult.Fail("FeedbackEmpty", "Write something first.");
        if (text.Length > FeedbackNote.MaxBodyLength)
            return ServiceResult.Fail("FeedbackTooLong", $"Keep it under {FeedbackNote.MaxBodyLength} characters.");
        if (item.Status == FeedbackStatus.Closed)
            return ServiceResult.Fail("FeedbackClosed", "This item is closed.");
        if (visibility == FeedbackNoteVisibility.Internal && kind != FeedbackActorKind.Triager)
            return ServiceResult.Fail("FeedbackForbidden", "Only a triager can write an internal note.");

        if (kind == FeedbackActorKind.Submitter
            && await notes.CountByAuthorSinceAsync(item.SubmitterId, DateTime.UtcNow.AddHours(-1), ct) >= _options.MaxNotesPerHour)
        {
            return ServiceResult.Fail("FeedbackRateLimited", "That's a lot of messages in a short time. Try again later.");
        }

        var bySubmitter = actor.PlayerId is { } id && id == item.SubmitterId;

        // The first words on an item flagged with one tap are the item itself.
        if (bySubmitter && visibility == FeedbackNoteVisibility.Published && string.IsNullOrWhiteSpace(item.Body))
        {
            item.Body = text;
            if (!await items.TryUpdateAsync(item, item.RowVersion, ct))
                return ServiceResult.Fail("FeedbackStaleVersion", "This item changed while you were writing. Reload and try again.");
        }
        else
        {
            await notes.AddAsync(new FeedbackNote
            {
                FeedbackId = item.FeedbackId,
                AuthorKind = bySubmitter && kind != FeedbackActorKind.Triager ? FeedbackActorKind.Submitter : kind.Value,
                AuthorPlayerId = actor.PlayerId,
                Visibility = visibility,
                Body = text,
            }, ct);
        }

        if (visibility != FeedbackNoteVisibility.Published) return ServiceResult.Ok();

        if (bySubmitter)
        {
            // Answering the question puts the item back in the queue.
            if (item.Status == FeedbackStatus.NeedsInfo)
            {
                item.Status = FeedbackStatus.New;
                await items.TryUpdateAsync(item, item.RowVersion, ct);
            }

            if (!item.Quarantined)
            {
                await NotifyTriagersAsync(item, exceptPlayerId: actor.PlayerId,
                    $"{FeedbackLabels.Name(item.Number)} has new words from the player.", ct);
            }
        }
        else
        {
            await NotifySubmitterAsync(item, "FeedbackReply", $"{FeedbackLabels.Name(item.Number)} has a reply.", ct);
        }

        return ServiceResult.Ok();
    }

    // ── Status ────────────────────────────────────────────────────────────────

    public async Task<ServiceResult> TransitionAsync(
        FeedbackActor actor, int number, FeedbackStatus to,
        FeedbackResolution? resolution = null, int? duplicateOf = null, long? rowVersion = null,
        CancellationToken ct = default)
    {
        var (item, kind) = await LoadForAsync(actor, number, ct);
        if (item is null || kind is null) return NotFound();

        if (rowVersion is { } expected && expected != item.RowVersion)
            return ServiceResult.Fail("FeedbackStaleVersion", "This item changed since you opened it. Reload and try again.");

        if (!Enum.IsDefined(to) || (resolution is { } r && !Enum.IsDefined(r)))
            return ServiceResult.Fail("FeedbackInvalidTransition", "That is not a status.");

        var from = item.Status;
        if (to == FeedbackStatus.Closed && from == FeedbackStatus.Resolved) resolution = null;

        var now = DateTime.UtcNow;
        if (FeedbackTransitions.Problem(item, kind.Value, to, resolution, now) is { } problem)
            return ServiceResult.Fail("FeedbackInvalidTransition", problem);

        if (resolution == FeedbackResolution.Duplicate)
        {
            if (duplicateOf is not { } other || other == item.Number || await items.GetByNumberAsync(other, ct) is null)
                return ServiceResult.Fail("FeedbackInvalidTransition", "Name the existing item this one duplicates.");
        }
        else
        {
            duplicateOf = null;
        }

        var version = item.RowVersion;
        item.Status = to;
        switch (to)
        {
            case FeedbackStatus.Resolved:
                item.Resolution = resolution;
                item.DuplicateOfNumber = duplicateOf;
                item.ResolvedAt = now;
                break;
            case FeedbackStatus.Closed when from != FeedbackStatus.Resolved:
                item.Resolution = resolution;
                item.DuplicateOfNumber = duplicateOf;
                item.ResolvedAt = now;
                break;
            case FeedbackStatus.Closed:
                break; // keeps the outcome it was resolved with
            default:
                item.Resolution = null;
                item.DuplicateOfNumber = null;
                item.ResolvedAt = null;
                break;
        }

        if (!await items.TryUpdateAsync(item, version, ct))
            return ServiceResult.Fail("FeedbackStaleVersion", "This item changed since you opened it. Reload and try again.");

        logger.LogInformation("Feedback {Number}: {From} -> {To} ({Resolution}) by {Actor}",
            item.Number, from, to, item.Resolution, kind);

        var bySubmitter = actor.PlayerId is { } id && id == item.SubmitterId;
        if (bySubmitter)
        {
            if (to == FeedbackStatus.New && !item.Quarantined)
            {
                await NotifyTriagersAsync(item, exceptPlayerId: actor.PlayerId,
                    $"{FeedbackLabels.Name(item.Number)} was reopened by the player.", ct);
            }
        }
        else if (StatusMessage(item) is { } message)
        {
            await NotifySubmitterAsync(item, "FeedbackStatusChanged", message, ct);
        }

        return ServiceResult.Ok();
    }

    /// <summary>The fixed sentence a submitter is sent for a status. Never contains player text.</summary>
    private static string? StatusMessage(FeedbackItem item)
    {
        var name = FeedbackLabels.Name(item.Number);
        return item.Status switch
        {
            FeedbackStatus.Accepted => $"{name} was accepted for work.",
            FeedbackStatus.NeedsInfo => $"{name} needs a few more words from you.",
            FeedbackStatus.Resolved when item.Resolution is { } r => $"{name} was resolved: {FeedbackLabels.For(r)}.",
            FeedbackStatus.Closed when item.Resolution is { } r => $"{name} was closed: {FeedbackLabels.For(r)}.",
            FeedbackStatus.Closed => $"{name} was closed.",
            _ => null, // Held and New are the triager's bookkeeping.
        };
    }

    public async Task<ServiceResult> ReleaseQuarantineAsync(FeedbackActor actor, int number, CancellationToken ct = default)
    {
        if (!ActsAsTriager(actor)) return NotFound();

        var item = await items.GetByNumberAsync(number, ct);
        if (item is null) return NotFound();
        if (!item.Quarantined) return ServiceResult.Ok();

        item.Quarantined = false;
        return await items.TryUpdateAsync(item, item.RowVersion, ct)
            ? ServiceResult.Ok()
            : ServiceResult.Fail("FeedbackStaleVersion", "This item changed since you opened it. Reload and try again.");
    }

    // ── Authority ─────────────────────────────────────────────────────────────

    private bool ActsAsTriager(FeedbackActor actor) =>
        actor.PlayerId is not { } id || IsTriager(id);

    /// <summary>
    /// Loads an item for a caller and says in what capacity they act on it.
    /// Returns (null, null) both when the item does not exist and when the
    /// caller may not see it, so a caller cannot tell the two apart.
    /// </summary>
    private async Task<(FeedbackItem? Item, FeedbackActorKind? Kind)> LoadForAsync(
        FeedbackActor actor, int number, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (number < 1) return (null, null);

        var item = await items.GetByNumberAsync(number, ct);
        if (item is null) return (null, null);

        if (ActsAsTriager(actor)) return (item, FeedbackActorKind.Triager);
        if (actor.PlayerId == item.SubmitterId && item.SubmitterId != Guid.Empty) return (item, FeedbackActorKind.Submitter);
        return (null, null);
    }

    // ── Notifications ─────────────────────────────────────────────────────────

    private async Task NotifyTriagersAsync(FeedbackItem item, Guid? exceptPlayerId, string message, CancellationToken ct)
    {
        foreach (var triagerId in _options.TriagerPlayerIds.Where(t => t != exceptPlayerId))
        {
            await notifications.NotifyAsync(triagerId, "FeedbackSubmitted", message, $"/feedback/{item.Number}", ct);
        }
    }

    private async Task NotifySubmitterAsync(FeedbackItem item, string type, string message, CancellationToken ct)
    {
        if (item.SubmitterId == Guid.Empty) return;
        await notifications.NotifyAsync(item.SubmitterId, type, message, $"/feedback/{item.Number}", ct);
    }

    // ── Untrusted input ───────────────────────────────────────────────────────

    /// <summary>
    /// Plain text only: trims, normalises line endings, and drops control and
    /// format characters (which can hide or reorder text) other than newline and tab.
    /// </summary>
    public static string Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";

        var sb = new StringBuilder(text.Length);
        foreach (var ch in text.ReplaceLineEndings("\n"))
        {
            if (ch is '\n' or '\t') { sb.Append(ch); continue; }
            var category = char.GetUnicodeCategory(ch);
            if (category is System.Globalization.UnicodeCategory.Control
                or System.Globalization.UnicodeCategory.Format
                or System.Globalization.UnicodeCategory.PrivateUse
                or System.Globalization.UnicodeCategory.OtherNotAssigned
                or System.Globalization.UnicodeCategory.LineSeparator
                or System.Globalization.UnicodeCategory.ParagraphSeparator)
            {
                continue;
            }
            sb.Append(ch);
        }

        return BlankRuns().Replace(sb.ToString(), "\n\n").Trim();
    }

    /// <summary>
    /// Keeps a route only as a plain path. Query strings and fragments are cut
    /// (reset and verification links carry tokens there); anything that is not
    /// a simple path becomes "(other)". Game and match ids are read from the path.
    /// </summary>
    public static (string? Route, Guid? GameId, Guid? MatchId) CleanRoute(string? route)
    {
        if (string.IsNullOrWhiteSpace(route)) return (null, null, null);

        var path = route.Trim();
        var cut = path.IndexOfAny(['?', '#']);
        if (cut >= 0) path = path[..cut];

        if (path.Length > 200 || !RoutePattern().IsMatch(path)) return ("(other)", null, null);

        Guid? gameId = GameRoute().Match(path) is { Success: true } g && Guid.TryParse(g.Groups[1].Value, out var gid) ? gid : null;
        Guid? matchId = MatchRoute().Match(path) is { Success: true } m && Guid.TryParse(m.Groups[1].Value, out var mid) ? mid : null;
        return (path, gameId, matchId);
    }

    [GeneratedRegex(@"^/[A-Za-z0-9/_\-]*$")]
    private static partial Regex RoutePattern();

    [GeneratedRegex(@"^/games/([0-9a-fA-F\-]{36})(?:/|$)")]
    private static partial Regex GameRoute();

    [GeneratedRegex(@"^/matches/([0-9a-fA-F\-]{36})(?:/|$)")]
    private static partial Regex MatchRoute();

    [GeneratedRegex(@"^\d{2,5}x\d{2,5}$")]
    private static partial Regex ViewportPattern();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex BlankRuns();
}

/// <summary>
/// Which build is running, as the host knows it. Registered by the host; the
/// services layer cannot see the web assembly's version itself.
/// </summary>
/// <param name="Version">The product version, for example "0.11.0".</param>
/// <param name="Commit">The commit it was built from, or null.</param>
public sealed record BuildStamp(string Version, string? Commit)
{
    /// <summary>"0.11.0+abc1234", or just the version when the commit is unknown.</summary>
    public string Describe() => Commit is { Length: >= 7 } c ? $"{Version}+{c[..7]}" : Version;
}
