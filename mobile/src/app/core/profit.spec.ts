import { Player } from './models';
import { playerProfit, profitSummary } from './profit';

function player(overrides: Partial<Player>): Player {
  return {
    id: 'p',
    name: 'Spieler',
    teamId: '1',
    teamName: null,
    position: 3,
    marketValue: 10_000_000,
    totalPoints: 0,
    averagePoints: 0,
    statusCode: 0,
    lastSeenAt: '2026-12-17T00:00:00Z',
    latestLineupStatus: null,
    latestMarketValueChange: null,
    sellScore: null,
    purchasePrice: null,
    ...overrides,
  };
}

describe('profit', () => {
  it('nimmt die Bilanz des Servers, auch für Startspieler ohne Kaufpreis', () => {
    expect(playerProfit(player({ purchasePrice: null, acquisitionKind: 'assigned', acquisitionValue: 8_000_000, profit: 2_000_000 }))).toBe(2_000_000);
  });

  it('zeigt keine Bilanz, wenn der Server den Einstand nicht kennt', () => {
    // Früher: alter Kaufpreis vor Verkauf und Rückkauf.
    expect(playerProfit(player({ purchasePrice: null, acquisitionKind: 'sold', acquisitionValue: null, profit: null }))).toBeNull();
  });

  it('rechnet bei älteren Servern aus dem Kaufpreis', () => {
    expect(playerProfit(player({ purchasePrice: 12_000_000 }))).toBe(-2_000_000);
    expect(playerProfit(player({ purchasePrice: null }))).toBeNull();
  });

  it('summiert nur bekannte Bilanzen und zählt die fehlenden', () => {
    const summary = profitSummary([
      player({ profit: 1_000_000 }),
      player({ profit: -250_000 }),
      player({ profit: null, acquisitionKind: 'unknown' }),
    ]);
    expect(summary).toEqual({ total: 750_000, missing: 1 });
    expect(profitSummary([player({ profit: null })])).toEqual({ total: null, missing: 1 });
  });
});
