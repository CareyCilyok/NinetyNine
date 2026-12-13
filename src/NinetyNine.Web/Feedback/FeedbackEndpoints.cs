using Microsoft.AspNetCore.Antiforgery;
using NinetyNine.Model;
using NinetyNine.Services;
using NinetyNine.Services.Feedback;
using NinetyNine.Web.Auth;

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

            var result = await feedback.SubmitAsync(playerId, new SubmitFeedback(
                category, form["body"], form["route"], form["viewport"], form["formFactor"]),
                context.RequestAborted);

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

            var visibility = form["internal"] == "true"
                ? FeedbackNoteVisibility.Internal
                : FeedbackNoteVisibility.Published;

            var result = await feedback.AddNoteAsync(
                FeedbackActor.Player(playerId), number, form["body"], visibility, context.RequestAborted);

            return Done(context, number, result, "Added");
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
                context.RequestAborted);

            return Done(context, number, result, "Updated");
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
        "FeedbackRejected" => "That didn't go through. Reload the page and try again.",
        _ => null,
    };

    /// <summary>The sentence shown after a successful post, or null for anything else.</summary>
    public static string? Confirmation(string? ok) => ok switch
    {
        "Saved" => "Saved. Add words now, or come back to it later.",
        "Added" => "Added.",
        "Updated" => "Updated.",
        _ => null,
    };
}
