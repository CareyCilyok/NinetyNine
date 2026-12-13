using System.Text;
using NinetyNine.Model;
using NinetyNine.Services.Feedback;

namespace NinetyNine.Services.Maintenance;

/// <summary>
/// Plain-text rendering of feedback for the owner's command line
/// (<c>--feedback-list</c>, <c>--feedback-show</c>). Everything a player typed
/// goes through <see cref="SiteMaintenanceService.Safe"/> line by line, so
/// feedback text cannot rewrite the terminal or forge a line of the report.
/// </summary>
public static class FeedbackReport
{
    public static string List(IReadOnlyList<FeedbackItem> items, IReadOnlyDictionary<Guid, string> names)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"FEEDBACK ({items.Count})");
        sb.AppendLine("  no.  status     kind            from                 sent (UTC)        words");
        foreach (var item in items)
        {
            var from = names.GetValueOrDefault(item.SubmitterId, "(removed)");
            sb.AppendLine(
                $"  {item.Number:000}  {Status(item),-10} {FeedbackLabels.For(item.Category),-15} " +
                $"{SiteMaintenanceService.Safe(from),-20} {item.CreatedAt:yyyy-MM-dd HH:mm}  " +
                $"{(item.Quarantined ? "[unknown sender] " : "")}{SiteMaintenanceService.Safe(FirstLine(item.Body))}");
        }
        return sb.ToString();
    }

    public static string Show(FeedbackView view)
    {
        var item = view.Item;
        var sb = new StringBuilder();
        sb.AppendLine($"{FeedbackLabels.Name(item.Number).ToUpperInvariant()}  {FeedbackLabels.For(item.Category)}");
        sb.AppendLine($"  status   {Status(item)}{(item.DuplicateOfNumber is { } d ? $" of {d:000}" : "")}{(item.Quarantined ? "  [unknown sender]" : "")}");
        sb.AppendLine($"  from     {SiteMaintenanceService.Safe(view.SubmitterName ?? "(removed)")}");
        sb.AppendLine($"  sent     {item.CreatedAt:yyyy-MM-dd HH:mm} UTC");
        sb.AppendLine($"  page     {SiteMaintenanceService.Safe(item.Context.Route ?? "-")}");
        if (item.Context.GameId is { } g) sb.AppendLine($"  game     {g}");
        if (item.Context.MatchId is { } m) sb.AppendLine($"  match    {m}");
        sb.AppendLine($"  build    {SiteMaintenanceService.Safe(item.Context.AppVersion)} {item.Context.FormFactor} {item.Context.Viewport}".TrimEnd());
        sb.AppendLine();
        sb.AppendLine("  PLAYER");
        Quote(sb, string.IsNullOrWhiteSpace(item.Body) ? "(no words yet)" : item.Body);

        foreach (var note in view.Notes)
        {
            sb.AppendLine();
            var who = note.AuthorKind == FeedbackActorKind.Submitter ? "PLAYER" : "OWNER";
            var hidden = note.Visibility == FeedbackNoteVisibility.Internal ? "  (internal)" : "";
            sb.AppendLine($"  {who}  {note.CreatedAt:yyyy-MM-dd HH:mm}{hidden}");
            Quote(sb, note.Body);
        }
        return sb.ToString();
    }

    private static string Status(FeedbackItem item) =>
        item.Resolution is { } r && !item.IsOpen ? $"{item.Status}:{r}" : item.Status.ToString();

    private static string FirstLine(string body) =>
        string.IsNullOrWhiteSpace(body) ? "(no words yet)" : body.Split('\n')[0];

    /// <summary>Prints text a player typed as an indented quote, one sanitised line at a time.</summary>
    private static void Quote(StringBuilder sb, string text)
    {
        foreach (var line in text.Split('\n'))
        {
            foreach (var chunk in line.Chunk(100))
            {
                sb.Append("    | ").AppendLine(SiteMaintenanceService.Safe(new string(chunk)));
            }
        }
    }
}
