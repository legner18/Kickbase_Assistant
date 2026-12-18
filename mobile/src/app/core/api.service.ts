import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  Lineup,
  MarketPlayerState,
  PreparedBidSendResult,
  PreparedBids,
  League,
  LeagueOverview,
  LeagueTransfer,
  LiveManagerStandings,
  ManagerDetails,
  MarketScanEntry,
  MatchdayOverview,
  MySale,
  NewsItem,
  Player,
  PlayerDetail,
  PlayerLeagueDetails,
  PushSettings,
  PushSubscriptionRequest,
} from './models';
import type { PlayerFixture, TeamInfo } from './models';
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

  /** Auch Angebote ohne Ablauf (von Managern): Ohne `openEnded` lässt der Server sie weg, ältere Apps kennen das nicht. */
  getMarketScan(leagueId: string): Observable<MarketScanEntry[]> {
    const params = { openEnded: true };
    return this.http.get<MarketScanEntry[]>(this.url(`leagues/${leagueId}/market-scan`), { params });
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

  // --- Phase 4: Aktionen (docs/phase4-schnittstelle.md). Jede Aktion erst nach Bestätigung aufrufen.

  getMySales(leagueId: string): Observable<MySale[]> {
    return this.http.get<MySale[]>(this.url(`leagues/${leagueId}/my-sales`));
  }

  getMarketState(leagueId: string, playerId: string): Observable<MarketPlayerState> {
    return this.http.get<MarketPlayerState>(this.url(`leagues/${leagueId}/market/${playerId}/state`));
  }

  placeOffer(leagueId: string, playerId: string, price: number): Observable<MarketPlayerState> {
    return this.http.post<MarketPlayerState>(this.url(`leagues/${leagueId}/market/${playerId}/offer`), { price });
  }

  withdrawOffer(leagueId: string, playerId: string): Observable<MarketPlayerState> {
    return this.http.delete<MarketPlayerState>(this.url(`leagues/${leagueId}/market/${playerId}/offer`));
  }

  listPlayer(leagueId: string, playerId: string, price: number): Observable<MarketPlayerState> {
    return this.http.post<MarketPlayerState>(this.url(`leagues/${leagueId}/market/${playerId}/listing`), { price });
  }

  removeListing(leagueId: string, playerId: string): Observable<MarketPlayerState> {
    return this.http.delete<MarketPlayerState>(this.url(`leagues/${leagueId}/market/${playerId}/listing`));
  }

  acceptOffer(leagueId: string, playerId: string, offerId: string): Observable<MarketPlayerState> {
    return this.http.post<MarketPlayerState>(
      this.url(`leagues/${leagueId}/market/${playerId}/offers/${offerId}/accept`),
      {},
    );
  }

  declineOffer(leagueId: string, playerId: string, offerId: string): Observable<MarketPlayerState> {
    return this.http.post<MarketPlayerState>(
      this.url(`leagues/${leagueId}/market/${playerId}/offers/${offerId}/decline`),
      {},
    );
  }

  /** Sofort an Kickbase. `marketValue` ist der bestätigte Betrag; hat er sich geändert, lehnt der Server ab. */
  sellToKickbase(leagueId: string, playerId: string, marketValue: number): Observable<MarketPlayerState> {
    return this.http.post<MarketPlayerState>(this.url(`leagues/${leagueId}/market/${playerId}/sell`), {
      price: marketValue,
    });
  }

  getPreparedBids(leagueId: string): Observable<PreparedBids> {
    return this.http.get<PreparedBids>(this.url(`leagues/${leagueId}/prepared-bids`));
  }

  savePreparedBid(leagueId: string, playerId: string, price: number): Observable<PreparedBids> {
    return this.http.post<PreparedBids>(this.url(`leagues/${leagueId}/prepared-bids`), { playerId, price });
  }

  updatePreparedBid(leagueId: string, id: number, price: number): Observable<PreparedBids> {
    return this.http.put<PreparedBids>(this.url(`leagues/${leagueId}/prepared-bids/${id}`), { price });
  }

  deletePreparedBid(leagueId: string, id: number): Observable<PreparedBids> {
    return this.http.delete<PreparedBids>(this.url(`leagues/${leagueId}/prepared-bids/${id}`));
  }

  /** Schickt die genannten (oder ohne ids alle noch vorbereiteten) Gebote nacheinander ab. */
  sendPreparedBids(
    leagueId: string,
    ids?: number[],
  ): Observable<{ results: PreparedBidSendResult[]; bids: PreparedBids }> {
    return this.http.post<{ results: PreparedBidSendResult[]; bids: PreparedBids }>(
      this.url(`leagues/${leagueId}/prepared-bids/send`),
      { ids: ids ?? null },
    );
  }

  getLineup(leagueId: string): Observable<Lineup> {
    return this.http.get<Lineup>(this.url(`leagues/${leagueId}/lineup`));
  }

  saveLineup(leagueId: string, formation: string, playerIds: string[]): Observable<Lineup> {
    return this.http.put<Lineup>(this.url(`leagues/${leagueId}/lineup`), { formation, playerIds });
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

  getPlayerFixtures(playerId: string): Observable<PlayerFixture[]> {
    return this.http.get<PlayerFixture[]>(this.url(`players/${playerId}/fixtures`));
  }

  getTeams(): Observable<TeamInfo[]> {
    return this.http.get<TeamInfo[]>(this.url('teams'));
  }
}
