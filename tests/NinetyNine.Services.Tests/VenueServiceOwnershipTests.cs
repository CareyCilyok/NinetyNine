using Microsoft.Extensions.Logging.Abstractions;
using NinetyNine.Model;
using NinetyNine.Repository.Repositories;
using NinetyNine.Services;

namespace NinetyNine.Services.Tests;

/// <summary>
/// The venue edit page once let any signed-in player edit or delete any venue,
/// and a save rebuilt the document from the form alone, wiping
/// <see cref="Venue.CreatedByPlayerId"/> and <see cref="Venue.CommunityId"/>.
/// These pin down the owner-checked paths that replaced it.
/// </summary>
[Collection(MongoCollection.Name)]
[Trait("Category", "Integration")]
public class VenueServiceOwnershipTests(MongoFixture fixture)
{
    private (IVenueService Service, IVenueRepository Venues) CreateService()
    {
        var ctx = fixture.CreateDbContext();
        var venues = new VenueRepository(ctx, NullLogger<VenueRepository>.Instance);
        var service = new VenueService(
            venues,
            new CommunityRepository(ctx, NullLogger<CommunityRepository>.Instance),
            new CommunityMemberRepository(ctx, NullLogger<CommunityMemberRepository>.Instance),
            NullLogger<VenueService>.Instance);
        return (service, venues);
    }

    private static async Task<Venue> Seed(IVenueRepository venues, Guid? owner, bool isPrivate = false, Guid? community = null)
    {
        var v = new Venue { Name = "V" + Guid.NewGuid().ToString("N")[..8], CreatedByPlayerId = owner, Private = isPrivate, CommunityId = community };
        await venues.CreateAsync(v);
        return v;
    }

    [Fact]
    public async Task SaveDetails_New_StampsCreator()
    {
        var (svc, venues) = CreateService();
        var me = Guid.NewGuid();

        var result = await svc.SaveDetailsAsync(null, " Home table ", "", "", true, me);

        result.Success.Should().BeTrue();
        var stored = await venues.GetByIdAsync(result.Value!.VenueId);
        stored!.CreatedByPlayerId.Should().Be(me);
        stored.Name.Should().Be("Home table");
        stored.Private.Should().BeTrue();
    }

    [Fact]
    public async Task SaveDetails_ByOwner_KeepsCreatorAndCommunity()
    {
        var (svc, venues) = CreateService();
        var me = Guid.NewGuid();
        var community = Guid.NewGuid();
        var v = await Seed(venues, me, community: community);

        var result = await svc.SaveDetailsAsync(v.VenueId, "Renamed", "1 Main St", "555", false, me);

        result.Success.Should().BeTrue();
        var stored = await venues.GetByIdAsync(v.VenueId);
        stored!.Name.Should().Be("Renamed");
        stored.CreatedByPlayerId.Should().Be(me, "an edit must not wipe ownership");
        stored.CommunityId.Should().Be(community, "an edit must not wipe the community affiliation");
    }

    [Fact]
    public async Task SaveDetails_ByAnotherPlayer_IsRefusedAndChangesNothing()
    {
        var (svc, venues) = CreateService();
        var v = await Seed(venues, Guid.NewGuid());

        var result = await svc.SaveDetailsAsync(v.VenueId, "Hijacked", "", "", false, Guid.NewGuid());

        result.Success.Should().BeFalse();
        result.ErrorCode.Should().Be("NotAuthorized");
        (await venues.GetByIdAsync(v.VenueId))!.Name.Should().Be(v.Name);
    }

    [Fact]
    public async Task SaveDetails_UnownedVenue_FirstEditorClaimsIt()
    {
        var (svc, venues) = CreateService();
        var v = await Seed(venues, owner: null);
        var me = Guid.NewGuid();

        var result = await svc.SaveDetailsAsync(v.VenueId, "Claimed", "", "", false, me);

        result.Success.Should().BeTrue();
        (await venues.GetByIdAsync(v.VenueId))!.CreatedByPlayerId.Should().Be(me);
    }

    [Fact]
    public async Task Delete_ByAnotherPlayer_IsRefused()
    {
        var (svc, venues) = CreateService();
        var v = await Seed(venues, Guid.NewGuid());

        var result = await svc.DeleteAsync(v.VenueId, Guid.NewGuid());

        result.Success.Should().BeFalse();
        result.ErrorCode.Should().Be("NotAuthorized");
        (await venues.GetByIdAsync(v.VenueId)).Should().NotBeNull();
    }

    [Fact]
    public async Task Delete_UnownedVenue_IsRefused()
    {
        var (svc, venues) = CreateService();
        var v = await Seed(venues, owner: null);

        var result = await svc.DeleteAsync(v.VenueId, Guid.NewGuid());

        result.Success.Should().BeFalse("seeded and legacy venues cannot be deleted outright");
        (await venues.GetByIdAsync(v.VenueId)).Should().NotBeNull();
    }

    [Fact]
    public async Task Delete_ByOwner_Removes()
    {
        var (svc, venues) = CreateService();
        var me = Guid.NewGuid();
        var v = await Seed(venues, me);

        (await svc.DeleteAsync(v.VenueId, me)).Success.Should().BeTrue();
        (await venues.GetByIdAsync(v.VenueId)).Should().BeNull();
    }

    [Fact]
    public async Task ListForViewer_HidesOtherPlayersPrivateVenues()
    {
        var (svc, venues) = CreateService();
        var me = Guid.NewGuid();
        var mine = await Seed(venues, me, isPrivate: true);
        var theirs = await Seed(venues, Guid.NewGuid(), isPrivate: true);
        var open = await Seed(venues, Guid.NewGuid());

        var forMe = (await svc.ListForViewerAsync(me)).Select(v => v.VenueId).ToList();
        var forAnon = (await svc.ListForViewerAsync(null)).Select(v => v.VenueId).ToList();

        forMe.Should().Contain(mine.VenueId).And.Contain(open.VenueId).And.NotContain(theirs.VenueId);
        forAnon.Should().Contain(open.VenueId).And.NotContain(mine.VenueId).And.NotContain(theirs.VenueId);
    }

    [Fact]
    public async Task APrivateVenue_IsNamedOnlyToWhoeverAddedIt_AndWhoWasThere()
    {
        var (svc, _) = CreateService();
        var (owner, other) = (Guid.NewGuid(), Guid.NewGuid());
        async Task<Guid> Add(string name, bool isPrivate) =>
            (await svc.SaveDetailsAsync(null, name, "1 Main St", "", isPrivate, owner)).Value!.VenueId;
        var (home, hall) = (await Add("Home Table", true), await Add("The Hall", false));

        (await svc.NameForViewerAsync(home, owner, wasThere: false)).Should().Be("Home Table");
        (await svc.NameForViewerAsync(home, other, wasThere: true)).Should().Be("Home Table");
        (await svc.NameForViewerAsync(home, other, wasThere: false)).Should().Be(IVenueService.PrivateVenue);
        (await svc.NameForViewerAsync(home, null, wasThere: false)).Should().Be(IVenueService.PrivateVenue);
        (await svc.NameForViewerAsync(hall, null, wasThere: false)).Should().Be("The Hall");
        (await svc.NameForViewerAsync(Guid.NewGuid(), owner, wasThere: true)).Should().BeNull();
    }

    [Fact]
    public async Task APrivateVenueWithNoOwner_IsNotForAnybodyToEdit()
    {
        var (svc, venues) = CreateService();

        svc.CanEdit(await Seed(venues, owner: null), Guid.NewGuid()).Should().BeTrue();
        svc.CanEdit(await Seed(venues, owner: null, isPrivate: true), Guid.NewGuid()).Should().BeFalse();
    }
}
