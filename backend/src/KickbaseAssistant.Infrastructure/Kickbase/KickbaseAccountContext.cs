namespace KickbaseAssistant.Infrastructure.Kickbase;

/// <summary>
/// Für welches Kickbase-Konto die Aufrufe von <see cref="KickbaseApiClient"/> gerade laufen. Wird
/// über AsyncLocal an den <see cref="KickbaseAuthHandler"/> durchgereicht, der den passenden Token
/// anhängt. Ohne gesetztes Konto nimmt der Handler das Standardkonto (erster Admin), das reicht
/// für Daten, die für alle gleich sind (Spieler, Bundesliga, Spieltage).
/// </summary>
/// <example>
/// <code>
/// using (KickbaseAccountContext.Use(userId))
/// {
///     var squad = await kickbaseApiClient.GetSquadAsync(leagueId, ct);
/// }
/// </code>
/// </example>
public static class KickbaseAccountContext
{
    private static readonly AsyncLocal<Frame?> Current = new();

    public static string? UserId => Current.Value?.UserId;

    /// <summary>Token direkt aus einem frischen Login, bevor das Konto bekannt ist.</summary>
    public static string? ExplicitToken => Current.Value?.Token;

    public static IDisposable Use(string userId) => Push(new Frame(userId, null));

    public static IDisposable UseToken(string token) => Push(new Frame(null, token));

    private static IDisposable Push(Frame frame)
    {
        var previous = Current.Value;
        Current.Value = frame;
        return new Restore(previous);
    }

    private sealed record Frame(string? UserId, string? Token);

    private sealed class Restore(Frame? previous) : IDisposable
    {
        public void Dispose() => Current.Value = previous;
    }
}
