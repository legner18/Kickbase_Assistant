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
import { money, signedMoney, trendClass } from '../core/format';
import { leagueResource } from '../core/league-resource';

/** Tab 6: Tabelle mit Gesamtpunkten, Teamwert und Marktwert-Änderung seit dem letzten Update. */
@Component({
  selector: 'app-table',
  template: `
    <ion-content>
      <ion-refresher slot="fixed" (ionRefresh)="refresh($event)">
        <ion-refresher-content></ion-refresher-content>
      </ion-refresher>

      @if (overview.loading()) {
        <div class="state"><ion-spinner name="crescent"></ion-spinner></div>
      } @else if (overview.error()) {
        <div class="state">{{ overview.error() }}</div>
      } @else {
        <div class="section-title">Gesamtwertung</div>
        <ion-list>
          @for (m of managers(); track m.managerId) {
            <ion-item
              [class.me]="m.isMe"
              [routerLink]="['manager', m.managerId]"
              [queryParams]="{ name: m.managerName }"
            >
              <span slot="start" class="rank num" [class]="medal(m.seasonRank)">{{ m.seasonRank }}</span>
              <ion-label class="ion-text-nowrap">
                <h3>{{ m.managerName }}</h3>
                <p>
                  Teamwert&nbsp;{{ money(m.teamValue) }} · {{ m.squadSize }}&nbsp;Spieler
                  @if (m.averageMatchdayPoints !== null) {
                    · Ø&nbsp;{{ m.averageMatchdayPoints.toFixed(0) }}
                  }
                </p>
              </ion-label>
              <div slot="end" class="points">
                <div class="num total">{{ m.seasonPoints }}</div>
                <div class="num small" [class]="trend(m.marketValueChangeToday)">
                  {{ signed(m.marketValueChangeToday) }}
                </div>
              </div>
            </ion-item>
          }
        </ion-list>
      }
    </ion-content>
  `,
  styles: `
    .rank {
      display: grid;
      place-items: center;
      width: 34px;
      height: 34px;
      border-radius: 50%;
      background: rgba(255, 255, 255, 0.07);
      color: var(--ion-color-medium-tint);
      font-size: 14px;
      font-weight: 800;
    }
    .r1 {
      background: linear-gradient(145deg, #fde68a, #d4a017);
      color: #3b2a00;
    }
    .r2 {
      background: linear-gradient(145deg, #f1f5f9, #94a3b8);
      color: #1e293b;
    }
    .r3 {
      background: linear-gradient(145deg, #fbc79a, #b4632a);
      color: #3a1a05;
    }
    h3 {
      font-weight: 600 !important;
    }
    p {
      white-space: normal;
    }
    .points {
      text-align: right;
    }
    .total {
      font-size: 18px;
      font-weight: 800;
    }
    .small {
      font-size: 12px;
    }
  `,
  imports: [IonContent, IonRefresher, IonRefresherContent, IonList, IonItem, IonLabel, IonSpinner, RouterLink],
})
export class TablePage {
  private readonly api = inject(ApiService);

  protected readonly overview = leagueResource(
    (leagueId) => this.api.getLeagueOverview(leagueId),
    'Tabelle konnte nicht geladen werden.',
  );

  protected readonly managers = computed(() =>
    [...(this.overview.value()?.managers ?? [])].sort((a, b) => a.seasonRank - b.seasonRank),
  );

  protected readonly money = money;
  protected readonly signed = signedMoney;
  protected readonly trend = trendClass;

  /** Gold, Silber und Bronze für die ersten drei. */
  protected medal(rank: number): string {
    return rank >= 1 && rank <= 3 ? `r${rank}` : '';
  }

  protected async refresh(event: RefresherCustomEvent): Promise<void> {
    await this.overview.reload();
    await event.target.complete();
  }
}
