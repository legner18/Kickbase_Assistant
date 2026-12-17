using System.Globalization;
using System.Text.Json;

namespace KickbaseAssistant.Infrastructure.Kickbase.Dtos;

public record KickbaseLineupPlayerDto(string PlayerId, int? Position, int? Order);

/// <summary>
/// Aufstellung aus GET /v4/leagues/{l}/lineup/overview (<c>t</c> Formation, <c>lis</c> Sperrzeit,
/// <c>lp[]</c> mit <c>pi</c>, <c>pos</c>, <c>lo</c>, <c>mdln</c>) bzw. als Rückfall aus
/// GET /v4/leagues/{l}/lineup (<c>it[]</c> mit <c>i</c>, <c>pos</c>, <c>lo</c>). Beide Formen sind
/// NICHT live verifiziert (Stand 2026-12-17), darum von Hand aus dem JsonElement gelesen: fehlende
/// oder anders geformte Felder werden null statt einer Ausnahme.
/// </summary>
public record KickbaseLineupDto(
    string? Formation, DateTimeOffset? LockedAt, int? Matchday, IReadOnlyList<KickbaseLineupPlayerDto> Players)
{
    /// <summary>Formation und Spieler vorhanden - sonst lohnt der Rückfall auf GET lineup.</summary>
    public bool IsComplete => !string.IsNullOrWhiteSpace(Formation) && Players.Count > 0;

    public static KickbaseLineupDto Parse(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return new KickbaseLineupDto(null, null, null, []);
        }

        var items = root.TryGetProperty("lp", out var lp) && lp.ValueKind == JsonValueKind.Array ? lp
            : root.TryGetProperty("it", out var it) && it.ValueKind == JsonValueKind.Array ? it
            : default;

        var players = new List<KickbaseLineupPlayerDto>();
        int? matchday = ReadInt(root, "mdln") ?? ReadInt(root, "day");
        if (items.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in items.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                var id = ReadString(item, "pi") ?? ReadString(item, "i");
                if (id is null)
                {
                    continue;
                }

                players.Add(new KickbaseLineupPlayerDto(id, ReadInt(item, "pos"), ReadInt(item, "lo")));
                matchday ??= ReadInt(item, "mdln");
            }
        }

        var formation = ReadString(root, "t") ?? ReadString(root, "type");
        return new KickbaseLineupDto(formation, ReadTime(root, "lis"), matchday, players);
    }

    private static string? ReadString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value)
            ? value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Number => value.GetRawText(),
                _ => null,
            }
            : null;

    private static int? ReadInt(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number))
        {
            return (int)number;
        }

        return value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString(), out var parsed) ? parsed : null;
    }

    /// <summary>ISO-Zeit oder Unix-Zeit in Sekunden/Millisekunden.</summary>
    private static DateTimeOffset? ReadTime(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
        {
            return parsed.ToUniversalTime();
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var unix) && unix > 0)
        {
            return unix > 100_000_000_000 ? DateTimeOffset.FromUnixTimeMilliseconds(unix) : DateTimeOffset.FromUnixTimeSeconds(unix);
        }

        return null;
    }
}
