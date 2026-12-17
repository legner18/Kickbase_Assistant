using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace KickbaseAssistant.Infrastructure.Users;

/// <summary>
/// AES-256-GCM für die gespeicherten Kickbase-Passwörter. Format: <c>v1:Nonce:Chiffre:Tag</c>
/// (jeweils Base64). Die Benutzer-Id geht als zusätzliche Authentifizierung ein, damit sich ein
/// verschlüsselter Wert nicht auf ein anderes Konto kopieren lässt.
/// </summary>
public class CredentialProtector(IOptions<AccountOptions> options)
{
    private const string Version = "v1";
    private const int NonceSize = 12;
    private const int TagSize = 16;

    public bool IsConfigured => TryGetKey(out _);

    public string Protect(string userId, string plaintext)
    {
        var key = GetKey();
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var plain = Encoding.UTF8.GetBytes(plaintext);
        var cipher = new byte[plain.Length];
        var tag = new byte[TagSize];
        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, plain, cipher, tag, Encoding.UTF8.GetBytes(userId));
        return string.Join(':', Version, Convert.ToBase64String(nonce), Convert.ToBase64String(cipher), Convert.ToBase64String(tag));
    }

    /// <exception cref="CryptographicException">Falscher Schlüssel, falsches Konto oder kaputter Wert.</exception>
    public string Unprotect(string userId, string protectedValue)
    {
        var parts = protectedValue.Split(':');
        if (parts.Length != 4 || parts[0] != Version)
        {
            throw new CryptographicException("Unbekanntes Format des gespeicherten Passworts.");
        }

        var nonce = Convert.FromBase64String(parts[1]);
        var cipher = Convert.FromBase64String(parts[2]);
        var tag = Convert.FromBase64String(parts[3]);
        var plain = new byte[cipher.Length];
        using var aes = new AesGcm(GetKey(), TagSize);
        aes.Decrypt(nonce, cipher, tag, plain, Encoding.UTF8.GetBytes(userId));
        return Encoding.UTF8.GetString(plain);
    }

    private byte[] GetKey() => TryGetKey(out var key)
        ? key
        : throw new InvalidOperationException(
            "Accounts:EncryptionKey fehlt oder ist kein Base64-Wert mit 32 Bytes - ohne ihn können keine Kickbase-Passwörter gespeichert werden.");

    private bool TryGetKey(out byte[] key)
    {
        key = [];
        try
        {
            key = Convert.FromBase64String(options.Value.EncryptionKey.Trim());
        }
        catch (FormatException)
        {
            return false;
        }

        return key.Length == 32;
    }
}
