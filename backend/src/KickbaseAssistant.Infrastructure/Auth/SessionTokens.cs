using System.Security.Cryptography;
using System.Text;

namespace KickbaseAssistant.Infrastructure.Auth;

/// <summary>Zufällige Sitzungs-Tokens; in der Datenbank steht nur ihr SHA-256.</summary>
public static class SessionTokens
{
    public static string Create() => Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

    public static string Hash(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
