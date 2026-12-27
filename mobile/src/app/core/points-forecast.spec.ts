import { describe, expect, it } from 'vitest';

import { forecastReason, type PointsForecast } from './points-forecast';

describe('forecastReason', () => {
  const forecast = (hasOdds: boolean): PointsForecast => ({
    expectedPoints: 90,
    pointsIfPlaying: 110,
    low: 50,
    high: 160,
    startProbability: 0.8,
    substituteProbability: 0.12,
    substitutePoints: 30,
    factors: [],
    match: { matchdayNumber: 15, kickoffAt: '2027-01-08T19:30:00Z', opponentTeamName: 'Nord', isHome: true, hasOdds },
  });
  const factor = (key: string) => ({ key, label: key, points: 5 });

  it('sagt, woher die Siegchance kommt', () => {
    expect(forecastReason(factor('opponent'), forecast(true))).toBe('Siegchance laut Wettquoten');
    expect(forecastReason(factor('opponent'), forecast(false))).toBe('Siegchance nach den bisherigen Ergebnissen');
    expect(forecastReason(factor('opponent'), { ...forecast(true), match: null })).toBe(
      'Siegchance nach den bisherigen Ergebnissen',
    );
  });

  it('kommt mit unbekannten Teilen eines neueren Servers zurecht', () => {
    expect(forecastReason(factor('home'), forecast(true))).toBeNull();
    expect(forecastReason(factor('wetter'), forecast(true))).toBeNull();
  });
});
