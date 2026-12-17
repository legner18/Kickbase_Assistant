import { Player } from './models';

/**
 * Bilanz eines Kaderspielers: Marktwert minus Kaufpreis bzw. Startwert. Ältere Server liefern nur
 * purchasePrice; dann wird daraus gerechnet. null, wenn der Einstand unbekannt ist.
 */
export function playerProfit(player: Player): number | null {
  if (player.profit !== undefined) {
    return player.profit;
  }
  return player.purchasePrice ? player.marketValue - player.purchasePrice : null;
}

export interface ProfitSummary {
  /** Summe über alle Spieler mit bekanntem Einstand; null, wenn es keinen gibt. */
  total: number | null;
  /** Spieler ohne bekannten Kaufpreis, nicht in total enthalten. */
  missing: number;
}

export function profitSummary(players: Player[]): ProfitSummary {
  let total: number | null = null;
  let missing = 0;
  for (const player of players) {
    const profit = playerProfit(player);
    if (profit === null) {
      missing++;
    } else {
      total = (total ?? 0) + profit;
    }
  }
  return { total, missing };
}
