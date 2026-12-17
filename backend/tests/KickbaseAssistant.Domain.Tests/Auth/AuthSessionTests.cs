using KickbaseAssistant.Domain.Auth;

namespace KickbaseAssistant.Domain.Tests.Auth;

public class AuthSessionTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 17, 18, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(180);
    private static readonly TimeSpan WriteInterval = TimeSpan.FromHours(1);

    private static AuthSession NewSession() => new()
    {
        UserId = "u1",
        TokenHash = new string('a', 64),
        DeviceName = "Android-App",
        Client = AuthClient.App,
        CreatedAt = Start,
        LastUsedAt = Start,
        ExpiresAt = Start + Lifetime,
    };

    [Fact]
    public void IsValid_UntilExpiry()
    {
        var session = NewSession();

        Assert.True(session.IsValidAt(Start + Lifetime - TimeSpan.FromSeconds(1)));
        Assert.False(session.IsValidAt(Start + Lifetime));
    }

    [Fact]
    public void Touch_WithinInterval_ChangesNothing()
    {
        var session = NewSession();

        Assert.False(session.Touch(Start + TimeSpan.FromMinutes(59), Lifetime, WriteInterval));
        Assert.Equal(Start, session.LastUsedAt);
        Assert.Equal(Start + Lifetime, session.ExpiresAt);
    }

    [Fact]
    public void Touch_AfterInterval_ExtendsExpiry()
    {
        var session = NewSession();
        var later = Start + TimeSpan.FromDays(30);

        Assert.True(session.Touch(later, Lifetime, WriteInterval));
        Assert.Equal(later, session.LastUsedAt);
        Assert.Equal(later + Lifetime, session.ExpiresAt);
    }
}
