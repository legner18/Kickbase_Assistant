import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, forkJoin, of, throwError } from 'rxjs';
import { bestLineupPoints } from './lineup';
import { SettingsService } from './settings.service';

// --- Antworten der Api (SimulatorController und SellPlanController, dieselben wie in der Web-App)

export interface SimulatorSquadPlayer {
  playerId: string;
  playerName: string;
  teamName: string | null;
  position: number;
  marketValue: number;
  latestChange: number | null;
  predictedNextChange: number;
  predictedChangeUntilKickoff: number;
  purchasePrice: number | null;
}

export interface SimulatorMarketPlayer {
  playerId: string;
  playerName: string;
  teamName: string | null;
  position: number;
  marketValue: number;
  price: number;
  /** Null bei Angeboten von Managern: die laufen nicht ab. */
  expiresAt: string | null;
  ownerManagerName: string | null;
  ownOfferPrice: number | null;
}

export interface PositionRequirement {
  position: number;
  minCount: number;
  label: string;
}

export interface SimulatorData {
  balance: number;
  nextMatchdayNumber: number;
  nextKickoffAt: string;
  updatesUntilKickoff: number;
  loginBonusDays: number;
  loginBonusPerDay: number;
  minimumPositions: PositionRequirement[];
  squad: SimulatorSquadPlayer[];
  market: SimulatorMarketPlayer[];
}

export interface SellPlanCandidate {
  playerId: string;
  playerName: string;
  position: number;
  marketValue: number;
  /** Punkte, wenn er spielt. */
  expectedPoints: number;
  /** Chance auf mindestens 60 Minuten, 0–1; fehlt bei einem älteren Server. */
  startProbability?: number;
  /** Mit den Einsatzchancen verrechnet; fehlt bei einem älteren Server. */
  weightedPoints?: number;
  locked: boolean;
  purchasePrice: number | null;
  profitLoss: number | null;
}

export function weightedPoints(candidate: SellPlanCandidate): number {
  return candidate.weightedPoints ?? candidate.expectedPoints * (candidate.startProbability ?? 1);
}

export interface SellPlanCombination {
  playerIds: string[];
  playerNames: string[];
  proceeds: number;
  /** Was die beste Elf durch den Verkauf an erwarteten Punkten verliert. */
  lostExpectedPoints: number;
  remainingSquadSize: number;
  resultingBalance: number;
  /** Plätze der Elf, die danach leer bleiben; fehlt bei einem älteren Server. */
  openSlots?: number;
}

export interface SellPlan {
  balance: number;
  candidates: SellPlanCandidate[];
  combinations: SellPlanCombination[];
}

/** Beides zusammen; data ist null, solange der Worker noch keinen Kontostand für die Liga hat. */
export interface SimulatorBundle {
  data: SimulatorData | null;
  plan: SellPlan | null;
}

/**
 * Nur lesende Aufrufe für den Verkaufs-Simulator. Er schickt nie etwas an Kickbase; verkauft wird
 * ausschließlich auf der Spielerseite mit Bestätigung.
 */
@Injectable({ providedIn: 'root' })
export class SimulatorService {
  private readonly http = inject(HttpClient);
  private readonly settings = inject(SettingsService);

  private url(path: string): string {
    const base = this.settings.serverUrl();
    if (!base) {
      throw new Error('Keine Serveradresse eingerichtet.');
    }
    return `${base}/api/${path}`;
  }

  getSimulator(leagueId: string): Observable<SimulatorData> {
    return this.http.get<SimulatorData>(this.url(`leagues/${leagueId}/simulator`));
  }

  getSellPlan(leagueId: string): Observable<SellPlan> {
    return this.http.get<SellPlan>(this.url(`leagues/${leagueId}/sell-plan`));
  }

  /** Simulator und Verkaufsvorschlag parallel; der Vorschlag ist optional und darf fehlen. */
  load(leagueId: string): Observable<SimulatorBundle> {
    return forkJoin({
      data: this.getSimulator(leagueId).pipe(
        catchError((error: unknown) =>
          error instanceof HttpErrorResponse && error.status === 404 ? of(null) : throwError(() => error),
        ),
      ),
      plan: this.getSellPlan(leagueId).pipe(catchError(() => of(null))),
    });
  }
}

// --- Rechnung (rein, ohne Angular, damit testbar)

/** Kickbase lässt den Kontostand bis −33 % vom Teamwert (abzüglich Schulden) fallen. */
export const CREDIT_LIMIT_RATE = 0.33;

/** Wie BalanceGuardCalculator.CreditLimit im Backend. */
export function creditLimit(teamValue: number, balance: number): number {
  return CREDIT_LIMIT_RATE * (teamValue - Math.max(0, -balance));
}

/** Was der Benutzer durchspielt: Verkaufspreis bzw. Gebot je Spieler-Id. */
export interface SimulationPlan {
  sales: ReadonlyMap<string, number>;
  purchases: ReadonlyMap<string, number>;
  loginBonusDays: number;
  successBonus: number;
}

export const EMPTY_PLAN: SimulationPlan = {
  sales: new Map(),
  purchases: new Map(),
  loginBonusDays: 0,
  successBonus: 0,
};

export interface PositionCount {
  position: number;
  label: string;
  minCount: number;
  count: number;
}

export interface SimulationResult {
  soldCount: number;
  salesTotal: number;
  /** Verkaufserlös minus letzter Kaufpreis, nur für Spieler mit bekanntem Kaufpreis. */
  salesProfit: number;
  purchasedCount: number;
  purchasesTotal: number;
  loginBonusTotal: number;
  successBonus: number;

  balanceNow: number;
  balanceAfter: number;
  teamValueNow: number;
  teamValueAfter: number;
  /** Tiefster erlaubter Kontostand (negativ). */
  floorNow: number;
  floorAfter: number;
  /** Abstand zur 33-%-Grenze = Kontostand + Kreditrahmen; unter 0 heißt: über der Grenze. */
  headroomNow: number;
  headroomAfter: number;

  squadSizeNow: number;
  squadSizeAfter: number;
  positions: PositionCount[];
  /** z. B. "Abwehr: 2/3" */
  gaps: string[];

  /** Erwartete Punkte der besten Elf und was die Verkäufe sie kosten, ohne Käufe; null ohne Verkaufsplan-Daten. */
  expectedPointsNow: number | null;
  expectedPointsLost: number | null;
  /** Prognostizierte Marktwert-Änderung bis zum Anpfiff der verbleibenden Spieler. */
  predictedUntilKickoffAfter: number;
}

function sum(values: number[]): number {
  return values.reduce((total, value) => total + value, 0);
}

/** Rechnet einen Plan auf den aktuellen Daten durch. Ids, die es nicht mehr gibt, zählen nicht. */
export function simulate(
  data: SimulatorData,
  plan: SimulationPlan,
  candidates: readonly SellPlanCandidate[] | null = null,
): SimulationResult {
  const sold = data.squad.filter((p) => plan.sales.has(p.playerId));
  const remaining = data.squad.filter((p) => !plan.sales.has(p.playerId));
  const bought = data.market.filter((p) => plan.purchases.has(p.playerId));

  const salesTotal = sum(sold.map((p) => plan.sales.get(p.playerId)!));
  const salesProfit = sum(
    sold.filter((p) => p.purchasePrice !== null).map((p) => plan.sales.get(p.playerId)! - p.purchasePrice!),
  );
  const purchasesTotal = sum(bought.map((p) => plan.purchases.get(p.playerId)!));
  const loginBonusDays = Math.max(0, Math.min(plan.loginBonusDays, data.loginBonusDays));
  const loginBonusTotal = loginBonusDays * data.loginBonusPerDay;

  const balanceNow = data.balance;
  const balanceAfter = balanceNow + salesTotal - purchasesTotal + loginBonusTotal + plan.successBonus;
  const teamValueNow = sum(data.squad.map((p) => p.marketValue));
  const teamValueAfter = sum(remaining.map((p) => p.marketValue)) + sum(bought.map((p) => p.marketValue));
  const limitNow = creditLimit(teamValueNow, balanceNow);
  const limitAfter = creditLimit(teamValueAfter, balanceAfter);

  const positionsAfter = [...remaining.map((p) => p.position), ...bought.map((p) => p.position)];
  const positions = data.minimumPositions.map((requirement) => ({
    position: requirement.position,
    label: requirement.label,
    minCount: requirement.minCount,
    count: positionsAfter.filter((position) => position === requirement.position).length,
  }));

  let expectedPointsNow: number | null = null;
  let expectedPointsLost: number | null = null;
  if (candidates) {
    const points = new Map(candidates.map((c) => [c.playerId, weightedPoints(c)]));
    const lineupPoints = (players: SimulatorSquadPlayer[]) =>
      bestLineupPoints(players.map((p) => ({ position: p.position, points: points.get(p.playerId) ?? 0 })));
    expectedPointsNow = lineupPoints(data.squad);
    // Gerundet, damit Rechenreste nicht wie ein Verlust aussehen.
    expectedPointsLost = Math.max(0, Math.round((expectedPointsNow - lineupPoints(remaining)) * 1e6) / 1e6);
  }

  return {
    soldCount: sold.length,
    salesTotal,
    salesProfit,
    purchasedCount: bought.length,
    purchasesTotal,
    loginBonusTotal,
    successBonus: plan.successBonus,
    balanceNow,
    balanceAfter,
    teamValueNow,
    teamValueAfter,
    floorNow: -limitNow,
    floorAfter: -limitAfter,
    headroomNow: balanceNow + limitNow,
    headroomAfter: balanceAfter + limitAfter,
    squadSizeNow: data.squad.length,
    squadSizeAfter: remaining.length + bought.length,
    positions,
    gaps: positions.filter((p) => p.count < p.minCount).map((p) => `${p.label}: ${p.count}/${p.minCount}`),
    expectedPointsNow,
    expectedPointsLost,
    predictedUntilKickoffAfter: sum(remaining.map((p) => p.predictedChangeUntilKickoff)),
  };
}

/** Vorschläge mit mindestens einem Spieler, deren Spieler noch im Kader sind. */
export function usableCombinations(plan: SellPlan | null, data: SimulatorData): SellPlanCombination[] {
  if (!plan || data.balance >= 0) {
    return [];
  }
  const squadIds = new Set(data.squad.map((p) => p.playerId));
  return plan.combinations.filter((c) => c.playerIds.length > 0 && c.playerIds.every((id) => squadIds.has(id)));
}

/** Startplan: die eigenen offenen Gebote gelten als Käufe, wie in der Web-App. */
export function initialPlan(data: SimulatorData): SimulationPlan {
  return {
    ...EMPTY_PLAN,
    purchases: new Map(
      data.market.filter((p) => p.ownOfferPrice !== null).map((p) => [p.playerId, p.ownOfferPrice as number]),
    ),
  };
}
