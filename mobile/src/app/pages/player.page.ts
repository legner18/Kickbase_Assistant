import { DecimalPipe } from '@angular/common';
import { Component, computed, inject, input, signal, viewChild } from '@angular/core';
import { RouterLink } from '@angular/router';
import type { RefresherCustomEvent } from '@ionic/angular';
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
} from '@ionic/angular';

import { ApiService } from '../core/api.service';
import { POSITION_LABELS, money, relativeTime, signedMoney, trendClass } from '../core/format';
import { leagueResource } from '../core/league-resource';
import { detailLinks } from '../core/links';
import { matchdayRows, recentValueDays } from '../core/player-detail';
import type { MatchdayRow } from '../core/player-detail';

import type { ChartBar, ChartPoint } from './charts';
import { BarChartComponent, LineChartComponent, changeSince } from './charts';
import { MarketActionsComponent } from './market-actions.component';
import { TeamCrestComponent } from './team-crest.component';

type Section = 'overview' | 'performance' | 'value' | 'transfers';

const LINEUP_LABELS: Record<string, string> = {
  Starting: 'Startelf',
  Doubtful: 'Fraglich',
  Bench: 'Bank',
  Out: 'Fällt aus',
};

const TIER_LABELS: Record<number, string> = { 1: 'sehr leicht', 2: 'leicht', 3: 'mittel', 4: 'schwer', 5: 'sehr schwer' };

/** Spieler antippen (Kader, Markt, Liga, Manager): alles zu dem Spieler in vier Bereichen. */
@Component({
  selector: 'app-player',
  template: `
    <ion-header>
      <ion-toolbar>
        <ion-buttons slot="start">
          <ion-back-button [defaultHref]="links.home()" text=""></ion-back-button>
        </ion-buttons>
        <ion-title>{{ player.value()?.name ?? name() ?? 'Spieler' }}</ion-title>
      </ion-toolbar>
    </ion-header>
    <ion-content>
      <ion-refresher slot="fixed" (ionRefresh)="refresh($event)">
        <ion-refresher-content></ion-refresher-content>
      </ion-refresher>

      @if (player.loading() && !player.value()) {
        <div class="state"><ion-spinner name="crescent"></ion-spinner></div>
      } @else if (player.error()) {
        <div class="state">{{ player.error() }}</div>
      } @else if (player.value(); as p) {
        <div class="hero">
          <div class="who">
            <span class="pill primary">{{ labels[p.position] ?? '–' }}</span>
            <span>{{ p.teamName ?? '–' }}</span>
            <span class="pill" [class.bad]="p.statusCode !== 0">{{ statusLabel(p.statusCode) }}</span>
          </div>
          <div class="figures">
            <div>
              <div class="label">Marktwert</div>
              <div class="value num">{{ money(p.marketValue) }}</div>
              @if (dayChange() !== null) {
                <div class="small num" [class]="trend(dayChange())">{{ signed(dayChange()) }} heute</div>
              }
            </div>
            <div>
              <div class="label">Punkte</div>
              <div class="value num">{{ p.totalPoints }}</div>
              <div class="small">Ø {{ p.averagePoints | number: '1.0-0' : 'de' }}</div>
            </div>
            <div>
              <div class="label">Besitzer</div>
              @if (details.value()?.owner; as owner) {
                <a class="value owner" [routerLink]="links.manager(owner.managerId)" [queryParams]="{ name: owner.managerName }">
                  {{ owner.isMe ? 'Du' : owner.managerName }}
                </a>
              } @else {
                <div class="value">{{ details.value() ? 'frei' : '…' }}</div>
              }
            </div>
          </div>
          @if (details.value()?.owner; as owner) {
            <div class="balance">
              <span>{{ owner.isMe ? 'Deine Bilanz' : 'Bilanz ' + owner.managerName }}:</span>
              @if (details.value()?.purchase; as purchase) {
                <strong class="num" [class]="trend(purchase.profit)">{{ signed(purchase.profit) }}</strong>
                <span class="small">(gekauft für {{ money(purchase.price) }} am {{ shortDay(purchase.boughtAt) }})</span>
              } @else {
                <span class="small">Kaufpreis unbekannt</span>
              }
            </div>
          }
        </div>

        <ion-segment [value]="section()" (ionChange)="section.set($any($event.detail.value))">
          <ion-segment-button value="overview"><ion-label>Übersicht</ion-label></ion-segment-button>
          <ion-segment-button value="performance"><ion-label>Leistung</ion-label></ion-segment-button>
          <ion-segment-button value="value"><ion-label>Marktwert</ion-label></ion-segment-button>
          <ion-segment-button value="transfers"><ion-label>Transfers</ion-label></ion-segment-button>
        </ion-segment>

        @if (section() === 'overview') {
          <div class="grid">
            <div><div class="label">Startelf-Quote</div><div class="num">{{ percent(p.startingXiQuota) }}</div></div>
            <div><div class="label">Median</div><div class="num">{{ p.medianPoints ?? '–' }}</div></div>
            <div><div class="label">LigaInsider</div><div>{{ lineupLabel() }}</div></div>
            <div>
              <div class="label">MW-Prognose</div>
              <div class="num" [class]="trend(p.predictedNextValue - p.marketValue)">
                {{ signed(p.predictedNextValue - p.marketValue) }}
              </div>
            </div>
          </div>
        }

        <!-- Bleibt beim Wechsel der Bereiche bestehen, damit Kickbase nicht jedes Mal neu gefragt wird. -->
        <app-market-actions
          [hidden]="section() !== 'overview'"
          [playerId]="playerId()"
          [fallback]="details.value()?.listing ?? null"
          (changed)="details.reload()"
        ></app-market-actions>

        @switch (section()) {
          @case ('overview') {
            @if (p.nextMatch; as match) {
              <div class="section-title">Nächstes Spiel · {{ match.matchdayNumber }}. Spieltag</div>
              <ion-list>
                <ion-item>
                  <ion-label>
                    <h3 class="match">
                      <app-team-crest
                        [url]="crestFor(match.matchdayNumber)"
                        [name]="match.opponentTeamName"
                        [symbol]="$any(match).opponentTeamSymbol"
                        [size]="22"
                      ></app-team-crest>
                      {{ match.isHome ? 'gegen' : 'bei' }} {{ match.opponentTeamName ?? '–' }}
                    </h3>
                    <p>{{ kickoff(match.kickoffAt) }}</p>
                    @if (match.odds; as odds) {
                      <div class="odds">
                        <span class="win" [style.flex-grow]="match.isHome ? odds.homeWinProbability : odds.awayWinProbability"></span>
                        <span class="draw" [style.flex-grow]="odds.drawProbability"></span>
                        <span class="loss" [style.flex-grow]="match.isHome ? odds.awayWinProbability : odds.homeWinProbability"></span>
                      </div>
                      <p class="odds-text">
                        Sieg {{ percent(match.isHome ? odds.homeWinProbability : odds.awayWinProbability) }} ·
                        Remis {{ percent(odds.drawProbability) }} ·
                        Niederlage {{ percent(match.isHome ? odds.awayWinProbability : odds.homeWinProbability) }}
                      </p>
                    }
                  </ion-label>
                </ion-item>
              </ion-list>
            }

            @if (p.upcomingFixtures.length > 0) {
              <div class="section-title">Nächste Gegner</div>
              <ion-list>
                @for (f of p.upcomingFixtures; track f.matchdayNumber) {
                  <ion-item>
                    <span slot="start" class="pill">{{ f.matchdayNumber }}.</span>
                    <ion-label class="match">
                      <app-team-crest [url]="crestFor(f.matchdayNumber)" [name]="f.opponentTeamName" [size]="22"></app-team-crest>
                      {{ f.isHome ? 'gegen' : 'bei' }} {{ f.opponentTeamName ?? f.opponentTeamId }}
                    </ion-label>
                    <span slot="end" class="tier" [attr.data-tier]="f.difficultyTier">{{ tierLabel(f.difficultyTier) }}</span>
                  </ion-item>
                }
              </ion-list>
            }

            @if (details.value()?.news?.length) {
              <div class="section-title">News</div>
              <ion-list>
                @for (n of details.value()!.news; track n.id) {
                  <ion-item [href]="n.url" target="_blank" rel="noopener" detail="false">
                    <ion-label class="ion-text-wrap">
                      <h3>{{ n.title }}</h3>
                      <p>{{ ago(n.firstSeenAt) }}@if (n.category) { · {{ n.category }}}</p>
                    </ion-label>
                  </ion-item>
                }
              </ion-list>
            }
          }

          @case ('performance') {
            @if (details.loading() && !details.value()) {
              <div class="state"><ion-spinner name="crescent"></ion-spinner></div>
            } @else {
              <div class="grid">
                <div><div class="label">Einsätze</div><div class="num">{{ appearances() }} / {{ rows().length }}</div></div>
                <div><div class="label">Startelf</div><div class="num">{{ starts() }}</div></div>
                <div><div class="label">Beste Punkte</div><div class="num">{{ best() ?? '–' }}</div></div>
              </div>
              <app-bar-chart [bars]="bars()"></app-bar-chart>
              <div class="section-title">Punkte je Spieltag</div>
              <ion-list>
                @for (m of rows(); track m.matchdayNumber) {
                  <ion-item [attr.aria-label]="rowLabel(m)">
                    <span slot="start" class="pill">{{ m.matchdayNumber }}.</span>
                    <ion-label class="match">
                      @if (m.fixture; as f) {
                        <span class="venue" [title]="f.isHome ? 'Heimspiel' : 'Auswärtsspiel'">{{ f.isHome ? 'H' : 'A' }}</span>
                        <app-team-crest
                          [url]="f.opponentCrestUrl"
                          [name]="f.opponentTeamName"
                          [symbol]="f.opponentSymbol"
                          [size]="22"
                        ></app-team-crest>
                        @if (f.goalsFor !== null && f.goalsAgainst !== null) {
                          <span class="result num" [attr.data-outcome]="m.outcome">{{ f.goalsFor }}:{{ f.goalsAgainst }}</span>
                        }
                      }
                      <span class="minutes">
                        {{ m.minutesPlayed > 0 ? m.minutesPlayed + ' Min.' : 'kein Einsatz' }}{{ m.startedInLineup ? ' · S11' : '' }}
                      </span>
                    </ion-label>
                    <span slot="end" class="num points" [class]="trend(m.points)">{{ m.points }}</span>
                  </ion-item>
                }
              </ion-list>
            }
          }

          @case ('value') {
            @if (details.loading() && !details.value()) {
              <div class="state"><ion-spinner name="crescent"></ion-spinner></div>
            } @else {
              <div class="grid">
                <div><div class="label">7 Tage</div><div class="num" [class]="trend(change(7))">{{ signed(change(7)) }}</div></div>
                <div><div class="label">30 Tage</div><div class="num" [class]="trend(change(30))">{{ signed(change(30)) }}</div></div>
                <div><div class="label">3 Monate</div><div class="num" [class]="trend(change(92))">{{ signed(change(92)) }}</div></div>
              </div>
              <app-line-chart
                [points]="valuePoints()"
                label="Marktwert-Verlauf"
                [reference]="details.value()?.purchase?.price ?? null"
                referenceLabel="Kaufpreis"
              ></app-line-chart>
              @if (valueDays().length > 0) {
                <div class="section-title">Letzte 7 Tage</div>
                <ion-list>
                  @for (d of valueDays(); track d.date) {
                    <ion-item>
                      <ion-label>{{ weekday(d.date) }}</ion-label>
                      <div slot="end" class="day">
                        <span class="num">{{ money(d.value) }}</span>
                        <span class="num day-change" [class]="trend(d.change)">{{ d.change === null ? '–' : signed(d.change) }}</span>
                      </div>
                    </ion-item>
                  }
                </ion-list>
              }
            }
          }

          @case ('transfers') {
            @if (details.loading() && !details.value()) {
              <div class="state"><ion-spinner name="crescent"></ion-spinner></div>
            } @else if (!details.value()?.transfers?.length) {
              <div class="state">In dieser Liga noch keine Transfers.</div>
            } @else {
              <ion-list>
                @for (t of details.value()!.transfers; track $index) {
                  <ion-item [routerLink]="links.manager(t.managerId)" [queryParams]="{ name: t.managerName }" detail="false">
                    <span slot="start" class="pill" [class.primary]="t.type === 'Buy'">{{ t.type === 'Buy' ? 'Kauf' : 'Verkauf' }}</span>
                    <ion-label>
                      <h3>{{ t.managerName }}</h3>
                      <p>
                        {{ day(t.occurredAt) }} ·
                        {{ t.type === 'Buy' ? 'von' : 'an' }} {{ t.otherManagerName ?? 'Kickbase' }}
                      </p>
                    </ion-label>
                    <div slot="end" class="num">{{ money(t.price) }}</div>
                  </ion-item>
                }
              </ion-list>
            }
          }
        }
      }
    </ion-content>
  `,
  styles: `
    .hero {
      margin: 12px 16px 8px;
      padding: 12px;
      border-radius: 12px;
      background: var(--ion-card-background);
    }
    .who {
      display: flex;
      align-items: center;
      gap: 8px;
      color: var(--ion-color-medium-tint);
      font-size: 14px;
    }
    .pill.bad {
      background: rgba(239, 68, 68, 0.2);
      color: var(--ion-color-danger);
    }
    .figures,
    .grid {
      display: grid;
      grid-template-columns: repeat(3, 1fr);
      gap: 8px;
      margin-top: 12px;
    }
    .grid {
      grid-template-columns: repeat(auto-fit, minmax(90px, 1fr));
      margin: 12px 16px 4px;
      font-weight: 600;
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
    .owner {
      display: block;
      overflow: hidden;
      color: var(--ion-color-primary-tint);
      text-decoration: none;
      text-overflow: ellipsis;
      white-space: nowrap;
    }
    .small {
      color: var(--ion-color-medium);
      font-size: 12px;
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
    h3 {
      font-weight: 600 !important;
    }
    .odds {
      display: flex;
      gap: 2px;
      height: 6px;
      margin: 8px 0 4px;
      overflow: hidden;
      border-radius: 3px;
    }
    .odds .win {
      background: var(--ion-color-success);
    }
    .odds .draw {
      background: var(--ion-color-medium);
    }
    .odds .loss {
      background: var(--ion-color-danger);
    }
    .odds-text {
      font-size: 12px !important;
    }
    .tier {
      font-size: 12px;
    }
    .tier[data-tier='1'],
    .tier[data-tier='2'] {
      color: var(--ion-color-success);
    }
    .tier[data-tier='3'] {
      color: var(--ion-color-warning);
    }
    .tier[data-tier='4'],
    .tier[data-tier='5'] {
      color: var(--ion-color-danger);
    }
    .points {
      font-weight: 700;
    }
    .balance {
      display: flex;
      flex-wrap: wrap;
      align-items: baseline;
      gap: 4px 6px;
      margin-top: 10px;
      padding-top: 8px;
      border-top: 1px solid var(--ion-border-color);
      font-size: 14px;
    }
    .match {
      display: flex !important;
      align-items: center;
      gap: 8px;
    }
    .venue {
      width: 14px;
      color: var(--ion-color-medium);
      font-size: 12px;
      font-weight: 700;
      text-align: center;
    }
    .result {
      font-size: 13px;
      font-weight: 600;
    }
    .result[data-outcome='win'] {
      color: var(--ion-color-success);
    }
    .result[data-outcome='loss'] {
      color: var(--ion-color-danger);
    }
    .minutes {
      overflow: hidden;
      color: var(--ion-color-medium);
      font-size: 13px;
      text-overflow: ellipsis;
      white-space: nowrap;
    }
    .day {
      display: flex;
      gap: 12px;
      font-size: 14px;
    }
    .day-change {
      min-width: 72px;
      text-align: right;
    }
  `,
  imports: [
    DecimalPipe,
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
    LineChartComponent,
    BarChartComponent,
    MarketActionsComponent,
    TeamCrestComponent,
  ],
})
export class PlayerPage {
  private readonly api = inject(ApiService);
  protected readonly links = detailLinks();

  /** Aus der Route (withComponentInputBinding). */
  readonly playerId = input.required<string>();
  /** Name als Query-Parameter, damit der Titel sofort stimmt. */
  readonly name = input<string>();

  protected readonly section = signal<Section>('overview');
  private readonly marketCard = viewChild(MarketActionsComponent);

  protected readonly player = leagueResource(
    () => this.api.getPlayer(this.playerId()),
    'Spieler konnte nicht geladen werden.',
  );
  protected readonly details = leagueResource(
    (leagueId) => this.api.getPlayerDetails(leagueId, this.playerId()),
    'Details konnten nicht geladen werden.',
  );

  /** Spielplan des Vereins (Gegner, Wappen, Ergebnis); fehlt er, bleiben nur die Punkte. */
  protected readonly fixtures = leagueResource(
    () => this.api.getPlayerFixtures(this.playerId()),
    'Spielplan konnte nicht geladen werden.',
  );

  protected readonly valuePoints = computed<ChartPoint[]>(() =>
    (this.details.value()?.marketValueHistory ?? []).map((d) => ({ date: d.date, value: d.marketValue })),
  );
  protected readonly dayChange = computed(() => this.change(1));
  protected readonly valueDays = computed(() => recentValueDays(this.valuePoints(), 7));

  /** Gespielte Spieltage, neueste zuerst, mit Gegner. */
  protected readonly rows = computed(() => matchdayRows(this.details.value()?.performance ?? [], this.fixtures.value() ?? []));
  protected readonly bars = computed<ChartBar[]>(() =>
    [...this.rows()].reverse().map((m) => ({ label: `${m.matchdayNumber}.`, value: m.points, muted: m.minutesPlayed === 0 })),
  );
  protected readonly appearances = computed(() => this.rows().filter((m) => m.minutesPlayed > 0).length);
  protected readonly starts = computed(() => this.rows().filter((m) => m.startedInLineup).length);
  protected readonly best = computed(() => {
    const played = this.rows().filter((m) => m.minutesPlayed > 0);
    return played.length ? Math.max(...played.map((m) => m.points)) : null;
  });
  private readonly crests = computed(() => new Map((this.fixtures.value() ?? []).map((f) => [f.matchdayNumber, f.opponentCrestUrl])));

  protected readonly lineupLabel = computed(() => {
    const latest = this.player.value()?.lineupHistory[0];
    return latest ? (LINEUP_LABELS[latest.status] ?? latest.status) : '–';
  });

  protected readonly labels = POSITION_LABELS;
  protected readonly money = money;
  protected readonly signed = signedMoney;
  protected readonly trend = trendClass;
  protected readonly ago = relativeTime;

  /** Änderung des Marktwerts über die letzten Tage, aus dem Verlauf. */
  protected change(days: number): number | null {
    return changeSince(this.valuePoints(), days);
  }

  /** Wappen des Gegners an einem Spieltag, aus dem Spielplan. */
  protected crestFor(matchdayNumber: number): string | null {
    return this.crests().get(matchdayNumber) ?? null;
  }

  protected rowLabel(m: MatchdayRow): string {
    const f = m.fixture;
    const result = f && f.goalsFor !== null && f.goalsAgainst !== null ? `, ${f.goalsFor}:${f.goalsAgainst}` : '';
    const match = f
      ? `${f.isHome ? 'Heimspiel gegen' : 'Auswärtsspiel bei'} ${f.opponentTeamName ?? f.opponentSymbol ?? 'unbekannt'}${result}, `
      : '';
    return `${m.matchdayNumber}. Spieltag, ${match}${m.points} Punkte`;
  }

  protected statusLabel(code: number): string {
    return code === 0 ? 'Fit' : code === 2 ? 'Verletzt' : 'Angeschlagen?';
  }

  protected tierLabel(tier: number): string {
    return TIER_LABELS[tier] ?? '–';
  }

  protected percent(value: number | null | undefined): string {
    return value === null || value === undefined ? '–' : `${Math.round(value * 100)} %`;
  }

  protected day(iso: string): string {
    return new Date(iso).toLocaleDateString('de-DE', { day: '2-digit', month: '2-digit', year: '2-digit' });
  }

  protected shortDay(iso: string): string {
    return new Date(iso).toLocaleDateString('de-DE', { day: '2-digit', month: '2-digit' });
  }

  protected weekday(iso: string): string {
    return new Date(iso).toLocaleDateString('de-DE', { weekday: 'short', day: '2-digit', month: '2-digit' });
  }

  protected kickoff(iso: string): string {
    return new Date(iso).toLocaleString('de-DE', {
      weekday: 'short',
      day: '2-digit',
      month: '2-digit',
      hour: '2-digit',
      minute: '2-digit',
    });
  }

  protected async refresh(event: RefresherCustomEvent): Promise<void> {
    await Promise.all([this.player.reload(), this.details.reload(), this.fixtures.reload(), this.marketCard()?.reload()]);
    await event.target.complete();
  }
}
