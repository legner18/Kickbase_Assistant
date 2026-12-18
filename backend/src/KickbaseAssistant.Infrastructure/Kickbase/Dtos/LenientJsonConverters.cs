using System.Text.Json;
using System.Text.Json.Serialization;

namespace KickbaseAssistant.Infrastructure.Kickbase.Dtos;

/// <summary>
/// Nachsichtige Konverter für die nicht live verifizierten Phase-4-Felder des Transfermarkts
/// (<c>uoid</c>, <c>u</c>, <c>ofs</c>). Hat ein Feld eine andere Form als angenommen, wird es null
/// statt die ganze Marktliste unlesbar zu machen - die Worker-Jobs lesen denselben DTO.
/// </summary>
public sealed class LenientStringConverter : JsonConverter<string?>
{
    public override bool HandleNull => true;

    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String:
                return reader.GetString();
            case JsonTokenType.Number:
                using (var doc = JsonDocument.ParseValue(ref reader))
                {
                    return doc.RootElement.GetRawText();
                }

            default:
                reader.Skip();
                return null;
        }
    }

    public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value);
}

/// <summary>Verkäufer als Objekt <c>{ i, n }</c>; eine bloße Id wird ebenfalls akzeptiert.</summary>
public sealed class LenientSellerConverter : JsonConverter<KickbaseMarketSellerDto?>
{
    public override bool HandleNull => true;

    public override KickbaseMarketSellerDto? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var doc = JsonDocument.ParseValue(ref reader);
        var root = doc.RootElement;
        return root.ValueKind switch
        {
            JsonValueKind.Object => new KickbaseMarketSellerDto { Id = ReadText(root, "i"), Name = ReadText(root, "n") },
            JsonValueKind.String or JsonValueKind.Number => new KickbaseMarketSellerDto { Id = Text(root) },
            _ => null,
        };
    }

    public override void Write(Utf8JsonWriter writer, KickbaseMarketSellerDto? value, JsonSerializerOptions options)
    {
        if (value is null)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteStartObject();
        writer.WriteString("i", value.Id);
        writer.WriteString("n", value.Name);
        writer.WriteEndObject();
    }

    private static string? ReadText(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? Text(value) : null;

    private static string? Text(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number => value.GetRawText(),
        _ => null,
    };
}

/// <summary>Gebotsliste; Einträge, die sich nicht lesen lassen, fallen weg.</summary>
public sealed class LenientOfferListConverter : JsonConverter<List<KickbaseMarketOfferDto>?>
{
    public override bool HandleNull => true;

    public override List<KickbaseMarketOfferDto>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var doc = JsonDocument.ParseValue(ref reader);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var offers = new List<KickbaseMarketOfferDto>();
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            try
            {
                if (item.Deserialize<KickbaseMarketOfferDto>() is { } offer)
                {
                    offers.Add(offer);
                }
            }
            catch (JsonException)
            {
                // Unerwartete Form - dieses Gebot überspringen.
            }
        }

        return offers;
    }

    public override void Write(Utf8JsonWriter writer, List<KickbaseMarketOfferDto>? value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, value);
}
