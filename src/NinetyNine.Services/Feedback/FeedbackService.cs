using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NinetyNine.Model;
using NinetyNine.Repository.Repositories;
using NinetyNine.Repository.Storage;

namespace NinetyNine.Services.Feedback;

/// <inheritdoc cref="IFeedbackService"/>
public sealed partial class FeedbackService(
    IFeedbackRepository items,
    IFeedbackNoteRepository notes,
    IFeedbackDiagnosticRepository diagnostics,
    IFeedbackFileStore files,
    IGameRepository games,
    IMatchRepository matches,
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

        // A snapshot of the moment, for the two kinds of report it helps with.
        var diagnostic = request.Category is FeedbackCategory.ScoreWrong or FeedbackCategory.Broken
            ? await BuildDiagnosticAsync(playerId, item, request, ct)
            : null;
        item.HasDiagnostic = diagnostic is not null;

        await items.CreateAsync(item, ct);
        if (diagnostic is not null)
        {
            try
            {
                await diagnostics.SaveAsync(diagnostic, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The flag itself is saved; losing the snapshot must not lose the flag.
                logger.LogWarning(ex, "Could not save the diagnostic snapshot for feedback {Number}", item.Number);
            }
        }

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

    public async Task<IReadOnlyList<FeedbackItem>> ListReadableAsync(
        Guid playerId, bool includeClosed, CancellationToken ct = default)
    {
        if (IsTriager(playerId)) return await items.ListAllAsync(includeClosed, ct: ct);
        if (!_options.SharedBoard)
        {
            var mine = await items.ListBySubmitterAsync(playerId, ct);
            return includeClosed ? mine : mine.Where(i => i.Status != FeedbackStatus.Closed).ToList();
        }

        // A quarantined item is from someone the triagers do not know yet. It
        // stays between that person and the triagers until it is released.
        return (await items.ListAllAsync(includeClosed, ct: ct))
            .Where(i => !i.Quarantined || i.SubmitterId == playerId)
            .Select(i => ForPlayer(i, isSubmitter: i.SubmitterId == playerId))
            .ToList();
    }

    /// <summary>
    /// The copy of an item a player gets. What a triager wrote for themselves
    /// (the task, the history, the hand-over record) is left out, and someone
    /// who is not the submitter does not get the game or match it was raised
    /// from, or the device details. Leaving these out here, not in a page,
    /// means no page can show them by mistake.
    /// </summary>
    private static FeedbackItem ForPlayer(FeedbackItem item, bool isSubmitter) => new()
    {
        FeedbackId = item.FeedbackId,
        Number = item.Number,
        Category = item.Category,
        Body = item.Body,
        SubmitterId = item.SubmitterId,
        CreatedAt = item.CreatedAt,
        UpdatedAt = item.UpdatedAt,
        Status = item.Status,
        Resolution = item.Resolution,
        ResolvedAt = item.ResolvedAt,
        DuplicateOfNumber = item.DuplicateOfNumber,
        Quarantined = item.Quarantined,
        RowVersion = item.RowVersion,
        HasDiagnostic = false,
        Attachments = item.Attachments,
        WorkOrder = null,
        History = [],
        Change = item.Change is { FixedInVersion: not null } fix
            ? new FeedbackChange { FixedInVersion = fix.FixedInVersion, FixCommit = fix.FixCommit, DeployedAt = fix.DeployedAt }
            : null,
        Context = new FeedbackContext
        {
            // The page, without the id of the game or match it names.
            Route = isSubmitter ? item.Context.Route : IdSegment().Replace(item.Context.Route ?? "", "/\u2026"),
            AppVersion = isSubmitter ? item.Context.AppVersion : "",
            GameId = isSubmitter ? item.Context.GameId : null,
            MatchId = isSubmitter ? item.Context.MatchId : null,
            Viewport = isSubmitter ? item.Context.Viewport : null,
            FormFactor = isSubmitter ? item.Context.FormFactor : null,
        },
    };

    /// <summary>
    /// Loads an item for reading. Like <see cref="LoadForAsync"/>, but with a
    /// shared board any player may read an item that is out of quarantine;
    /// such a reader gets no kind, because they may not act on it.
    /// </summary>
    private async Task<(FeedbackItem? Item, FeedbackActorKind? Kind)> LoadForReadingAsync(
        FeedbackActor actor, int number, CancellationToken ct)
    {
        var (item, kind) = await LoadForAsync(actor, number, ct);
        if (item is not null || !_options.SharedBoard || actor.PlayerId is null || number < 1) return (item, kind);

        var shared = await items.GetByNumberAsync(number, ct);
        return shared is { Quarantined: false } ? (shared, null) : (null, null);
    }

    public async Task<ServiceResult<FeedbackView>> GetAsync(FeedbackActor actor, int number, CancellationToken ct = default)
    {
        var (item, kind) = await LoadForReadingAsync(actor, number, ct);
        if (item is null)
            return ServiceResult<FeedbackView>.Fail("FeedbackNotFound", "That feedback item was not found.");

        var all = await notes.ListAsync(item.FeedbackId, ct);
        // A submitter sees the published conversation only: never an internal
        // note, never a draft that has not been sent.
        var visible = kind == FeedbackActorKind.Triager
            ? all
            : all.Where(n => n.Visibility == FeedbackNoteVisibility.Published).ToList();

        var submitter = item.SubmitterId == Guid.Empty ? null : await players.GetByIdAsync(item.SubmitterId, ct);

        return ServiceResult<FeedbackView>.Ok(new FeedbackView(
            kind == FeedbackActorKind.Triager ? item : ForPlayer(item, isSubmitter: kind == FeedbackActorKind.Submitter),
            visible, submitter?.DisplayName,
            ReaderIsTriager: kind == FeedbackActorKind.Triager,
            ReaderIsSubmitter: actor.PlayerId is { } id && id == item.SubmitterId)
        {
            // The snapshot is the triager's alone: it is not part of what a player sees.
            Diagnostic = kind == FeedbackActorKind.Triager && item.HasDiagnostic
                ? await diagnostics.GetAsync(item.FeedbackId, ct)
                : null,
        });
    }

    // ── Diagnostic snapshot ───────────────────────────────────────────────────

    /// <summary>
    /// Builds the snapshot from what the server can verify plus a few
    /// allowlisted things the browser reported. Game facts are read from the
    /// database, and only for a game the submitter owns or a match they are in.
    /// </summary>
    private async Task<FeedbackDiagnostic?> BuildDiagnosticAsync(
        Guid playerId, FeedbackItem item, SubmitFeedback request, CancellationToken ct)
    {
        var diagnostic = new FeedbackDiagnostic
        {
            FeedbackId = item.FeedbackId,
            CircuitState = request.CircuitState is "Connected" or "Reconnecting" or "Failed" or "Rejected"
                ? request.CircuitState
                : "Unknown",
            Entry = CleanEntry(request.Entry),
            ClientErrors = (request.ClientErrors ?? [])
                .Select(Scrub)
                .Where(e => e.Length > 0)
                .TakeLast(FeedbackDiagnostic.MaxClientErrors)
                .ToList(),
        };

        try
        {
            Game? game = null;
            Guid? matchId = null;

            if (item.Context.MatchId is { } mid && await matches.GetByIdAsync(mid, ct) is { } match)
            {
                var seat = match.PlayerIds.IndexOf(playerId);
                if (seat >= 0 && seat < match.GameIds.Count)
                {
                    matchId = match.MatchId;
                    game = await games.GetByIdAsync(match.GameIds[seat], ct);
                }
            }
            else if (item.Context.GameId is { } gid && await games.GetByIdAsync(gid, ct) is { } own && own.PlayerId == playerId)
            {
                game = own;
            }

            if (game is not null && game.PlayerId == playerId)
            {
                diagnostic.Play = new FeedbackPlayContext
                {
                    GameId = game.GameId,
                    MatchId = matchId,
                    ActiveFrameNumber = game.IsInProgress ? game.CurrentFrameNumber : null,
                    IsEfren = game.IsEfrenVariant,
                    RunningTotal = game.RunningTotal,
                    CompletedFrames = game.CompletedFrames,
                };
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not read the game for feedback from {PlayerId}", playerId);
        }

        var empty = diagnostic.Play is null && diagnostic.Entry is null
                    && diagnostic.ClientErrors.Count == 0 && diagnostic.CircuitState == "Unknown";
        return empty ? null : diagnostic;
    }

    private static FeedbackHalfFrame? CleanEntry(FeedbackHalfFrame? entry)
    {
        if (entry is null) return null;

        var balls = entry.Balls.Where(b => b is >= 1 and <= 9).Distinct().Order().ToList();
        if (!entry.BreakBonus && !entry.BreakScratch && balls.Count == 0) return null;
        return new FeedbackHalfFrame { BreakBonus = entry.BreakBonus, BreakScratch = entry.BreakScratch, Balls = balls };
    }

    /// <summary>One client error line: single line, no email addresses or long tokens, 300 characters at most.</summary>
    public static string Scrub(string? line)
    {
        var text = Clean(line).ReplaceLineEndings(" ");
        text = EmailPattern().Replace(text, "[email]");
        text = TokenPattern().Replace(text, "[token]");
        return text.Length <= 300 ? text : text[..300];
    }

    // ── Attachments ───────────────────────────────────────────────────────────

    /// <summary>Largest upload accepted for a feedback image.</summary>
    public const long MaxAttachmentBytes = 8 * 1024 * 1024;

    /// <summary>Longest side of a stored feedback image; larger uploads are scaled down.</summary>
    public const int MaxAttachmentSidePx = 1600;

    public async Task<ServiceResult> AddAttachmentAsync(
        FeedbackActor actor, int number, Stream image, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(image);

        var (item, kind) = await LoadForAsync(actor, number, ct);
        if (item is null || kind is null) return NotFound();
        if (item.Status == FeedbackStatus.Closed)
            return ServiceResult.Fail("FeedbackClosed", "This item is closed.");
        if (item.Attachments.Count >= FeedbackItem.MaxAttachments)
            return ServiceResult.Fail("FeedbackAttachmentLimit", $"An item carries at most {FeedbackItem.MaxAttachments} images.");

        if (kind == FeedbackActorKind.Submitter)
        {
            var since = DateTime.UtcNow.AddDays(-1);
            var recent = (await items.ListBySubmitterAsync(item.SubmitterId, ct))
                .SelectMany(i => i.Attachments).Count(a => a.UploadedAt >= since);
            if (recent >= _options.MaxAttachmentsPerDay)
                return ServiceResult.Fail("FeedbackRateLimited", "That's a lot of images in one day. Try again tomorrow.");
        }

        // Read with a hard cap: never trust a declared length.
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await image.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > MaxAttachmentBytes)
                return ServiceResult.Fail("FeedbackAttachmentTooLarge", "That image is too large. Send a smaller one.");
            buffer.Write(chunk, 0, read);
        }

        // Decode and re-encode. What is stored is this output, not the upload:
        // metadata, trailing data and anything that is not a picture are gone.
        var processed = AvatarService.Process(buffer.ToArray(), MaxAttachmentSidePx);
        if (!processed.Success)
            return ServiceResult.Fail("FeedbackAttachmentRejected", "That file isn't a PNG, JPEG or WebP picture we can read.");

        var picture = processed.Value!;
        await using var stored = new MemoryStream(picture.Encoded, writable: false);
        var fileId = await files.UploadAsync(
            stored, picture.ContentType, $"feedback_{item.Number:000}_{Guid.NewGuid():N}{picture.Extension}", ct);

        // As with words: a picture added by a sender the triagers do not know
        // takes a released item back off the shared board.
        if (kind == FeedbackActorKind.Submitter && !item.Quarantined
            && !await IsKnownToATriagerAsync(item.SubmitterId, ct))
        {
            item.Quarantined = true;
        }

        item.Attachments.Add(new FeedbackAttachment
        {
            FileId = fileId,
            ContentType = picture.ContentType,
            Bytes = picture.Encoded.Length,
            Width = picture.Width,
            Height = picture.Height,
        });

        if (!await items.TryUpdateAsync(item, item.RowVersion, ct))
        {
            await files.DeleteAsync(fileId, ct);
            return ServiceResult.Fail("FeedbackStaleVersion", "This item changed while the image was uploading. Try again.");
        }

        if (kind == FeedbackActorKind.Submitter && !item.Quarantined)
        {
            await NotifyTriagersAsync(item, exceptPlayerId: actor.PlayerId,
                $"{FeedbackLabels.Name(item.Number)} has a new image from the player.", ct);
        }

        return ServiceResult.Ok();
    }

    public async Task<FeedbackFile?> OpenAttachmentAsync(
        FeedbackActor actor, int number, string fileId, CancellationToken ct = default)
    {
        // Pictures follow the item: whoever may read the item may see them.
        var (item, _) = await LoadForReadingAsync(actor, number, ct);
        if (item is null) return null;

        // The id must belong to this item: an id alone opens nothing.
        var attachment = item.Attachments.FirstOrDefault(a => string.Equals(a.FileId, fileId, StringComparison.Ordinal));
        if (attachment is null) return null;

        var file = await files.DownloadAsync(attachment.FileId, ct);
        // Serve the type recorded when the image was re-encoded, never one from the request.
        return file is null ? null : new FeedbackFile(file.Value.Content, attachment.ContentType);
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
        if (!Enum.IsDefined(visibility)) return ServiceResult.Fail("FeedbackForbidden", "That is not a kind of note.");
        if (visibility != FeedbackNoteVisibility.Published && kind != FeedbackActorKind.Triager)
            return ServiceResult.Fail("FeedbackForbidden", "Only a triager can write an internal note or a draft.");

        if (kind == FeedbackActorKind.Submitter
            && await notes.CountByAuthorSinceAsync(item.SubmitterId, DateTime.UtcNow.AddHours(-1), ct) >= _options.MaxNotesPerHour)
        {
            return ServiceResult.Fail("FeedbackRateLimited", "That's a lot of messages in a short time. Try again later.");
        }

        var bySubmitter = actor.PlayerId is { } id && id == item.SubmitterId;

        // Releasing an item vouched for what it said then, not for whatever
        // its sender adds later. New words from someone the triagers still
        // do not know take the item off the shared board until it is looked at again.
        var requarantine = bySubmitter && kind == FeedbackActorKind.Submitter && !item.Quarantined
                           && !await IsKnownToATriagerAsync(item.SubmitterId, ct);

        // The first words on an item flagged with one tap are the item itself.
        if (bySubmitter && visibility == FeedbackNoteVisibility.Published && string.IsNullOrWhiteSpace(item.Body))
        {
            item.Body = text;
            if (requarantine) item.Quarantined = true;
            if (!await items.TryUpdateAsync(item, item.RowVersion, ct))
                return ServiceResult.Fail("FeedbackStaleVersion", "This item changed while you were writing. Reload and try again.");
        }
        else if (requarantine)
        {
            // Hide the item first: if this fails, the new note is never written.
            item.Quarantined = true;
            if (!await items.TryUpdateAsync(item, item.RowVersion, ct))
                return ServiceResult.Fail("FeedbackStaleVersion", "This item changed while you were writing. Reload and try again.");

            await notes.AddAsync(new FeedbackNote
            {
                FeedbackId = item.FeedbackId,
                AuthorKind = FeedbackActorKind.Submitter,
                AuthorPlayerId = actor.PlayerId,
                Visibility = visibility,
                Body = text,
            }, ct);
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
                var version = item.RowVersion;
                Apply(item, FeedbackStatus.New, resolution: null, duplicateOf: null,
                    FeedbackActorKind.Submitter, actor.PlayerId, commit: null, DateTime.UtcNow);
                await items.TryUpdateAsync(item, version, ct);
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
        string? workOrder = null, CancellationToken ct = default)
    {
        var (item, kind) = await LoadForAsync(actor, number, ct);
        if (item is null || kind is null) return NotFound();

        // Accepting is the moment player text becomes work. The triager says
        // what the work is, in their own words; that line is the instruction.
        var task = Clean(workOrder).ReplaceLineEndings(" ");
        if (to == FeedbackStatus.Accepted)
        {
            if (task.Length == 0)
                return ServiceResult.Fail("FeedbackTaskRequired", "Say what the task is, in your own words, to accept this.");
            if (task.Length > FeedbackItem.MaxWorkOrderLength)
                return ServiceResult.Fail("FeedbackTooLong", $"Keep the task under {FeedbackItem.MaxWorkOrderLength} characters.");
        }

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
        if (to == FeedbackStatus.Accepted) item.WorkOrder = task;
        Apply(item, to, resolution, duplicateOf, kind.Value, actor.PlayerId, commit: null, now);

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

    /// <summary>Moves an item to a status, keeping resolution fields consistent, and records it in the history.</summary>
    private static void Apply(
        FeedbackItem item, FeedbackStatus to, FeedbackResolution? resolution, int? duplicateOf,
        FeedbackActorKind by, Guid? byPlayerId, string? commit, DateTime now)
    {
        var from = item.Status;
        item.Status = to;
        switch (to)
        {
            case FeedbackStatus.Resolved:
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
                // Reopened: whatever fixed it before no longer counts as the fix.
                if (item.Change is { } change)
                {
                    change.FixCommit = null;
                    change.FixedInVersion = null;
                    change.DeployedAt = null;
                }
                break;
        }

        item.History.Add(new FeedbackStatusChange
        {
            At = now,
            From = from,
            To = to,
            Resolution = item.Resolution,
            By = by,
            ByPlayerId = byPlayerId,
            Commit = commit,
        });
    }

    // ── Drafts ────────────────────────────────────────────────────────────────

    public async Task<ServiceResult> SendDraftAsync(FeedbackActor actor, int number, Guid noteId, CancellationToken ct = default)
    {
        if (!ActsAsTriager(actor)) return NotFound();

        var item = await items.GetByNumberAsync(number, ct);
        if (item is null) return NotFound();
        if (!await notes.PublishDraftAsync(item.FeedbackId, noteId, ct))
            return ServiceResult.Fail("FeedbackNotFound", "That draft was not found. It may already have been sent.");

        await NotifySubmitterAsync(item, "FeedbackReply", $"{FeedbackLabels.Name(item.Number)} has a reply.", ct);
        return ServiceResult.Ok();
    }

    // ── Work orders ───────────────────────────────────────────────────────────

    public async Task<ServiceResult<IReadOnlyList<FeedbackView>>> ExportAsync(
        FeedbackActor actor, IReadOnlyCollection<int> numbers, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(numbers);
        if (!ActsAsTriager(actor))
            return ServiceResult<IReadOnlyList<FeedbackView>>.Fail("FeedbackForbidden", "Only a triager can export work orders.");

        var accepted = await items.ListByStatusAsync(FeedbackStatus.Accepted, ct);
        var preview = numbers.Count == 0;

        var missing = numbers.Where(n => accepted.All(i => i.Number != n)).ToList();
        if (missing.Count > 0)
        {
            // Only accepted work is ever handed over; naming anything else is an error, not a skip.
            return ServiceResult<IReadOnlyList<FeedbackView>>.Fail("FeedbackNotAccepted",
                $"Not accepted, so not exported: {string.Join(", ", missing.Select(n => n.ToString("000")))}.");
        }

        var views = new List<FeedbackView>();
        foreach (var item in accepted.Where(i => preview || numbers.Contains(i.Number)))
        {
            if (!preview)
            {
                item.Change ??= new FeedbackChange();
                item.Change.ExportedAt = DateTime.UtcNow;
                if (!await items.TryUpdateAsync(item, item.RowVersion, ct))
                {
                    return ServiceResult<IReadOnlyList<FeedbackView>>.Fail("FeedbackStaleVersion",
                        $"{FeedbackLabels.Name(item.Number)} changed during the export. Run it again.");
                }
            }

            var all = await notes.ListAsync(item.FeedbackId, ct);
            var submitter = item.SubmitterId == Guid.Empty ? null : await players.GetByIdAsync(item.SubmitterId, ct);
            views.Add(new FeedbackView(item, all, submitter?.DisplayName, ReaderIsTriager: true, ReaderIsSubmitter: false)
            {
                Diagnostic = item.HasDiagnostic ? await diagnostics.GetAsync(item.FeedbackId, ct) : null,
            });
        }

        return ServiceResult<IReadOnlyList<FeedbackView>>.Ok(views);
    }

    // ── Fixed in this build ───────────────────────────────────────────────────

    public async Task<ServiceResult<IReadOnlyList<FeedbackFixOutcome>>> MarkFixedAsync(
        string commit, IReadOnlyCollection<int> numbers, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(numbers);

        // A build may only speak for itself. The deploy passes the commit it
        // just rolled out; if this process is not that commit, the fix is not
        // live here and nobody should be told it is.
        if (build.Commit is not { Length: > 0 } mine
            || !string.Equals(mine, commit?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return ServiceResult<IReadOnlyList<FeedbackFixOutcome>>.Fail("FeedbackWrongBuild",
                "This build is not the commit named, so it cannot mark anything fixed.");
        }

        var outcomes = new List<FeedbackFixOutcome>();
        var now = DateTime.UtcNow;

        foreach (var number in numbers.Distinct().Order())
        {
            var item = await items.GetByNumberAsync(number, ct);
            if (item is null)
            {
                outcomes.Add(new(number, false, "no such item"));
                continue;
            }
            if (item.Status != FeedbackStatus.Accepted)
            {
                // A commit can name any number. Only work the triager accepted is closed by a deploy.
                outcomes.Add(new(number, false, $"is {item.Status}, not Accepted"));
                continue;
            }

            var version = item.RowVersion;
            Apply(item, FeedbackStatus.Resolved, FeedbackResolution.Fixed, duplicateOf: null,
                FeedbackActorKind.System, byPlayerId: null, commit: mine, now);
            item.Change ??= new FeedbackChange();
            item.Change.FixCommit = mine;
            item.Change.FixedInVersion = build.Describe();
            item.Change.DeployedAt = now;

            if (!await items.TryUpdateAsync(item, version, ct))
            {
                outcomes.Add(new(number, false, "changed during the update; run again"));
                continue;
            }

            // Replies the triager wrote for this fix go out now, as a consequence of the deploy.
            var sent = 0;
            foreach (var draft in (await notes.ListAsync(item.FeedbackId, ct))
                         .Where(n => n.Visibility == FeedbackNoteVisibility.Draft))
            {
                if (await notes.PublishDraftAsync(item.FeedbackId, draft.NoteId, ct)) sent++;
            }

            await NotifySubmitterAsync(item, "FeedbackFixed",
                $"{FeedbackLabels.Name(item.Number)} is fixed in the update that is live now.", ct);

            logger.LogInformation("Feedback {Number} marked fixed in {Version}", item.Number, item.Change.FixedInVersion);
            outcomes.Add(new(number, true, sent > 0 ? $"fixed; {sent} reply sent" : "fixed"));
        }

        return ServiceResult<IReadOnlyList<FeedbackFixOutcome>>.Ok(outcomes);
    }

    // ── Housekeeping ──────────────────────────────────────────────────────────

    public async Task<int> SweepAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var closed = 0;

        foreach (var item in await items.ListByStatusAsync(FeedbackStatus.Resolved, ct))
        {
            if (item.ResolvedAt is not { } at || at.AddDays(FeedbackTransitions.ReopenWindowDays) > now) continue;

            var version = item.RowVersion;
            Apply(item, FeedbackStatus.Closed, resolution: null, duplicateOf: null,
                FeedbackActorKind.System, byPlayerId: null, commit: null, now);
            if (await items.TryUpdateAsync(item, version, ct)) closed++;
        }

        foreach (var item in await items.ListByStatusAsync(FeedbackStatus.NeedsInfo, ct))
        {
            if (item.UpdatedAt.AddDays(FeedbackTransitions.NoReplyDays) > now) continue;

            var version = item.RowVersion;
            Apply(item, FeedbackStatus.Closed, FeedbackResolution.NoReply, duplicateOf: null,
                FeedbackActorKind.System, byPlayerId: null, commit: null, now);
            if (!await items.TryUpdateAsync(item, version, ct)) continue;

            closed++;
            await NotifySubmitterAsync(item, "FeedbackStatusChanged",
                $"{FeedbackLabels.Name(item.Number)} was closed: no reply. You can send it again any time.", ct);
        }

        if (closed > 0) logger.LogInformation("Feedback sweep closed {Count} item(s)", closed);
        return closed;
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

    // A path segment that is an id (a GUID, with or without dashes).
    [GeneratedRegex(@"/[0-9a-fA-F]{8}-?[0-9a-fA-F]{4}-?[0-9a-fA-F]{4}-?[0-9a-fA-F]{4}-?[0-9a-fA-F]{12}(?=/|$)")]
    private static partial Regex IdSegment();

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}")]
    private static partial Regex EmailPattern();

    // Long runs of hex or base64-url characters: ids, tokens, hashes.
    [GeneratedRegex(@"[A-Za-z0-9_\-]{24,}")]
    private static partial Regex TokenPattern();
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
