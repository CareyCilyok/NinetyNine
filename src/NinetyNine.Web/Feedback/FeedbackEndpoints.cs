using Microsoft.AspNetCore.Antiforgery;
using NinetyNine.Model;
using NinetyNine.Services;
using NinetyNine.Services.Feedback;
using NinetyNine.Web.Auth;
using NinetyNine.Web.Services;

namespace NinetyNine.Web.Feedback;

/// <summary>
/// The write side of the feedback mechanism, as plain form posts. They are
/// minimal-API endpoints rather than Blazor event handlers on purpose: a
/// player flags a problem exactly when the circuit may be dead, and a form
/// post (or the fetch that <c>feedback-capture.js</c> makes of it) does not
/// need one.
/// </summary>
public static class FeedbackEndpoints
{
    /// <summary>
    /// Coarse, site-wide backstop. The per-player limits that matter are in
    /// <see cref="FeedbackService"/>, where they survive a restart.
    /// </summary>
    public const string RateLimitPolicy = "feedback";

    /// <summary>Header set by <c>feedback-capture.js</c>; the reply is then JSON, not a redirect.</summary>
    private const string FetchHeader = "X-NN-Fetch";

    public static IEndpointRouteBuilder MapFeedbackEndpoints(this IEndpointRouteBuilder app)
    {
        // Under /api, not /feedback: the Razor pages at /feedback and
        // /feedback/{n} match every HTTP method, so a POST there is ambiguous.
        var group = app.MapGroup("/api/feedback")
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicy);

        // Flag something. One tap is enough: the body may be empty.
        group.MapPost("", async (HttpContext context, IFeedbackService feedback, IAntiforgery antiforgery) =>
        {
            if (await ReadAsync(context, antiforgery) is not var (playerId, form)) return Rejected(context);

            if (!Enum.TryParse<FeedbackCategory>(form["category"], ignoreCase: false, out var category)
                || !Enum.IsDefined(category))
            {
                return Failed(context, "/feedback", "FeedbackInvalidCategory");
            }

            // The half-entered frame, in the scoring screen's own storage form
            // ("b|s|1,4,9"). Anything that does not parse is dropped.
            FeedbackHalfFrame? entry = FrameEntryBuffer.TryParse(form["entry"], out var parsed)
                ? new FeedbackHalfFrame
                {
                    BreakBonus = parsed.BreakBonus,
                    BreakScratch = parsed.BreakScratch,
                    Balls = [.. parsed.BallsPocketed],
                }
                : null;

            var result = await feedback.SubmitAsync(playerId, new SubmitFeedback(
                category, form["body"], form["route"], form["viewport"], form["formFactor"])
            {
                Entry = entry,
                CircuitState = form["circuit"],
                ClientErrors = form["clientError"].OfType<string>().Take(FeedbackDiagnostic.MaxClientErrors).ToList(),
            }, context.RequestAborted);

            if (!result.Success) return Failed(context, "/feedback", result.ErrorCode);

            var number = result.Value!.Number;
            return IsFetch(context)
                ? Results.Json(new { number, name = FeedbackLabels.Name(number) })
                : Results.LocalRedirect($"/feedback/{number}?ok=Saved");
        });

        // Add words: the submitter's first words, a reply, or a triager's note.
        group.MapPost("/{number:int}/note", async (
            int number, HttpContext context, IFeedbackService feedback, IAntiforgery antiforgery) =>
        {
            if (await ReadAsync(context, antiforgery) is not var (playerId, form)) return Rejected(context);

            // "kind" is offered to triagers only; the service refuses anything
            // but a published note from anyone else.
            var visibility = form["kind"].ToString() switch
            {
                "internal" => FeedbackNoteVisibility.Internal,
                "draft" => FeedbackNoteVisibility.Draft,
                _ => FeedbackNoteVisibility.Published,
            };

            var result = await feedback.AddNoteAsync(
                FeedbackActor.Player(playerId), number, form["body"], visibility, context.RequestAborted);

            return Done(context, number, result, "Added");
        });

        // Send a draft reply now (triagers only).
        group.MapPost("/{number:int}/notes/{noteId:guid}/send", async (
            int number, Guid noteId, HttpContext context, IFeedbackService feedback, IAntiforgery antiforgery) =>
        {
            if (await ReadAsync(context, antiforgery) is not var (playerId, _)) return Rejected(context);

            var result = await feedback.SendDraftAsync(
                FeedbackActor.Player(playerId), number, noteId, context.RequestAborted);

            return Done(context, number, result, "Sent");
        });

        // Change status: a triager's decision, or the submitter withdrawing or reopening.
        group.MapPost("/{number:int}/status", async (
            int number, HttpContext context, IFeedbackService feedback, IAntiforgery antiforgery) =>
        {
            if (await ReadAsync(context, antiforgery) is not var (playerId, form)) return Rejected(context);

            if (!Enum.TryParse<FeedbackStatus>(form["to"], out var to))
                return Failed(context, $"/feedback/{number}", "FeedbackInvalidTransition");

            FeedbackResolution? resolution =
                Enum.TryParse<FeedbackResolution>(form["resolution"], out var r) ? r : null;
            int? duplicateOf = int.TryParse(form["duplicateOf"], out var d) ? d : null;
            long? rowVersion = long.TryParse(form["rowVersion"], out var v) ? v : null;

            var result = await feedback.TransitionAsync(
                FeedbackActor.Player(playerId), number, to, resolution, duplicateOf, rowVersion,
                workOrder: form["task"], ct: context.RequestAborted);

            return Done(context, number, result, "Updated");
        });

        // Attach a picture. The form is read before the antiforgery check so an
        // over-limit body is reported as too large, not as an expired page.
        group.MapPost("/{number:int}/attachment", async (
            int number, HttpContext context, IFeedbackService feedback, IAntiforgery antiforgery) =>
        {
            IFormCollection form;
            try
            {
                form = await context.Request.ReadFormAsync(context.RequestAborted);
            }
            catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
            {
                return Failed(context, $"/feedback/{number}", "FeedbackAttachmentTooLarge");
            }
            catch (InvalidDataException)
            {
                return Failed(context, $"/feedback/{number}", "FeedbackAttachmentRejected");
            }

            if (!await antiforgery.IsRequestValidAsync(context)
                || !Guid.TryParse(context.User.FindFirst(ClaimNames.PlayerId)?.Value, out var playerId))
            {
                return Rejected(context);
            }

            if (form.Files.GetFile("file") is not { Length: > 0 } file)
                return Failed(context, $"/feedback/{number}", "FeedbackAttachmentRejected");
            if (file.Length > FeedbackService.MaxAttachmentBytes)
                return Failed(context, $"/feedback/{number}", "FeedbackAttachmentTooLarge");

            await using var stream = file.OpenReadStream();
            var result = await feedback.AddAttachmentAsync(
                FeedbackActor.Player(playerId), number, stream, context.RequestAborted);

            return Done(context, number, result, "Attached");
        })
        .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(FeedbackService.MaxAttachmentBytes + 64 * 1024));

        // Read a picture. Only for someone who may see the item, and only a
        // file that belongs to it. The bytes are the server's own re-encoding.
        group.MapGet("/{number:int}/files/{fileId}", async (
            int number, string fileId, HttpContext context, IFeedbackService feedback) =>
        {
            if (!Guid.TryParse(context.User.FindFirst(ClaimNames.PlayerId)?.Value, out var playerId))
                return Results.NotFound();

            var file = await feedback.OpenAttachmentAsync(
                FeedbackActor.Player(playerId), number, fileId, context.RequestAborted);
            if (file is null) return Results.NotFound();

            context.Response.Headers.XContentTypeOptions = "nosniff";
            context.Response.Headers.CacheControl = "private, max-age=3600";
            context.Response.Headers.ContentDisposition = "inline";
            return Results.Stream(file.Content, file.ContentType);
        });

        // Release a stranger's item from quarantine (triagers only).
        group.MapPost("/{number:int}/release", async (
            int number, HttpContext context, IFeedbackService feedback, IAntiforgery antiforgery) =>
        {
            if (await ReadAsync(context, antiforgery) is not var (playerId, _)) return Rejected(context);

            var result = await feedback.ReleaseQuarantineAsync(
                FeedbackActor.Player(playerId), number, context.RequestAborted);

            return Done(context, number, result, "Updated");
        });

        return app;
    }

    /// <summary>Validates the antiforgery token and reads the form and the signed-in player. Null means reject.</summary>
    private static async Task<(Guid PlayerId, IFormCollection Form)?> ReadAsync(HttpContext context, IAntiforgery antiforgery)
    {
        if (!context.Request.HasFormContentType) return null;
        if (!await antiforgery.IsRequestValidAsync(context)) return null;

        var claim = context.User.FindFirst(ClaimNames.PlayerId)?.Value;
        if (!Guid.TryParse(claim, out var playerId)) return null;

        return (playerId, await context.Request.ReadFormAsync(context.RequestAborted));
    }

    private static bool IsFetch(HttpContext context) => context.Request.Headers.ContainsKey(FetchHeader);

    private static IResult Rejected(HttpContext context) =>
        IsFetch(context)
            ? Results.Json(new { error = Message("FeedbackRejected") }, statusCode: StatusCodes.Status400BadRequest)
            : Results.LocalRedirect("/feedback?e=FeedbackRejected");

    private static IResult Done(HttpContext context, int number, ServiceResult result, string ok)
    {
        if (!result.Success) return Failed(context, $"/feedback/{number}", result.ErrorCode);

        return IsFetch(context)
            ? Results.Json(new { number })
            : Results.LocalRedirect($"/feedback/{number}?ok={ok}");
    }

    /// <summary>
    /// Fails with a stable error code. Pages turn the code into a fixed
    /// sentence (<see cref="Message"/>); no request text is ever echoed back.
    /// </summary>
    private static IResult Failed(HttpContext context, string backTo, string? code)
    {
        code = Message(code) is not null && code is not null ? code : "FeedbackRejected";
        if (IsFetch(context))
        {
            var status = code == "FeedbackRateLimited" ? StatusCodes.Status429TooManyRequests : StatusCodes.Status400BadRequest;
            return Results.Json(new { error = Message(code) }, statusCode: status);
        }

        // A hidden item must look the same as a missing one: go to the list.
        if (code == "FeedbackNotFound") backTo = "/feedback";
        return Results.LocalRedirect($"{backTo}?e={code}");
    }

    /// <summary>The sentence shown for an error code, or null for a code this feature does not know.</summary>
    public static string? Message(string? code) => code switch
    {
        "FeedbackNotFound" => "That feedback item was not found.",
        "FeedbackForbidden" => "You can't do that on this item.",
        "FeedbackInvalidTransition" => "That change isn't available for this item right now.",
        "FeedbackStaleVersion" => "This item changed since you opened it. Check it and try again.",
        "FeedbackRateLimited" => "That's a lot of feedback in a short time. Try again later.",
        "FeedbackQuotaExceeded" => "You have many open items already. Wait for some to be answered.",
        "FeedbackTooLong" => "That's too long. Shorten it and try again.",
        "FeedbackEmpty" => "Write something first.",
        "FeedbackClosed" => "This item is closed.",
        "FeedbackInvalidCategory" => "Choose what kind of feedback this is.",
        "FeedbackTaskRequired" => "Say what the task is, in your own words, to accept this.",
        "FeedbackAttachmentRejected" => "That file isn't a PNG, JPEG or WebP picture we can read.",
        "FeedbackAttachmentTooLarge" => "That picture is too large. Send a smaller one.",
        "FeedbackAttachmentLimit" => "This item already has as many pictures as it can carry.",
        "FeedbackRejected" => "That didn't go through. Reload the page and try again.",
        _ => null,
    };

    /// <summary>The sentence shown after a successful post, or null for anything else.</summary>
    public static string? Confirmation(string? ok) => ok switch
    {
        "Saved" => "Saved. Add words now, or come back to it later.",
        "Added" => "Added.",
        "Updated" => "Updated.",
        "Attached" => "Picture added.",
        "Sent" => "Reply sent.",
        _ => null,
    };
}
