using System.Net.Http.Json;

namespace KickbaseAssistant.Infrastructure.Cups;

public sealed record OpenLigaTeam(int TeamId, string TeamName);

public sealed record OpenLigaMatch(DateTimeOffset MatchDateTimeUTC, OpenLigaTeam? Team1, OpenLigaTeam? Team2);

/// <summary>
/// Spielpläne von DFB-Pokal und Europapokal aus OpenLigaDB (https://www.openligadb.de), einer freien
/// Datenbank ohne Anmeldung, die von Freiwilligen gepflegt wird.
/// </summary>
public class OpenLigaClient(HttpClient httpClient)
{
    public const string BaseUrl = "https://api.openligadb.de";

    /// <param name="shortcut">Kürzel des Wettbewerbs, z. B. "dfb".</param>
    /// <param name="seasonStartYear">2026 für die Saison 2026/27.</param>
    public async Task<IReadOnlyList<OpenLigaMatch>> GetMatchesAsync(string shortcut, int seasonStartYear, CancellationToken ct)
    {
        var matches = await LoadAsync(shortcut, seasonStartYear, ct);

        // Manche Wettbewerbe hängen das Jahr ans Kürzel ("uel2026"); unter dem kurzen steht dann nichts.
        return matches.Count > 0 ? matches : await LoadAsync($"{shortcut}{seasonStartYear}", seasonStartYear, ct);
    }

    private async Task<IReadOnlyList<OpenLigaMatch>> LoadAsync(string shortcut, int seasonStartYear, CancellationToken ct) =>
        await httpClient.GetFromJsonAsync<List<OpenLigaMatch>>($"getmatchdata/{shortcut}/{seasonStartYear}", ct) ?? [];
}
