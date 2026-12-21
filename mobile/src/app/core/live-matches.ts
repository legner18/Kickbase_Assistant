import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { SettingsService } from './settings.service';

/** Spiele des laufenden Spieltags, wie sie auch die Web-App zeigt (LiveMatchesController). */
export type LiveMatchStatus = 'NotStarted' | 'Live' | 'Finished';

/** Platzverweis; der Server erkennt ihn an den Ereignissen des Spielers. */
export type SendingOff = 'Red' | 'YellowRed';

export interface LiveMatchTeam {
  teamId: string;
  name: string | null;
  /** Kürzel der Mannschaft, z. B. "BVB". */
  symbol: string | null;
  goals: number | null;
  points: number | null;
  /** Eigene Spieler dieser Mannschaft in diesem Spiel und ihre Punkte. */
  ownPlayerCount: number;
  ownPoints: number;
}

export interface LiveMatch {
  matchId: string;
  matchdayNumber: number;
  kickoffAt: string;
  status: LiveMatchStatus;
  minute: string | null;
  pointsUpdatedAt: string | null;
  home: LiveMatchTeam;
  away: LiveMatchTeam;
}

export interface LiveMatchday {
  matchday: number | null;
  nextKickoffAt: string | null;
  matches: LiveMatch[];
}

export interface LiveTeamPlayer {
  playerId: string;
  playerName: string;
  position: number | null;
  points: number;
  eventKeys: number[];
  sentOff: SendingOff | null;
  ownerManagerName: string | null;
  isMine: boolean;
  /** Spieler ist in der DB bekannt, die Spielerseite lässt sich öffnen. */
  hasDetail: boolean;
  /** Einzelne Ereignisse sind geladen, siehe {@link LiveMatchesService.timeline}. */
  hasTimeline: boolean;
}

export interface LiveTeamPoints {
  matchId: string;
  teamId: string;
  teamName: string | null;
  points: number | null;
  pointsUpdatedAt: string | null;
  players: LiveTeamPlayer[];
}

export interface LiveTimelineEvent {
  eventId: string;
  minute: number;
  title: string | null;
  points: number;
}

/** Alle Ereignisse eines Spielers in einem Spiel, das neueste zuerst. */
export interface LivePlayerTimeline {
  matchId: string;
  playerId: string;
  playerName: string;
  points: number;
  fetchedAt: string | null;
  events: LiveTimelineEvent[];
}

/** GET api/leagues/{leagueId}/live-matches, …/{matchId}/players/{playerId}/timeline und …/{matchId}/teams/{teamId}. */
@Injectable({ providedIn: 'root' })
export class LiveMatchesService {
  private readonly http = inject(HttpClient);
  private readonly settings = inject(SettingsService);

  matchday(leagueId: string): Observable<LiveMatchday> {
    return this.http.get<LiveMatchday>(`${this.base()}/api/leagues/${leagueId}/live-matches`);
  }

  team(leagueId: string, matchId: string, teamId: string): Observable<LiveTeamPoints> {
    return this.http.get<LiveTeamPoints>(
      `${this.base()}/api/leagues/${leagueId}/live-matches/${encodeURIComponent(matchId)}/teams/${encodeURIComponent(teamId)}`,
    );
  }

  timeline(leagueId: string, matchId: string, playerId: string): Observable<LivePlayerTimeline> {
    return this.http.get<LivePlayerTimeline>(
      `${this.base()}/api/leagues/${leagueId}/live-matches/${encodeURIComponent(matchId)}/players/${encodeURIComponent(playerId)}/timeline`,
    );
  }

  private base(): string {
    const base = this.settings.serverUrl();
    if (!base) {
      throw new Error('Keine Serveradresse eingerichtet.');
    }
    return base;
  }
}

/** Nach so langer Zeit ohne neue Punkte gilt ein laufendes Spiel als veraltet (wie in der Web-App). */
export const LIVE_STALE_AFTER_MS = 2 * 60_000;

const kickoffFormat = new Intl.DateTimeFormat('de-DE', {
  weekday: 'short',
  day: '2-digit',
  month: '2-digit',
  hour: '2-digit',
  minute: '2-digit',
});

/** Schlüssel einer Mannschaft in einem Spiel. */
export function teamKey(matchId: string, teamId: string): string {
  return `${matchId}:${teamId}`;
}

/** "Live · 58′", "Beendet" oder die Anstoßzeit "Sa., 13.12., 15:30". */
export function matchStatusLabel(match: Pick<LiveMatch, 'status' | 'minute' | 'kickoffAt'>): string {
  switch (match.status) {
    case 'Live':
      return match.minute ? `Live · ${match.minute}′` : 'Live';
    case 'Finished':
      return 'Beendet';
    default:
      return kickoffFormat.format(new Date(match.kickoffAt));
  }
}

/** Spielerpunkte gibt es erst, wenn das Spiel läuft oder schon einmal abgefragt wurde. */
export function canOpenMatch(match: Pick<LiveMatch, 'status' | 'pointsUpdatedAt'>): boolean {
  return match.status !== 'NotStarted' || match.pointsUpdatedAt !== null;
}

/** Laufendes Spiel, dessen Punkte länger nicht aktualisiert wurden. */
export function isMatchStale(match: Pick<LiveMatch, 'status' | 'pointsUpdatedAt'>, now = Date.now()): boolean {
  return (
    match.status === 'Live' &&
    !!match.pointsUpdatedAt &&
    now - Date.parse(match.pointsUpdatedAt) > LIVE_STALE_AFTER_MS
  );
}

/**
 * Kürzel für das Wappen-Abzeichen: das Symbol, sonst die Anfangsbuchstaben der Wörter
 * ("Borussia Mönchengladbach" → "BM") bzw. die ersten drei Buchstaben eines einzelnen Worts.
 */
export function teamBadge(team: Pick<LiveMatchTeam, 'symbol' | 'name' | 'teamId'>): string {
  if (team.symbol) {
    return team.symbol.slice(0, 3).toUpperCase();
  }
  const words = (team.name ?? '').split(/[^\p{L}\p{N}]+/u).filter(Boolean);
  const badge = words.length > 1 ? words.map((word) => word[0]).join('') : (words[0] ?? team.teamId);
  return badge.slice(0, 3).toUpperCase();
}

/**
 * Punkteänderungen gegenüber dem vorigen Stand, z. B. nach dem automatischen Neuladen.
 * Schlüssel ohne vorigen Wert oder ohne Punkte zählen nicht.
 */
export function pointChanges(
  previous: ReadonlyMap<string, number>,
  current: Iterable<readonly [string, number | null]>,
): Map<string, number> {
  const changes = new Map<string, number>();
  for (const [key, points] of current) {
    const before = previous.get(key);
    if (points !== null && before !== undefined && before !== points) {
      changes.set(key, points - before);
    }
  }
  return changes;
}

/** Punkte je Schlüssel, ohne Einträge ohne Punkte. */
export function pointsByKey(entries: Iterable<readonly [string, number | null]>): Map<string, number> {
  const result = new Map<string, number>();
  for (const [key, points] of entries) {
    if (points !== null) {
      result.set(key, points);
    }
  }
  return result;
}

const EVENT_LABELS: Record<number, string> = {
  1: 'Tor',
  2: 'Eigentor',
  3: 'Vorlage',
  4: 'Gelb',
  8: 'Eingewechselt',
  9: 'Ausgewechselt',
};

export type MatchEventTone = 'good' | 'bad' | 'warn' | 'neutral';

const EVENT_TONES: Record<number, MatchEventTone> = { 1: 'good', 2: 'bad', 3: 'good', 4: 'warn' };

export interface MatchEventChip {
  label: string;
  tone: MatchEventTone;
}

const SENDING_OFF_LABELS: Record<SendingOff, string> = { Red: 'Rot', YellowRed: 'Gelb-Rot' };

/**
 * Fasst Ereignisse zusammen: [1, 1, 4] → "2× Tor", "Gelb". Unbekannte Schlüssel entfallen, ein
 * Platzverweis steht vorn.
 */
export function summarizeEvents(eventKeys: readonly number[], sentOff: SendingOff | null = null): MatchEventChip[] {
  const counts = new Map<number, number>();
  for (const key of eventKeys) {
    if (EVENT_LABELS[key]) {
      counts.set(key, (counts.get(key) ?? 0) + 1);
    }
  }
  const chips = [...counts.entries()]
    .sort(([a], [b]) => a - b)
    .map(([key, count]) => ({
      label: (count > 1 ? `${count}× ` : '') + EVENT_LABELS[key],
      tone: EVENT_TONES[key] ?? 'neutral',
    }));
  return sentOff ? [{ label: SENDING_OFF_LABELS[sentOff], tone: 'bad' }, ...chips] : chips;
}

/** Ab so vielen Punkten gilt ein Ereignis als groß (wie in der Web-App). */
const BIG_EVENT_POINTS = 10;

/** Tore, Karten und Ähnliches sowie Marken ohne Punkte (Anpfiff, Wechsel), nicht jeder Pass. */
export function isBigEvent(event: Pick<LiveTimelineEvent, 'points'>): boolean {
  return event.points === 0 || Math.abs(event.points) >= BIG_EVENT_POINTS;
}
