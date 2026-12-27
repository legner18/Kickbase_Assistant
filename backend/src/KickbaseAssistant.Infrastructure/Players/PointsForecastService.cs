using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Infrastructure.Players;

/// <summary>Das Spiel, für das eine Prognose gilt.</summary>
/// <param name="HasOdds">Die Siegchance stammt aus Wettquoten, sonst aus den Toren der Saison.</param>
public sealed record ForecastMatch(int MatchdayNumber, DateTimeOffset KickoffAt, string? OpponentTeamName, bool IsHome, bool HasOdds);

public sealed record PlayerForecast(PointsForecast Points, ForecastMatch? Match);

/// <summary>
/// Trägt aus der Datenbank zusammen, was <see cref="PointsForecastCalculator"/> braucht, und rechnet
/// die erwarteten Punkte aus. Eine feste Zahl von Abfragen, egal für wie viele Spieler; Kickbase wird
/// nicht aufgerufen.
/// </summary>
public class PointsForecastService(AppDbContext dbContext, TimeProvider timeProvider)
{
    /// <summary>So lange darf ein Spiel nach dem Anpfiff noch als offen gelten (der Worker stand kurz).</summary>
    private static readonly TimeSpan LateStart = TimeSpan.FromHours(3);

    /// <summary>Eine offizielle Startelf erscheint rund eine Stunde vor dem Anpfiff.</summary>
    private static readonly TimeSpan OfficialLineupWindow = TimeSpan.FromHours(3);

    private static readonly TimeSpan MidweekWindow = TimeSpan.FromDays(5);

    /// <summary>
    /// Fehlen zu einem Spiel die Minuten, gilt es ab so vielen Punkten als langer Einsatz. Das stimmt in
    /// 78 % der Fälle, und die Form verschiebt sich dadurch im Schnitt nicht.
    /// </summary>
    private const int LikelyLongFrom = 20;

    private sealed record PlayerRow(string Id, string TeamId, int Position, int StatusCode, int CompetitionId);

    private sealed record MatchRow(
        string Id, int MatchdayNumber, DateTimeOffset KickoffAt, LiveMatchStatus Status,
        string HomeTeamId, string? HomeTeamName, int? HomeGoals, string AwayTeamId, string? AwayTeamName, int? AwayGoals)
    {
        public bool IsFinished => Status == LiveMatchStatus.Finished && HomeGoals is not null && AwayGoals is not null;
        public bool Involves(string teamId) => HomeTeamId == teamId || AwayTeamId == teamId;
    }

    private sealed record EventRow(string PlayerId, int MatchdayNumber, int EventTypeId, int Count, int Points);

    private sealed record PredictionRow(string PlayerId, StartingChance Chance, bool IsOfficial, DateTimeOffset ScrapedAt);

    /// <summary>Prognose je Spieler. Unbekannte Ids fehlen im Ergebnis.</summary>
    /// <param name="matchdayNumber">Spieltag, um den es geht; sonst das nächste Spiel seines Vereins.</param>
    public async Task<IReadOnlyDictionary<string, PlayerForecast>> ForecastAsync(
        IReadOnlyCollection<string> playerIds, CancellationToken ct, int? matchdayNumber = null)
    {
        var players = await dbContext.Players
            .Where(player => playerIds.Contains(player.Id))
            .Select(player => new PlayerRow(player.Id, player.TeamId, player.Position, player.StatusCode, player.CompetitionId))
            .ToListAsync(ct);

        var forecasts = new Dictionary<string, PlayerForecast>();
        foreach (var competition in players.GroupBy(player => player.CompetitionId))
        {
            await ForecastCompetitionAsync(competition.Key, [.. competition], matchdayNumber, forecasts, ct);
        }

        return forecasts;
    }

    private async Task ForecastCompetitionAsync(
        int competitionId, List<PlayerRow> players, int? matchdayNumber, Dictionary<string, PlayerForecast> forecasts, CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        var competitionKey = competitionId.ToString();
        var playerIds = players.ConvertAll(player => player.Id);
        var seasonStart = LeagueSeasons.StartOf(now);

        var matches = await dbContext.LiveMatches
            .Where(match => match.CompetitionId == competitionKey && match.KickoffAt >= seasonStart)
            .OrderBy(match => match.KickoffAt)
            .Select(match => new MatchRow(
                match.Id, match.MatchdayNumber, match.KickoffAt, match.Status,
                match.HomeTeamId, match.HomeTeamName, match.HomeGoals, match.AwayTeamId, match.AwayTeamName, match.AwayGoals))
            .ToListAsync(ct);
        var finished = matches.Where(match => match.IsFinished).ToList();
        var strength = TeamStrength.FromResults(
            [.. finished.Select(match => new MatchResult(match.HomeTeamId, match.AwayTeamId, match.HomeGoals!.Value, match.AwayGoals!.Value))]);

        var matchByTeam = players.Select(player => player.TeamId).Distinct().ToDictionary(
            teamId => teamId,
            teamId => matches.FirstOrDefault(match => match.Involves(teamId) && (matchdayNumber is { } wanted
                ? match.MatchdayNumber == wanted
                : match.Status == LiveMatchStatus.NotStarted && match.KickoffAt > now - LateStart)));
        var recentMatchdaysByTeam = matchByTeam.ToDictionary(
            team => team.Key,
            team => finished
                .Where(match => match.Involves(team.Key) && match.Id != team.Value?.Id)
                .TakeLast(PlayingChanceCalculator.RecentMatchdays)
                .Select(match => match.MatchdayNumber)
                .ToList());

        var seasons = LeagueSeasons.From(await LoadSeasonsAsync(competitionId, ct), finished.Count > 0);
        var appearances = (await dbContext.PlayerMatchdayPerformances
                .Where(row => playerIds.Contains(row.PlayerId) && row.MinutesPlayed > 0
                    && (row.SeasonId == seasons.Current || row.SeasonId == seasons.Previous))
                .Select(row => new { row.PlayerId, row.SeasonId, row.MatchdayNumber, row.Points, row.StartedInLineup })
                .ToListAsync(ct))
            .ToLookup(row => (row.PlayerId, row.SeasonId));

        // Spieltagspunkte kommen erst nach dem Spiel und nicht für jeden Spieler; die Spielansicht hat alle.
        var livePoints = (await dbContext.PlayersWithPoints()
                .Where(row => playerIds.Contains(row.PlayerId) && row.Match!.CompetitionId == competitionKey && row.Match.KickoffAt >= seasonStart)
                .Select(row => new { row.PlayerId, row.Match!.MatchdayNumber, row.Points })
                .ToListAsync(ct))
            .ToLookup(row => row.PlayerId);

        var events = (await LoadEventsAsync(competitionKey, seasonStart, ct)).ToLookup(row => (row.PlayerId, row.MatchdayNumber));
        var takers = await dbContext.SetPieceTakers
            .Where(taker => taker.Player!.CompetitionId == competitionId)
            .Select(taker => new { taker.PlayerId, taker.Player!.TeamId, taker.Kind, taker.IsMain })
            .ToListAsync(ct);
        var penaltiesTaken = events.SelectMany(rows => rows)
            .Where(row => ChanceQuality.Penalties.Contains(row.EventTypeId))
            .GroupBy(row => row.PlayerId)
            .ToDictionary(rows => rows.Key, rows => rows.Sum(row => row.Count));

        var predictions = await LoadPredictionsAsync(
            [.. playerIds.Concat(takers.Select(taker => taker.PlayerId)).Concat(penaltiesTaken.Keys).Distinct()], now, ct);
        var penaltyTeams = await dbContext.Players
            .Where(player => penaltiesTaken.Keys.Contains(player.Id))
            .Select(player => new { player.Id, player.TeamId })
            .ToDictionaryAsync(player => player.Id, player => player.TeamId, ct);
        var penaltyShares = matchByTeam.Keys
            .SelectMany(teamId => PenaltyShares.ForTeam(
                takers
                    .Where(taker => taker.TeamId == teamId && taker.Kind == SetPieceKind.Penalty && CanPlay(taker.PlayerId))
                    .Select(taker => (taker.PlayerId, taker.IsMain)),
                penaltiesTaken
                    .Where(taken => penaltyTeams.GetValueOrDefault(taken.Key) == teamId && CanPlay(taken.Key))
                    .Select(taken => (taken.Key, taken.Value))))
            .ToDictionary();

        var odds = await LoadOddsAsync([.. matchByTeam.Values.OfType<MatchRow>()], ct);
        var cupMatches = (await dbContext.CupMatches
                .Where(match => matchByTeam.Keys.Contains(match.TeamId))
                .Select(match => new { match.TeamId, match.KickoffAt })
                .ToListAsync(ct))
            .ToLookup(match => match.TeamId, match => match.KickoffAt);

        foreach (var player in players)
        {
            var match = matchByTeam[player.TeamId];
            var isHome = match?.HomeTeamId == player.TeamId;
            var nextMatchday = match?.MatchdayNumber ?? (finished.Count == 0 ? 1 : finished.Max(row => row.MatchdayNumber) + 1);
            var stored = seasons.Current is null
                ? []
                : appearances[(player.Id, seasons.Current)].Select(row => (row.MatchdayNumber, row.Points, PlayedLong: row.StartedInLineup)).ToList();
            var season = stored
                .Concat(livePoints[player.Id].Select(row => (row.MatchdayNumber, row.Points, PlayedLong: row.Points >= LikelyLongFrom)))
                .DistinctBy(row => row.MatchdayNumber)
                .Where(row => row.MatchdayNumber != nextMatchday)
                .Select(row => ToSeasonMatch(row.MatchdayNumber, row.Points, row.PlayedLong, events[(player.Id, row.MatchdayNumber)]))
                .ToList();
            var previousSeason = seasons.Previous is null
                ? []
                : appearances[(player.Id, seasons.Previous)].Where(row => row.StartedInLineup).ToList();

            var playedMidweek = match is not null
                && cupMatches[player.TeamId].Any(kickoffAt => kickoffAt < match.KickoffAt && kickoffAt >= match.KickoffAt - MidweekWindow);
            var prediction = predictions.GetValueOrDefault(player.Id);
            var isOfficial = prediction is { IsOfficial: true } && match is not null && prediction.ScrapedAt >= match.KickoffAt - OfficialLineupWindow;
            var chance = prediction is not null
                ? PlayingChanceCalculator.FromPrediction(prediction.Chance, isOfficial)
                : PlayingChanceCalculator.FromRecentMatches(
                    season, recentMatchdaysByTeam[player.TeamId], previousSeason.Count, player.StatusCode == PlayerStatus.Verletzt);

            var matchOdds = match is null ? null : odds.GetValueOrDefault(match.Id);
            var forecast = PointsForecastCalculator.Forecast(new PointsForecastInput
            {
                Position = player.Position,
                MatchdayNumber = nextMatchday,
                Season = season,
                PreviousSeasonMatches = previousSeason.Count,
                PreviousSeasonPoints = previousSeason.Sum(row => row.Points),
                Chance = playedMidweek && !isOfficial ? PlayingChanceCalculator.AfterMidweekMatch(chance) : chance,
                Match = match is null
                    ? null
                    : strength.Outlook(player.TeamId, isHome ? match.AwayTeamId : match.HomeTeamId, isHome, matchOdds),
                PenaltyShare = penaltyShares.GetValueOrDefault(player.Id),
                Corners = Role(player.Id, SetPieceKind.Corner),
                FreeKicks = Role(player.Id, SetPieceKind.FreeKick),
                PlayedMidweek = playedMidweek,
            });

            forecasts[player.Id] = new PlayerForecast(forecast, match is null
                ? null
                : new ForecastMatch(match.MatchdayNumber, match.KickoffAt, isHome ? match.AwayTeamName : match.HomeTeamName, isHome, matchOdds is not null));
        }

        bool CanPlay(string playerId) => predictions.GetValueOrDefault(playerId)?.Chance != StartingChance.RuledOut;

        SetPieceRole Role(string playerId, SetPieceKind kind)
        {
            var roles = takers.Where(taker => taker.PlayerId == playerId && taker.Kind == kind).ToList();
            return roles.Count == 0 ? SetPieceRole.None : roles.Any(role => role.IsMain) ? SetPieceRole.Main : SetPieceRole.Candidate;
        }
    }

    private static SeasonMatch ToSeasonMatch(int matchdayNumber, int points, bool playedLong, IEnumerable<EventRow> events)
    {
        var rows = events.ToList();
        return new SeasonMatch(
            matchdayNumber,
            points,
            playedLong,
            ChanceQuality.LuckyGoals(rows.ToDictionary(row => row.EventTypeId, row => row.Count)),
            rows.Where(row => ChanceQuality.Penalties.Contains(row.EventTypeId)).Sum(row => row.Points));
    }

    private async Task<List<StoredSeason>> LoadSeasonsAsync(int competitionId, CancellationToken ct) =>
        await dbContext.PlayerMatchdayPerformances
            .Where(row => row.Player!.CompetitionId == competitionId)
            .GroupBy(row => row.SeasonId)
            .Select(season => new StoredSeason(
                season.Key, season.Select(row => row.PlayerId).Distinct().Count(), season.Max(row => row.MinutesPlayed) > 0))
            .ToListAsync(ct);

    /// <summary>
    /// Abschlüsse, Tore und Elfmeter der Saison, von allen Spielern: Die Elfmeter zählen auch für die
    /// Mitspieler. Nimmt Kickbase etwas zurück (Tor aberkannt), folgt dasselbe Ereignis mit umgekehrten
    /// Punkten - beide zusammen zählen null Mal.
    /// </summary>
    private async Task<List<EventRow>> LoadEventsAsync(string competitionId, DateTimeOffset seasonStart, CancellationToken ct) =>
        await dbContext.LiveMatchPlayerEvents
            .Where(row => ChanceQuality.EventTypes.Contains(row.EventTypeId)
                && row.Player!.Match!.CompetitionId == competitionId && row.Player.Match.KickoffAt >= seasonStart)
            .GroupBy(row => new { row.Player!.PlayerId, row.Player.Match!.MatchdayNumber, row.EventTypeId })
            .Select(rows => new EventRow(
                rows.Key.PlayerId, rows.Key.MatchdayNumber, rows.Key.EventTypeId,
                Math.Abs(rows.Sum(row => row.Points > 0 ? 1 : row.Points < 0 ? -1 : 0)), rows.Sum(row => row.Points)))
            .ToListAsync(ct);

    /// <summary>Startelf-Stufen, wie die Apps sie anzeigen; ältere als vier Tage zählen nicht.</summary>
    private async Task<Dictionary<string, PredictionRow>> LoadPredictionsAsync(
        IReadOnlyCollection<string> playerIds, DateTimeOffset now, CancellationToken ct) =>
        (await dbContext.CurrentStartProbabilities(now)
            .Where(prediction => playerIds.Contains(prediction.PlayerId))
            .Select(prediction => new PredictionRow(
                prediction.PlayerId, prediction.StartProbability!.Value,
                prediction.Source == LineupPrediction.OfficialStartingElevenSource, prediction.ScrapedAt))
            .ToListAsync(ct))
        .GroupBy(prediction => prediction.PlayerId)
        .ToDictionary(rows => rows.Key, rows => rows.First());

    /// <summary>Nur Quoten von vor dem Anpfiff: Danach ändern sie sich mit dem Spielstand.</summary>
    private async Task<Dictionary<string, OutcomeProbabilities?>> LoadOddsAsync(IReadOnlyCollection<MatchRow> matches, CancellationToken ct)
    {
        var kickoffs = matches.DistinctBy(match => match.Id).ToDictionary(match => match.Id, match => match.KickoffAt);
        var rows = await dbContext.MatchOdds.Where(odds => kickoffs.Keys.Contains(odds.MatchId)).ToListAsync(ct);
        return rows
            .Where(odds => odds.UpdatedAt < kickoffs[odds.MatchId])
            .ToDictionary(
                odds => odds.MatchId,
                odds => (OutcomeProbabilities?)new OutcomeProbabilities(odds.HomeWinProbability, odds.DrawProbability, odds.AwayWinProbability));
    }
}
