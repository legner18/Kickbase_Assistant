using KickbaseAssistant.Domain.Players;
using Microsoft.Extensions.Logging;

namespace KickbaseAssistant.Infrastructure.LigaInsider;

/// <summary>
/// Liest LigaInsider (keine API, kein Login). Es gibt kein festgelegtes Rate-Limit und robots.txt
/// erlaubt das Crawlen; trotzdem nur wenige Abrufe am Tag und nacheinander (siehe
/// LigaInsiderScrapeJob). Nur für den privaten Gebrauch - LigaInsiders Inhalte werden nicht
/// öffentlich weitergegeben.
/// </summary>
public class LigaInsiderClient(IHttpClientFactory httpClientFactory, ILogger<LigaInsiderClient> logger)
{
    public const string InjuriesPath = "/bundesliga/verletzte-und-gesperrte-spieler/";

    /// <summary>Übersicht der Standardschützen; erscheint jedes Jahr zum Saisonstart unter neuer Adresse.</summary>
    public const string SetPiecesPath = "/ligainsider_1381/uebersicht-die-standardschuetzen-der-saison-2026-27-416770/";

    /// <summary>Die neuesten News (erste Seite der Übersicht, rund 15 Einträge), ein einziger Abruf.</summary>
    public async Task<IReadOnlyList<LigaInsiderNews>> GetLatestNewsAsync(CancellationToken ct = default)
    {
        var client = httpClientFactory.CreateClient(LigaInsiderHttpClientNames.Default);
        var news = LigaInsiderNewsParser.Parse(await client.GetStringAsync("/bundesliga-news/uebersicht/", ct));
        if (news.Count == 0)
        {
            logger.LogWarning("LigaInsider: keine News in der Übersicht gefunden - Seitenstruktur hat sich vermutlich geändert.");
        }

        return news;
    }

    /// <summary>
    /// Voraussichtliche Aufstellung eines Vereins (ligainsider.de/{slug}/{id}/), ein Abruf. Ist sie
    /// nicht vollständig (<see cref="LigaInsiderLineup.IsComplete"/>), steht der Grund im Log.
    /// </summary>
    public async Task<LigaInsiderLineup> GetPredictedLineupAsync(string teamSlug, string teamId, CancellationToken ct = default)
    {
        var client = httpClientFactory.CreateClient(LigaInsiderHttpClientNames.Default);
        var lineup = LigaInsiderLineupParser.Parse(await client.GetStringAsync($"/{teamSlug}/{teamId}/", ct));
        if (lineup.SlotCount == 0)
        {
            logger.LogWarning(
                "LigaInsider: keine Aufstellungs-Slots gefunden für {Slug}/{Id} - Seitenstruktur hat sich vermutlich geändert.",
                teamSlug, teamId);
        }
        else if (!lineup.IsComplete)
        {
            logger.LogWarning(
                "LigaInsider: Aufstellung für {Slug}/{Id} unvollständig ({SlotCount} Positionen, {FilledSlots} davon mit Spielern, erwartet {Expected}) - Seitenstruktur hat sich vermutlich geändert.",
                teamSlug, teamId, lineup.SlotCount, lineup.FilledSlots, LigaInsiderLineup.Positions);
        }

        foreach (var candidate in lineup.Candidates.Where(candidate =>
            candidate.IconLabel is not null && !StartingChanceCalculator.IsKnownIcon(candidate.IconLabel)))
        {
            logger.LogWarning(
                "LigaInsider: unbekanntes Status-Icon {Label} bei {Name} ({Slug}) - vorsorglich als unsicher eingestuft.",
                candidate.IconLabel, candidate.Name, teamSlug);
        }

        return lineup;
    }

    /// <summary>Verletzte und gesperrte Spieler aller Vereine der Bundesliga, ein Abruf.</summary>
    public async Task<IReadOnlyList<LigaInsiderInjury>> GetInjuriesAsync(CancellationToken ct = default)
    {
        var client = httpClientFactory.CreateClient(LigaInsiderHttpClientNames.Default);
        var list = LigaInsiderInjuryParser.Parse(await client.GetStringAsync(InjuriesPath, ct));
        if (list.TeamCount == 0)
        {
            logger.LogWarning(
                "LigaInsider: keine Vereine auf der Seite der Verletzten und Gesperrten gefunden - Seitenstruktur hat sich vermutlich geändert.");
        }

        foreach (var reason in list.Injuries.Select(injury => injury.Reason).Distinct()
            .Where(reason => !StartingChanceCalculator.IsKnownInjuryReason(reason)))
        {
            logger.LogInformation(
                "LigaInsider: unbekannter Grund {Reason} auf der Seite der Verletzten - als \"Startelf unwahrscheinlich\" eingestuft.",
                reason);
        }

        return list.Injuries;
    }

    /// <summary>Schützen von Elfmetern, Ecken und Freistößen aller Vereine, ein Abruf.</summary>
    public async Task<LigaInsiderSetPieceList> GetSetPieceTakersAsync(CancellationToken ct = default)
    {
        var client = httpClientFactory.CreateClient(LigaInsiderHttpClientNames.Default);
        return LigaInsiderSetPieceParser.Parse(await client.GetStringAsync(SetPiecesPath, ct));
    }
}
