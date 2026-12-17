using NinetyNine.Model;

namespace NinetyNine.Services;

/// <summary>
/// Manages CRUD operations for venues.
/// </summary>
public interface IVenueService
{
    Task<Venue> CreateAsync(Venue venue, CancellationToken ct = default);
    Task<Venue?> GetAsync(Guid venueId, CancellationToken ct = default);
    Task<IReadOnlyList<Venue>> ListAsync(bool includePrivate, CancellationToken ct = default);
    Task<Venue> UpdateAsync(Venue venue, CancellationToken ct = default);
    Task DeleteAsync(Guid venueId, CancellationToken ct = default);

    /// <summary>
    /// What to call a venue on a game this viewer may see. A public venue is
    /// public information. A private one, such as somebody's home, is named
    /// only to whoever added it and to the players who were there; anyone else
    /// gets <see cref="PrivateVenue"/>. Null when there is no such venue.
    /// Every page that shows where a game was played asks this.
    /// </summary>
    /// <param name="wasThere">The viewer played in the game.</param>
    Task<string?> NameForViewerAsync(
        Guid venueId, Guid? viewerId, bool wasThere, CancellationToken ct = default);

    /// <summary>What a private venue is called for someone who may not know which it is.</summary>
    const string PrivateVenue = "Private venue";

    /// <summary>
    /// Venues a given viewer may see: every public venue, plus the private
    /// venues that viewer created. Pass <c>null</c> for an anonymous viewer.
    /// </summary>
    Task<IReadOnlyList<Venue>> ListForViewerAsync(Guid? viewerId, CancellationToken ct = default);

    /// <summary>
    /// True when <paramref name="playerId"/> may edit the venue's details:
    /// they created it, or it is public and has no recorded creator (legacy
    /// and seeded venues, which the first editor claims).
    /// </summary>
    bool CanEdit(Venue venue, Guid playerId);

    /// <summary>
    /// Creates a venue owned by <paramref name="byPlayerId"/> (when
    /// <paramref name="venueId"/> is null) or updates the name, address,
    /// phone and privacy of an existing one. Ownership and community
    /// affiliation are never changed by an update. Error codes:
    /// <c>VenueNotFound</c>, <c>NotAuthorized</c>, <c>VenueNameRequired</c>.
    /// </summary>
    Task<ServiceResult<Venue>> SaveDetailsAsync(
        Guid? venueId,
        string name,
        string address,
        string phoneNumber,
        bool isPrivate,
        Guid byPlayerId,
        CancellationToken ct = default);

    /// <summary>
    /// Deletes a venue. Only its recorded creator may; a venue with no
    /// recorded creator cannot be deleted through this path. Error codes:
    /// <c>VenueNotFound</c>, <c>NotAuthorized</c>.
    /// </summary>
    Task<ServiceResult> DeleteAsync(Guid venueId, Guid byPlayerId, CancellationToken ct = default);

    /// <summary>
    /// Set or clear the venue's community affiliation (<see cref="Venue.CommunityId"/>).
    /// Authorization: the acting pool player must be the venue's
    /// <see cref="Venue.CreatedByPlayerId"/>. For legacy venues with a null
    /// <c>CreatedByPlayerId</c> (seeded before Sprint 3), the first editor
    /// claims authorship by passing their player id as the actor — the
    /// service stamps the field on first save.
    /// <para>
    /// <paramref name="communityId"/> must be either <c>null</c> (to clear)
    /// or the id of an existing community the actor is currently a member
    /// of. Venue ↔ community is affiliation-only; see the
    /// <c>project-pool-players-only</c> memory and the plan's 2026-04-11
    /// fork-B reversal.
    /// </para>
    /// </summary>
    /// <returns>
    /// A <see cref="ServiceResult{T}"/> carrying the updated venue on success,
    /// or a domain-coded failure (<c>VenueNotFound</c>, <c>NotAuthorized</c>,
    /// <c>CommunityNotFound</c>, <c>NotACommunityMember</c>).
    /// </returns>
    Task<ServiceResult<Venue>> SetCommunityAffiliationAsync(
        Guid venueId,
        Guid? communityId,
        Guid byPlayerId,
        CancellationToken ct = default);
}
