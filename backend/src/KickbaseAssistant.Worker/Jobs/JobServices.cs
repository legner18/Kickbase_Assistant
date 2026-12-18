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

        return services;
    }
}
