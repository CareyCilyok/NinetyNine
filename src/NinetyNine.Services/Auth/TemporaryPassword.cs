using System.Security.Cryptography;

namespace NinetyNine.Services.Auth;

/// <summary>
/// Generates a temporary password that satisfies <see cref="PasswordValidator"/>
/// and is easy to read aloud or type from a text message: no look-alike
/// characters (0/O, 1/l/I), grouped with dashes.
/// </summary>
public static class TemporaryPassword
{
    private const string Upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Lower = "abcdefghijkmnpqrstuvwxyz";
    private const string Digits = "23456789";

    /// <summary>Example shape: <c>Kq7m-Xw4p-Bn9t</c> (14 characters).</summary>
    public static string Generate()
    {
        static string Group() => string.Concat(
            Pick(Upper), Pick(Lower), Pick(Digits), Pick(Lower));

        return $"{Group()}-{Group()}-{Group()}";
    }

    private static char Pick(string alphabet) =>
        alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
}
