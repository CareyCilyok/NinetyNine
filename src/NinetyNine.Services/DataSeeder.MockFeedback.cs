using Microsoft.Extensions.Logging;
using NinetyNine.Model;
using NinetyNine.Services.SeedData;

namespace NinetyNine.Services;

public sealed partial class DataSeeder
{
    /// <summary>
    /// Development seed only: inserts the mock feedback in
    /// <see cref="MockDataTemplates.Feedback"/> once. Every item belongs to a
    /// mock player, so real feedback is never touched and <c>--prune</c>
    /// removes these with the mock roster. Idempotent: if the first template's
    /// submitter already has feedback, nothing is added.
    /// </summary>
    private async Task<int> ReconcileMockFeedbackAsync(CancellationToken ct)
    {
        var templates = MockDataTemplates.Feedback;
        if (templates.Length == 0) return 0;

        var submitters = new Dictionary<string, Player>(StringComparer.Ordinal);
        foreach (var name in templates.Select(MockDataTemplates.FeedbackSubmitter).Distinct())
        {
            if (await playerRepository.GetByDisplayNameAsync(name, ct) is not { } player) return 0;
            submitters[name] = player;
        }

        var first = submitters[MockDataTemplates.FeedbackSubmitter(templates[0])];
        if ((await feedbackRepository.ListBySubmitterAsync(first.PlayerId, ct)).Count > 0) return 0;

        // Replies in the mock conversations come from the dev owner account.
        var triager = await playerRepository.GetByDisplayNameAsync(IDataSeeder.TestPlayerDisplayNames[0], ct);

        var now = DateTime.UtcNow;
        var numbers = new List<int>();

        foreach (var template in templates)
        {
            var created = now.AddDays(-template.DaysAgo).AddMinutes(-numbers.Count);
            var settled = template.Status is FeedbackStatus.Resolved or FeedbackStatus.Closed;

            var item = new FeedbackItem
            {
                Category = template.Category,
                Body = template.Body,
                SubmitterId = submitters[MockDataTemplates.FeedbackSubmitter(template)].PlayerId,
                CreatedAt = created,
                UpdatedAt = created,
                Status = template.Status,
                Resolution = template.Resolution,
                ResolvedAt = settled ? created.AddHours(6) : null,
                DuplicateOfNumber = template.DuplicateOfOrdinal is { } ordinal ? numbers[ordinal - 1] : null,
                WorkOrder = template.WorkOrder,
                Context = new FeedbackContext { Route = template.Route, AppVersion = "mock", FormFactor = "Phone", Viewport = "390x844" },
            };

            await feedbackRepository.CreateAsync(item, ct);
            numbers.Add(item.Number);

            if (item.Problem() is { } problem)
                logger.LogWarning("Mock feedback {Number} is inconsistent: {Problem}", item.Number, problem);

            var minutes = 30;
            foreach (var note in template.Notes)
            {
                await feedbackNoteRepository.AddAsync(new FeedbackNote
                {
                    FeedbackId = item.FeedbackId,
                    AuthorKind = note.FromSubmitter ? FeedbackActorKind.Submitter : FeedbackActorKind.Triager,
                    AuthorPlayerId = note.FromSubmitter ? item.SubmitterId : triager?.PlayerId,
                    Visibility = note.Internal ? FeedbackNoteVisibility.Internal : FeedbackNoteVisibility.Published,
                    Body = note.Body,
                    CreatedAt = created.AddMinutes(minutes),
                }, ct);
                minutes += 45;
            }
        }

        return numbers.Count;
    }
}
