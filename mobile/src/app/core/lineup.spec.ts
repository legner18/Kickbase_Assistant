import {
  STANDARD_FORMATIONS,
  assignSlot,
  bestLineupPoints,
  buildSlots,
  orderedIds,
  parseFormation,
  sameLineup,
  shortName,
  validateLineup,
} from './lineup';

// 2 Torwarte, 5 Abwehr, 5 Mittelfeld, 3 Sturm
const players = [
  ...['g1', 'g2'].map((playerId) => ({ playerId, position: 1 })),
  ...['d1', 'd2', 'd3', 'd4', 'd5'].map((playerId) => ({ playerId, position: 2 })),
  ...['m1', 'm2', 'm3', 'm4', 'm5'].map((playerId) => ({ playerId, position: 3 })),
  ...['f1', 'f2', 'f3'].map((playerId) => ({ playerId, position: 4 })),
];
const xi442 = ['g1', 'd1', 'd2', 'd3', 'd4', 'm1', 'm2', 'm3', 'm4', 'f1', 'f2'];

describe('lineup', () => {
  it('liest Formationen', () => {
    expect(parseFormation('4-4-2')).toEqual({ 1: 1, 2: 4, 3: 4, 4: 2 });
    expect(parseFormation(' 3 - 5 - 2 ')).toEqual({ 1: 1, 2: 3, 3: 5, 4: 2 });
    expect(parseFormation('3-6-1')).toEqual({ 1: 1, 2: 3, 3: 6, 4: 1 });
    expect(parseFormation('4-2-4')).toEqual({ 1: 1, 2: 4, 3: 2, 4: 4 });
    expect(parseFormation('4-4-3')).toBeNull();
    expect(parseFormation('4-4')).toBeNull();
    expect(parseFormation(null)).toBeNull();
  });

  it('verteilt Ids auf die Plätze und sortiert für Kickbase', () => {
    const slots = buildSlots('4-4-2', ['f1', 'm1', 'g1', 'x', 'd1', 'd1'], players);
    expect(slots[1]).toEqual(['g1']);
    expect(slots[2]).toEqual(['d1', null, null, null]);
    expect(slots[4]).toEqual(['f1', null]);
    expect(orderedIds(slots)).toEqual(['g1', 'd1', 'm1', 'f1']);
  });

  it('behält beim Formationswechsel, was passt', () => {
    const slots = buildSlots('3-4-3', xi442, players);
    expect(orderedIds(slots)).toEqual(['g1', 'd1', 'd2', 'd3', 'm1', 'm2', 'm3', 'm4', 'f1', 'f2']);
    expect(slots[4]).toEqual(['f1', 'f2', null]);
  });

  it('setzt und leert Plätze', () => {
    const slots = buildSlots('4-4-2', xi442, players);
    expect(assignSlot(slots, 4, 1, 'f3')).toEqual([...xi442.slice(0, 10), 'f3']);
    expect(assignSlot(slots, 1, 0, null)).toEqual(xi442.slice(1));
  });

  it('prüft die Aufstellung', () => {
    expect(validateLineup('4-4-2', xi442, players)).toEqual([]);
    expect(validateLineup('4-4-2', xi442.slice(1, 10), players)).toEqual(['Es fehlen: 1 Torwart, 1 Stürmer.']);
    expect(validateLineup('4-3-3', xi442, players)).toEqual([
      'Es fehlen: 1 Stürmer.',
      'Zu viele für 4-3-3: 1 Mittelfeldspieler.',
    ]);
    expect(validateLineup('4-4-2', [...xi442.slice(0, 10), 'x'], players)[0]).toBe(
      'Ein Spieler ist nicht mehr im Kader.',
    );
    expect(validateLineup('9-9-9', xi442, players)).toEqual(['Unbekannte Formation „9-9-9“.']);
  });

  it('vergleicht Aufstellungen ohne Reihenfolge', () => {
    expect(
      sameLineup({ formation: '4-4-2', playerIds: xi442 }, { formation: '4-4-2', playerIds: [...xi442].reverse() }),
    ).toBe(true);
    expect(sameLineup({ formation: '4-4-2', playerIds: xi442 }, { formation: '4-5-1', playerIds: xi442 })).toBe(false);
  });

  it('findet die Punkte der besten Elf über alle Formationen', () => {
    expect(STANDARD_FORMATIONS.map((f) => parseFormation(f)).includes(null)).toBe(false);

    const worth = (byPosition: Record<number, number>) =>
      players.map((p) => ({ position: p.position, points: byPosition[p.position] }));
    // 5-2-3 bzw. 3-5-2: jeweils so viele wie möglich auf der starken Position.
    expect(bestLineupPoints(worth({ 1: 10, 2: 9, 3: 1, 4: 5 }))).toBe(10 + 5 * 9 + 2 * 1 + 3 * 5);
    expect(bestLineupPoints(worth({ 1: 10, 2: 1, 3: 9, 4: 5 }))).toBe(10 + 3 * 1 + 5 * 9 + 2 * 5);
    expect(bestLineupPoints([])).toBe(0);
  });

  it('besetzt bei zu kleinem Kader erst möglichst viele Plätze', () => {
    // Ohne Sturm bleibt im 4-5-1 und 5-4-1 nur ein Platz leer, auch wenn die Verteidiger Minuspunkte bringen.
    const squad = players
      .filter((p) => p.position !== 4)
      .map((p) => ({ position: p.position, points: p.position === 2 ? -1 : 10 }));
    expect(bestLineupPoints(squad)).toBe(10 + 4 * -1 + 5 * 10);
  });

  it('kürzt Namen', () => {
    expect(shortName('Thomas Müller')).toBe('Müller');
    expect(shortName('Kevin De Bruyne')).toBe('De Bruyne');
    expect(shortName('Raphinha')).toBe('Raphinha');
  });
});
