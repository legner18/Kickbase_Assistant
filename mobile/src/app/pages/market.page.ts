import { Component, computed, inject, signal, viewChild } from '@angular/core';
import { RouterLink } from '@angular/router';
import type { RefresherCustomEvent } from '@ionic/angular';
import {
  IonContent,
  IonIcon,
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
import { addIcons } from 'ionicons';
import { checkmarkOutline, pricetagsOutline, starOutline, timeOutline } from 'ionicons/icons';

import { ApiService } from '../core/api.service';
import { POSITION_LABELS, dayAndTime, money, remaining, signedMoney, trendClass } from '../core/format';
import { leagueResource } from '../core/league-resource';
import { detailLinks } from '../core/links';
import { euros } from '../core/market-actions';
import type { MarketScanEntry } from '../core/models';
import type { MarketSort } from '../core/settings.service';
import { SettingsService } from '../core/settings.service';

import { MySalesComponent } from './my-sales.component';
import { PlayerAvatarComponent } from './player-avatar.component';

type Section = 'buy' | 'bids' | 'sell';

/**
 * Tab 3: Transfermarkt, wie in der Kickbase-App in drei Abschnitten. "Kauf" hat Suche, Positionsfilter und
 * Sortierung, "Gebote" meine offenen Gebote, "Verkauf" die Gebote auf meine Spieler. Ein Spieler öffnet
 * seine Detailseite, dort wird geboten.
 */
@Component({
  selector: 'app-market',
  template: `
    <ion-content>
      <ion-refresher slot="fixed" (ionRefresh)="refresh($event)">
        <ion-refresher-content></ion-refresher-content>
      </ion-refresher>

      <ion-segment class="view" [value]="section()" (ionChange)="section.set($any($event.detail.value))">
        <ion-segment-button value="buy"><ion-label>Kauf</ion-label></ion-segment-button>
        <ion-segment-button value="bids">
          <ion-label>
            Gebote
            @if (bids().length > 0) {
              <span class="count num" title="Offene Gebote">{{ bids().length }}</span>
            }
          </ion-label>
        </ion-segment-button>
        <ion-segment-button value="sell">
          <ion-label>
            Verkauf
            @if (receivedOffers() > 0) {
              <span class="count num" title="Gebote auf deine Spieler">{{ receivedOffers() }}</span>
            }
          </ion-label>
        </ion-segment-button>
      </ion-segment>

      @if (section() === 'sell') {
        <app-my-sales />
      } @else {
        @if (section() === 'bids') {
          <ion-list class="links">
            <ion-item [routerLink]="['/tabs', 'markt', 'gebote']" detail="true" lines="none">
              <span slot="start" class="icon"><ion-icon name="pricetags-outline"></ion-icon></span>
              <ion-label>
                <h3>Vorgemerkte Gebote</h3>
                <p>Gebote sammeln, Kontostand prüfen und gesammelt abschicken</p>
              </ion-label>
            </ion-item>
          </ion-list>
          @if (bids().length > 0) {
            <div class="sum">
              {{ bids().length === 1 ? '1 offenes Gebot' : bids().length + ' offene Gebote' }} ·
              <span class="num">{{ euros(bidTotal()) }}</span>
            </div>
          }
        } @else {
          <ion-list class="links">
            <ion-item [routerLink]="['/tabs', 'markt', 'dreamteam']" detail="true" lines="none">
              <span slot="start" class="icon"><ion-icon name="star-outline"></ion-icon></span>
              <ion-label>
                <h3>Dreamteam</h3>
                <p>Beste Elf aus der ganzen Bundesliga planen, mit Budget</p>
              </ion-label>
            </ion-item>
          </ion-list>

          <ion-searchbar
            placeholder="Spieler oder Verein"
            [value]="query()"
            [debounce]="150"
            (ionInput)="query.set($event.detail.value ?? '')"
          ></ion-searchbar>

          <div class="filters">
            <ion-segment [value]="position()" (ionChange)="position.set(+($event.detail.value ?? 0))">
              <ion-segment-button [value]="0"><ion-label>Alle</ion-label></ion-segment-button>
              @for (p of positions; track p) {
                <ion-segment-button [value]="p">
                  <ion-label>{{ labels[p] }}</ion-label>
                </ion-segment-button>
              }
            </ion-segment>
            <div class="sortbar">
              @if (market.value()) {
                <span>{{ entries().length }} Spieler</span>
              }
              <ion-select
                interface="popover"
                aria-label="Sortierung"
                [value]="settings.marketSort()"
                (ionChange)="settings.setMarketSort($event.detail.value)"
              >
                <ion-select-option value="expires">Läuft ab</ion-select-option>
                <ion-select-option value="score">Empfehlung</ion-select-option>
                <ion-select-option value="points">Erwartete Punkte</ion-select-option>
                <ion-select-option value="price">Preis</ion-select-option>
                <ion-select-option value="trend">Letzte MW-Änderung</ion-select-option>
              </ion-select>
            </div>
          </div>
        }

        @if (market.loading()) {
          <div class="state"><ion-spinner name="crescent"></ion-spinner></div>
        } @else if (market.error()) {
          <div class="state">{{ market.error() }}</div>
        } @else if (entries().length === 0) {
          <div class="state">
            {{ section() === 'bids' ? 'Du hast gerade kein offenes Gebot.' : 'Keine Spieler gefunden.' }}
          </div>
        } @else {
          <ion-list>
            @for (e of entries(); track e.playerId) {
              @if (dividers().get(e.playerId); as text) {
                <div class="divider">{{ text }}</div>
              }
              <ion-item [routerLink]="links.player(e.playerId)" [queryParams]="{ name: e.playerName }" detail="false">
                <app-player-avatar
                  slot="start"
                  [playerId]="e.playerId"
                  [name]="e.playerName"
                  [position]="e.position"
                  [teamId]="e.teamId"
                  [teamName]="e.teamName"
                  [startProbability]="e.startProbability"
                />
                <ion-label class="ion-text-nowrap">
                  <div class="title">
                    <h3>{{ e.playerName }}</h3>
                    <span class="score num" [style.--score]="e.overallScore" title="Empfehlung">
                      {{ e.overallScore.toFixed(0) }}
                    </span>
                    @if (e.forecast; as forecast) {
                      <span class="points num" title="Erwartete Punkte im nächsten Spiel">
                        ≈ {{ forecast.expectedPoints.toFixed(0) }} Pkt.
                      </span>
                    }
                  </div>
                  <p>
                    <span class="pill" [class]="posClass(e.position)">{{ labels[e.position] ?? '–' }}</span>
                    {{ e.teamName ?? '–' }}
                    @if (e.ownerManagerName) {
                      · von {{ e.ownerManagerName }}
                    }
                  </p>
                  <p class="sub">
                    @if (e.expiresAt) {
                      <span class="time num" [class.soon]="endsSoon(e.expiresAt)">
                        <ion-icon name="time-outline"></ion-icon>{{ left(e.expiresAt) }}
                      </span>
                    } @else {
                      <span class="time">läuft nicht ab</span>
                    }
                    @if (e.offerCount > 0) {
                      · {{ e.offerCount }} {{ e.offerCount === 1 ? 'Gebot' : 'Gebote' }}
                    }
                  </p>
                </ion-label>
                <div slot="end" class="price">
                  <div class="num mv">{{ money(e.price) }}</div>
                  @let change = lastChange(e);
                  <div class="num small" [class]="trend(change)" title="Letzte Marktwertänderung">
                    {{ change === null ? '–' : signed(change) }}
                  </div>
                  @if (e.ownOfferPrice) {
                    <div class="num bid" title="Dein Gebot">
                      <ion-icon name="checkmark-outline"></ion-icon>{{ money(e.ownOfferPrice) }}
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
    .view {
      margin: 10px 16px 0;
      width: auto;
    }
    .view ion-segment-button {
      --padding-start: 4px;
      --padding-end: 4px;
    }
    .count {
      display: inline-block;
      min-width: 18px;
      padding: 0 5px;
      border-radius: 9px;
      background: var(--ion-color-primary);
      color: #fff;
      font-size: 11px;
      font-weight: 700;
      line-height: 18px;
    }
    .sum {
      margin: 14px 16px 4px;
      color: var(--ion-color-medium);
      font-size: 13px;
    }
    .divider {
      display: flex;
      align-items: center;
      gap: 10px;
      padding: 8px 16px;
      color: var(--ion-color-medium);
      font-size: 12px;
      font-weight: 600;
    }
    .divider::before,
    .divider::after {
      flex: 1;
      height: 1px;
      background: rgba(255, 255, 255, 0.25);
      content: '';
    }
    .links {
      margin: 10px 12px 0;
      padding: 0;
      overflow: hidden;
      border: 1px solid rgba(255, 255, 255, 0.06);
      border-radius: 14px;
    }
    .icon {
      display: grid;
      place-items: center;
      width: 36px;
      height: 36px;
      border-radius: 10px;
      background: rgba(var(--ion-color-primary-rgb), 0.16);
      color: var(--ion-color-primary-tint);
      font-size: 20px;
    }
    .filters {
      padding: 0 12px 4px;
    }
    ion-segment-button {
      min-width: 0;
    }
    .sortbar {
      display: flex;
      align-items: center;
      padding-left: 4px;
      color: var(--ion-color-medium);
      font-size: 13px;
    }
    ion-select {
      width: fit-content;
      margin-left: auto;
      font-size: 14px;
    }
    .title {
      display: flex;
      align-items: center;
      gap: 6px;
    }
    h3 {
      font-weight: 600 !important;
    }
    .title h3 {
      overflow: hidden;
      text-overflow: ellipsis;
    }
    .score {
      flex: none;
      min-width: 24px;
      padding: 0 5px;
      border-radius: 6px;
      background: color-mix(in srgb, var(--ion-color-success) calc(var(--score) * 1%), var(--ion-color-danger));
      color: #fff;
      font-size: 12px;
      font-weight: 800;
      line-height: 18px;
      text-align: center;
    }
    .points {
      flex: none;
      color: var(--ion-color-medium);
      font-size: 12px;
      font-weight: 600;
    }
    .sub {
      font-size: 12px !important;
    }
    .time {
      display: inline-flex;
      align-items: center;
      gap: 3px;
      padding: 0 6px;
      border-radius: 6px;
      background: rgba(255, 255, 255, 0.08);
      font-size: 11px;
      font-weight: 600;
      line-height: 18px;
    }
    .soon {
      background: rgba(239, 68, 68, 0.18);
      color: var(--ion-color-danger);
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
    .bid {
      display: inline-flex;
      align-items: center;
      gap: 3px;
      margin-top: 2px;
      padding: 0 6px;
      border-radius: 6px;
      background: rgba(34, 197, 94, 0.18);
      color: var(--ion-color-success);
      font-size: 12px;
      line-height: 18px;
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
    IonIcon,
    IonLabel,
    IonList,
    IonItem,
    IonSpinner,
    RouterLink,
    MySalesComponent,
    PlayerAvatarComponent,
  ],
})
export class MarketPage {
  private readonly api = inject(ApiService);
  protected readonly settings = inject(SettingsService);
  protected readonly links = detailLinks();
  private readonly mySales = viewChild(MySalesComponent);

  protected readonly market = leagueResource(
    (leagueId) => this.api.getMarketScan(leagueId),
    'Transfermarkt konnte nicht geladen werden.',
    { marketValues: true },
  );

  protected readonly section = signal<Section>('buy');
  protected readonly query = signal('');
  protected readonly position = signal(0);
  /** In "Gebote" zählt nur, was bald endet. */
  private readonly sort = computed<MarketSort>(() =>
    this.section() === 'bids' ? 'expires' : this.settings.marketSort(),
  );

  protected readonly bids = computed(() => (this.market.value() ?? []).filter((e) => e.ownOfferPrice));
  protected readonly bidTotal = computed(() => this.bids().reduce((sum, e) => sum + (e.ownOfferPrice ?? 0), 0));
  /** Gebote anderer auf meine Spieler. */
  protected readonly receivedOffers = computed(() =>
    (this.market.value() ?? []).filter((e) => e.isMine).reduce((sum, e) => sum + e.offerCount, 0),
  );

  protected readonly entries = computed(() =>
    [...(this.section() === 'bids' ? this.bids() : this.buyable())].sort(comparer(this.sort())),
  );
  protected readonly dividers = computed(() =>
    this.sort() === 'expires' ? dividerTexts(this.entries()) : new Map<string, string>(),
  );

  private readonly buyable = computed(() => {
    const query = this.query().trim().toLowerCase();
    const position = this.position();
    return (this.market.value() ?? []).filter(
      (e) =>
        !e.isMine &&
        (position === 0 || e.position === position) &&
        (!query || e.playerName.toLowerCase().includes(query) || (e.teamName ?? '').toLowerCase().includes(query)),
    );
  });

  protected readonly positions = [1, 2, 3, 4];
  protected readonly labels = POSITION_LABELS;
  protected readonly money = money;
  protected readonly euros = euros;
  protected readonly signed = signedMoney;
  protected readonly trend = trendClass;
  protected readonly left = remaining;
  protected readonly lastChange = lastMarketValueChange;

  constructor() {
    addIcons({ checkmarkOutline, pricetagsOutline, starOutline, timeOutline });
  }

  /** Farbe der Position (global.scss), unbekannte grau. */
  protected posClass(position: number): string {
    return `pos-${POSITION_LABELS[position] ? position : 0}`;
  }

  /** Weniger als eine Stunde übrig: Zeit rot. */
  protected endsSoon(iso: string): boolean {
    return new Date(iso).getTime() - Date.now() < 3_600_000;
  }

  protected async refresh(event: RefresherCustomEvent): Promise<void> {
    await Promise.all([this.market.reload(), this.mySales()?.reload()]);
    await event.target.complete();
  }
}

/**
 * Letzte Marktwertänderung: aus den täglichen Schnappschüssen (wie "MW heute" im Kader), sonst die
 * Tagesänderung aus dem Scan (ältere Server, Spieler ohne Schnappschuss).
 */
function lastMarketValueChange(e: MarketScanEntry): number | null {
  return e.latestMarketValueChange ?? e.dayChangeAbs ?? null;
}

function comparer(sort: MarketSort): (a: MarketScanEntry, b: MarketScanEntry) => number {
  switch (sort) {
    case 'expires':
      // Angebote von Managern laufen nicht ab und kommen deshalb immer ans Ende.
      return (a, b) =>
        Number(!!a.ownerManagerName) - Number(!!b.ownerManagerName) ||
        (a.expiresAt ?? '').localeCompare(b.expiresAt ?? '');
    case 'points':
      return (a, b) => (b.forecast?.expectedPoints ?? -1e12) - (a.forecast?.expectedPoints ?? -1e12);
    case 'price':
      return (a, b) => b.price - a.price;
    case 'trend':
      return (a, b) => (lastMarketValueChange(b) ?? -1e12) - (lastMarketValueChange(a) ?? -1e12);
    default:
      return (a, b) => b.overallScore - a.overallScore;
  }
}

/**
 * Trennlinien der nach Ablauf sortierten Liste: je Spieler der Text, der über ihm steht. Wie in der
 * Kickbase-App trennt "Marktwert-Update" die Angebote, die vor 22 Uhr enden, von denen danach.
 */
function dividerTexts(entries: MarketScanEntry[]): Map<string, string> {
  const texts = new Map<string, string>();
  let above: string | null = null;
  for (const entry of entries) {
    const text = entry.ownerManagerName ? 'Von Managern angeboten' : updateText(entry.lastValueUpdateAt);
    if (text && text !== above) {
      texts.set(entry.playerId, text);
    }
    above = text;
  }
  return texts;
}

/** Null auch, wenn das Update inzwischen vorbei ist, z. B. in einer Liste von kurz vor 22 Uhr. */
function updateText(updateAt: string | null): string | null {
  return updateAt && new Date(updateAt).getTime() > Date.now() ? `Marktwert-Update · ${dayAndTime(updateAt)}` : null;
}
