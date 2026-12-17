using System.Text.Json;
using System.Text.Json.Serialization;

namespace KickbaseAssistant.Infrastructure.Kickbase.Dtos;

/// <summary>
/// Field names confirmed live against GET /v4/competitions/{id}/table on 2026-09-21. Only "tid"
/// and "tn" are mapped - the endpoint is a league table and also carries points/rank/goal-diff,
/// which Phase 8 (Liga-Analyse) can add if needed.
/// </summary>
public class KickbaseTeamDto
{
    [JsonPropertyName("tid")]
    public required string Id { get; set; }

    [JsonPropertyName("tn")]
    public required string Name { get; set; }

    /// <summary>Current league placement (1 = top of the table = toughest opponent).</summary>
    [JsonPropertyName("cpl")]
    public int CurrentPlacement { get; set; }

    /// <summary>
    /// Wappen - NICHT live verifiziert. Laut Community-Doku ein relativer Pfad wie
    /// "content/file/….png" (CDN siehe TeamCrestUrl); fehlt das Feld, bleibt es null.
    /// </summary>
    [JsonPropertyName("tim")]
    [JsonConverter(typeof(LenientStringConverter))]
    public string? ImagePath { get; set; }

    /// <summary>Alle übrigen Felder, nur damit sie einmal ins Log geschrieben werden können.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? OtherFields { get; set; }
}

public class KickbaseTableResponseDto
{
    [JsonPropertyName("it")]
    public required List<KickbaseTeamDto> Teams { get; set; }
}
