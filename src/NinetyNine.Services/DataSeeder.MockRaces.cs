using Microsoft.Extensions.Logging;
using NinetyNine.Services.SeedData;

namespace NinetyNine.Services;

public sealed partial class DataSeeder
{
    /// <summary>
    /// Development seed only: stores the races in <see cref="MockRaces"/>.
    /// Each has an id of its own, so one that is already there is left alone
    /// and a new template is added at the next start.
    /// </summary>
    private async Task<int> ReconcileMockRacesAsync(CancellationToken ct)
    {
        var venues = (await venueRepository.GetAllAsync(includePrivate: true, ct))
            .ToDictionary(v => v.Name, v => v.VenueId, StringComparer.OrdinalIgnoreCase);
        var added = 0;

        foreach (var template in MockRaces.Templates)
        {
            var id = MockRaces.IdOf(template.Key);
            if (await playSessionRepository.GetByIdAsync(id, ct) is not null) continue;

            var players = new Dictionary<string, Guid>(StringComparer.Ordinal);
            foreach (var name in template.Seats.Select(s => s.Player).OfType<string>())
                if (await playerRepository.GetByDisplayNameAsync(name, ct) is { } player)
                    players[name] = player.PlayerId;
            if (template.Seats.Any(s => s.Player is not null && !players.ContainsKey(s.Player)))
            {
                logger.LogWarning("Skipping mock race {Key}: somebody in it does not exist", template.Key);
                continue;
            }

            var venue = template.Venue is not null && venues.TryGetValue(template.Venue, out var venueId) ? venueId : (Guid?)null;
            var race = MockRaces.Play(template, name => players[name], venue, DateTime.UtcNow);

            // The session goes last: without it the race is not there, so a
            // start that died half way is put right by the next one.
            await rackRepository.DeleteBySessionAsync(id, ct);
            foreach (var rack in race.Racks) await rackRepository.CreateAsync(rack, ct);
            await playSessionRepository.CreateAsync(race.Session, ct);
            added++;
        }

        return added;
    }
}
