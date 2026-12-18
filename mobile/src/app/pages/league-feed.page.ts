import { Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import {
  IonContent,
  IonItem,
  IonLabel,
  IonList,
  IonRefresher,
  IonRefresherContent,
  IonSpinner,
  RefresherCustomEvent,
} from '@ionic/angular';
import { ApiService } from '../core/api.service';
import { money, relativeTime, signedMoney, trendClass } from '../core/format';
import { leagueResource } from '../core/league-resource';
import { LeagueService } from '../core/league.service';
import { detailLinks } from '../core/links';
import { LeagueTransfer } from '../core/models';
import { PlayerAvatarComponent } from './player-avatar.component';

interface DayGroup {
  label: string;
  transfers: LeagueTransfer[];
}

/** Tab 2: Was in der Liga passiert ist, wer wen gekauft und verkauft hat, nach Tagen gruppiert. */
@Component({
  selector: 'app-league-feed',
  template: `
    <ion-content>
      <ion-refresher slot="fixed" (ionRefresh)="refresh($event)">
        <ion-refresher-content></ion-refresher-content>
      </ion-refresher>

      @if (feed.loading()) {
        <div class="state"><ion-spinner name="crescent"></ion-spinner></div>
      } @else if (feed.error()) {
        <div class="state">{{ feed.error() }}</div>
      } @else if (groups().length === 0) {
        <div class="state">Noch keine Transfers in dieser Liga.</div>
      } @else {
        @for (group of groups(); track group.label) {
          <div class="section-title">{{ group.label }}</div>
          <ion-list>
            @for (t of group.transfers; track t.id) {
              <ion-item
                [class.me]="t.managerId === ownId()"
                [routerLink]="links.player(t.playerId)"
                [queryParams]="{ name: t.playerName }"
                detail="false"
              >
                <app-player-avatar slot="start" [playerId]="t.playerId" [name]="t.playerName" />
                <ion-label class="ion-text-nowrap">
                  <h3>{{ t.playerName }}</h3>
                  <p>
                    <span class="badge" [class.buy]="t.type === 'Buy'">
                      {{ t.type === 'Buy' ? 'Kauf' : 'Verkauf' }}
                    </span>
                    <strong>{{ t.managerName }}</strong>
                    @if (t.type === 'Buy') {
                      kauft {{ t.otherManagerName ? 'von ' + t.otherManagerName : 'vom Markt' }}
                    } @else {
                      verkauft {{ t.otherManagerName ? 'an ' + t.otherManagerName : 'an Kickbase' }}
                    }
                    · {{ time(t.occurredAt) }}
                  </p>
                </ion-label>
                <div slot="end" class="price">
                  <div class="num mv">{{ money(t.price) }}</div>
                  @if (t.overpayPercent !== null) {
                    <div class="num small" [class]="trend(-t.overpayPercent)">
                      {{ t.overpayPercent > 0 ? '+' : '' }}{{ t.overpayPercent.toFixed(0) }} % MW
                    </div>
                  } @else if (t.marketValueAtTransfer) {
                    <div class="num small" [class]="trend(t.price - t.marketValueAtTransfer)">
                      {{ signed(t.price - t.marketValueAtTransfer) }}
                    </div>
                  }
                </div>
              </ion-item>
            }
          </ion-list>
        }
      }
    </ion-content>
  `,
  styles: `
    .badge {
      display: inline-block;
      margin-right: 2px;
      padding: 0 6px;
      border-radius: 5px;
      background: rgba(239, 68, 68, 0.15);
      color: var(--ion-color-danger);
      font-size: 11px;
      font-weight: 700;
      line-height: 17px;
    }
    .badge.buy {
      background: rgba(34, 197, 94, 0.15);
      color: var(--ion-color-success);
    }
    h3 {
      font-weight: 600 !important;
    }
    p {
      white-space: normal;
    }
    .price {
      text-align: right;
      font-weight: 600;
    }
    .mv {
      font-size: 15px;
      font-weight: 700;
    }
    .small {
      font-size: 12px;
      font-weight: 500;
    }
  `,
  imports: [
    IonContent,
    IonRefresher,
    IonRefresherContent,
    IonList,
    IonItem,
    IonLabel,
    IonSpinner,
    RouterLink,
    PlayerAvatarComponent,
  ],
})
export class LeagueFeedPage {
  private readonly api = inject(ApiService);
  private readonly leagues = inject(LeagueService);
  protected readonly links = detailLinks();

  protected readonly feed = leagueResource(
    (leagueId) => this.api.getTransfers(leagueId),
    'Liga-News konnten nicht geladen werden.',
  );

  /** Eigene Transfers werden hervorgehoben (wie die eigene Zeile in der Tabelle). */
  protected readonly ownId = computed(() => this.leagues.selected()?.ownUserId ?? null);

  protected readonly groups = computed<DayGroup[]>(() => {
    const transfers = [...(this.feed.value() ?? [])].sort((a, b) => b.occurredAt.localeCompare(a.occurredAt));
    const groups: DayGroup[] = [];
    for (const transfer of transfers.slice(0, 200)) {
      const label = dayLabel(transfer.occurredAt);
      const group = groups.at(-1);
      if (group?.label === label) {
        group.transfers.push(transfer);
      } else {
        groups.push({ label, transfers: [transfer] });
      }
    }
    return groups;
  });

  protected readonly money = money;
  protected readonly signed = signedMoney;
  protected readonly trend = trendClass;
  protected readonly time = relativeTime;

  protected async refresh(event: RefresherCustomEvent): Promise<void> {
    await this.feed.reload();
    await event.target.complete();
  }
}

function dayLabel(iso: string): string {
  const date = new Date(iso);
  const today = new Date();
  const yesterday = new Date(today);
  yesterday.setDate(today.getDate() - 1);
  if (date.toDateString() === today.toDateString()) {
    return 'Heute';
  }
  if (date.toDateString() === yesterday.toDateString()) {
    return 'Gestern';
  }
  return date.toLocaleDateString('de-DE', { weekday: 'long', day: '2-digit', month: '2-digit' });
}
