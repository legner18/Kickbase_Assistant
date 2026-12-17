import { budgetChoiceOf, flattenSlots, unflattenSlots } from './dreamteam';
import { parseFormation } from './lineup';

describe('dreamteam', () => {
  it('liest die Budget-Auswahl aus dem Plan', () => {
    expect(budgetChoiceOf({ budget: null, useOwnBudget: false })).toEqual({ kind: 'none' });
    expect(budgetChoiceOf({ budget: 100_000_000, useOwnBudget: false })).toEqual({
      kind: 'fixed',
      value: 100_000_000,
    });
    expect(budgetChoiceOf({ budget: 87_000_000, useOwnBudget: true })).toEqual({ kind: 'own' });
    expect(budgetChoiceOf({ budget: null, useOwnBudget: true })).toEqual({ kind: 'own' });
  });

  it('legt Plätze in Server-Reihenfolge ab: Torwart, Abwehr, Mittelfeld, Sturm', () => {
    const slots = { 1: ['tw'], 2: ['a1', null, 'a3'], 3: ['m1', 'm2', null, 'm4', 'm5'], 4: ['s1', null] };
    expect(flattenSlots(slots)).toEqual(['tw', 'a1', null, 'a3', 'm1', 'm2', null, 'm4', 'm5', 's1', null]);
  });

  it('verteilt Plätze wieder auf die Formation', () => {
    const flat = ['tw', 'a1', null, 'a3', 'a4', 'm1', 'm2', 'm3', 'm4', 's1', 's2'];
    const slots = unflattenSlots(parseFormation('4-4-2')!, flat);
    expect(slots).toEqual({ 1: ['tw'], 2: ['a1', null, 'a3', 'a4'], 3: ['m1', 'm2', 'm3', 'm4'], 4: ['s1', 's2'] });
    expect(flattenSlots(slots)).toEqual(flat);
  });

  it('füllt fehlende Plätze leer auf und lässt überzählige weg', () => {
    expect(unflattenSlots(parseFormation('3-4-3')!, ['tw', 'a1'])).toEqual({
      1: ['tw'],
      2: ['a1', null, null],
      3: [null, null, null, null],
      4: [null, null, null],
    });
    const long = unflattenSlots(parseFormation('4-4-2')!, [...Array<string>(11).fill('x'), 'zuviel']);
    expect(flattenSlots(long)).toHaveLength(11);
  });
});
