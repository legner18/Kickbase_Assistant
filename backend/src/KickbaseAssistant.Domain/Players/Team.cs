namespace KickbaseAssistant.Domain.Players;

/// <summary>
/// Ein Verein einer Competition mit seinem Wappen. Kickbases Team-Id ("tid") ist der Schlüssel.
/// TransferMarketScanJob schreibt die Zeilen aus der Tabelle, die er ohnehin lädt - kein
/// zusätzlicher Kickbase-Aufruf. ImageUrl ist absolut oder null, wenn Kickbase kein Bild liefert.
/// </summary>
public class Team
{
    public required string Id { get; set; }
    public required string CompetitionId { get; set; }
    public required string Name { get; set; }
    public string? ImageUrl { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Adressen der Vereinswappen auf Kickbases Bilder-CDN.</summary>
public static class TeamCrestUrl
{
    /// <summary>Kickbases CDN für Bilder (Wappen, Spielerfotos) laut Community-Doku.</summary>
    public const string CdnBase = "https://kickbase.b-cdn.net/";

    /// <summary>
    /// Wappen über die Vereins-Id: "pool/teams/{tid}.png" liegt für alle Vereine auf dem CDN (geprüft
    /// 12/2026). Statische Datei, kein Api-Aufruf. Null für Ids, die keine Kickbase-Zahl sind.
    /// </summary>
    public static string? ForTeam(string? teamId)
    {
        var id = teamId?.Trim();
        return !string.IsNullOrEmpty(id) && id.Length <= 10 && id.All(char.IsAsciiDigit)
            ? $"{CdnBase}pool/teams/{id}.png"
            : null;
    }

    /// <summary>Macht aus Kickbases Bildpfad ("content/file/….png") eine absolute Adresse.</summary>
    public static string? From(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var value = raw.Trim();
        // Nicht über Uri.TryCreate(Absolute) prüfen: unter Linux gilt "/content/…" als file-URI.
        if (value.Contains("://"))
        {
            return Uri.TryCreate(value, UriKind.Absolute, out var absolute) && absolute.Scheme == Uri.UriSchemeHttps
                ? absolute.ToString()
                : null;
        }

        // Nur einfache relative Pfade übernehmen; alles Ungewöhnliche lieber verwerfen.
        var path = value.TrimStart('/');
        if (path.Length == 0 || path.Contains("..") || path.Contains(':') || path.Any(char.IsWhiteSpace))
        {
            return null;
        }

        return Uri.TryCreate(CdnBase + path, UriKind.Absolute, out var combined) ? combined.ToString() : null;
    }
}
