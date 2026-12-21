using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Infrastructure.Players;

/// <summary>
/// Trägt nach dem Marktwert-Update um 22 Uhr die neuen Marktwerte der Spieler auf dem Transfermarkt ein.
/// Sie stehen im Markt, den LiveMarketJob ohnehin jede Minute lädt - kein zusätzlicher Kickbase-Aufruf.
/// Ohne das zeigte die Markt-Liste bis zum Lauf über alle Bundesliga-Spieler (23:05 Uhr) die Änderung vom
/// Vortag, während die Spielerseite den Verlauf live holt und schon die neue kannte.
///
/// Der Aufrufer hält LeagueDataLock.OwnSquadLock: MarketValueSnapshotJob legt zur selben Zeit die
/// Schnappschüsse der eigenen Kader an, und je Spieler und Tag darf es nur einen geben.
/// </summary>
public class MarketValueUpdateService(AppDbContext dbContext)
{
    private static readonly TimeZoneInfo GermanyTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    /// <param name="marketValues">Marktwert je Spieler laut Kickbase.</param>
    /// <param name="loadedAt">Wann sie geladen wurden.</param>
    /// <returns>Zahl der Spieler, deren neuer Marktwert eingetragen wurde.</returns>
    public async Task<int> ApplyAsync(IReadOnlyDictionary<string, int> marketValues, DateTimeOffset loadedAt, CancellationToken ct)
    {
        var phase = MarketValueUpdateWindow.PhaseAt(loadedAt, GermanyTimeZone);
        if (phase == MarketValueUpdatePhase.None)
        {
            return 0;
        }

        var today = DateOnly.FromDateTime(loadedAt.UtcDateTime);
        var yesterday = today.AddDays(-1);
        var playerIds = marketValues.Where(value => value.Value > 0).Select(value => value.Key).ToList();
        var recent = await dbContext.MarketValueSnapshots
            .Where(snapshot => playerIds.Contains(snapshot.PlayerId) && (snapshot.Date == today || snapshot.Date == yesterday))
            .Select(snapshot => new { snapshot.PlayerId, snapshot.Date, snapshot.MarketValue })
            .ToListAsync(ct);
        var done = recent.Where(snapshot => snapshot.Date == today).Select(snapshot => snapshot.PlayerId).ToHashSet();

        // Verglichen wird nur mit gestern: Fehlt der Tag, wäre die Differenz keine Tagesänderung, und schon der
        // alte Marktwert sähe wie ein neuer aus. Diese Spieler trägt der Lauf um 23:05 Uhr nach.
        var updates = recent
            .Where(snapshot => snapshot.Date == yesterday && !done.Contains(snapshot.PlayerId))
            .Select(snapshot => (snapshot.PlayerId, Before: snapshot.MarketValue, Now: marketValues[snapshot.PlayerId]))
            .Where(update => phase == MarketValueUpdatePhase.Done || update.Now != update.Before)
            .ToList();
        if (updates.Count == 0)
        {
            return 0;
        }

        var updatedIds = updates.Select(update => update.PlayerId).ToList();
        var players = await dbContext.Players.Where(player => updatedIds.Contains(player.Id)).ToDictionaryAsync(player => player.Id, ct);
        foreach (var (playerId, before, now) in updates)
        {
            var player = players[playerId];
            player.MarketValue = now;
            dbContext.MarketValueSnapshots.Add(new MarketValueSnapshot
            {
                PlayerId = playerId,
                Date = today,
                MarketValue = now,
                MarketValueChange = now - before,
                StatusCode = player.StatusCode,
            });
        }

        await dbContext.SaveChangesAsync(ct);

        // Spalte "MW seit gestern" der Web-App. Direkt in der Datenbank, weil der Transfermarkt-Scan die Zeilen
        // gleichzeitig ersetzen kann - er rechnet dann selbst mit dem neuen Marktwert.
        foreach (var (playerId, before, now) in updates.Where(update => update.Before > 0))
        {
            double change = now - before;
            var percent = change / before * 100;
            await dbContext.MarketScanResults
                .Where(row => row.PlayerId == playerId)
                .ExecuteUpdateAsync(row => row
                    .SetProperty(result => result.DayChangeAbs, change)
                    .SetProperty(result => result.DayChangePercent, percent), ct);
        }

        return updates.Count;
    }
}
