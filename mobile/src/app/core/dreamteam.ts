import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

import { SettingsService } from './settings.service';

/** Ein Spieler im Dreamteam oder in der Ersatz-Suche. */
export interface DreamTeamPlayer {
  playerId: string;
  name: string;
  /** 1 TW, 2 ABW, 3 MF, 4 ST */
  position: number;
  teamName: string | null;
  marketValue: number;
  /** Form-Punkte × Startwahrscheinlichkeit, wie beim Aufstellungs-Vorschlag. */
  expectedPoints: number;
  /** Ø der letzten 5 gespielten Spieltage, sonst Saison-Ø. */
  formPoints: number;
  startProbability: number;
  averagePoints: number;
  /** Kickbase-Status: 0 fit, 2 verletzt, sonst auffällig. */
  status: number;
  ownedByMe: boolean;
  /** Anderer Manager der Liga, dem der Spieler gehört. */
  ownerName: string | null;
}

export interface DreamTeam {
  formation: string;
  formations: string[];
  /** null = ohne Grenze */
  budget: number | null;
  includeInjured: boolean;
  players: DreamTeamPlayer[];
  totalMarketValue: number;
  totalExpectedPoints: number;
  candidateCount: number;
  ownSquadValue: number;
  ownBalance: number | null;
  /** Teamwert + Kontostand, wenn der Kontostand bekannt ist. */
  ownBudget: number | null;
  /** Grund, wenn keine Elf zustande kam. */
  message: string | null;
}

/** Budget-Auswahl: ohne Grenze, eigener Teamwert + Kontostand oder ein fester Betrag in €. */
export type BudgetChoice = { kind: 'none' } | { kind: 'own' } | { kind: 'fixed'; value: number };

/** Was die Seite je Liga behält: Einstellungen, Vorschlag des Servers und die evtl. geänderte Elf. */
export interface SavedDreamTeam {
  formation: string;
  choice: BudgetChoice;
  team: DreamTeam;
  players: DreamTeamPlayer[];
}

/**
 * Dreamteam-Planer (Phase 5): der Server schlägt die beste Elf aus der ganzen Bundesliga vor.
 * Nur lesend – bei Kickbase ändert sich dadurch nichts. Die zusammengestellte Elf bleibt nur im
 * Speicher der App (bis sie beendet wird), nicht auf dem Server.
 */
@Injectable({ providedIn: 'root' })
export class DreamTeamService {
  private readonly http = inject(HttpClient);
  private readonly settings = inject(SettingsService);
  private readonly saved = new Map<string, SavedDreamTeam>();

  recall(leagueId: string): SavedDreamTeam | null {
    return this.saved.get(leagueId) ?? null;
  }

  remember(leagueId: string, state: SavedDreamTeam): void {
    this.saved.set(leagueId, state);
  }

  private url(path: string): string {
    const base = this.settings.serverUrl();
    if (!base) {
      throw new Error('Keine Serveradresse eingerichtet.');
    }
    return `${base}/api/${path}`;
  }

  getDreamTeam(leagueId: string, formation: string, budget: number | null): Observable<DreamTeam> {
    const params: Record<string, string> = { formation };
    if (budget !== null) {
      params['budget'] = String(Math.round(budget));
    }
    return this.http.get<DreamTeam>(this.url(`leagues/${leagueId}/dreamteam`), { params });
  }

  getCandidates(leagueId: string, position: number, query = '', limit = 200): Observable<DreamTeamPlayer[]> {
    const params: Record<string, string> = { position: String(position), limit: String(limit) };
    if (query.trim()) {
      params['query'] = query.trim();
    }
    return this.http.get<DreamTeamPlayer[]>(this.url(`leagues/${leagueId}/dreamteam/candidates`), { params });
  }
}
