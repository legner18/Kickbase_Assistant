import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { API_BASE_URL } from './api-config';
import {
  DreamTeam,
  DreamTeamPlan,
  DreamTeamPlanSave,
  DreamTeamPlayer,
  FairValueComparisonEntry,
  FairValueRadar,
  FinanceCheck,
  ForecastReview,
  League,
  LeagueOverview,
  MarketReport,
  MatchdayOverview,
  LeagueBalanceStatus,
  LeagueManager,
  LeagueTransfer,
  LineupOptimizerResult,
  LiveManagerDetail,
  LiveManagerStandings,
  LiveMatchday,
  LivePlayerTimeline,
  LiveTeamPoints,
  ManagerStat,
  MarketScanEntry,
  MarketValueHistoryPoint,
  NewsItem,
  OwnSquadLineup,
  PlayerMarking,
  Player,
  PlayerComparables,
  PlayerDetail,
  PlayerSearchResult,
  PushSettings,
  PushSubscriptionRequest,
  SellAlert,
  SellPlan,
  SetMarkingRequest,
  SimulatorData,
  SquadForecast,
  TransferBalance,
  ValueRankingEntry,
} from './models';

@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);
  private readonly base = API_BASE_URL;

  getLeagues(includeArchived = false): Observable<League[]> {
    const params: Record<string, string> = {};
    if (includeArchived) {
      params['includeArchived'] = 'true';
    }
    return this.http.get<League[]>(`${this.base}/api/leagues`, { params });
  }

  getManagers(leagueId: string): Observable<LeagueManager[]> {
    return this.http.get<LeagueManager[]>(`${this.base}/api/leagues/${leagueId}/managers`);
  }

  getBalanceStatus(leagueId: string): Observable<LeagueBalanceStatus> {
    return this.http.get<LeagueBalanceStatus>(`${this.base}/api/leagues/${leagueId}/balance-status`);
  }

  getSellPlan(leagueId: string): Observable<SellPlan> {
    return this.http.get<SellPlan>(`${this.base}/api/leagues/${leagueId}/sell-plan`);
  }

  toggleSellLock(leagueId: string, playerId: string): Observable<{ locked: boolean }> {
    return this.http.post<{ locked: boolean }>(`${this.base}/api/leagues/${leagueId}/sell-plan/lock/${playerId}`, {});
  }

  getTransferBalance(leagueId: string): Observable<TransferBalance> {
    return this.http.get<TransferBalance>(`${this.base}/api/leagues/${leagueId}/transfer-balance`);
  }

  getSquadForecast(leagueId: string): Observable<SquadForecast> {
    return this.http.get<SquadForecast>(`${this.base}/api/leagues/${leagueId}/squad-forecast`);
  }

  getFinanceCheck(leagueId: string): Observable<FinanceCheck> {
    return this.http.get<FinanceCheck>(`${this.base}/api/leagues/${leagueId}/finance-check`);
  }

  getSimulator(leagueId: string): Observable<SimulatorData> {
    return this.http.get<SimulatorData>(`${this.base}/api/leagues/${leagueId}/simulator`);
  }

  getMarketReport(leagueId: string, matchday?: number): Observable<MarketReport> {
    const params: Record<string, string> = {};
    if (matchday) {
      params['matchday'] = String(matchday);
    }
    return this.http.get<MarketReport>(`${this.base}/api/leagues/${leagueId}/market-report`, { params });
  }

  getMatchday(leagueId: string, matchday?: number): Observable<MatchdayOverview> {
    const params: Record<string, string> = {};
    if (matchday) {
      params['matchday'] = String(matchday);
    }
    return this.http.get<MatchdayOverview>(`${this.base}/api/leagues/${leagueId}/matchday`, { params });
  }

  getLeagueOverview(leagueId: string): Observable<LeagueOverview> {
    return this.http.get<LeagueOverview>(`${this.base}/api/leagues/${leagueId}/league-overview`);
  }

  getFairValueRadar(leagueId: string): Observable<FairValueRadar> {
    return this.http.get<FairValueRadar>(`${this.base}/api/leagues/${leagueId}/fair-value-radar`);
  }

  getLineupOptimizer(leagueId: string): Observable<LineupOptimizerResult> {
    return this.http.get<LineupOptimizerResult>(`${this.base}/api/leagues/${leagueId}/lineup-optimizer`);
  }

  getFairValueComparison(leagueId: string): Observable<FairValueComparisonEntry[]> {
    return this.http.get<FairValueComparisonEntry[]>(`${this.base}/api/leagues/${leagueId}/fair-value-comparison`);
  }

  getMarkings(leagueId: string): Observable<PlayerMarking[]> {
    return this.http.get<PlayerMarking[]>(`${this.base}/api/leagues/${leagueId}/markings`);
  }

  setMarking(leagueId: string, playerId: string, request: SetMarkingRequest): Observable<void> {
    return this.http.put<void>(`${this.base}/api/leagues/${leagueId}/markings/${playerId}`, request);
  }

  deleteMarking(leagueId: string, playerId: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/api/leagues/${leagueId}/markings/${playerId}`);
  }

  getSquad(leagueId: string, managerId?: string): Observable<Player[]> {
    const query = managerId ? `?managerId=${managerId}` : '';
    return this.http.get<Player[]>(`${this.base}/api/leagues/${leagueId}/squad${query}`);
  }

  getPlayerDetail(playerId: string): Observable<PlayerDetail> {
    return this.http.get<PlayerDetail>(`${this.base}/api/players/${playerId}`);
  }

  searchPlayers(query: string): Observable<PlayerSearchResult[]> {
    return this.http.get<PlayerSearchResult[]>(`${this.base}/api/players/search?q=${encodeURIComponent(query)}`);
  }

  getPlayerComparables(playerId: string): Observable<PlayerComparables> {
    return this.http.get<PlayerComparables>(`${this.base}/api/players/${playerId}/comparables`);
  }

  /** Gespeicherte Prognosen gegen die echten Punkte; ohne Spieltag der neueste. */
  getForecastReview(leagueId: string, matchday?: number): Observable<ForecastReview> {
    const query = matchday ? `?matchday=${matchday}` : '';
    return this.http.get<ForecastReview>(`${this.base}/api/leagues/${leagueId}/forecast-review${query}`);
  }

  getValueRanking(position?: number): Observable<ValueRankingEntry[]> {
    const query = position ? `?position=${position}` : '';
    return this.http.get<ValueRankingEntry[]>(`${this.base}/api/players/value-ranking${query}`);
  }

  getMarketValueHistory(playerId: string): Observable<MarketValueHistoryPoint[]> {
    return this.http.get<MarketValueHistoryPoint[]>(`${this.base}/api/players/${playerId}/market-value-history`);
  }

  getSellAlerts(leagueId: string, includeAcknowledged = false): Observable<SellAlert[]> {
    return this.http.get<SellAlert[]>(`${this.base}/api/sell-alerts`, {
      params: { leagueId, includeAcknowledged },
    });
  }

  acknowledgeSellAlert(id: number): Observable<void> {
    return this.http.post<void>(`${this.base}/api/sell-alerts/${id}/acknowledge`, {});
  }

  /** Auch Angebote ohne Ablauf (von Managern); ohne `openEnded` lässt der Server sie für ältere Apps weg. */
  getMarketScan(leagueId: string): Observable<MarketScanEntry[]> {
    return this.http.get<MarketScanEntry[]>(`${this.base}/api/leagues/${leagueId}/market-scan?openEnded=true`);
  }

  getManagerStats(leagueId: string): Observable<ManagerStat[]> {
    return this.http.get<ManagerStat[]>(`${this.base}/api/leagues/${leagueId}/manager-stats`);
  }

  getTransfers(leagueId: string): Observable<LeagueTransfer[]> {
    return this.http.get<LeagueTransfer[]>(`${this.base}/api/leagues/${leagueId}/transfers`);
  }

  getLiveMatches(leagueId: string): Observable<LiveMatchday> {
    return this.http.get<LiveMatchday>(`${this.base}/api/leagues/${leagueId}/live-matches`);
  }

  getLiveTeamPoints(leagueId: string, matchId: string, teamId: string): Observable<LiveTeamPoints> {
    return this.http.get<LiveTeamPoints>(`${this.base}/api/leagues/${leagueId}/live-matches/${matchId}/teams/${teamId}`);
  }

  getLivePlayerTimeline(leagueId: string, matchId: string, playerId: string): Observable<LivePlayerTimeline> {
    return this.http.get<LivePlayerTimeline>(
      `${this.base}/api/leagues/${leagueId}/live-matches/${matchId}/players/${playerId}/timeline`,
    );
  }

  getLiveManagers(leagueId: string): Observable<LiveManagerStandings> {
    return this.http.get<LiveManagerStandings>(`${this.base}/api/leagues/${leagueId}/live-managers`);
  }

  getLiveManager(leagueId: string, managerId: string): Observable<LiveManagerDetail> {
    return this.http.get<LiveManagerDetail>(`${this.base}/api/leagues/${leagueId}/live-managers/${managerId}`);
  }

  /** Beste Elf der ganzen Bundesliga für diese Formation; ohne `budget` ohne Grenze. */
  getDreamTeam(leagueId: string, formation: string, budget: number | null): Observable<DreamTeam> {
    const params: Record<string, string | number> = { formation };
    if (budget !== null) {
      params['budget'] = Math.round(budget);
    }
    return this.http.get<DreamTeam>(`${this.base}/api/leagues/${leagueId}/dreamteam`, { params });
  }

  getDreamTeamCandidates(leagueId: string, position: number): Observable<DreamTeamPlayer[]> {
    return this.http.get<DreamTeamPlayer[]>(`${this.base}/api/leagues/${leagueId}/dreamteam/candidates`, {
      params: { position, limit: 200 },
    });
  }

  getDreamTeamOwnSquad(leagueId: string, formation: string): Observable<OwnSquadLineup> {
    return this.http.get<OwnSquadLineup>(`${this.base}/api/leagues/${leagueId}/dreamteam/own-squad`, { params: { formation } });
  }

  /** null, wenn kein Plan gespeichert ist. */
  getDreamTeamPlan(leagueId: string): Observable<DreamTeamPlan | null> {
    return this.http.get<DreamTeamPlan | null>(`${this.base}/api/leagues/${leagueId}/dreamteam/plan`);
  }

  saveDreamTeamPlan(leagueId: string, plan: DreamTeamPlanSave): Observable<unknown> {
    return this.http.put(`${this.base}/api/leagues/${leagueId}/dreamteam/plan`, plan);
  }

  deleteDreamTeamPlan(leagueId: string): Observable<unknown> {
    return this.http.delete(`${this.base}/api/leagues/${leagueId}/dreamteam/plan`);
  }

  getNews(onlySquad: boolean): Observable<NewsItem[]> {
    return this.http.get<NewsItem[]>(`${this.base}/api/news`, { params: { onlySquad } });
  }

  getPushPublicKey(): Observable<{ publicKey: string | null }> {
    return this.http.get<{ publicKey: string | null }>(`${this.base}/api/push/public-key`);
  }

  savePushSubscription(request: PushSubscriptionRequest): Observable<PushSettings> {
    return this.http.put<PushSettings>(`${this.base}/api/push/subscription`, request);
  }

  deletePushSubscription(endpoint: string): Observable<void> {
    return this.http.post<void>(`${this.base}/api/push/unsubscribe`, { endpoint });
  }

  sendPushTest(endpoint: string): Observable<{ delivered: boolean }> {
    return this.http.post<{ delivered: boolean }>(`${this.base}/api/push/test`, { endpoint });
  }
}
