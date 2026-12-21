namespace KickbaseAssistant.Domain.Players;

/// <summary>Platzverweis eines Spielers in einem Spiel.</summary>
public enum SendingOff
{
    Red,
    YellowRed,
}

/// <summary>
/// Erkennt Platzverweise an den deutschen Ereignistiteln von Kickbase. Die Kurzschlüssel eines Spielers
/// (<see cref="LiveMatchPlayer.EventKeys"/>) sind nur für Tor, Eigentor, Vorlage, Gelb und Wechsel belegt.
/// </summary>
public static class SendingOffs
{
    /// <param name="points">Ein Platzverweis bringt nie Punkte - "Rote Karte herausgeholt" wäre keiner.</param>
    public static SendingOff? FromEvent(string? title, int points)
    {
        if (title is null || points > 0)
        {
            return null;
        }

        if (Contains("gelb-rot") || Contains("gelbrot") || Contains("gelb/rot"))
        {
            return SendingOff.YellowRed;
        }

        return Contains("rote karte") || Contains("platzverweis") ? SendingOff.Red : null;

        bool Contains(string text) => title.Contains(text, StringComparison.OrdinalIgnoreCase);
    }
}
