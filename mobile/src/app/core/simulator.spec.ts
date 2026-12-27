import {
  type SellPlan,
  type SellPlanCandidate,
  type SimulatorData,
  type SimulatorSquadPlayer,
  EMPTY_PLAN,
  creditLimit,
  initialPlan,
  simulate,
  usableCombinations,
} from './simulator';

function squadPlayer(playerId: string, position: number, marketValue: number, purchasePrice: number | null = null) {
  return {
    playerId,
    playerName: playerId,
    teamName: null,
    position,
    marketValue,
    latestChange: 10_000,
    predictedNextChange: 10_000,
    predictedChangeUntilKickoff: 20_000,
    purchasePrice,
  } satisfies SimulatorSquadPlayer;
}

const data: SimulatorData = {
  balance: -2_000_000,
  nextMatchdayNumber: 15,
  nextKickoffAt: '2026-12-19T14:30:00Z',
  updatesUntilKickoff: 2,
  loginBonusDays: 2,
  loginBonusPerDay: 100_000,
  minimumPositions: [
    { position: 1, minCount: 1, label: 'Torwart' },
    { position: 2, minCount: 3, label: 'Abwehr' },
    { position: 3, minCount: 2, label: 'Mittelfeld' },
    { position: 4, minCount: 1, label: 'Sturm' },
  ],
  squad: [
    squadPlayer('g1', 1, 1_000_000),
    squadPlayer('d1', 2, 3_000_000, 2_000_000),
    squadPlayer('d2', 2, 2_000_000),
    squadPlayer('d3', 2, 2_000_000),
    squadPlayer('m1', 3, 5_000_000, 6_000_000),
    squadPlayer('m2', 3, 4_000_000),
    squadPlayer('f1', 4, 3_000_000),
  ],
  market: [
    {
      playerId: 'x1',
      playerName: 'x1',
      teamName: null,
      position: 2,
      marketValue: 1_500_000,
      price: 1_500_000,
      expiresAt: '2026-12-18T10:00:00Z',
      ownerManagerName: null,
      ownOfferPrice: 1_600_000,
    },
    {
      playerId: 'x2',
      playerName: 'x2',
      teamName: null,
      position: 3,
      marketValue: 800_000,
      price: 900_000,
      expiresAt: '2026-12-18T12:00:00Z',
      ownerManagerName: 'Max',
      ownOfferPrice: null,
    },
  ],
};

describe('simulator', () => {
  it('rechnet die 33-%-Grenze wie das Backend', () => {
    expect(creditLimit(20_000_000, 1_000_000)).toBeCloseTo(6_600_000);
    expect(creditLimit(20_000_000, -2_000_000)).toBeCloseTo(5_940_000);
  });

  it('ohne Plan bleibt alles beim Alten', () => {
    const r = simulate(data, EMPTY_PLAN);
    expect(r.balanceAfter).toBe(-2_000_000);
    expect(r.teamValueAfter).toBe(20_000_000);
    expect(r.teamValueNow).toBe(20_000_000);
    expect(r.headroomAfter).toBeCloseTo(-2_000_000 + 0.33 * 18_000_000);
    expect(r.floorAfter).toBeCloseTo(-0.33 * 18_000_000);
    expect(r.gaps).toEqual([]);
    expect(r.squadSizeAfter).toBe(7);
    expect(r.expectedPointsNow).toBeNull();
  });

  it('rechnet Verkäufe mit eigenem Preis, Bilanz und Lücken', () => {
    const r = simulate(data, {
      ...EMPTY_PLAN,
      sales: new Map([
        ['d1', 3_300_000],
        ['m1', 5_000_000],
      ]),
    });
    expect(r.soldCount).toBe(2);
    expect(r.salesTotal).toBe(8_300_000);
    expect(r.salesProfit).toBe(1_300_000 - 1_000_000);
    expect(r.balanceAfter).toBe(6_300_000);
    // Teamwert zählt den Marktwert, nicht den Verkaufspreis.
    expect(r.teamValueAfter).toBe(12_000_000);
    expect(r.headroomAfter).toBeCloseTo(6_300_000 + 0.33 * 12_000_000);
    expect(r.gaps).toEqual(['Abwehr: 2/3', 'Mittelfeld: 1/2']);
    expect(r.positions.find((p) => p.position === 2)?.count).toBe(2);
    expect(r.predictedUntilKickoffAfter).toBe(5 * 20_000);
  });

  it('rechnet Käufe, Login-Bonus und Erfolgsprämie dazu', () => {
    const r = simulate(data, {
      sales: new Map([['m1', 5_000_000]]),
      purchases: new Map([['x2', 1_000_000]]),
      loginBonusDays: 5, // mehr als möglich → auf 2 begrenzt
      successBonus: 300_000,
    });
    expect(r.purchasesTotal).toBe(1_000_000);
    expect(r.loginBonusTotal).toBe(200_000);
    expect(r.balanceAfter).toBe(-2_000_000 + 5_000_000 - 1_000_000 + 200_000 + 300_000);
    expect(r.teamValueAfter).toBe(15_000_000 + 800_000);
    expect(r.squadSizeAfter).toBe(7);
    expect(r.gaps).toEqual([]);
  });

  it('ignoriert Ids, die nicht mehr im Kader oder auf dem Markt sind', () => {
    const r = simulate(data, { ...EMPTY_PLAN, sales: new Map([['weg', 9_000_000]]), purchases: new Map([['y', 1]]) });
    expect(r.soldCount).toBe(0);
    expect(r.purchasedCount).toBe(0);
    expect(r.balanceAfter).toBe(-2_000_000);
  });

  it('rechnet als Verlust, was die beste Elf danach weniger erwarten lässt', () => {
    // Beste Elf im 3-4-3: 50 + 3 × 60 + 4 × 70 + 3 × 80. Auf der Bank ein Torwart und ein verletzter Stürmer.
    const squad = [
      squadPlayer('g1', 1, 1_000_000),
      squadPlayer('g2', 1, 1_000_000),
      ...['d1', 'd2', 'd3'].map((id) => squadPlayer(id, 2, 1_000_000)),
      ...['m1', 'm2', 'm3', 'm4'].map((id) => squadPlayer(id, 3, 1_000_000)),
      ...['f1', 'f2', 'f3', 'verletzt'].map((id) => squadPlayer(id, 4, 1_000_000)),
    ];
    const points: Record<string, number> = { g1: 50, g2: 40, verletzt: 150 };
    const candidates: SellPlanCandidate[] = squad.map((p) => ({
      playerId: p.playerId,
      playerName: p.playerName,
      position: p.position,
      marketValue: p.marketValue,
      expectedPoints: points[p.playerId] ?? [0, 50, 60, 70, 80][p.position],
      startProbability: p.playerId === 'verletzt' ? 0 : 1,
      locked: false,
      purchasePrice: null,
      profitLoss: null,
    }));
    const sell = (...ids: string[]) =>
      simulate({ ...data, squad }, { ...EMPTY_PLAN, sales: new Map(ids.map((id) => [id, 1])) }, candidates);

    expect(sell().expectedPointsNow).toBe(50 + 180 + 280 + 240);
    expect(sell('g2', 'verletzt').expectedPointsLost).toBe(0);
    expect(sell('g1').expectedPointsLost).toBe(10);
    // Für den verkauften Stürmer rückt nur der Verletzte nach.
    expect(sell('f1').expectedPointsLost).toBe(80);

    // Der Server rechnet Kurzeinsätze mit ein; sein Wert geht vor.
    candidates.push({ ...candidates.pop()!, weightedPoints: 30 });
    expect(sell('f1').expectedPointsLost).toBe(50);
  });

  it('übernimmt offene Gebote als Käufe', () => {
    expect([...initialPlan(data).purchases]).toEqual([['x1', 1_600_000]]);
  });

  it('zeigt Vorschläge nur bei Minus und nur mit Spielern aus dem Kader', () => {
    const plan: SellPlan = {
      balance: data.balance,
      candidates: [],
      combinations: [
        {
          playerIds: ['m2'],
          playerNames: ['m2'],
          proceeds: 4_000_000,
          lostExpectedPoints: 3,
          remainingSquadSize: 6,
          resultingBalance: 2_000_000,
        },
        {
          playerIds: ['weg'],
          playerNames: ['weg'],
          proceeds: 4_000_000,
          lostExpectedPoints: 1,
          remainingSquadSize: 6,
          resultingBalance: 2_000_000,
        },
        {
          playerIds: [],
          playerNames: [],
          proceeds: 0,
          lostExpectedPoints: 0,
          remainingSquadSize: 7,
          resultingBalance: 0,
        },
      ],
    };
    expect(usableCombinations(plan, data).map((c) => c.playerIds)).toEqual([['m2']]);
    expect(usableCombinations(plan, { ...data, balance: 100 })).toEqual([]);
    expect(usableCombinations(null, data)).toEqual([]);
  });
});
