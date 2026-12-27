using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Infrastructure.Players;

/// <summary>
/// Startelf-Wahrscheinlichkeit für Api und Apps ("startProbability", 1-5). Die einzige Stelle mit
/// der Regel, welche Prognose angezeigt wird: die neueste eines Spielers, und nur, wenn sie höchstens
/// <see cref="MaxAge"/> alt ist und eine Stufe hat (Zeilen vom alten Scraper haben keine). Ist die
/// neueste älter oder ohne Stufe, gibt es keine Angabe - lieber nichts als ein veralteter Stand.
/// Zum Rechnen dient <see cref="LoadStartProbabilitiesAsync"/>.
/// </summary>
public static class StartProbabilityQueries
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(4);

    /// <summary>
    /// Die geltenden Prognosen, höchstens eine je Spieler. Aufrufer filtern nur noch nach dem
    /// Spieler, auch innerhalb einer Projektion, z. B.
    /// <c>current.Where(l => l.PlayerId == p.Id).Select(l => (int?)l.StartProbability).FirstOrDefault()</c>.
    /// </summary>
    public static IQueryable<LineupPrediction> CurrentStartProbabilities(this AppDbContext dbContext, DateTimeOffset now)
    {
        var since = now - MaxAge;
        return dbContext.LineupPredictions.Where(prediction =>
            prediction.StartProbability != null
            && prediction.ScrapedAt >= since
            && !dbContext.LineupPredictions.Any(newer =>
                newer.PlayerId == prediction.PlayerId && newer.ScrapedAt > prediction.ScrapedAt));
    }

    /// <summary>
    /// Startwahrscheinlichkeit 0-1 je Spieler aus seiner neuesten Prognose, egal wie alt - für erwartete
    /// Punkte und den Transfermarkt-Scanner. Spieler ohne Prognose fehlen; was dann gilt, entscheidet
    /// der Aufrufer (meist <see cref="StartingChanceCalculator.UnknownProbability"/>).
    /// </summary>
    public static async Task<Dictionary<string, double>> LoadStartProbabilitiesAsync(
        this AppDbContext dbContext, IReadOnlyCollection<string> playerIds, CancellationToken ct)
    {
        var latest = await dbContext.LineupPredictions
            .Where(prediction => playerIds.Contains(prediction.PlayerId))
            .GroupBy(prediction => prediction.PlayerId)
            .Select(predictions => predictions
                .OrderByDescending(prediction => prediction.ScrapedAt)
                .Select(prediction => new { prediction.PlayerId, prediction.StartProbability, prediction.Status })
                .First())
            .ToListAsync(ct);

        return latest.ToDictionary(
            prediction => prediction.PlayerId,
            prediction => StartingChanceCalculator.Probability(prediction.StartProbability, prediction.Status));
    }
}
