using System.Net.Mail;
using NinetyNine.Model;

namespace NinetyNine.Services.Auth;

/// <summary>Whether an account's address is known to be its owner's. Never the address itself.</summary>
public enum EmailState
{
    /// <summary>Verified, at an address that can receive mail.</summary>
    Verified,

    /// <summary>Not verified, but a link can be sent: required verification locks them out until they use it.</summary>
    NotVerified,

    /// <summary>Marked verified by the seeder at an address nobody can have. Not locked out, and not reachable.</summary>
    VerifiedNowhere,

    /// <summary>Not verified and no link can reach them: required verification locks them out for good.</summary>
    Unreachable,

    /// <summary>The account was deleted: nobody signs in to it.</summary>
    Deleted,
}

/// <summary>What can be told about an email address without sending to it.</summary>
public static class EmailAddresses
{
    // Reserved by RFC 2606 and RFC 6762: nobody can ever receive mail there. The
    // seeded accounts have such addresses.
    private static readonly string[] NowhereDomains =
        ["example.com", "example.net", "example.org", "example", "test", "invalid", "localhost", "local"];

    public static EmailState StateOf(Player player) =>
        player.RetiredAt is not null ? EmailState.Deleted : (player.EmailVerified, CanReceive(player.EmailAddress)) switch
        {
            (true, true) => EmailState.Verified,
            (false, true) => EmailState.NotVerified,
            (true, false) => EmailState.VerifiedNowhere,
            (false, false) => EmailState.Unreachable,
        };

    /// <summary>False for an address that is malformed or in a domain nobody can have.</summary>
    public static bool CanReceive(string? address)
    {
        if (!MailAddress.TryCreate(address, out var parsed)) return false;
        var host = parsed.Host.TrimEnd('.');
        return host.Contains('.') && !NowhereDomains.Any(d =>
            host.Equals(d, StringComparison.OrdinalIgnoreCase) || host.EndsWith($".{d}", StringComparison.OrdinalIgnoreCase));
    }
}
