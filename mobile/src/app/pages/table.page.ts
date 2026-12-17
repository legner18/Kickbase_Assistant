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
              <span slot="start" class="rank num">{{ m.seasonRank }}</span>
              <ion-label>
                <h3>{{ m.managerName }}</h3>
                <p>
                  Teamwert {{ money(m.teamValue) }} · {{ m.squadSize }} Spieler
                  @if (m.averageMatchdayPoints !== null) {
                    · Ø {{ m.averageMatchdayPoints.toFixed(0) }}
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
      width: 24px;
      color: var(--ion-color-medium);
      font-weight: 700;
      text-align: center;
    }
    h3 {
      font-weight: 600 !important;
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

  protected async refresh(event: RefresherCustomEvent): Promise<void> {
    await this.overview.reload();
    await event.target.complete();
  }
}
