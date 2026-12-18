import { Component, computed, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import {
  IonBackButton,
  IonButtons,
  IonContent,
  IonHeader,
  IonItem,
  IonLabel,
  IonList,
  IonRefresher,
  IonRefresherContent,
  IonSegment,
  IonSegmentButton,
  IonSpinner,
  IonTitle,
  IonToolbar,
  RefresherCustomEvent,
} from '@ionic/angular';
import { ApiService } from '../core/api.service';
import { money, signedMoney, trendClass } from '../core/format';
import { leagueResource } from '../core/league-resource';
import { detailLinks } from '../core/links';
import { BarChartComponent, ChartBar, ChartPoint, LineChartComponent, changeSince } from './charts';
import { PlayerAvatarComponent } from './player-avatar.component';
import { PlayerListComponent } from './player-list.component';

type Section = 'squad' | 'value' | 'points' | 'transfers';

/** Manager antippen (Tabelle, Live, Transfers): Kader, Teamwert-Verlauf, Punkte und Transfers. */
@Component({
  selector: 'app-manager',
  template: `
    <ion-header>
      <ion-toolbar>
        <ion-buttons slot="start">
          <ion-back-button [defaultHref]="links.home()" text=""></ion-back-button>
        </ion-buttons>
        <ion-title>{{ details.value()?.managerName ?? name() ?? 'Manager' }}</ion-title>
      </ion-toolbar>
    </ion-header>
    <ion-content>
      <ion-refresher slot="fixed" (ionRefresh)="refresh($event)">
        <ion-refresher-content></ion-refresher-content>
      </ion-refresher>

      @if (details.value(); as m) {
        <div class="summary">
          <div>
            <div class="label">Teamwert</div>
            <div class="value num">{{ money(m.teamValue) }}</div>
            @if (valueChange() !== null) {
              <div class="delta num" [class]="trend(valueChange())">{{ signed(valueChange()) }} in 7 T.</div>
            }
          </div>
          <div>
            <div class="label">Kontostand</div>
            <div class="value num" [class.trend-down]="(m.balance?.amount ?? 0) < 0">
              {{ m.balance ? (m.balance.isExact ? '' : '≈ ') + money(m.balance.amount) : '–' }}
            </div>
            @if (m.balance && !m.balance.isExact) {
              <div class="small">geschätzt</div>
            }
          </div>
          <div>
            <div class="label">Punkte</div>
            <div class="value num">{{ m.seasonPoints ?? '–' }}</div>
            @if (m.seasonRank) {
              <span class="place" [class]="medal(m.seasonRank)">Platz {{ m.seasonRank }}</span>
            }
          </div>
        </div>
      }

      <ion-segment [value]="section()" (ionChange)="section.set($any($event.detail.value))">
        <ion-segment-button value="squad"><ion-label>Kader</ion-label></ion-segment-button>
        <ion-segment-button value="value"><ion-label>Teamwert</ion-label></ion-segment-button>
        <ion-segment-button value="points"><ion-label>Punkte</ion-label></ion-segment-button>
        <ion-segment-button value="transfers"><ion-label>Transfers</ion-label></ion-segment-button>
      </ion-segment>

      @switch (section()) {
        @case ('squad') {
          @if (squad.loading()) {
            <div class="state"><ion-spinner name="crescent"></ion-spinner></div>
          } @else if (squad.error()) {
            <div class="state">{{ squad.error() }}</div>
          } @else if (squad.value(); as players) {
            <app-player-list [players]="players"></app-player-list>
          }
        }
        @default {
          @if (details.loading() && !details.value()) {
            <div class="state"><ion-spinner name="crescent"></ion-spinner></div>
          } @else if (details.error()) {
            <div class="state">{{ details.error() }}</div>
          } @else if (details.value(); as m) {
            @switch (section()) {
              @case ('value') {
                <app-line-chart [points]="valuePoints()" label="Teamwert-Verlauf"></app-line-chart>
                <p class="note">
                  Aus dem heutigen Kader und den Transfers zurückgerechnet, mit den Marktwerten der letzten drei Monate.
                  @if (missing() > 0) {
                    Für {{ missing() }} {{ missing() === 1 ? 'Spieler fehlt' : 'Spieler fehlen' }} an manchen Tagen der
                    Marktwert.
                  }
                </p>
              }
              @case ('points') {
                <app-bar-chart [bars]="pointBars()"></app-bar-chart>
                <ion-list>
                  @for (d of matchdaysDesc(); track d.matchdayNumber) {
                    <ion-item>
                      <span slot="start" class="pill">{{ d.matchdayNumber }}.</span>
                      <ion-label>
                        <p>
                          <span class="place" [class]="medal(d.rank)">Platz {{ d.rank }}</span> am Spieltag
                        </p>
                      </ion-label>
                      <span slot="end" class="num strong">{{ d.points }}</span>
                    </ion-item>
                  }
                </ion-list>
              }
              @case ('transfers') {
                <div class="grid">
                  <div>
                    <div class="label">Transfers</div>
                    <div class="value num">{{ m.transferCount }}</div>
                  </div>
                  <div>
                    <div class="label">Gewinn</div>
                    @if (m.realizedProfit !== undefined) {
                      <div class="value num" [class]="trend(m.realizedProfit)">{{ signed(m.realizedProfit) }}</div>
                    } @else {
                      <div class="value num">–</div>
                    }
                  </div>
                  <div>
                    <div class="label">Ø Aufpreis</div>
                    <div class="value num">
                      {{
                        m.averageOverpayPercent === null
                          ? '–'
                          : m.averageOverpayPercent.toLocaleString('de-DE', { maximumFractionDigits: 1 }) + ' %'
                      }}
                    </div>
                  </div>
                </div>
                @if (m.salesCount !== undefined) {
                  <p class="note">
                    Gewinn = Verkaufspreis minus Kaufpreis (bei Startspielern Startwert) aus
                    {{ m.salesCount }} {{ m.salesCount === 1 ? 'Verkauf' : 'Verkäufen' }}, davon
                    {{ m.profitableSalesCount ?? 0 }} mit Plus.
                    @if ((m.salesWithoutPurchaseCount ?? 0) > 0) {
                      {{ m.salesWithoutPurchaseCount }}
                      {{ m.salesWithoutPurchaseCount === 1 ? 'Verkauf' : 'Verkäufe' }} ohne bekannten Kaufpreis
                      {{ m.salesWithoutPurchaseCount === 1 ? 'zählt' : 'zählen' }} nicht mit.
                    }
                  </p>
                }
                @if (m.transfers.length === 0) {
                  <div class="state">Noch keine Transfers.</div>
                } @else {
                  <ion-list>
                    @for (t of m.transfers; track $index) {
                      <ion-item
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
                            {{ day(t.occurredAt) }} · {{ t.type === 'Buy' ? 'von' : 'an' }}
                            {{ t.otherManagerName ?? 'Kickbase' }}
                          </p>
                        </ion-label>
                        <div slot="end" class="price">
                          <div class="num mv">{{ money(t.price) }}</div>
                          @if (t.type === 'Sell') {
                            @if (t.profit !== undefined && t.profit !== null) {
                              <div class="num delta" [class]="trend(t.profit)">{{ signed(t.profit) }}</div>
                            } @else if (t.profit === null) {
                              <div class="small">Kauf unbekannt</div>
                            }
                          }
                        </div>
                      </ion-item>
                    }
                  </ion-list>
                }
              }
            }
          }
        }
      }
    </ion-content>
  `,
  styles: `
    .summary,
    .grid {
      display: grid;
      grid-template-columns: repeat(3, 1fr);
      gap: 8px;
      margin: 12px 16px 8px;
      padding: 14px;
      border: 1px solid rgba(255, 255, 255, 0.06);
      border-radius: 14px;
      background: var(--ion-card-background);
    }
    .summary {
      /* Teamwert und Kontostand stehen mit allen Stellen da; Punkte brauchen weniger Platz. */
      grid-template-columns: 1fr 1fr auto;
      background:
        linear-gradient(135deg, rgba(var(--ion-color-primary-rgb), 0.16), transparent 60%), var(--ion-card-background);
    }
    .label {
      color: var(--ion-color-medium);
      font-size: 11px;
      font-weight: 500;
      letter-spacing: 0.05em;
      text-transform: uppercase;
    }
    .value {
      margin-top: 2px;
      font-size: 17px;
      font-weight: 700;
    }
    .small {
      color: var(--ion-color-medium);
      font-size: 12px;
    }
    .delta {
      font-size: 12px;
      font-weight: 600;
    }
    .place {
      display: inline-block;
      margin-top: 2px;
      padding: 0 6px;
      border-radius: 6px;
      background: rgba(255, 255, 255, 0.08);
      color: var(--ion-color-medium-tint);
      font-size: 11px;
      font-weight: 700;
      line-height: 18px;
    }
    .r1 {
      background: rgba(250, 204, 21, 0.18);
      color: #facc15;
    }
    .r2 {
      background: rgba(203, 213, 225, 0.16);
      color: #e2e8f0;
    }
    .r3 {
      background: rgba(217, 119, 6, 0.2);
      color: #f59e0b;
    }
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
    ion-segment {
      margin: 4px 12px 0;
      width: auto;
    }
    ion-segment-button {
      min-width: 0;
      --padding-start: 4px;
      --padding-end: 4px;
      font-size: 13px;
      letter-spacing: 0;
      text-transform: none;
    }
    .note {
      margin: 8px 16px;
      color: var(--ion-color-medium);
      font-size: 12px;
    }
    h3 {
      font-weight: 600 !important;
    }
    ion-item p {
      white-space: normal;
    }
    .strong {
      font-size: 16px;
      font-weight: 700;
    }
    .price {
      text-align: right;
    }
    .mv {
      font-size: 15px;
      font-weight: 700;
    }
  `,
  imports: [
    RouterLink,
    IonHeader,
    IonToolbar,
    IonButtons,
    IonBackButton,
    IonTitle,
    IonContent,
    IonRefresher,
    IonRefresherContent,
    IonSegment,
    IonSegmentButton,
    IonLabel,
    IonList,
    IonItem,
    IonSpinner,
    PlayerAvatarComponent,
    PlayerListComponent,
    LineChartComponent,
    BarChartComponent,
  ],
})
export class ManagerPage {
  private readonly api = inject(ApiService);
  protected readonly links = detailLinks();

  /** Aus der Route (withComponentInputBinding). */
  readonly managerId = input.required<string>();
  /** Name kommt als Query-Parameter mit, damit der Titel sofort stimmt. */
  readonly name = input<string>();

  protected readonly section = signal<Section>('squad');

  protected readonly squad = leagueResource(
    (leagueId) => this.api.getSquad(leagueId, this.managerId()),
    'Kader konnte nicht geladen werden.',
  );
  protected readonly details = leagueResource(
    (leagueId) => this.api.getManagerDetails(leagueId, this.managerId()),
    'Details konnten nicht geladen werden.',
  );

  protected readonly valuePoints = computed<ChartPoint[]>(() =>
    (this.details.value()?.teamValueHistory ?? []).map((p) => ({ date: p.date, value: p.teamValue })),
  );
  protected readonly valueChange = computed(() =>
    changeSince(
      (this.details.value()?.teamValueHistory ?? []).map((p) => ({ date: p.date, value: p.teamValue })),
      7,
    ),
  );
  protected readonly missing = computed(() =>
    Math.max(0, ...(this.details.value()?.teamValueHistory ?? []).map((p) => p.missingPlayers)),
  );
  protected readonly pointBars = computed<ChartBar[]>(() =>
    (this.details.value()?.matchdays ?? []).map((d) => ({ label: `${d.matchdayNumber}.`, value: d.points })),
  );
  protected readonly matchdaysDesc = computed(() => [...(this.details.value()?.matchdays ?? [])].reverse());

  protected readonly money = money;
  protected readonly signed = signedMoney;
  protected readonly trend = trendClass;

  protected day(iso: string): string {
    return new Date(iso).toLocaleDateString('de-DE', { day: '2-digit', month: '2-digit', year: '2-digit' });
  }

  /** Gold, Silber und Bronze für die Plätze 1 bis 3. */
  protected medal(rank: number): string {
    return rank >= 1 && rank <= 3 ? `r${rank}` : '';
  }

  protected async refresh(event: RefresherCustomEvent): Promise<void> {
    await Promise.all([this.squad.reload(), this.details.reload()]);
    await event.target.complete();
  }
}
