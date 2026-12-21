import { DreamTeamPlayer } from '../../core/models';

export const DEFAULT_FORMATION = '4-4-2';

/** Platz auf dem Feld; `index` zählt wie beim Server durch: Torwart, Abwehr, Mittelfeld, Sturm. */
export interface Slot {
  index: number;
  position: number;
  player: DreamTeamPlayer | null;
}

/** Position je Platz: "4-4-2" → [1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4]. */
export function slotPositions(formation: string): number[] {
  const rows = formation.split('-').map(Number);
  const valid = rows.length === 3 && rows.every((count) => count > 0) && rows[0] + rows[1] + rows[2] === 10;
  return valid
    ? [1, ...rows.flatMap((count, row) => Array<number>(count).fill(row + 2))]
    : slotPositions(DEFAULT_FORMATION);
}

/** Gespeicherte Elf auf die Plätze legen; fehlende bleiben leer. */
export function planSlots(formation: string, players: readonly (DreamTeamPlayer | null)[]): Slot[] {
  return slotPositions(formation).map((position, index) => ({ index, position, player: players[index] ?? null }));
}

/** Vorgeschlagene Spieler der Reihe nach auf die Plätze ihrer Position verteilen. */
export function suggestedSlots(formation: string, players: readonly DreamTeamPlayer[]): Slot[] {
  const rest = [...players];
  return slotPositions(formation).map((position, index) => {
    const next = rest.findIndex((player) => player.position === position);
    return { index, position, player: next >= 0 ? rest.splice(next, 1)[0] : null };
  });
}

/** Eingetippter Betrag, nur die Ziffern zählen: "120.000.000 €" → 120000000; ohne Betrag null. */
export function parseMoney(text: string): number | null {
  return Number(text.replace(/\D/g, '')) || null;
}

/** "Thomas Müller" → "Müller", "Kevin De Bruyne" → "De Bruyne", "Raphinha" → "Raphinha". */
export function shortName(name: string): string {
  const parts = name.trim().split(/\s+/);
  return parts.length > 1 ? parts.slice(1).join(' ') : parts[0];
}
