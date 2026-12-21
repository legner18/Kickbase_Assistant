import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { SendingOff } from './live-matches';
import { SettingsService } from './settings.service';

/** Stand eines aufgestellten Spielers am laufenden Spieltag (siehe LiveProjectionCalculator). */
export type LivePlayerState = 'Running' | 'Finished' | 'NotStarted' | 'NotPlaying' | 'NoMatch';

export interface LiveProjectionMatch {
  matchId: string;
  status: 'NotStarted' | 'Live' | 'Finished';
  minute: string | null;
  /** Gespielte Minuten, mit denen gerechnet wurde (nur bei laufendem Spiel). */
  playedMinutes: number | null;
  kickoffAt: string;
  opponent: string | null;
  isHome: boolean;
}

export interface LiveProjectionPlayer {
  playerId: string;
  playerName: string;
  position: number | null;
  teamName: string | null;
  hasDetail: boolean;
  state: LivePlayerState;
  points: number;
  expectedRemaining: number;
  projectedPoints: number;
  averagePoints: number | null;
  startProbability: number | null;
  eventKeys: number[];
  sentOff: SendingOff | null;
  hasTimeline: boolean;
  match: LiveProjectionMatch | null;
}

export interface LiveProjectionManager {
  managerId: string;
  managerName: string;
  isMe: boolean;
  pointsCounted: boolean;
  points: number;
  projectedPoints: number;
  matchdayRank: number;
  projectedMatchdayRank: number;
  seasonPoints: number;
  seasonRank: number;
  projectedSeasonPoints: number;
  projectedSeasonRank: number;
  lineupCount: number;
  liveCount: number;
  openCount: number;
  players: LiveProjectionPlayer[];
}

export interface LiveProjection {
  matchday: number | null;
  updatedAt: string | null;
  managers: LiveProjectionManager[];
}

/** Live-Hochrechnung des Spieltags (Phase 5): GET api/leagues/{leagueId}/live-projection. */
@Injectable({ providedIn: 'root' })
export class LiveProjectionService {
  private readonly http = inject(HttpClient);
  private readonly settings = inject(SettingsService);

  get(leagueId: string): Observable<LiveProjection> {
    const base = this.settings.serverUrl();
    if (!base) {
      throw new Error('Keine Serveradresse eingerichtet.');
    }
    return this.http.get<LiveProjection>(`${base}/api/leagues/${leagueId}/live-projection`);
  }
}

/** Kurzer Text zum Spielerstand, z. B. "läuft · 67′" oder "beendet". */
export function playerStateLabel(player: LiveProjectionPlayer): string {
  switch (player.state) {
    case 'Running': {
      const minute = player.match?.minute ?? player.match?.playedMinutes;
      return minute !== null && minute !== undefined && minute !== '' ? `läuft · ${minute}′` : 'läuft';
    }
    case 'Finished':
      return 'beendet';
    case 'NotStarted':
      return 'noch nicht gespielt';
    case 'NotPlaying':
      return player.match?.status === 'Finished' ? 'nicht eingesetzt' : 'nicht in der Startelf';
    default:
      return 'kein Spiel';
  }
}
