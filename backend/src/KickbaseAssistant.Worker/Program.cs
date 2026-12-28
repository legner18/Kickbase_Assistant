using KickbaseAssistant.Infrastructure;
using KickbaseAssistant.Worker.Jobs;
using KickbaseAssistant.Worker.Monitoring;
using Quartz;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddKickbaseAssistantDatabase(builder.Configuration);
builder.Services.AddKickbaseAssistantKickbaseClient(builder.Configuration);
builder.Services.AddKickbaseAssistantLigaInsider(builder.Configuration);
builder.Services.AddKickbaseAssistantWebPush(builder.Configuration);
builder.Services.AddKickbaseAssistantRealtime(builder.Configuration);
builder.Services.AddKickbaseAssistantOdds(builder.Configuration);
builder.Services.AddKickbaseAssistantCups();
builder.Services.AddKickbaseAssistantJobServices();
builder.Services.AddHostedService<KickbaseAssistant.Worker.ConfiguredAccountImporter>();
builder.Services.AddJobMonitoring();

builder.Services.AddQuartz(q =>
{
    q.UseJobFactory<RecordingJobFactory>();

    var healthCheckJobKey = new JobKey(nameof(KickbaseHealthCheckJob));
    q.AddJob<KickbaseHealthCheckJob>(opts => opts.WithIdentity(healthCheckJobKey));
    q.AddTrigger(t => t
        .ForJob(healthCheckJobKey)
        .WithIdentity($"{nameof(KickbaseHealthCheckJob)}-trigger")
        .WithDescription("alle 15 Minuten")
        .WithSimpleSchedule(s => s.WithIntervalInMinutes(15).RepeatForever())
        .StartNow());

    var germanyTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    var leagueSyncJobKey = new JobKey(nameof(LeagueSyncJob));
    q.AddJob<LeagueSyncJob>(opts => opts.WithIdentity(leagueSyncJobKey));
    q.AddTrigger(t => t
        .ForJob(leagueSyncJobKey)
        .WithIdentity($"{nameof(LeagueSyncJob)}-trigger")
        .WithDescription("stündlich zur vollen Stunde")
        // Stündlich: neue Ligen zügig entdecken, verlassene Ligen zügig archivieren.
        .WithCronSchedule("0 0 * * * ?", x => x.InTimeZone(germanyTimeZone)));

    var marketValueSnapshotJobKey = new JobKey(nameof(MarketValueSnapshotJob));
    q.AddJob<MarketValueSnapshotJob>(opts => opts.WithIdentity(marketValueSnapshotJobKey));
    q.AddTrigger(t => t
        .ForJob(marketValueSnapshotJobKey)
        .WithIdentity($"{nameof(MarketValueSnapshotJob)}-trigger")
        .WithDescription("22:01 bis 22:45 Uhr jede Minute")
        // Kickbases echtes Marktwert-Update läuft um 22:00 Uhr. Minütlich von 22:01 bis 22:45,
        // bis der Job selbst eine tatsächliche Änderung sieht (siehe MarketValueSnapshotJob) -
        // ein einzelner Lauf um 21:00 würde regelmäßig vor dem Update feuern und einen
        // "0 Änderung"-Snapshot festschreiben, der nie mehr korrigiert wird.
        .WithCronSchedule("0 1-45 22 * * ?", x => x.InTimeZone(germanyTimeZone)));

    var ligaInsiderScrapeJobKey = new JobKey(nameof(LigaInsiderScrapeJob));
    q.AddJob<LigaInsiderScrapeJob>(opts => opts.WithIdentity(ligaInsiderScrapeJobKey));
    q.AddTrigger(t => t
        .ForJob(ligaInsiderScrapeJobKey)
        .WithIdentity($"{nameof(LigaInsiderScrapeJob)}-trigger")
        .WithDescription("9, 13 und 18 Uhr")
        // Ein paar Mal täglich, wie in der Planung vorgesehen (LigaInsider hat keine API/ToS-
        // Rate-Limit-Angabe, aber "sparsam abfragen" gilt trotzdem): morgens, mittags, abends.
        .WithCronSchedule("0 0 9,13,18 * * ?", x => x.InTimeZone(germanyTimeZone)));

    var ligaInsiderNewsJobKey = new JobKey(nameof(LigaInsiderNewsJob));
    q.AddJob<LigaInsiderNewsJob>(opts => opts.WithIdentity(ligaInsiderNewsJobKey));
    q.AddTrigger(t => t
        .ForJob(ligaInsiderNewsJobKey)
        .WithIdentity($"{nameof(LigaInsiderNewsJob)}-trigger")
        .WithDescription("6 bis 24 Uhr alle 5 Minuten")
        // Alle 5 Minuten von 6 bis 24 Uhr, versetzt zu den Jobs auf xx:00/xx:30. Das ist genau ein
        // Seitenabruf pro Lauf; nachts schreibt LigaInsider kaum, morgens wird alles nachgeholt.
        .WithCronSchedule("30 2/5 6-23 * * ?", x => x.InTimeZone(germanyTimeZone)));

    var sellAlertJobKey = new JobKey(nameof(SellAlertJob));
    q.AddJob<SellAlertJob>(opts => opts.WithIdentity(sellAlertJobKey));
    q.AddTrigger(t => t
        .ForJob(sellAlertJobKey)
        .WithIdentity($"{nameof(SellAlertJob)}-trigger")
        .WithDescription("22:50 Uhr")
        // Nach dem Ende des Marktwert-Snapshot-Fensters (22:45), damit der heutige Wert sicher
        // in der DB steht.
        .WithCronSchedule("0 50 22 * * ?", x => x.InTimeZone(germanyTimeZone)));

    var liveMatchJobKey = new JobKey(nameof(LiveMatchJob));
    q.AddJob<LiveMatchJob>(opts => opts.WithIdentity(liveMatchJobKey));
    q.AddTrigger(t => t
        .ForJob(liveMatchJobKey)
        .WithIdentity($"{nameof(LiveMatchJob)}-trigger")
        .WithDescription("alle 5 Sekunden")
        // Alle 5s die Punkte laufender Spiele (2 Teamcenter-Aufrufe pro Spiel); Spielplan, Ranking,
        // Aufstellungen und Timelines nur bei jedem sechsten Lauf (alle 30s), siehe LiveMatchJob.
        .WithSimpleSchedule(s => s.WithIntervalInSeconds(5).RepeatForever())
        .StartNow());

    var transferMarketScanJobKey = new JobKey(nameof(TransferMarketScanJob));
    q.AddJob<TransferMarketScanJob>(opts => opts.WithIdentity(transferMarketScanJobKey));
    q.AddTrigger(t => t
        .ForJob(transferMarketScanJobKey)
        .WithIdentity($"{nameof(TransferMarketScanJob)}-trigger")
        .WithDescription("8 bis 22 Uhr alle 2 Stunden")
        // Alle 2h während wacher Stunden - Marktlisten ändern sich, wenn Leute kaufen/verkaufen,
        // aber nicht sekündlich wie Live-Punkte.
        .WithCronSchedule("0 0 8-22/2 * * ?", x => x.InTimeZone(germanyTimeZone)));
    q.AddTrigger(t => t
        .ForJob(transferMarketScanJobKey)
        .WithIdentity($"{nameof(TransferMarketScanJob)}-after-update-trigger")
        .WithDescription("22:30 Uhr")
        // Kickbase aktualisiert Marktwerte und beendet Angebote um 22:00 - der 22-Uhr-Lauf kommt
        // davor. Dieser Lauf holt die neuen Werte, sonst stünden bis 8 Uhr die vom Vortag da.
        .WithCronSchedule("0 30 22 * * ?", x => x.InTimeZone(germanyTimeZone)));

    var leagueAnalysisJobKey = new JobKey(nameof(LeagueAnalysisJob));
    q.AddJob<LeagueAnalysisJob>(opts => opts.WithIdentity(leagueAnalysisJobKey));
    q.AddTrigger(t => t
        .ForJob(leagueAnalysisJobKey)
        .WithIdentity($"{nameof(LeagueAnalysisJob)}-trigger")
        .WithDescription("alle 30 Minuten")
        // Alle 30 Minuten (xx:15/xx:45, versetzt zu LeagueSyncJob/TransferMarketScanJob um xx:00 und
        // BalanceGuardJob um xx:30): schreibt LeagueTransfers, aus denen Transfer-Liste, Kaufpreis
        // und Gewinn/Verlust kommen - die sollen nach einem Kauf nicht bis zum Abend veraltet sein.
        // Pro Lauf nur Ranking/Budget + Transferverlauf je Manager, bei einer Liga mit wenigen
        // Managern also eine Handvoll Aufrufe.
        .WithCronSchedule("0 15/30 * * * ?", x => x.InTimeZone(germanyTimeZone)));

    var leagueSquadSyncJobKey = new JobKey(nameof(LeagueSquadSyncJob));
    q.AddJob<LeagueSquadSyncJob>(opts => opts.WithIdentity(leagueSquadSyncJobKey));
    q.AddTrigger(t => t
        .ForJob(leagueSquadSyncJobKey)
        .WithIdentity($"{nameof(LeagueSquadSyncJob)}-trigger")
        .WithDescription("22:55 Uhr")
        // Kurz nach dem eigenen Marktwert-Snapshot: holt die neuen Marktwerte der fremden Kader.
        .WithCronSchedule("0 55 22 * * ?", x => x.InTimeZone(germanyTimeZone)));
    q.AddTrigger(t => t
        .ForJob(leagueSquadSyncJobKey)
        .WithIdentity($"{nameof(LeagueSquadSyncJob)}-daytime-trigger")
        .WithDescription("7:50 bis 21:50 Uhr alle 2 Stunden")
        // Tagsüber alle 2 Stunden (7:50 bis 21:50), damit Käufe und Verkäufe der Mitspieler nicht
        // erst abends auf den Managerseiten stehen. Ein Ranking- und ein Kader-Aufruf je Manager.
        .WithCronSchedule("0 50 7-21/2 * * ?", x => x.InTimeZone(germanyTimeZone)));

    var bundesligaMarketValueJobKey = new JobKey(nameof(BundesligaMarketValueJob));
    q.AddJob<BundesligaMarketValueJob>(options => options.WithIdentity(bundesligaMarketValueJobKey));
    q.AddTrigger(trigger => trigger
        .ForJob(bundesligaMarketValueJobKey)
        .WithIdentity($"{nameof(BundesligaMarketValueJob)}-trigger")
        .WithDescription("23:05 Uhr")
        // Nach Snapshot-Fenster und Liga-Kader-Sync (22:55), damit beide Schreiber derselben
        // Player-Zeilen nicht gleichzeitig laufen; ein Aufruf je Bundesliga-Verein.
        .WithCronSchedule("0 5 23 * * ?", schedule => schedule.InTimeZone(germanyTimeZone)));

    var bettingOddsJobKey = new JobKey(nameof(BettingOddsJob));
    q.AddJob<BettingOddsJob>(options => options.WithIdentity(bettingOddsJobKey));
    q.AddTrigger(trigger => trigger
        .ForJob(bettingOddsJobKey)
        .WithIdentity($"{nameof(BettingOddsJob)}-trigger")
        .WithDescription("9 und 17 Uhr")
        // Zweimal täglich, ein Abruf kostet 1 von 500 freien Credits im Monat; ohne Odds:ApiKey ein No-op.
        .WithCronSchedule("0 0 9,17 * * ?", schedule => schedule.InTimeZone(germanyTimeZone)));

    // Beides ändert sich selten. Ab Programmstart statt zu fester Uhrzeit, damit die Daten nach dem
    // ersten Start gleich da sind.
    var setPieceTakersJobKey = new JobKey(nameof(SetPieceTakersJob));
    q.AddJob<SetPieceTakersJob>(options => options.WithIdentity(setPieceTakersJobKey));
    q.AddTrigger(trigger => trigger
        .ForJob(setPieceTakersJobKey)
        .WithIdentity($"{nameof(SetPieceTakersJob)}-trigger")
        .WithDescription("einmal am Tag")
        .WithSimpleSchedule(schedule => schedule.WithIntervalInHours(24).RepeatForever())
        .StartAt(DateTimeOffset.UtcNow.AddMinutes(1)));

    var cupMatchesJobKey = new JobKey(nameof(CupMatchesJob));
    q.AddJob<CupMatchesJob>(options => options.WithIdentity(cupMatchesJobKey));
    q.AddTrigger(trigger => trigger
        .ForJob(cupMatchesJobKey)
        .WithIdentity($"{nameof(CupMatchesJob)}-trigger")
        .WithDescription("einmal am Tag")
        .WithSimpleSchedule(schedule => schedule.WithIntervalInHours(24).RepeatForever())
        .StartAt(DateTimeOffset.UtcNow.AddMinutes(1)));

    var matchPointsBackfillJobKey = new JobKey(nameof(MatchPointsBackfillJob));
    q.AddJob<MatchPointsBackfillJob>(options => options.WithIdentity(matchPointsBackfillJobKey));
    q.AddTrigger(trigger => trigger
        .ForJob(matchPointsBackfillJobKey)
        .WithIdentity($"{nameof(MatchPointsBackfillJob)}-trigger")
        .WithDescription("alle 10 Minuten")
        // Alle 10 Minuten höchstens 3 ältere Spiele (6 Aufrufe), damit der Nachholbedarf langsam abgebaut wird.
        .WithCronSchedule("0 3/10 * * * ?", schedule => schedule.InTimeZone(germanyTimeZone)));

    var dailySummaryJobKey = new JobKey(nameof(DailySummaryJob));
    q.AddJob<DailySummaryJob>(opts => opts.WithIdentity(dailySummaryJobKey));
    q.AddTrigger(t => t
        .ForJob(dailySummaryJobKey)
        .WithIdentity($"{nameof(DailySummaryJob)}-trigger")
        .WithDescription("23:15 Uhr")
        // Nach den Abend-Jobs (Snapshot/Alarm/Kader-Sync), damit sie für heute schon fertig sind,
        // bevor zusammengefasst wird.
        .WithCronSchedule("0 15 23 * * ?", x => x.InTimeZone(germanyTimeZone)));

    var playerMatchdayIngestJobKey = new JobKey(nameof(PlayerMatchdayIngestJob));
    q.AddJob<PlayerMatchdayIngestJob>(opts => opts.WithIdentity(playerMatchdayIngestJobKey));
    q.AddTrigger(t => t
        .ForJob(playerMatchdayIngestJobKey)
        .WithIdentity($"{nameof(PlayerMatchdayIngestJob)}-trigger")
        .WithDescription("23:20 Uhr")
        // Ganz am Ende der Abend-Kette: ein Aufruf je Spieler, zusammen ein paar hundert.
        .WithCronSchedule("0 20 23 * * ?", x => x.InTimeZone(germanyTimeZone)));

    var finishedMatchPointsJobKey = new JobKey(nameof(FinishedMatchPointsJob));
    q.AddJob<FinishedMatchPointsJob>(opts => opts.WithIdentity(finishedMatchPointsJobKey));
    q.AddTrigger(t => t
        .ForJob(finishedMatchPointsJobKey)
        .WithIdentity($"{nameof(FinishedMatchPointsJob)}-trigger")
        .WithDescription("14:10 bis 22:40 Uhr alle 30 Minuten")
        // In dieser Zeit enden die Spiele. Fragt Kickbase nur nach Spielern, deren Spiel vorbei und
        // deren Spieltag noch leer ist; was danach kommt, holt der nächtliche Lauf.
        .WithCronSchedule("0 10/30 14-22 * * ?", x => x.InTimeZone(germanyTimeZone)));

    var forecastHistoryJobKey = new JobKey(nameof(ForecastHistoryJob));
    q.AddJob<ForecastHistoryJob>(opts => opts.WithIdentity(forecastHistoryJobKey));
    q.AddTrigger(t => t
        .ForJob(forecastHistoryJobKey)
        .WithIdentity($"{nameof(ForecastHistoryJob)}-trigger")
        .WithDescription("alle 10 Minuten")
        // Rechnet nur, wenn ein Spiel bevorsteht. Versetzt zu den News (xx:x2/xx:x7), aus denen die
        // offizielle Startelf kommt.
        .WithCronSchedule("0 9/10 * * * ?", x => x.InTimeZone(germanyTimeZone)));

    var balanceGuardJobKey = new JobKey(nameof(BalanceGuardJob));
    q.AddJob<BalanceGuardJob>(opts => opts.WithIdentity(balanceGuardJobKey));
    q.AddTrigger(t => t
        .ForJob(balanceGuardJobKey)
        .WithIdentity($"{nameof(BalanceGuardJob)}-trigger")
        .WithDescription("stündlich um halb")
        // Stündlich, versetzt zu den anderen Jobs: die 24h/3h-Alarmfenster vor Spieltagsbeginn
        // brauchen keine höhere Auflösung, aber auch tagsüber unabhängig von der Abend-Kette.
        .WithCronSchedule("0 30 * * * ?", x => x.InTimeZone(germanyTimeZone)));

    var liveMarketJobKey = new JobKey(nameof(LiveMarketJob));
    q.AddJob<LiveMarketJob>(opts => opts.WithIdentity(liveMarketJobKey));
    q.AddTrigger(t => t
        .ForJob(liveMarketJobKey)
        .WithIdentity($"{nameof(LiveMarketJob)}-trigger")
        .WithDescription("jede Minute")
        // Feuert alle 60s, der Job selbst pausiert nachts (1-7 Uhr) und pusht nur
        // bei echten Änderungen (siehe MarketChangeDetector) - kein Dauerfeuer ohne neue Daten.
        .WithSimpleSchedule(s => s.WithIntervalInSeconds(60).RepeatForever())
        .StartNow());

    var ownSquadSyncJobKey = new JobKey(nameof(OwnSquadSyncJob));
    q.AddJob<OwnSquadSyncJob>(opts => opts.WithIdentity(ownSquadSyncJobKey));
    q.AddTrigger(t => t
        .ForJob(ownSquadSyncJobKey)
        .WithIdentity($"{nameof(OwnSquadSyncJob)}-trigger")
        .WithDescription("alle 2 Minuten")
        // Alle 2 Minuten: Käufe/Verkäufe sollen im Verkaufsplaner zeitnah auftauchen, nicht erst
        // mit dem 22-Uhr-Snapshot. Der Job selbst pausiert nachts und im Snapshot-Fenster.
        .WithCronSchedule("0 0/2 * * * ?", x => x.InTimeZone(germanyTimeZone)));

    // Phase 9+: Punkteprognose + Optimierer wird hier mit eigenem Cron-Schedule registriert.
});

builder.Services.AddQuartzHostedService(opts => opts.WaitForJobsToComplete = true);

var host = builder.Build();
host.Run();
