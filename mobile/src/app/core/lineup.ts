/**
 * Reine Hilfsfunktionen für die Aufstellung (ohne Angular), damit die Regeln leicht prüfbar sind.
 * Positionen wie bei Kickbase: 1 Torwart, 2 Abwehr, 3 Mittelfeld, 4 Sturm.
 */

export type Position = 1 | 2 | 3 | 4;

export const POSITIONS: readonly Position[] = [1, 2, 3, 4];

/** Anzahl Plätze je Position. */
export type FormationCounts = Record<Position, number>;

/** Plätze je Position; `null` ist ein leerer Platz. */
export type LineupSlots = Record<Position, (string | null)[]>;

/** Was die Helfer von einem Spieler brauchen. */
export interface PositionedPlayer {
  playerId: string;
  position: number;
}

const POSITION_NAMES: Record<Position, [string, string]> = {
  1: ['Torwart', 'Torwarte'],
  2: ['Abwehrspieler', 'Abwehrspieler'],
  3: ['Mittelfeldspieler', 'Mittelfeldspieler'],
  4: ['Stürmer', 'Stürmer'],
};

export function isPosition(value: number): value is Position {
  return value === 1 || value === 2 || value === 3 || value === 4;
}

/** "4-4-2" → { 1: 1, 2: 4, 3: 4, 4: 2 }; `null`, wenn es keine Formation für 10 Feldspieler ist. */
export function parseFormation(text: string | null | undefined): FormationCounts | null {
  const match = /^\s*(\d)\s*-\s*(\d)\s*-\s*(\d)\s*$/.exec(text ?? '');
  if (!match) {
    return null;
  }
  const [def, mid, fwd] = match.slice(1).map(Number);
  if (def + mid + fwd !== 10 || def === 0 || mid === 0 || fwd === 0) {
    return null;
  }
  return { 1: 1, 2: def, 3: mid, 4: fwd };
}

/** Formationen, die Kickbase zur Wahl stellt (wie LineupOptimizer.StandardFormations im Backend). */
export const STANDARD_FORMATIONS: readonly string[] = [
  '3-4-3',
  '3-5-2',
  '3-6-1',
  '4-2-4',
  '4-3-3',
  '4-4-2',
  '4-5-1',
  '5-2-3',
  '5-3-2',
  '5-4-1',
];

/**
 * Erwartete Punkte der besten Elf über alle Formationen (wie SellPlanOptimizer im Backend). Fehlen
 * Spieler für eine volle Elf, zählt die Formation mit den meisten besetzten Plätzen.
 */
export function bestLineupPoints(players: readonly { position: number; points: number }[]): number {
  const ranked = (position: Position) =>
    players
      .filter((p) => p.position === position)
      .map((p) => p.points)
      .sort((a, b) => b - a);
  const byPosition: Record<Position, number[]> = { 1: ranked(1), 2: ranked(2), 3: ranked(3), 4: ranked(4) };

  let best = { filled: 0, points: 0 };
  for (const formation of STANDARD_FORMATIONS) {
    const counts = parseFormation(formation)!;
    const lineup = POSITIONS.flatMap((position) => byPosition[position].slice(0, counts[position]));
    const points = lineup.reduce((total, value) => total + value, 0);
    if (lineup.length > best.filled || (lineup.length === best.filled && points > best.points)) {
      best = { filled: lineup.length, points };
    }
  }
  return best.points;
}

/**
 * Verteilt Spieler-Ids auf die Plätze der Formation, in der gegebenen Reihenfolge. Unbekannte Ids,
 * doppelte Ids und Spieler, für die in ihrer Position kein Platz mehr frei ist, fallen weg.
 */
export function buildSlots(
  formation: string,
  playerIds: readonly string[],
  players: readonly PositionedPlayer[],
): LineupSlots {
  const counts = parseFormation(formation) ?? { 1: 1, 2: 0, 3: 0, 4: 0 };
  const positions = new Map(players.map((p) => [p.playerId, p.position]));
  const slots = emptySlots(counts);
  const fill: FormationCounts = { 1: 0, 2: 0, 3: 0, 4: 0 };
  const seen = new Set<string>();

  for (const id of playerIds) {
    const position = positions.get(id);
    if (seen.has(id) || position === undefined || !isPosition(position) || fill[position] >= counts[position]) {
      continue;
    }
    seen.add(id);
    slots[position][fill[position]++] = id;
  }
  return slots;
}

function emptySlots(counts: FormationCounts): LineupSlots {
  return {
    1: new Array<string | null>(counts[1]).fill(null),
    2: new Array<string | null>(counts[2]).fill(null),
    3: new Array<string | null>(counts[3]).fill(null),
    4: new Array<string | null>(counts[4]).fill(null),
  };
}

/** Ids der Startelf in der Reihenfolge für Kickbase: Torwart, Abwehr, Mittelfeld, Sturm. Leere Plätze fallen weg. */
export function orderedIds(slots: LineupSlots): string[] {
  return POSITIONS.flatMap((position) => slots[position].filter((id): id is string => id !== null));
}

/** Setzt einen Spieler auf einen Platz (oder leert ihn mit `null`) und gibt die neuen Ids zurück. */
export function assignSlot(slots: LineupSlots, position: Position, index: number, playerId: string | null): string[] {
  const next: LineupSlots = { ...slots, [position]: [...slots[position]] };
  // Ein Spieler kann nur auf einem Platz stehen.
  if (playerId !== null) {
    next[position] = next[position].map((id) => (id === playerId ? null : id));
  }
  next[position][index] = playerId;
  return orderedIds(next);
}

/**
 * Was zum Speichern fehlt oder nicht passt, als deutsche Sätze; leer heißt: darf gespeichert werden.
 * Prüft genau 11 verschiedene Spieler, 1 Torwart und Abwehr/Mittelfeld/Sturm wie in der Formation.
 */
export function validateLineup(
  formation: string,
  playerIds: readonly string[],
  players: readonly PositionedPlayer[],
): string[] {
  const counts = parseFormation(formation);
  if (!counts) {
    return [`Unbekannte Formation „${formation}“.`];
  }
  const problems: string[] = [];
  const positions = new Map(players.map((p) => [p.playerId, p.position]));
  const unique = new Set(playerIds);
  if (unique.size !== playerIds.length) {
    problems.push('Ein Spieler steht doppelt in der Aufstellung.');
  }
  const unknown = [...unique].filter((id) => !positions.has(id)).length;
  if (unknown > 0) {
    problems.push(
      unknown === 1 ? 'Ein Spieler ist nicht mehr im Kader.' : `${unknown} Spieler sind nicht mehr im Kader.`,
    );
  }

  const actual: FormationCounts = { 1: 0, 2: 0, 3: 0, 4: 0 };
  for (const id of unique) {
    const position = positions.get(id);
    if (position !== undefined && isPosition(position)) {
      actual[position]++;
    }
  }

  const missing: string[] = [];
  const surplus: string[] = [];
  for (const position of POSITIONS) {
    const diff = counts[position] - actual[position];
    if (diff > 0) {
      missing.push(countLabel(diff, position));
    } else if (diff < 0) {
      surplus.push(countLabel(-diff, position));
    }
  }
  if (missing.length > 0) {
    problems.push(`Es fehlen: ${missing.join(', ')}.`);
  }
  if (surplus.length > 0) {
    problems.push(`Zu viele für ${formation}: ${surplus.join(', ')}.`);
  }
  if (problems.length === 0 && unique.size !== 11) {
    problems.push(`Es müssen genau 11 Spieler sein, aufgestellt sind ${unique.size}.`);
  }
  return problems;
}

function countLabel(count: number, position: Position): string {
  const [one, many] = POSITION_NAMES[position];
  return `${count} ${count === 1 ? one : many}`;
}

/** Gleiche Formation und gleiche Startelf (Reihenfolge innerhalb einer Position egal)? */
export function sameLineup(
  a: { formation: string; playerIds: readonly string[] },
  b: { formation: string; playerIds: readonly string[] },
): boolean {
  if (a.formation.trim() !== b.formation.trim() || a.playerIds.length !== b.playerIds.length) {
    return false;
  }
  const other = new Set(b.playerIds);
  return a.playerIds.every((id) => other.has(id));
}

/** "Thomas Müller" → "Müller", "Kevin De Bruyne" → "De Bruyne", "Raphinha" → "Raphinha". */
export function shortName(name: string): string {
  const parts = name.trim().split(/\s+/);
  return parts.length > 1 ? parts.slice(1).join(' ') : (parts[0] ?? '');
}
