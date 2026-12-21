import {
  canOpenMatch,
  isMatchStale,
  matchStatusLabel,
  pointChanges,
  pointsByKey,
  summarizeEvents,
  teamBadge,
} from './live-matches';

describe('live-matches', () => {
  it('beschreibt den Stand eines Spiels', () => {
    const kickoffAt = '2026-12-12T14:30:00Z';
    expect(matchStatusLabel({ status: 'Live', minute: '58', kickoffAt })).toBe('Live · 58′');
    expect(matchStatusLabel({ status: 'Live', minute: null, kickoffAt })).toBe('Live');
    expect(matchStatusLabel({ status: 'Finished', minute: null, kickoffAt })).toBe('Beendet');
    expect(matchStatusLabel({ status: 'NotStarted', minute: null, kickoffAt })).toMatch(/12\.12\./);
  });

  it('öffnet Mannschaften erst, wenn es Punkte geben kann', () => {
    expect(canOpenMatch({ status: 'NotStarted', pointsUpdatedAt: null })).toBe(false);
    expect(canOpenMatch({ status: 'NotStarted', pointsUpdatedAt: '2026-12-12T14:30:00Z' })).toBe(true);
    expect(canOpenMatch({ status: 'Live', pointsUpdatedAt: null })).toBe(true);
    expect(canOpenMatch({ status: 'Finished', pointsUpdatedAt: null })).toBe(true);
  });

  it('erkennt veraltete Live-Punkte', () => {
    const now = Date.parse('2026-12-12T15:00:00Z');
    expect(isMatchStale({ status: 'Live', pointsUpdatedAt: '2026-12-12T14:59:00Z' }, now)).toBe(false);
    expect(isMatchStale({ status: 'Live', pointsUpdatedAt: '2026-12-12T14:55:00Z' }, now)).toBe(true);
    expect(isMatchStale({ status: 'Finished', pointsUpdatedAt: '2026-12-12T12:00:00Z' }, now)).toBe(false);
    expect(isMatchStale({ status: 'Live', pointsUpdatedAt: null }, now)).toBe(false);
  });

  it('bildet ein Kürzel für das Wappen', () => {
    expect(teamBadge({ symbol: 'bvb', name: 'Dortmund', teamId: '3' })).toBe('BVB');
    expect(teamBadge({ symbol: null, name: 'Team Süd', teamId: '3' })).toBe('TS');
    expect(teamBadge({ symbol: null, name: 'Hoffenheim', teamId: '3' })).toBe('HOF');
    expect(teamBadge({ symbol: null, name: null, teamId: '42' })).toBe('42');
  });

  it('rechnet Punkteänderungen gegenüber dem vorigen Stand', () => {
    const previous = pointsByKey([
      ['a', 10],
      ['b', 20],
      ['c', null],
    ]);
    expect([...previous.keys()]).toEqual(['a', 'b']);
    const changes = pointChanges(previous, [
      ['a', 14],
      ['b', 20],
      ['c', 5],
      ['d', 3],
      ['e', null],
    ]);
    expect([...changes.entries()]).toEqual([['a', 4]]);
  });

  it('fasst Ereignisse zusammen', () => {
    expect(summarizeEvents([4, 1, 1, 99])).toEqual([
      { label: '2× Tor', tone: 'good' },
      { label: 'Gelb', tone: 'warn' },
    ]);
    expect(summarizeEvents([])).toEqual([]);
    expect(summarizeEvents([4, 3], 'YellowRed').map((e) => e.label)).toEqual(['Gelb-Rot', 'Vorlage', 'Gelb']);
    expect(summarizeEvents([], 'Red')).toEqual([{ label: 'Rot', tone: 'bad' }]);
  });
});
