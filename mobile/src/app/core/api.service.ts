import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  League,
  LeagueOverview,
  LeagueTransfer,
  LiveManagerStandings,
  ManagerDetails,
  MarketScanEntry,
  MatchdayOverview,
  NewsItem,
  Player,
  PlayerDetail,
  PlayerLeagueDetails,
  PushSettings,
  PushSubscriptionRequest,
} from './models';
import { SettingsService } from './settings.service';

/**
 * Zugriff auf die Kickbase-Assistant-Api. Auf dem Handy laufen die Anfragen über CapacitorHttp
 * (siehe capacitor.config.ts), deshalb braucht der Server keine CORS-Freigabe.
 */
@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);
  private readonly settings = inject(SettingsService);

  private url(path: string, base = this.settings.serverUrl()): string {
    if (!base) {
      throw new Error('Keine Serveradresse eingerichtet.');
    }
    return `${base}/api/${path}`;
  }

  getLeagues(): Observable<League[]> {
    return this.http.get<League[]>(this.url('leagues'));
  }

  getNews(onlySquad: boolean): Observable<NewsItem[]> {
    return this.http.get<NewsItem[]>(this.url('news'), { params: { onlySquad } });
  }

  getTransfers(leagueId: string): Observable<LeagueTransfer[]> {
    return this.http.get<LeagueTransfer[]>(this.url(`leagues/${leagueId}/transfers`));
  }

  getMarketScan(leagueId: string): Observable<MarketScanEntry[]> {
    return this.http.get<MarketScanEntry[]>(this.url(`leagues/${leagueId}/market-scan`));
  }

  getSquad(leagueId: string, managerId?: string): Observable<Player[]> {
    const params: Record<string, string> = managerId ? { managerId } : {};
    return this.http.get<Player[]>(this.url(`leagues/${leagueId}/squad`), { params });
  }

  getPlayer(playerId: string): Observable<PlayerDetail> {
    return this.http.get<PlayerDetail>(this.url(`players/${playerId}`));
  }

  getPlayerDetails(leagueId: string, playerId: string): Observable<PlayerLeagueDetails> {
    return this.http.get<PlayerLeagueDetails>(this.url(`leagues/${leagueId}/players/${playerId}/details`));
  }

  getManagerDetails(leagueId: string, managerId: string): Observable<ManagerDetails> {
    return this.http.get<ManagerDetails>(this.url(`leagues/${leagueId}/managers/${managerId}/details`));
  }

  getLiveManagers(leagueId: string): Observable<LiveManagerStandings> {
    return this.http.get<LiveManagerStandings>(this.url(`leagues/${leagueId}/live-managers`));
  }

  getLeagueOverview(leagueId: string): Observable<LeagueOverview> {
    return this.http.get<LeagueOverview>(this.url(`leagues/${leagueId}/league-overview`));
  }

  getMatchday(leagueId: string, matchday?: number): Observable<MatchdayOverview> {
    const params: Record<string, string> = matchday ? { matchday: String(matchday) } : {};
    return this.http.get<MatchdayOverview>(this.url(`leagues/${leagueId}/matchday`), { params });
  }

  savePushSubscription(request: PushSubscriptionRequest): Observable<PushSettings> {
    return this.http.put<PushSettings>(this.url('push/subscription'), request);
  }

  deletePushSubscription(endpoint: string): Observable<void> {
    return this.http.post<void>(this.url('push/unsubscribe'), { endpoint });
  }

  sendPushTest(endpoint: string): Observable<{ delivered: boolean }> {
    return this.http.post<{ delivered: boolean }>(this.url('push/test'), { endpoint });
  }
}
