using NinetyNine.Web.Components.Pages;

namespace NinetyNine.Web.Tests;

/// <summary>
/// Sign-in once redirected to whatever <c>ReturnUrl</c> said (an open
/// redirect). Only a path on this site is allowed.
/// </summary>
public class LoginReturnUrlTests
{
    [Theory]
    [InlineData("/")]
    [InlineData("/games")]
    [InlineData("/games/3f2504e0-4f89-11d3-9a0c-0305e82c3301/play")]
    [InlineData("/stats/me?x=1")]
    public void LocalPaths_AreKept(string url) =>
        Login.SafeReturnUrl(url).Should().Be(url);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://evil.example/")]
    [InlineData("http://evil.example")]
    [InlineData("//evil.example")]
    [InlineData("/\\evil.example")]
    [InlineData("javascript:alert(1)")]
    [InlineData("games")]
    [InlineData("/ok\r\nSet-Cookie: x=1")]
    public void AnythingElse_FallsBackToHome(string? url) =>
        Login.SafeReturnUrl(url).Should().Be("/");
}
