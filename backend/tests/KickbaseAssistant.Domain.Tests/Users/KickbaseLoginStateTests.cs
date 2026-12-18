using KickbaseAssistant.Domain.Users;

namespace KickbaseAssistant.Domain.Tests.Users;

public class KickbaseLoginStateTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(AppUserStatus.Approved, 10, null, KickbaseLoginState.Ok)]
    [InlineData(AppUserStatus.Approved, 10, "HTTP 500", KickbaseLoginState.Failed)]
    [InlineData(AppUserStatus.Approved, 60, null, KickbaseLoginState.Outdated)]
    [InlineData(AppUserStatus.Approved, null, null, KickbaseLoginState.NotChecked)]
    [InlineData(AppUserStatus.Pending, 10, null, KickbaseLoginState.Paused)]
    [InlineData(AppUserStatus.Blocked, 10, "HTTP 500", KickbaseLoginState.Paused)]
    public void KickbaseLoginAt(AppUserStatus status, int? checkedMinutesAgo, string? error, KickbaseLoginState expected)
    {
        var user = NewUser(status, checkedMinutesAgo, error);

        Assert.Equal(expected, user.KickbaseLoginAt(Now));
    }

    [Fact]
    public void KickbaseLoginAt_RejectedPasswordWins()
    {
        var user = NewUser(AppUserStatus.Approved, 10, null);
        user.CredentialsRejectedAt = Now.AddMinutes(-20);

        Assert.Equal(KickbaseLoginState.PasswordRejected, user.KickbaseLoginAt(Now));
    }

    private static AppUser NewUser(AppUserStatus status, int? checkedMinutesAgo, string? error) => new()
    {
        Id = "1",
        Email = "a@example.com",
        Name = "A",
        Status = status,
        KickbaseCheckedAt = checkedMinutesAgo is null ? null : Now.AddMinutes(-checkedMinutesAgo.Value),
        KickbaseCheckError = error,
    };
}
