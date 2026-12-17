import type { MatchdayPoints, PlayerFixture } from './models';
import { matchdayRows, nearestIndex, recentValueDays, teamAbbreviation } from './player-detail';

function fixture(
  matchdayNumber: number,
  status: PlayerFixture['status'],
  goalsFor: number | null,
  goalsAgainst: number | null,
): PlayerFixture {
  return {
    matchdayNumber,
    kickoffAt: '2026-12-01T15:30:00Z',
    status,
    isHome: matchdayNumber % 2 === 0,
    opponentTeamId: 't' + matchdayNumber,
    opponentTeamName: 'Gegner ' + matchdayNumber,
    opponentSymbol: null,
    opponentCrestUrl: null,
    goalsFor,
    goalsAgainst,
  };
}

function points(matchdayNumber: number, value: number): MatchdayPoints {
  return { matchdayNumber, points: value, minutesPlayed: value ? 90 : 0, startedInLineup: value > 0 };
}

describe('player-detail', () => {
  it('zeigt die letzten 7 Tage, neueste zuerst, mit Änderung zum Vortag', () => {
    const history = Array.from({ length: 10 }, (_, i) => ({
      date: `2026-12-${String(i + 1).padStart(2, '0')}`,
      value: 1_000_000 + i * 100_000,
    }));
    const days = recentValueDays(history);
    expect(days.length).toBe(7);
    expect(days[0]).toEqual({ date: '2026-12-10', value: 1_900_000, change: 100_000 });
    expect(days[6].date).toBe('2026-12-04');
  });

  it('nimmt bei fehlenden Tagen den letzten vorhandenen Wert davor', () => {
    const days = recentValueDays([
      { date: '2026-12-01', value: 500 },
      { date: '2026-12-05', value: 800 },
      { date: '2026-12-06', value: 700 },
    ]);
    expect(days.map((d) => d.change)).toEqual([-100, 300, null]);
    expect(recentValueDays([])).toEqual([]);
  });

  it('findet den nächsten Punkt zur Tipp-Position', () => {
    expect(nearestIndex(5, 0)).toBe(0);
    expect(nearestIndex(5, 0.49)).toBe(2);
    expect(nearestIndex(5, 1.4)).toBe(4);
    expect(nearestIndex(5, -1)).toBe(0);
    expect(nearestIndex(0, 0.5)).toBeNull();
    expect(nearestIndex(3, Number.NaN)).toBeNull();
  });

  it('kürzt Vereinsnamen auf drei Buchstaben', () => {
    expect(teamAbbreviation('Bayern')).toBe('BAY');
    expect(teamAbbreviation('1. FC Köln')).toBe('KÖL');
    expect(teamAbbreviation('St. Pauli')).toBe('PAU');
    expect(teamAbbreviation('Team Nord')).toBe('NOR');
    expect(teamAbbreviation("M'gladbach")).toBe('GLA');
    expect(teamAbbreviation(null)).toBe('?');
  });

  it('legt Punkte und Gegner zusammen und lässt künftige Spieltage weg', () => {
    const rows = matchdayRows(
      [points(1, 40), points(2, 0), points(3, -5), points(4, 0)],
      [
        fixture(1, 'Finished', 2, 1),
        fixture(2, 'Finished', 1, 1),
        fixture(3, 'Live', 0, 2),
        fixture(4, 'NotStarted', null, null),
      ],
    );
    expect(rows.map((r) => r.matchdayNumber)).toEqual([3, 2, 1]);
    expect(rows.map((r) => r.outcome)).toEqual(['loss', 'draw', 'win']);
    expect(rows[0].fixture?.opponentTeamName).toBe('Gegner 3');
  });

  it('zeigt ohne Spielplan alle Spieltage ohne Gegner', () => {
    const rows = matchdayRows([points(1, 10), points(2, 20)], []);
    expect(rows.map((r) => [r.matchdayNumber, r.fixture, r.outcome])).toEqual([
      [2, null, null],
      [1, null, null],
    ]);
  });
});
