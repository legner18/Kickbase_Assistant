import { Component, OnDestroy, computed, inject } from '@angular/core';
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
  ViewDidEnter,
  ViewDidLeave,
} from '@ionic/angular';
import { ApiService } from '../core/api.service';
import { detailLinks } from '../core/links';
import { relativeTime } from '../core/format';
import { leagueResource } from '../core/league-resource';

/** Alle so viele Sekunden neu laden, solange der Tab offen ist. */
const REFRESH_SECONDS = 30;

/** Tab 5: Live-Punkte des Spieltags, Gesamtpunkte immer aktuell. */
@Component({
  selector: 'app-live',
  template: `
    <ion-content>
      <ion-refresher slot="fixed" (ionRefresh)="refresh($event)">
        <ion-refresher-content></ion-refresher-content>
      </ion-refresher>

      @if (live.loading()) {
        <div class="state"><ion-spinner name="crescent"></ion-spinner></div>
      } @else if (live.error()) {
        <div class="state">{{ live.error() }}</div>
      } @else if (live.value(); as standings) {
        <div class="head">
          <span>{{ standings.matchday ? standings.matchday + '. Spieltag' : 'Spieltag' }}</span>
          @if (standings.updatedAt) {
            <span class="updated">aktualisiert {{ time(standings.updatedAt) }}</span>
          }
        </div>
        <div class="columns">
          <span>Manager</span>
          <span>Spieltag</span>
          <span>Gesamt</span>
        </div>
        <ion-list>
          @for (m of managers(); track m.managerId) {
            <ion-item
              [class.me]="m.isMe"
              [routerLink]="links.manager(m.managerId)"
              [queryParams]="{ name: m.managerName }"
              detail="false"
            >
              <span slot="start" class="rank num">{{ m.matchdayRank }}</span>
              <ion-label>
                <h3>{{ m.managerName }}</h3>
                <p>
                  @if (m.liveCount > 0) {
                    <span class="dot"></span> {{ m.liveCount }} live ·
                  }
                  {{ m.startedCount }}/{{ m.lineupCount }} gespielt
                </p>
              </ion-label>
              <div slot="end" class="points">
                <div class="num md">{{ m.points }}</div>
                <div class="num total">{{ m.seasonPoints }} <span class="rank-small">#{{ m.seasonRank }}</span></div>
              </div>
            </ion-item>
          }
        </ion-list>
      }
    </ion-content>
  `,
  styles: `
    .head {
      display: flex;
      justify-content: space-between;
      align-items: baseline;
      margin: 14px 16px 4px;
      font-weight: 700;
    }
    .updated {
      color: var(--ion-color-medium);
      font-size: 12px;
      font-weight: 400;
    }
    .columns {
      display: grid;
      grid-template-columns: 1fr auto;
      grid-auto-flow: column;
      gap: 16px;
      padding: 4px 16px;
      color: var(--ion-color-medium);
      font-size: 11px;
      text-transform: uppercase;
    }
    .columns span:nth-child(3) {
      display: none;
    }
    .rank {
      width: 24px;
      color: var(--ion-color-medium);
      font-weight: 700;
      text-align: center;
    }
    h3 {
      font-weight: 600 !important;
    }
    .dot {
      display: inline-block;
      width: 7px;
      height: 7px;
      border-radius: 50%;
      background: var(--ion-color-danger);
      animation: pulse 1.4s infinite;
    }
    @keyframes pulse {
      50% {
        opacity: 0.3;
      }
    }
    .points {
      text-align: right;
    }
    .md {
      font-size: 18px;
      font-weight: 800;
    }
    .total {
      color: var(--ion-color-medium);
      font-size: 12px;
    }
    .rank-small {
      opacity: 0.7;
    }
  `,
  imports: [IonContent, IonRefresher, IonRefresherContent, IonList, IonItem, IonLabel, IonSpinner, RouterLink],
})
export class LivePage implements ViewDidEnter, ViewDidLeave, OnDestroy {
  private readonly api = inject(ApiService);
  protected readonly links = detailLinks();
  private timer?: ReturnType<typeof setInterval>;

  protected readonly live = leagueResource(
    (leagueId) => this.api.getLiveManagers(leagueId),
    'Live-Punkte konnten nicht geladen werden.',
  );

  protected readonly managers = computed(() =>
    [...(this.live.value()?.managers ?? [])].sort((a, b) => a.matchdayRank - b.matchdayRank),
  );

  protected readonly time = relativeTime;

  ionViewDidEnter(): void {
    void this.live.reload();
    this.timer = setInterval(() => void this.live.reload(), REFRESH_SECONDS * 1000);
  }

  ionViewDidLeave(): void {
    clearInterval(this.timer);
  }

  ngOnDestroy(): void {
    clearInterval(this.timer);
  }

  protected async refresh(event: RefresherCustomEvent): Promise<void> {
    await this.live.reload();
    await event.target.complete();
  }
}
