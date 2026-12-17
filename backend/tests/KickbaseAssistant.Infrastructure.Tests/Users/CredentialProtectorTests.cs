using System.Security.Cryptography;
using KickbaseAssistant.Infrastructure.Users;
using Microsoft.Extensions.Options;

namespace KickbaseAssistant.Infrastructure.Tests.Users;

public class CredentialProtectorTests
{
    private static CredentialProtector Create(string? key) =>
        new(Options.Create(new AccountOptions { EncryptionKey = key ?? string.Empty }));

    private static string NewKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    [Fact]
    public void Protect_Unprotect_RoundTrip()
    {
        var protector = Create(NewKey());

        var stored = protector.Protect("123", "geheim äöü");

        Assert.StartsWith("v1:", stored);
        Assert.DoesNotContain("geheim", stored);
        Assert.Equal("geheim äöü", protector.Unprotect("123", stored));
    }

    [Fact]
    public void Protect_UsesFreshNoncePerCall()
    {
        var protector = Create(NewKey());

        Assert.NotEqual(protector.Protect("123", "pw"), protector.Protect("123", "pw"));
    }

    [Fact]
    public void Unprotect_ForOtherUser_Fails()
    {
        var protector = Create(NewKey());
        var stored = protector.Protect("123", "pw");

        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect("456", stored));
    }

    [Fact]
    public void Unprotect_WithOtherKey_Fails()
    {
        var stored = Create(NewKey()).Protect("123", "pw");

        Assert.ThrowsAny<CryptographicException>(() => Create(NewKey()).Unprotect("123", stored));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("kein-base64")]
    [InlineData("c2hvcnQ=")]
    public void MissingOrInvalidKey_IsNotConfigured(string? key)
    {
        var protector = Create(key);

        Assert.False(protector.IsConfigured);
        Assert.Throws<InvalidOperationException>(() => protector.Protect("123", "pw"));
    }
}
