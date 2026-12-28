using KickbaseAssistant.Infrastructure.Cups;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using KickbaseAssistant.Infrastructure.Leagues;
using KickbaseAssistant.Infrastructure.LigaInsider;
using KickbaseAssistant.Infrastructure.Market;
using KickbaseAssistant.Infrastructure.Monitoring;
using KickbaseAssistant.Infrastructure.Odds;
using KickbaseAssistant.Infrastructure.Players;
using KickbaseAssistant.Infrastructure.Notifications;
using KickbaseAssistant.Infrastructure.Realtime;
using KickbaseAssistant.Infrastructure.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace KickbaseAssistant.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the database. Used by both Api (reads) and Worker (writes).
    /// </summary>
    public static IServiceCollection AddKickbaseAssistantDatabase(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(configuration.GetConnectionString("Default")));
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<PlayerMetricsService>();
        services.AddScoped<PointsForecastService>();
        services.AddScoped<ForecastReviewService>();

        return services;
    }

    /// <summary>
    /// Registers the Kickbase HTTP client with one token per account (see KickbaseTokenProvider).
    /// The Worker loads all data; the Api only uses it to check credentials at sign-in.
    /// </summary>
    public static IServiceCollection AddKickbaseAssistantKickbaseClient(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<KickbaseOptions>(configuration.GetSection(KickbaseOptions.SectionName));

        services.AddHttpClient(KickbaseHttpClientNames.Anonymous, (sp, client) =>
        {
            client.BaseAddress = new Uri(
                configuration[$"{KickbaseOptions.SectionName}:BaseUrl"] ?? "https://api.kickbase.com");
            client.Timeout = KickbaseHttpClientNames.Timeout;
        }).AddHttpMessageHandler<KickbaseCallCountingHandler>();

        services.AddSingleton<KickbaseCallCounter>();
        services.AddTransient<KickbaseCallCountingHandler>();
        services.AddTransient<KickbaseAuthHandler>();
        services.Configure<AccountOptions>(configuration.GetSection(AccountOptions.SectionName));
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<CredentialProtector>();
        services.AddSingleton<KickbaseLoginClient>();
        services.AddSingleton<KickbaseTokenProvider>();

        services.AddHttpClient(KickbaseHttpClientNames.Authenticated, (sp, client) =>
        {
            client.BaseAddress = new Uri(
                configuration[$"{KickbaseOptions.SectionName}:BaseUrl"] ?? "https://api.kickbase.com");
            client.Timeout = KickbaseHttpClientNames.Timeout;
        })
            .AddHttpMessageHandler<KickbaseAuthHandler>()
            .AddHttpMessageHandler<KickbaseCallCountingHandler>();

        services.AddScoped<KickbaseApiClient>();
        services.AddMemoryCache();
        services.AddScoped<MarketValueHistoryService>();
        services.AddScoped<MarketValueUpdateService>();
        services.AddScoped<LeagueSyncService>();
        services.AddScoped<OwnSquadSyncService>();
        services.AddScoped<PlayerFirstNameService>();
        services.AddScoped<KickbaseSignInService>();
        services.AddScoped<MarketActionService>();
        services.AddScoped<PreparedBidService>();
        services.AddScoped<LineupService>();

        return services;
    }

    /// <summary>
    /// Speichert für den Admin-Bereich, was im Programm läuft (siehe <see cref="MonitoringWriter"/>):
    /// die Aufrufe bei Kickbase und, wenn <see cref="JobMonitor"/> registriert ist, die Jobs.
    /// </summary>
    public static IServiceCollection AddKickbaseAssistantMonitoring(this IServiceCollection services, string sourceName)
    {
        services.AddSingleton(new MonitoringSource(sourceName));
        services.AddHostedService<MonitoringWriter>();

        return services;
    }

    /// <summary>Misst laufend die Auslastung des Servers (siehe <see cref="ServerMonitor"/>). Nur für die Api.</summary>
    public static IServiceCollection AddKickbaseAssistantServerMonitor(this IServiceCollection services)
    {
        services.AddSingleton<ServiceStatusReader>();
        services.AddSingleton<ServerMonitor>();
        services.AddHostedService(provider => provider.GetRequiredService<ServerMonitor>());

        return services;
    }

    /// <summary>
    /// Registers the LigaInsider scraper client (no API, no auth - see LigaInsiderClient for
    /// the scraping/rate-limit notes) and the ntfy.sh push notification sender used by the
    /// Aufstellungs-Wächter (Phase 4).
    /// </summary>
    public static IServiceCollection AddKickbaseAssistantLigaInsider(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpClient(LigaInsiderHttpClientNames.Default, client =>
        {
            client.BaseAddress = new Uri(LigaInsiderTeamMap.SiteUrl);
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) KickbaseAssistant/1.0 (privat, siehe README)");
        });
        services.AddScoped<LigaInsiderClient>();

        return services;
    }

    /// <summary>
    /// Push an die Web-App (Web-Push) und die Android-App (Firebase). Der Worker verschickt News und
    /// Alarme, die Api braucht den Versand nur für die Testnachricht und den öffentlichen Schlüssel.
    /// </summary>
    public static IServiceCollection AddKickbaseAssistantWebPush(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<WebPushOptions>(configuration.GetSection(WebPushOptions.SectionName));
        services.Configure<FcmOptions>(configuration.GetSection(FcmOptions.SectionName));
        services.TryAddSingleton(TimeProvider.System);
        services.AddHttpClient<WebPushService>();
        services.AddScoped<FcmPushService>();
        services.AddScoped<PushDispatcher>();
        services.Configure<NtfyOptions>(configuration.GetSection(NtfyOptions.SectionName));
        services.AddHttpClient<NtfyPushService>();
        services.AddScoped<AlertPushService>();
        services.AddScoped<NewsPushService>();

        return services;
    }

    /// <summary>Spielpläne von DFB-Pokal und Europapokal, nur für den Worker.</summary>
    public static IServiceCollection AddKickbaseAssistantCups(this IServiceCollection services)
    {
        services.AddHttpClient<OpenLigaClient>(client =>
        {
            client.BaseAddress = new Uri(OpenLigaClient.BaseUrl);
            client.Timeout = TimeSpan.FromSeconds(30);
        });

        return services;
    }

    public static IServiceCollection AddKickbaseAssistantOdds(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<OddsOptions>(configuration.GetSection(OddsOptions.SectionName));
        services.AddHttpClient<OddsApiClient>();

        return services;
    }

    /// <summary>
    /// Registers the Worker's SignalR client to the Api's live hub (Phase 6). Only the Worker
    /// uses this - the Api hosts the hub instead (see KickbaseAssistant.Api/Realtime/LiveHub.cs).
    /// </summary>
    public static IServiceCollection AddKickbaseAssistantRealtime(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<LiveHubOptions>(configuration.GetSection(LiveHubOptions.SectionName));
        services.AddSingleton<LiveHubClient>();
        services.AddSingleton<LiveMarketStateCache>();
        services.AddSingleton<LiveMatchStateCache>();
        services.AddScoped<LiveNotificationService>();
        services.AddScoped<LiveLeagueSyncService>();
        services.AddScoped<LiveTimelineSyncService>();

        return services;
    }
}
