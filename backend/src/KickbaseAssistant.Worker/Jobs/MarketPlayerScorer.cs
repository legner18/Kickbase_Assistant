using System.Collections.Concurrent;
using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using KickbaseAssistant.Infrastructure.Kickbase.Dtos;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Worker.Jobs;

/// <summary>
/// Was das Restprogramm einer Liga braucht - Platzierungen, Spielplan und aktueller Spieltag, wie der
/// Transfermarkt-Scan sie bei Kickbase lädt -, dazu die Vereinsnamen für neu angelegte Spieler.
/// </summary>
public sealed record MarketScoringData(
    IReadOnlyDictionary<string, int> Placements,
    IReadOnlyDictionary<string, string> TeamNames,
    IReadOnlyList<FixtureMatch> Matches,
    int CurrentMatchday,
    DateTimeOffset LoadedAt)
{
    public double FixtureScore(string teamId) =>
        FixtureDifficultyCalculator.ComputeScore(teamId, Matches, CurrentMatchday, Placements);
}

/// <summary>Die drei Teilwerte eines Spielers (je 0-100) und ihr gleich gewichteter Durchschnitt.</summary>
public sealed record PlayerScore(MarketValueChanges Momentum, double LineupScore, double FixtureScore)
{
    public double OverallScore => (Momentum.MomentumScore + LineupScore + FixtureScore) / 3.0;
}

/// <summary>
/// Gemeinsamer Stand von TransferMarketScanJob und LiveMarketJob (Singleton): die Daten fürs
/// Restprogramm aus dem letzten Scan je Liga und eine Sperre, damit nie beide zugleich
/// MarketScanResults schreiben. Geht bei einem Neustart verloren - bis zum nächsten Scan bewertet
/// LiveMarketJob dann keine neuen Spieler.
/// </summary>
public class MarketScanState
{
    /// <summary>Ältere Daten nimmt LiveMarketJob nicht mehr (der Scan läuft tagsüber alle 2 Stunden).</summary>
    public static readonly TimeSpan MaxDataAge = TimeSpan.FromHours(12);

    private readonly ConcurrentDictionary<string, MarketScoringData> _dataByLeague = new();

    /// <summary>Nur wer sie hält, schreibt MarketScanResults.</summary>
    public SemaphoreSlim WriteLock { get; } = new(1, 1);

    public void Remember(string leagueId, MarketScoringData data) => _dataByLeague[leagueId] = data;

    /// <summary>Daten aus dem letzten Scan der Liga; null, wenn es keine gibt oder sie zu alt sind.</summary>
    public MarketScoringData? Get(string leagueId, DateTimeOffset now) =>
        _dataByLeague.TryGetValue(leagueId, out var data) && now - data.LoadedAt <= MaxDataAge ? data : null;
}

/// <summary>
/// Bewertet einen Spieler wie der Transfermarkt-Scan (Formeln siehe TransferMarketScanJob): Momentum
/// aus der 92-Tage-Marktwerthistorie (ein Kickbase-Aufruf), Aufstellung aus der neuesten
/// LigaInsider-Prognose (Datenbank) und Restprogramm aus <see cref="MarketScoringData"/> (kein
/// Aufruf). Der Scan bewertet damit den ganzen Markt und die Kader, LiveMarketJob neu gelistete Spieler.
/// </summary>
public class MarketPlayerScorer(
    KickbaseApiClient kickbaseApiClient,
    AppDbContext dbContext,
    ILogger<MarketPlayerScorer> logger)
{
    private const int MarketValueTimeframeDays = 92;

    public async Task<PlayerScore> ScoreAsync(
        string competitionId, string playerId, string teamId, MarketScoringData data, CancellationToken ct)
    {
        var momentum = await ComputeMomentumAsync(competitionId, playerId, ct);
        var lineupScore = await ComputeLineupScoreAsync(playerId, ct);
        return new PlayerScore(momentum, lineupScore, data.FixtureScore(teamId));
    }

    public static MarketScanResult CreateResult(
        string leagueId, KickbaseMarketPlayerDto marketPlayer, PlayerScore score, DateTimeOffset now) => new()
    {
        LeagueId = leagueId,
        PlayerId = marketPlayer.Id,
        Price = marketPlayer.Price,
        OfferCount = marketPlayer.OfferCount,
        ExpiresAt = marketPlayer.EndsAt(now),
        SellerId = marketPlayer.SellerId,
        SellerName = marketPlayer.SellerName,
        MomentumScore = score.Momentum.MomentumScore,
        LineupScore = score.LineupScore,
        FixtureScore = score.FixtureScore,
        OverallScore = score.OverallScore,
        MarketValueChangeAbs = score.Momentum.TwoWeeks?.Abs,
        MarketValueChangePercent = score.Momentum.TwoWeeks?.Percent,
        DayChangeAbs = score.Momentum.Day?.Abs,
        DayChangePercent = score.Momentum.Day?.Percent,
        ScannedAt = now,
    };

    /// <summary>Legt den Spieler aus der Marktlistung an oder aktualisiert ihn (gespeichert wird mit dem Aufrufer).</summary>
    public async Task UpsertPlayerAsync(
        KickbaseMarketPlayerDto marketPlayer, string competitionId, IReadOnlyDictionary<string, string> teamNames, CancellationToken ct)
    {
        var player = await dbContext.Players.FindAsync([marketPlayer.Id], ct);
        if (player is null)
        {
            player = new Player
            {
                Id = marketPlayer.Id,
                Name = marketPlayer.Name,
                TeamId = marketPlayer.TeamId,
                Position = marketPlayer.Position,
                CompetitionId = int.TryParse(competitionId, out var parsed) ? parsed : 0,
            };
            dbContext.Players.Add(player);
        }

        player.Name = marketPlayer.Name;
        player.TeamId = marketPlayer.TeamId;
        player.TeamName = teamNames.TryGetValue(marketPlayer.TeamId, out var teamName) ? teamName : player.TeamName;
        player.Position = marketPlayer.Position;
        player.MarketValue = marketPlayer.MarketValue;
        player.TotalPoints = marketPlayer.TotalPoints;
        player.AveragePoints = marketPlayer.AveragePoints;
        player.LastSeenAt = DateTimeOffset.UtcNow;
        // IsInSquad bleibt unangetastet - ein Marktangebot ist keine Kader-Mitgliedschaft.
    }

    private async Task<MarketValueChanges> ComputeMomentumAsync(string competitionId, string playerId, CancellationToken ct)
    {
        try
        {
            var history = await kickbaseApiClient.GetMarketValueHistoryAsync(
                competitionId, playerId, MarketValueTimeframeDays, ct);
            return MarketValueChangeCalculator.Compute(
                history.Select(point => new MarketValueHistoryPoint(point.DayIndex, point.MarketValue)).ToList());
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Marktwert-Historie für Spieler {PlayerId} konnte nicht geladen werden.", playerId);
            return new MarketValueChanges(null, null, 50);
        }
    }

    private async Task<double> ComputeLineupScoreAsync(string playerId, CancellationToken ct)
    {
        var latest = await dbContext.LineupPredictions
            .Where(l => l.PlayerId == playerId)
            .OrderByDescending(l => l.ScrapedAt)
            .FirstOrDefaultAsync(ct);

        if (latest?.StartProbability is { } chance)
        {
            return StartingChanceCalculator.LineupScore(chance);
        }

        // Zeilen vom alten Scraper haben nur den groben Status.
        return latest?.Status switch
        {
            LineupStatus.Starting => 100,
            LineupStatus.Doubtful => 50,
            LineupStatus.Bench => 20,
            LineupStatus.Out => 0,
            _ => 50,
        };
    }
}
