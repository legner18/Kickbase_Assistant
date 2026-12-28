namespace KickbaseAssistant.Api.Tests;

/// <summary>Eine Uhr, die stehen bleibt.</summary>
internal sealed class FixedTime(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}
