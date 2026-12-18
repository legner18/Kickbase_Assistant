using System.Net;
using System.Net.Http.Json;
using KickbaseAssistant.Api.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace KickbaseAssistant.Api.Tests;

/// <summary>
/// Alles unter /api/admin ist nur für Admins da. Geprüft wird die Liste der Endpunkte, die die Api
/// selbst kennt - ein neuer Admin-Endpunkt ohne Absicherung fällt damit von allein auf.
/// </summary>
[Collection(ApiCollection.Name)]
public class AdminAccessTests(ApiFixture api)
{
    [DatabaseFact]
    public void EveryAdminEndpoint_RequiresTheAdminPolicy()
    {
        var endpoints = AdminEndpoints();

        Assert.True(endpoints.Count >= 8, $"Nur {endpoints.Count} Admin-Endpunkte gefunden.");
        Assert.All(endpoints, endpoint =>
        {
            Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), data => data.Policy == SessionAuthDefaults.AdminPolicy);
            Assert.Null(endpoint.Metadata.GetMetadata<IAllowAnonymous>());
        });
    }

    [DatabaseFact]
    public async Task WithoutLogin_EveryAdminEndpointAnswers401()
    {
        using var client = api.ClientWith(null);
        foreach (var (method, url) in AdminRequests())
        {
            Assert.Equal((url, HttpStatusCode.Unauthorized), (url, await StatusAsync(client, method, url)));
        }
    }

    [DatabaseFact]
    public async Task WithoutAdminRights_EveryAdminEndpointAnswers403()
    {
        using var client = api.ClientWith(api.MemberToken);
        foreach (var (method, url) in AdminRequests())
        {
            Assert.Equal((url, HttpStatusCode.Forbidden), (url, await StatusAsync(client, method, url)));
        }

        // Angemeldet ist das Konto dabei wirklich.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/leagues")).StatusCode);
    }

    [DatabaseTheory]
    [InlineData("/api/admin/users")]
    [InlineData("/api/admin/data")]
    [InlineData("/api/admin/jobs")]
    [InlineData("/api/admin/jobs/LiveMatchJob/runs")]
    [InlineData("/api/admin/server")]
    [InlineData("/api/admin/database/tables")]
    public async Task Admins_GetEveryPage_WithoutAnySecret(string url)
    {
        using var client = api.ClientWith(api.AdminToken);

        using var response = await client.GetAsync(url);

        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {body}");
        Assert.All(api.Secrets, secret => Assert.DoesNotContain(secret, body));
    }

    private List<RouteEndpoint> AdminEndpoints() =>
        api.Factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.TrimStart('/').StartsWith("api/admin", StringComparison.OrdinalIgnoreCase) == true)
            .ToList();

    /// <summary>Jeder Endpunkt mit einem Wert, den es nicht gibt, damit kein Aufruf etwas ändern könnte.</summary>
    private IEnumerable<(HttpMethod Method, string Url)> AdminRequests() =>
        from endpoint in AdminEndpoints()
        from method in endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods
        select (new HttpMethod(method),
            "/" + string.Join('/', endpoint.RoutePattern.PathSegments.Select(segment =>
                segment.Parts is [{ IsLiteral: true }] ? ((Microsoft.AspNetCore.Routing.Patterns.RoutePatternLiteralPart)segment.Parts[0]).Content : "unbekannt")));

    private static async Task<HttpStatusCode> StatusAsync(HttpClient client, HttpMethod method, string url)
    {
        using var request = new HttpRequestMessage(method, url);
        if (method == HttpMethod.Post)
        {
            request.Content = JsonContent.Create(new { sql = "SELECT 1" });
        }

        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }
}
