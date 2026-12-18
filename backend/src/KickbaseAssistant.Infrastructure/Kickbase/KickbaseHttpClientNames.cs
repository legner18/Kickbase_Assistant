namespace KickbaseAssistant.Infrastructure.Kickbase;

public static class KickbaseHttpClientNames
{
    public const string Anonymous = "Kickbase.Anonymous";
    public const string Authenticated = "Kickbase.Authenticated";

    /// <summary>Ein Aufruf ohne Antwort soll Jobs, Benachrichtigungen und die App nicht lange aufhalten (Vorgabe: 100 s).</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);
}
