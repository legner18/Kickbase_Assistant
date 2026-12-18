import { alert, checkmark, close, help, sparkles } from 'ionicons/icons';

/**
 * Startelf-Wahrscheinlichkeit wie bei Kickbase in fünf Stufen: 1 sicher, 2 erwartet, 3 unsicher,
 * 4 unwahrscheinlich, 5 fällt aus. Der Server bildet sie aus den Aufstellungsprognosen von
 * LigaInsider (Abruf dreimal am Tag).
 *
 * Nicht zu verwechseln mit `startProbability` im Dreamteam und in der Live-Hochrechnung: dort ist es
 * eine Wahrscheinlichkeit von 0 bis 1 für die Punkte-Rechnung.
 */
export type StartProbability = 1 | 2 | 3 | 4 | 5;

export interface StartProbabilityInfo {
  level: StartProbability;
  /** Ganzer Text, z. B. zum Vorlesen: "Startelf sicher". */
  label: string;
  /** Kurz für Legende und Überschrift: "Sicher". */
  short: string;
  /** Name des Ionicons, registriert über {@link START_PROBABILITY_ICONS}. */
  icon: string;
  /** Füllfarbe der Plakette; das Symbol darauf ist weiß. */
  color: string;
  /** Bedeutung der Stufe, wie Kickbase sie erklärt. */
  description: string;
}

/** Symbole der Stufen für `addIcons`; die Namen stehen in {@link StartProbabilityInfo.icon}. */
export const START_PROBABILITY_ICONS: Record<string, string> = { sparkles, checkmark, help, alert, close };

const LEVELS: Record<StartProbability, Omit<StartProbabilityInfo, 'level'>> = {
  1: {
    label: 'Startelf sicher',
    short: 'Sicher',
    icon: 'sparkles',
    color: '#3b82f6',
    description: 'Steht sicher in der Startelf.',
  },
  2: {
    label: 'Startelf erwartet',
    short: 'Erwartet',
    icon: 'checkmark',
    color: '#16a34a',
    description: 'Voraussichtlich in der Startelf, es gibt aber Konkurrenz um den Platz.',
  },
  3: {
    label: 'Startelf unsicher',
    short: 'Unsicher',
    icon: 'help',
    color: '#f97316',
    description: 'Könnte starten, wenn er fit ist und sich gegen die Konkurrenz durchsetzt.',
  },
  4: {
    label: 'Startelf unwahrscheinlich',
    short: 'Unwahrscheinlich',
    icon: 'alert',
    color: '#ef4444',
    description: 'Laut Prognose nicht in der Startelf.',
  },
  5: {
    label: 'Fällt aus',
    short: 'Fällt aus',
    icon: 'close',
    color: '#121419',
    description: 'Verletzt, gesperrt, im Aufbautraining oder nicht im Kader.',
  },
};

/** Alle Stufen von sicher bis fällt aus, z. B. für die Legende. */
export const START_PROBABILITY_LEVELS: readonly StartProbabilityInfo[] = ([1, 2, 3, 4, 5] as const).map((level) => ({
  level,
  ...LEVELS[level],
}));

export function isStartProbability(value: unknown): value is StartProbability {
  return value === 1 || value === 2 || value === 3 || value === 4 || value === 5;
}

/**
 * Angaben zur Stufe; null ohne Wert (älterer Server, Spieler ohne Prognose) und bei unbekannten
 * Werten, damit nie eine falsche Plakette erscheint.
 */
export function startProbabilityInfo(value: number | null | undefined): StartProbabilityInfo | null {
  return isStartProbability(value) ? (START_PROBABILITY_LEVELS[value - 1] ?? null) : null;
}

/** Herkunft der Prognose: "LigaInsider · Stand Fr., 18.12., 14:30"; ohne gültige Zeit nur "LigaInsider". */
export function startProbabilitySource(at: string | null | undefined): string {
  const time = at ? new Date(at) : null;
  if (!time || Number.isNaN(time.getTime())) {
    return 'LigaInsider';
  }
  const stand = time.toLocaleString('de-DE', {
    weekday: 'short',
    day: '2-digit',
    month: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
  });
  return `LigaInsider · Stand ${stand}`;
}
