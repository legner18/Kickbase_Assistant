import type { MatchdayPoints, PlayerFixture } from './models';

/** Ein Tag aus dem Marktwert-Verlauf mit der Änderung zum vorigen Eintrag. */
export interface ValueDay {
  /** ISO-Datum (yyyy-mm-dd). */
  date: string;
  value: number;
  /** Änderung zum vorigen Eintrag im Verlauf; null beim ältesten. */
  change: number | null;
}

/**
 * Die Tage der letzten Woche (ab dem neuesten Eintrag `days` Tage zurück), neueste zuerst. Fehlt
 * im Verlauf ein Tag, gilt die Änderung zum letzten vorhandenen Eintrag davor.
 */
export function recentValueDays(points: { date: string; value: number }[], days = 7): ValueDay[] {
  if (points.length === 0) {
    return [];
  }
  const newest = new Date(points[points.length - 1].date).getTime();
  const cutoff = newest - days * 86_400_000;
  const result: ValueDay[] = [];
  for (let i = points.length - 1; i >= 0; i--) {
    if (new Date(points[i].date).getTime() <= cutoff) {
      break;
    }
    result.push({
      date: points[i].date,
      value: points[i].value,
      change: i > 0 ? points[i].value - points[i - 1].value : null,
    });
  }
  return result;
}

/** Index des Punkts, der einer relativen x-Position (0 = links, 1 = rechts) am nächsten liegt. */
export function nearestIndex(count: number, ratio: number): number | null {
  if (count <= 0 || !Number.isFinite(ratio)) {
    return null;
  }
  const clamped = Math.min(1, Math.max(0, ratio));
  return Math.round(clamped * (count - 1));
}

/** Wörter, die in Vereinsnamen nichts unterscheiden ("1. FC Köln" → "KÖL"). */
const NAME_FILLERS = new Set(['team', 'fc', 'sc', 'sv', 'vfb', 'vfl', 'tsg', 'fsv', 'bsc', 'rb', 'sg', 'ssv', 'spvgg']);

/** Drei Buchstaben für das Ersatzwappen, wenn Kickbase kein Kürzel liefert. */
export function teamAbbreviation(name: string | null | undefined): string {
  const words = (name ?? '')
    .split(/[\s.\-'’/]+/)
    .map((word) => word.replace(/[^\p{L}]/gu, ''))
    .filter((word) => word.length > 0);
  const meaningful = words.filter((word) => word.length >= 3 && !NAME_FILLERS.has(word.toLowerCase()));
  const pick = meaningful[0] ?? words[0] ?? '';
  return pick.slice(0, 3).toUpperCase() || '?';
}

/** Ein Spieltag des Spielers mit Gegner (falls der Spielplan bekannt ist). */
export interface MatchdayRow extends MatchdayPoints {
  fixture: PlayerFixture | null;
  /** 'win' | 'draw' | 'loss' aus Sicht des Spielers, null ohne Ergebnis. */
  outcome: 'win' | 'draw' | 'loss' | null;
}

/**
 * Spieltagspunkte und Spielplan zusammenlegen, neueste zuerst. Spieltage, deren Spiel noch nicht
 * begonnen hat, fallen weg (Kickbase liefert die ganze Saison, auch künftige Spieltage ohne Punkte).
 */
export function matchdayRows(performance: MatchdayPoints[], fixtures: PlayerFixture[]): MatchdayRow[] {
  const byMatchday = new Map(fixtures.map((f) => [f.matchdayNumber, f]));
  return performance
    .map((m) => {
      const fixture = byMatchday.get(m.matchdayNumber) ?? null;
      return { ...m, fixture, outcome: outcome(fixture) };
    })
    .filter((row) => row.fixture?.status !== 'NotStarted')
    .sort((a, b) => b.matchdayNumber - a.matchdayNumber);
}

function outcome(fixture: PlayerFixture | null): MatchdayRow['outcome'] {
  if (!fixture || fixture.goalsFor === null || fixture.goalsAgainst === null || fixture.status === 'NotStarted') {
    return null;
  }
  return fixture.goalsFor > fixture.goalsAgainst ? 'win' : fixture.goalsFor < fixture.goalsAgainst ? 'loss' : 'draw';
}
