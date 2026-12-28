using KickbaseAssistant.Infrastructure.Players;

namespace KickbaseAssistant.Worker.Jobs;

public static class JobServices
{
    /// <summary>Dienste, die sich mehrere Jobs des Workers teilen.</summary>
    public static IServiceCollection AddKickbaseAssistantJobServices(this IServiceCollection services)
    {
        // Startelf-Wahrscheinlichkeit: regulärer Scrape und offizielle Startelf aus den News.
        services.AddScoped<StartingChanceService>();
        services.AddScoped<OfficialLineupService>();
        services.AddSingleton<SeenClubNews>();

        // Transfermarkt: voller Scan und minütlicher Abgleich teilen Bewertung, Daten und Sperre.
        services.AddSingleton<MarketScanState>();
        services.AddScoped<MarketPlayerScorer>();
        services.AddScoped<MarketScanLiveUpdater>();

        // Kader und Liga-Transfers: regelmäßige Jobs und der Abgleich gleich nach einem Transfer.
        services.AddSingleton<LeagueDataLock>();
        services.AddScoped<AppUserSquadSyncService>();
        services.AddScoped<ManagerSquadSyncService>();
        services.AddScoped<TransferFollowUpService>();

        // Spieltagspunkte: nächtlicher Lauf über alle Spieler und der kleine nach Abpfiff.
        services.AddScoped<MatchdayPointsSyncService>();

        // Prognosen vor dem Anpfiff, für den Vergleich mit den echten Punkten.
        services.AddScoped<ForecastHistoryService>();

        return services;
    }
}
