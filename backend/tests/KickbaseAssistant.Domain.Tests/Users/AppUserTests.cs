using KickbaseAssistant.Domain.Users;

namespace KickbaseAssistant.Domain.Tests.Users;

public class AppUserTests
{
    private static AppUser NewUser(AppUserStatus status, string password = "v1:x", DateTimeOffset? rejectedAt = null) => new()
    {
        Id = "1",
        Email = "a@example.com",
        Name = "A",
        EncryptedPassword = password,
        Status = status,
        CredentialsRejectedAt = rejectedAt,
    };

    [Fact]
    public void CanSync_ApprovedWithPassword() => Assert.True(NewUser(AppUserStatus.Approved).CanSync);

    [Theory]
    [InlineData(AppUserStatus.Pending)]
    [InlineData(AppUserStatus.Blocked)]
    public void CanSync_NotApproved_False(AppUserStatus status) => Assert.False(NewUser(status).CanSync);

    [Fact]
    public void CanSync_PasswordRejected_False() =>
        Assert.False(NewUser(AppUserStatus.Approved, rejectedAt: DateTimeOffset.UtcNow).CanSync);

    [Fact]
    public void CanSync_NoPassword_False() => Assert.False(NewUser(AppUserStatus.Approved, password: "").CanSync);
}
