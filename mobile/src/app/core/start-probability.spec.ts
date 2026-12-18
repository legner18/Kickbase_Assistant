import {
  START_PROBABILITY_ICONS,
  START_PROBABILITY_LEVELS,
  isStartProbability,
  startProbabilityInfo,
  startProbabilitySource,
} from './start-probability';

describe('start-probability', () => {
  it('kennt fünf Stufen von sicher bis fällt aus', () => {
    expect(START_PROBABILITY_LEVELS.map((s) => s.level)).toEqual([1, 2, 3, 4, 5]);
    expect(START_PROBABILITY_LEVELS.map((s) => s.short)).toEqual([
      'Sicher',
      'Erwartet',
      'Unsicher',
      'Unwahrscheinlich',
      'Fällt aus',
    ]);
    expect(startProbabilityInfo(1)?.description).toBe('Steht sicher in der Startelf.');
    expect(startProbabilityInfo(5)?.label).toBe('Fällt aus');
  });

  it('hat je Stufe ein eigenes, registriertes Symbol und eine eigene Farbe', () => {
    const icons = START_PROBABILITY_LEVELS.map((s) => s.icon);
    expect(new Set(icons).size).toBe(5);
    expect(new Set(START_PROBABILITY_LEVELS.map((s) => s.color)).size).toBe(5);
    for (const icon of icons) {
      expect(START_PROBABILITY_ICONS[icon]).toMatch(/^data:image\/svg\+xml/);
    }
    for (const level of START_PROBABILITY_LEVELS) {
      expect(level.description.length).toBeGreaterThan(10);
    }
  });

  it('zeigt bei fehlenden oder fremden Werten nichts', () => {
    expect(startProbabilityInfo(null)).toBeNull();
    expect(startProbabilityInfo(undefined)).toBeNull();
    expect(startProbabilityInfo(0)).toBeNull();
    expect(startProbabilityInfo(6)).toBeNull();
    expect(startProbabilityInfo(2.5)).toBeNull();
    // Dreamteam und Live-Hochrechnung rechnen mit 0–1; so ein Wert ist keine Stufe.
    expect(startProbabilityInfo(0.85)).toBeNull();
    expect(isStartProbability('1')).toBe(false);
    expect(isStartProbability(3)).toBe(true);
  });

  it('nennt Quelle und Stand der Prognose', () => {
    const at = new Date(2026, 11, 18, 14, 30).toISOString();
    expect(startProbabilitySource(at)).toBe('LigaInsider · Stand Fr., 18.12., 14:30');
    expect(startProbabilitySource(null)).toBe('LigaInsider');
    expect(startProbabilitySource('kein Datum')).toBe('LigaInsider');
  });
});
