using System.Net.Mail;

namespace NinetyNine.Services.Auth;

/// <summary>What can be told about an email address without sending to it.</summary>
public static class EmailAddresses
{
    // Reserved by RFC 2606 and RFC 6762: nobody can ever receive mail there. The
    // seeded accounts have such addresses.
    private static readonly string[] NowhereDomains =
        ["example.com", "example.net", "example.org", "example", "test", "invalid", "localhost", "local"];

    /// <summary>False for an address that is malformed or in a domain nobody can have.</summary>
    public static bool CanReceive(string? address)
    {
        if (!MailAddress.TryCreate(address, out var parsed)) return false;
        var host = parsed.Host.TrimEnd('.');
        return host.Contains('.') && !NowhereDomains.Any(d =>
            host.Equals(d, StringComparison.OrdinalIgnoreCase) || host.EndsWith($".{d}", StringComparison.OrdinalIgnoreCase));
    }
}
