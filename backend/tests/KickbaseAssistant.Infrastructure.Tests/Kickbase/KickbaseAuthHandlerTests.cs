using System.Net.Http.Json;
using KickbaseAssistant.Infrastructure.Kickbase;

namespace KickbaseAssistant.Infrastructure.Tests.Kickbase;

public class KickbaseAuthHandlerTests
{
    [Fact]
    public async Task CloneRequest_KeepsBodyContentTypeAndHeaders_WithNewToken()
    {
        var original = new HttpRequestMessage(HttpMethod.Post, "https://api.kickbase.com/v4/leagues/1/market/2/offers")
        {
            Content = JsonContent.Create(new { price = 1_500_000 }),
        };
        original.Headers.Add("Accept-Language", "de");
        var body = await original.Content.ReadAsByteArrayAsync();

        // Wie im Handler: das Original ist inzwischen gesendet und entsorgt.
        original.Content.Dispose();
        using var clone = KickbaseAuthHandler.CloneRequest(original, body, "neu");

        Assert.Equal(HttpMethod.Post, clone.Method);
        Assert.Equal(original.RequestUri, clone.RequestUri);
        Assert.Equal("Bearer neu", clone.Headers.Authorization!.ToString());
        Assert.Equal("de", string.Join(",", clone.Headers.AcceptLanguage));
        Assert.Equal("application/json", clone.Content!.Headers.ContentType!.MediaType);
        Assert.Equal("{\"price\":1500000}", await clone.Content.ReadAsStringAsync());
    }

    [Fact]
    public void CloneRequest_WithoutBody_HasNoContent()
    {
        var original = new HttpRequestMessage(HttpMethod.Get, "https://api.kickbase.com/v4/user/me");

        using var clone = KickbaseAuthHandler.CloneRequest(original, null, "neu");

        Assert.Null(clone.Content);
    }
}
