import { Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import type { RefresherCustomEvent } from '@ionic/angular';
import {
  IonContent,
  IonItem,
  IonLabel,
  IonList,
  IonRefresher,
  IonRefresherContent,
  IonSearchbar,
  IonSegment,
  IonSegmentButton,
  IonSelect,
  IonSelectOption,
  IonSpinner,
} from '@ionic/angular';

import { ApiService } from '../core/api.service';
import { POSITION_LABELS, money, remaining, signedMoney, trendClass } from '../core/format';
import { leagueResource } from '../core/league-resource';
import { detailLinks } from '../core/links';
import type { MarketScanEntry } from '../core/models';

type SortKey = 'score' | 'expires' | 'price' | 'trend' | 'trend14';

/**
 * Tab 3: Transfermarkt mit Suche, Positionsfilter und Sortierung; ein Spieler öffnet seine
 * Detailseite (dort wird geboten). Oben geht es zu den vorgemerkten Geboten.
 */
@Component({
  selector: 'app-market',
  template: `
    <ion-content>
      <ion-refresher slot="fixed" (ionRefresh)="refresh($event)">
        <ion-refresher-content></ion-refresher-content>
      </ion-refresher>

      <ion-list class="prepared">
        <ion-item [routerLink]="['/tabs', 'markt', 'gebote']" detail="true">
          <ion-label>
            <h3>Vorgemerkte Gebote</h3>
            <p>Gebote sammeln, Kontostand prüfen und gesammelt abschicken</p>
          </ion-label>
        </ion-item>
        <ion-item [routerLink]="['/tabs', 'markt', 'dreamteam']" detail="true">
          <ion-label>
            <h3>Dreamteam</h3>
            <p>Beste Elf aus der ganzen Bundesliga planen, mit Budget</p>
          </ion-label>
        </ion-item>
      </ion-list>

      <ion-searchbar
        placeholder="Spieler oder Verein"
        [debounce]="150"
        (ionInput)="query.set($event.detail.value ?? '')"
      ></ion-searchbar>

      <div class="filters">
        <ion-segment [value]="position()" (ionChange)="position.set(+($event.detail.value ?? 0))">
          <ion-segment-button [value]="0"><ion-label>Alle</ion-label></ion-segment-button>
          @for (p of positions; track p) {
            <ion-segment-button [value]="p"><ion-label>{{ labels[p] }}</ion-label></ion-segment-button>
          }
        </ion-segment>
        <ion-select
          interface="popover"
          aria-label="Sortierung"
          [value]="sort()"
          (ionChange)="sort.set($event.detail.value)"
        >
          <ion-select-option value="score">Empfehlung</ion-select-option>
          <ion-select-option value="expires">Läuft ab</ion-select-option>
          <ion-select-option value="price">Preis</ion-select-option>
          <ion-select-option value="trend">MW seit gestern</ion-select-option>
          <ion-select-option value="trend14">MW 14 Tage</ion-select-option>
        </ion-select>
      </div>

      @if (market.loading()) {
        <div class="state"><ion-spinner name="crescent"></ion-spinner></div>
      } @else if (market.error()) {
        <div class="state">{{ market.error() }}</div>
      } @else if (entries().length === 0) {
        <div class="state">Keine Spieler gefunden.</div>
      } @else {
        <ion-list>
          @for (e of entries(); track e.playerId) {
            <ion-item [routerLink]="links.player(e.playerId)" [queryParams]="{ name: e.playerName }" detail="false">
              <div slot="start" class="score" [style.--score]="e.overallScore">
                {{ e.overallScore.toFixed(0) }}
              </div>
              <ion-label>
                <h3>{{ e.playerName }}</h3>
                <p>
                  <span class="pill">{{ labels[e.position] ?? '–' }}</span>
                  {{ e.teamName ?? '–' }}
                  @if (e.ownerManagerName) {
                    · von {{ e.ownerManagerName }}
                  }
                </p>
                <p class="sub">
                  ⏱ {{ left(e.expiresAt) }}
                  @if (e.offerCount > 0) {
                    · {{ e.offerCount }} {{ e.offerCount === 1 ? 'Gebot' : 'Gebote' }}
                  }
                </p>
              </ion-label>
              <div slot="end" class="price">
                <div class="num">{{ money(e.price) }}</div>
                <div class="num small" [class]="trend(e.dayChangeAbs)" title="Marktwert seit gestern">
                  {{ e.dayChangeAbs === null ? '–' : signed(e.dayChangeAbs) }}
                </div>
                <div class="num small two-weeks" [class]="trend(e.marketValueChangeAbs)" title="Marktwert über 14 Tage">
                  14 T. {{ e.marketValueChangeAbs === null ? 'neu' : signed(e.marketValueChangeAbs) }}
                </div>
              </div>
            </ion-item>
          }
        </ion-list>
      }
    </ion-content>
  `,
  styles: `
    .prepared {
      margin: 8px 0 0;
    }
    .filters {
      padding: 0 12px 4px;
    }
    ion-segment-button {
      min-width: 0;
    }
    ion-select {
      width: fit-content;
      margin-left: auto;
      font-size: 14px;
    }
    .score {
      display: grid;
      place-items: center;
      width: 40px;
      height: 40px;
      border-radius: 10px;
      background: color-mix(in srgb, var(--ion-color-success) calc(var(--score) * 1%), var(--ion-color-danger));
      color: #fff;
      font-weight: 800;
    }
    h3 {
      font-weight: 600 !important;
    }
    .sub {
      font-size: 12px !important;
    }
    .price {
      text-align: right;
      font-weight: 600;
    }
    .small {
      font-size: 12px;
      font-weight: 500;
    }
    .two-weeks {
      font-size: 11px;
      opacity: 0.75;
    }
  `,
  imports: [
    IonContent,
    IonRefresher,
    IonRefresherContent,
    IonSearchbar,
    IonSegment,
    IonSegmentButton,
    IonSelect,
    IonSelectOption,
    IonLabel,
    IonList,
    IonItem,
    IonSpinner,
    RouterLink,
  ],
})
export class MarketPage {
  private readonly api = inject(ApiService);
  protected readonly links = detailLinks();

  protected readonly market = leagueResource(
    (leagueId) => this.api.getMarketScan(leagueId),
    'Transfermarkt konnte nicht geladen werden.',
  );

  protected readonly query = signal('');
  protected readonly position = signal(0);
  protected readonly sort = signal<SortKey>('score');

  protected readonly entries = computed(() => {
    const query = this.query().trim().toLowerCase();
    const position = this.position();
    const list = (this.market.value() ?? []).filter(
      (e) =>
        (position === 0 || e.position === position) &&
        (!query || e.playerName.toLowerCase().includes(query) || (e.teamName ?? '').toLowerCase().includes(query)),
    );
    return list.sort(comparer(this.sort()));
  });

  protected readonly positions = [1, 2, 3, 4];
  protected readonly labels = POSITION_LABELS;
  protected readonly money = money;
  protected readonly signed = signedMoney;
  protected readonly trend = trendClass;
  protected readonly left = remaining;

  protected async refresh(event: RefresherCustomEvent): Promise<void> {
    await this.market.reload();
    await event.target.complete();
  }
}

function comparer(sort: SortKey): (a: MarketScanEntry, b: MarketScanEntry) => number {
  switch (sort) {
    case 'expires':
      // Angebote anderer Manager laufen deutlich länger als die von Kickbase und verdecken sonst
      // die bald endenden Spieler - sie kommen deshalb immer ans Ende.
      return (a, b) =>
        Number(!!a.ownerManagerName) - Number(!!b.ownerManagerName) || a.expiresAt.localeCompare(b.expiresAt);
    case 'price':
      return (a, b) => b.price - a.price;
    case 'trend':
      return (a, b) => (b.dayChangeAbs ?? -1e12) - (a.dayChangeAbs ?? -1e12);
    case 'trend14':
      return (a, b) => (b.marketValueChangeAbs ?? -1e12) - (a.marketValueChangeAbs ?? -1e12);
    default:
      return (a, b) => b.overallScore - a.overallScore;
  }
}
