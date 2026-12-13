using NinetyNine.Model;
using NinetyNine.Web.Auth;

namespace NinetyNine.Web.Tests;

public class PasswordStampTests
{
    [Fact]
    public void NeverChanged_IsZero_MatchingCookiesIssuedBeforeStampsExisted() =>
        PasswordStamp.For(new Player()).Should().Be("0");

    [Fact]
    public void ChangingThePassword_MovesTheStamp()
    {
        var player = new Player { PasswordChangedAt = new DateTime(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc) };
        var before = PasswordStamp.For(player);

        player.PasswordChangedAt = player.PasswordChangedAt.Value.AddSeconds(1);

        PasswordStamp.For(player).Should().NotBe(before).And.NotBe("0");
    }
}
