using System.Reflection;
using System.Security.Claims;
using Bunit;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NinetyNine.Model;
using NinetyNine.Services;
using NinetyNine.Services.Models;
using NinetyNine.Web.Auth;
using NinetyNine.Web.Components.Shared;

namespace NinetyNine.Web.Tests.Components;

/// <summary>A player service that answers only who may see whose picture.</summary>
public class PictureService : DispatchProxy
{
    public Func<Guid, Guid?, bool> MaySee { get; set; } = (_, _) => false;
    public bool Retired { get; set; }
    public int Calls { get; private set; }

    public static (IPlayerService Service, PictureService Fake) Create()
    {
        var service = Create<IPlayerService, PictureService>();
        return (service, (PictureService)(object)service);
    }

    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        if (method?.Name != nameof(IPlayerService.GetProfileForViewerAsync)) throw new NotSupportedException(method?.Name);
        Calls++;
        var (target, viewer) = ((Guid)args![0]!, (Guid?)args[1]);
        return Task.FromResult<ViewerScopedPlayerProfile?>(new ViewerScopedPlayerProfile
        {
            PlayerId = target,
            DisplayName = "Alice",
            CreatedAt = DateTime.UtcNow,
            IsOwnProfile = viewer == target,
            Relationship = ViewerRelationship.Public,
            IsRetired = Retired,
            Avatar = MaySee(target, viewer) ? new AvatarRef { StorageKey = "key1" } : null,
        });
    }
}

public class PlayerAvatarTests : BunitContext
{
    private static readonly Guid Alice = Guid.NewGuid(), Friend = Guid.NewGuid(), Stranger = Guid.NewGuid();
    private readonly PictureService _pictures;

    public PlayerAvatarTests()
    {
        (var service, _pictures) = PictureService.Create();
        Services.AddMemoryCache();
        Services.AddSingleton(service);
    }

    private string Seen(Guid? player, Guid? viewer)
    {
        var claims = viewer is { } id ? new ClaimsIdentity([new Claim(ClaimNames.PlayerId, id.ToString())], "test") : new ClaimsIdentity();
        return Render<PlayerAvatar>(p => p
            .Add(x => x.PlayerId, player)
            .Add(x => x.Name, "Alice")
            .AddCascadingValue(Task.FromResult(new AuthenticationState(new ClaimsPrincipal(claims))))).Markup;
    }

    [Fact]
    public void AHiddenPicture_LooksTheSameAsNone_AndNoAnswerReachesAnotherViewer()
    {
        _pictures.MaySee = (_, viewer) => viewer == Friend;

        // The friend first, so a shared cache entry would be the friend's.
        Seen(Alice, Friend).Should().Contain($"/api/avatars/{Alice}?v=key1");
        foreach (var viewer in new Guid?[] { Stranger, null })
            Seen(Alice, viewer).Should().NotContain("<img").And.NotContain("key1").And.Contain("<svg");
        Seen(Alice, Friend).Should().Contain("key1", "the stranger's answer is not the friend's either");
    }

    [Fact]
    public void ItAsksOncePerViewer()
    {
        for (var i = 0; i < 3; i++) Seen(Alice, Friend);
        _pictures.Calls.Should().Be(1);
    }

    [Fact]
    public void AClosedAccountOrAGuest_HasInitialsOnly()
    {
        _pictures.MaySee = (_, _) => true;
        _pictures.Retired = true;
        Seen(Alice, Friend).Should().NotContain("<img");
        Seen(null, Friend).Should().NotContain("<img").And.Contain("<svg");
    }
}
