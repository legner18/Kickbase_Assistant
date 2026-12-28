import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { Observable, firstValueFrom, map } from 'rxjs';

import { POSITIONS, type FormationCounts, type Position } from './lineup';
import { actionError } from './market-actions';
import type { PointsForecast } from './points-forecast';
import { SettingsService } from './settings.service';

/** Ein Spieler im Dreamteam oder in der Ersatz-Suche. */
export interface DreamTeamPlayer {
  playerId: string;
  name: string;
  /** 1 TW, 2 ABW, 3 MF, 4 ST */
  position: number;
  teamName: string | null;
  marketValue: number;
  /** Mit den Einsatzchancen verrechnet, wie beim Aufstellungs-Vorschlag. */
  expectedPoints: number;
  /** Punkte, wenn er spielt. */
  formPoints: number;
  /** Chance auf mindestens 60 Minuten, 0–1. */
  startProbability: number;
  /** Fehlt bei einem älteren Server. */
  forecast?: PointsForecast;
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

/** Plätze je Position; `null` ist ein leerer Platz. */
export type PlanSlots<T> = Record<Position, (T | null)[]>;

/** Gespeicherter Plan vom Server, Spieler mit aktuellem Marktwert und erwarteten Punkten. */
export interface DreamTeamPlan {
  formation: string;
  /** null = ohne Grenze; bei `useOwnBudget` der Wert beim Speichern. */
  budget: number | null;
  useOwnBudget: boolean;
  includeInjured: boolean;
  /** Je Platz: Torwart, Abwehr, Mittelfeld, Sturm laut Formation; null = leer. */
  slots: (DreamTeamPlayer | null)[];
  totalMarketValue: number;
  totalExpectedPoints: number;
  /** Gespeicherte Spieler, die es nicht mehr gibt oder die die Position gewechselt haben. */
  removedCount: number;
  updatedAt: string;
}

/** Beste Elf aus dem eigenen Kader für die gewählte Formation, noch nicht gespeichert. */
export type OwnSquadLineup = Pick<DreamTeamPlan, 'formation' | 'slots'>;

/** Was zum Speichern an den Server geht. */
export interface DreamTeamPlanSave {
  formation: string;
  budget: number | null;
  useOwnBudget: boolean;
  includeInjured: boolean;
  slotPlayerIds: (string | null)[];
}

/** Stand des Plans auf dem Server aus Sicht der App. */
export type PlanSaveState = 'none' | 'pending' | 'saving' | 'saved' | 'offline' | 'error';

/** Was die Seite je Liga behält: Einstellungen, Vorschlag des Servers und die evtl. geänderte Elf. */
export interface SavedDreamTeam {
  formation: string;
  choice: BudgetChoice;
  team: DreamTeam;
  /** Eigene Elf je Platz in Server-Reihenfolge; null = leer. */
  slots: (DreamTeamPlayer | null)[];
  /** Es gibt einen eigenen Plan (gespeichert oder auf dem Weg zum Server). */
  hasPlan: boolean;
  /** Hinweis zum geladenen Plan, z. B. geleerte Plätze. */
  planNote: string | null;
}

/** Wartezeit nach der letzten Änderung, bevor gespeichert wird. */
export const PLAN_SAVE_DELAY_MS = 1000;

/** Budget-Auswahl aus einem gespeicherten Plan. */
export function budgetChoiceOf(plan: Pick<DreamTeamPlan, 'budget' | 'useOwnBudget'>): BudgetChoice {
  if (plan.useOwnBudget) {
    return { kind: 'own' };
  }
  return plan.budget === null ? { kind: 'none' } : { kind: 'fixed', value: plan.budget };
}

/** Plätze in Server-Reihenfolge: Torwart, Abwehr, Mittelfeld, Sturm. */
export function flattenSlots<T>(slots: PlanSlots<T>): (T | null)[] {
  return POSITIONS.flatMap((position) => slots[position]);
}

/** Umkehrung von {@link flattenSlots}; fehlende Plätze bleiben leer, überzählige fallen weg. */
export function unflattenSlots<T>(counts: FormationCounts, flat: readonly (T | null)[]): PlanSlots<T> {
  let index = 0;
  const slots = {} as PlanSlots<T>;
  for (const position of POSITIONS) {
    slots[position] = Array.from({ length: counts[position] }, () => flat[index++] ?? null);
  }
  return slots;
}

/**
 * Dreamteam-Planer (Phase 5): der Server schlägt die beste Elf aus der ganzen Bundesliga vor.
 * Nur Planung – bei Kickbase ändert sich dadurch nichts. Die selbst zusammengestellte Elf wird je
 * Liga auf dem Server gespeichert (kurz nach jeder Änderung, gesammelt), damit sie App-Neustarts
 * und Gerätewechsel übersteht; im Speicher bleibt sie zusätzlich für schnelle Tabwechsel.
 */
@Injectable({ providedIn: 'root' })
export class DreamTeamService {
  private readonly http = inject(HttpClient);
  private readonly settings = inject(SettingsService);
  private readonly saved = new Map<string, SavedDreamTeam>();

  private readonly states = signal<ReadonlyMap<string, { state: PlanSaveState; error: string | null }>>(new Map());
  /** Wartet auf den Ablauf der Wartezeit. */
  private readonly pending = new Map<string, DreamTeamPlanSave>();
  /** Offline gescheitert, wird wiederholt: Plan oder null = löschen. */
  private readonly failed = new Map<string, DreamTeamPlanSave | null>();
  private timer: ReturnType<typeof setTimeout> | null = null;
  /** Alle Schreibzugriffe nacheinander, damit ein älteres Speichern kein neueres überholt. */
  private queue: Promise<void> = Promise.resolve();
  private readonly changes = new Map<string, number>();

  constructor() {
    if (typeof window !== 'undefined') {
      window.addEventListener('online', () => void this.retryFailed());
    }
  }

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

  getOwnSquad(leagueId: string, formation: string): Observable<OwnSquadLineup> {
    return this.http.get<OwnSquadLineup>(this.url(`leagues/${leagueId}/dreamteam/own-squad`), {
      params: { formation },
    });
  }

  /** Gespeicherter Plan oder null, wenn es keinen gibt (204). */
  getPlan(leagueId: string): Observable<DreamTeamPlan | null> {
    return this.http
      .get<DreamTeamPlan | null>(this.url(`leagues/${leagueId}/dreamteam/plan`), { observe: 'response' })
      .pipe(map((response) => (response.status === 204 ? null : response.body)));
  }

  /** Speicherstand des Plans einer Liga (reaktiv). */
  planState(leagueId: string): PlanSaveState {
    return this.states().get(leagueId)?.state ?? 'none';
  }

  planError(leagueId: string): string | null {
    return this.states().get(leagueId)?.error ?? null;
  }

  /**
   * Zählt die Änderungen am Plan einer Liga. Hat sich die Zahl seit einer Anfrage geändert, kennt deren
   * Antwort die letzte Änderung noch nicht.
   */
  changeCount(leagueId: string): number {
    return this.changes.get(leagueId) ?? 0;
  }

  /** Plan wurde gerade vom Server geladen – Stand ist "gespeichert". */
  markLoaded(leagueId: string, hasPlan: boolean): void {
    if (!this.pending.has(leagueId) && !this.failed.has(leagueId)) {
      this.setState(leagueId, hasPlan ? 'saved' : 'none');
    }
  }

  /** Speichert nach {@link PLAN_SAVE_DELAY_MS} ohne weitere Änderung; neuere Stände ersetzen ältere. */
  schedulePlanSave(leagueId: string, plan: DreamTeamPlanSave): void {
    this.changes.set(leagueId, this.changeCount(leagueId) + 1);
    this.pending.set(leagueId, plan);
    this.failed.delete(leagueId);
    this.setState(leagueId, 'pending');
    if (this.timer) {
      clearTimeout(this.timer);
    }
    this.timer = setTimeout(() => void this.flush(), PLAN_SAVE_DELAY_MS);
  }

  /** Wartende Stände sofort abschicken; das Promise endet, wenn alles durch ist. */
  flush(): Promise<void> {
    if (this.timer) {
      clearTimeout(this.timer);
      this.timer = null;
    }
    const batch = [...this.pending];
    this.pending.clear();
    for (const [leagueId, plan] of batch) {
      this.enqueue(leagueId, plan);
    }
    return this.queue;
  }

  /** Plan löschen (auch einen noch wartenden); danach gilt wieder nur der Vorschlag. */
  discardPlan(leagueId: string): Promise<void> {
    this.changes.set(leagueId, this.changeCount(leagueId) + 1);
    this.pending.delete(leagueId);
    this.failed.delete(leagueId);
    this.setState(leagueId, 'saving');
    this.enqueue(leagueId, null);
    return this.queue;
  }

  /** Offline gescheiterte Schreibzugriffe noch einmal versuchen. */
  retryFailed(): Promise<void> {
    const batch = [...this.failed];
    this.failed.clear();
    for (const [leagueId, plan] of batch) {
      this.setState(leagueId, 'saving');
      this.enqueue(leagueId, plan);
    }
    return this.queue;
  }

  /**
   * Plan speichern oder (null) löschen, sobald alles davor durch ist. Es zählt nur der neueste Stand einer
   * Liga: Steht schon ein neuerer an, entfällt der Zugriff, und läuft er gerade, meldet er weder
   * "gespeichert" noch einen Fehler - sonst würde der alte Stand später wiederholt und ersetzte den neuen.
   */
  private enqueue(leagueId: string, plan: DreamTeamPlanSave | null): void {
    const change = this.changeCount(leagueId);
    const outdated = () => change !== this.changeCount(leagueId);
    const write = async () => {
      if (outdated()) {
        return;
      }
      this.setState(leagueId, 'saving');
      try {
        const url = this.url(`leagues/${leagueId}/dreamteam/plan`);
        await firstValueFrom(plan ? this.http.put(url, plan) : this.http.delete(url));
        if (!outdated()) {
          this.setState(leagueId, plan ? 'saved' : 'none');
        }
      } catch (error) {
        if (!outdated()) {
          this.fail(leagueId, plan, error);
        }
      }
    };
    this.queue = this.queue.then(write, write);
  }

  private fail(leagueId: string, plan: DreamTeamPlanSave | null, error: unknown): void {
    if (error instanceof HttpErrorResponse && error.status === 0) {
      this.failed.set(leagueId, plan);
      this.setState(leagueId, 'offline');
    } else {
      this.setState(leagueId, 'error', actionError(error, 'Plan konnte nicht gespeichert werden.'));
    }
  }

  private setState(leagueId: string, state: PlanSaveState, error: string | null = null): void {
    this.states.update((states) => new Map(states).set(leagueId, { state, error }));
  }
}
