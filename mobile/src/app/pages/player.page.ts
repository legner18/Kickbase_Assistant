import { DecimalPipe } from '@angular/common';
import { Component, computed, inject, input, signal, viewChild } from '@angular/core';
import { RouterLink } from '@angular/router';
import type { RefresherCustomEvent } from '@ionic/angular';
import {
  IonBackButton,
  IonButtons,
  IonContent,
  IonHeader,
  IonIcon,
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
import { addIcons } from 'ionicons';
import { openOutline } from 'ionicons/icons';

import { ApiService } from '../core/api.service';
import { POSITION_LABELS, money, relativeTime, signedMoney, trendClass } from '../core/format';
import { leagueResource } from '../core/league-resource';
import { detailLinks } from '../core/links';
import { matchdayRows, recentValueDays } from '../core/player-detail';
import type { MatchdayRow } from '../core/player-detail';
import { startProbabilityInfo } from '../core/start-probability';

import type { ChartBar, ChartPoint } from './charts';
import { BarChartComponent, LineChartComponent, changeSince } from './charts';
import { MarketActionsComponent } from './market-actions.component';
import { PlayerAvatarComponent } from './player-avatar.component';
import { PointsForecastComponent } from './points-forecast.component';
import { StartProbabilityCardComponent } from './start-probability.component';
import { TeamCrestComponent } from './team-crest.component';

type Section = 'overview' | 'performance' | 'value' | 'transfers';

/** Farbe eines Abzeichens (Status, Schwierigkeit, Ergebnis, Punkte). */
type Tone = 'good' | 'bad' | 'warn' | 'flat';

/** Gegner an einem Spieltag fürs Wappen: Adresse vom Server, sonst Vereins-Id; Kürzel als Ersatz. */
interface Opponent {
  url: string | null;
  teamId: string | null;
  symbol: string | null;
}

const LINEUP_LABELS: Record<string, string> = {
  Starting: 'Startelf',
  Doubtful: 'Fraglich',
  Bench: 'Bank',
  Out: 'Fällt aus',
};

const LINEUP_TONES: Record<string, Tone> = { Starting: 'good', Doubtful: 'warn', Out: 'bad' };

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
        <div class="hero" [class]="'pos-' + p.position">
          <app-team-crest class="watermark" aria-hidden="true" [teamId]="p.teamId" [name]="p.teamName" [size]="150" />
          <div class="identity">
            <app-player-avatar
              [playerId]="p.id"
              [name]="p.name"
              [position]="p.position"
              [size]="88"
              [alwaysPhoto]="true"
              [startProbability]="p.startProbability"
            />
            <div class="who">
              <h1>{{ p.name }}</h1>
              <div class="club">
                <app-team-crest [teamId]="p.teamId" [name]="p.teamName" [size]="18" />
                <span class="ellipsis">{{ p.teamName ?? '–' }}</span>
              </div>
              <div class="tags">
                <span class="pill" [class]="'pos-' + p.position">{{ labels[p.position] ?? '–' }}</span>
                <span class="status" [attr.data-tone]="statusTone(p.statusCode)">{{ statusLabel(p.statusCode) }}</span>
              </div>
            </div>
          </div>
          <div class="figures">
            <div>
              <div class="label">Marktwert</div>
              <div class="value mv num">{{ money(p.marketValue) }}</div>
              @if (dayChange() !== null) {
                <div class="change num" [class]="trend(dayChange())">{{ signed(dayChange()) }} heute</div>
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
          <div class="grid two">
            @if (hasChance()) {
              <app-start-probability-card class="wide" [value]="p.startProbability" [at]="p.startProbabilityAt" />
            }
            @if (p.ligaInsiderLineupUrl; as url) {
              <a class="wide spread" [href]="url" target="_blank" rel="noopener">
                <span class="ellipsis">Startaufstellung {{ p.teamName }}</span>
                <span class="small">LigaInsider <ion-icon name="open-outline" aria-hidden="true"></ion-icon></span>
              </a>
            }
            <div><div class="label">Startelf bisher</div><div class="num">{{ percent(p.startingXiQuota) }}</div></div>
            <div><div class="label">Median</div><div class="num">{{ p.medianPoints ?? '–' }}</div></div>
            @if (!hasChance()) {
              <!-- Server ohne Startelf-Prognose: letzte Meldung von LigaInsider. -->
              <div>
                <div class="label">LigaInsider</div>
                <span [attr.data-tone]="lineupTone()">{{ lineupLabel() }}</span>
              </div>
            }
            <div [class.wide]="hasChance()">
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
        ></app-market-actions>

        @switch (section()) {
          @case ('overview') {
            @if (p.forecast; as forecast) {
              <div class="section-title">Punkte-Prognose</div>
              <app-points-forecast [forecast]="forecast" />
            }

            @if (p.nextMatch; as match) {
              @let opponent = opponents().get(match.matchdayNumber);
              <div class="section-title">Nächstes Spiel · {{ match.matchdayNumber }}. Spieltag</div>
              <div class="card">
                <div class="fixture">
                  <div class="side">
                    <app-team-crest [teamId]="p.teamId" [name]="p.teamName" [size]="44" />
                    <span class="ellipsis">{{ p.teamName ?? '–' }}</span>
                  </div>
                  <div class="kickoff">
                    <span class="vs">{{ match.isHome ? 'gegen' : 'bei' }}</span>
                    <strong class="num">{{ clock(match.kickoffAt) }}</strong>
                    <span class="num">{{ weekday(match.kickoffAt) }}</span>
                  </div>
                  <div class="side">
                    <app-team-crest
                      [url]="opponent?.url"
                      [teamId]="opponent?.teamId"
                      [name]="match.opponentTeamName"
                      [symbol]="opponent?.symbol ?? $any(match).opponentTeamSymbol"
                      [size]="44"
                    />
                    <span class="ellipsis">{{ match.opponentTeamName ?? '–' }}</span>
                  </div>
                </div>
                @if (match.odds; as odds) {
                  @let win = match.isHome ? odds.homeWinProbability : odds.awayWinProbability;
                  @let loss = match.isHome ? odds.awayWinProbability : odds.homeWinProbability;
                  <div class="odds">
                    <span class="win" [style.flex-grow]="win"></span>
                    <span class="draw" [style.flex-grow]="odds.drawProbability"></span>
                    <span class="loss" [style.flex-grow]="loss"></span>
                  </div>
                  <div class="spread">
                    <span class="trend-up">Sieg {{ percent(win) }}</span>
                    <span class="trend-flat">Remis {{ percent(odds.drawProbability) }}</span>
                    <span class="trend-down">Niederlage {{ percent(loss) }}</span>
                  </div>
                }
              </div>
            }

            @if (p.upcomingFixtures.length > 0) {
              <div class="section-title">Nächste Gegner</div>
              <ion-list>
                @for (f of p.upcomingFixtures; track f.matchdayNumber) {
                  @let opponent = opponents().get(f.matchdayNumber);
                  <ion-item>
                    <span slot="start" class="pill">{{ f.matchdayNumber }}.</span>
                    <ion-label class="match">
                      <app-team-crest
                        [url]="opponent?.url"
                        [teamId]="f.opponentTeamId"
                        [name]="f.opponentTeamName"
                        [symbol]="opponent?.symbol"
                        [size]="26"
                      />
                      <span class="ellipsis">
                        {{ f.isHome ? 'gegen' : 'bei' }} {{ f.opponentTeamName ?? f.opponentTeamId }}
                      </span>
                    </ion-label>
                    <span slot="end" [attr.data-tone]="tierTone(f.difficultyTier)">
                      {{ tierLabel(f.difficultyTier) }}
                    </span>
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
              <div class="card chart"><app-bar-chart [bars]="bars()"></app-bar-chart></div>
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
                          [teamId]="f.opponentTeamId"
                          [name]="f.opponentTeamName"
                          [symbol]="f.opponentSymbol"
                          [size]="24"
                        />
                        @if (f.goalsFor !== null && f.goalsAgainst !== null) {
                          <span class="result num" [attr.data-tone]="outcomeTone(m.outcome)">
                            {{ f.goalsFor }}:{{ f.goalsAgainst }}
                          </span>
                        }
                      }
                      <span class="minutes ellipsis">
                        {{ m.minutesPlayed > 0 ? m.minutesPlayed + ' Min.' : 'kein Einsatz' }}{{ m.startedInLineup ? ' · S11' : '' }}
                      </span>
                    </ion-label>
                    <span slot="end" class="points num" [attr.data-tone]="pointsTone(m.points)">{{ m.points }}</span>
                  </ion-item>
                }
              </ion-list>
            }
          }

          @case ('value') {
            @if (details.loading() && !details.value()) {
              <div class="state"><ion-spinner name="crescent"></ion-spinner></div>
            } @else {
              <div class="grid changes">
                <div><div class="label">7 Tage</div><div class="num" [class]="trend(change(7))">{{ signed(change(7)) }}</div></div>
                <div><div class="label">30 Tage</div><div class="num" [class]="trend(change(30))">{{ signed(change(30)) }}</div></div>
                <div><div class="label">3 Monate</div><div class="num" [class]="trend(change(92))">{{ signed(change(92)) }}</div></div>
              </div>
              <div class="card chart">
                <app-line-chart
                  [points]="valuePoints()"
                  label="Marktwert-Verlauf"
                  [reference]="details.value()?.purchase?.price ?? null"
                  referenceLabel="Kaufpreis"
                ></app-line-chart>
              </div>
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
      position: relative;
      margin: 12px 12px 8px;
      padding: 14px;
      overflow: hidden;
      border: 1px solid rgba(255, 255, 255, 0.06);
      border-radius: 14px;
      background-color: var(--ion-card-background);
      background-image: linear-gradient(150deg, rgba(var(--pos-color, var(--pos-0-rgb)), 0.32), transparent 62%);
    }
    .watermark {
      position: absolute;
      top: -22px;
      right: -26px;
      opacity: 0.08;
      filter: grayscale(1);
      pointer-events: none;
    }
    .identity,
    .figures,
    .balance {
      position: relative;
    }
    .identity {
      display: flex;
      align-items: center;
      gap: 14px;
    }
    .who {
      min-width: 0;
    }
    h1 {
      margin: 0;
      font-size: 21px;
      font-weight: 800;
      line-height: 1.2;
    }
    .club,
    .tags {
      display: flex;
      align-items: center;
      gap: 6px;
      margin-top: 6px;
    }
    .club {
      color: var(--ion-color-medium-tint);
      font-size: 14px;
    }
    .ellipsis,
    .owner {
      max-width: 100%;
      overflow: hidden;
      text-overflow: ellipsis;
      white-space: nowrap;
    }
    [data-tone] {
      --c: var(--ion-color-medium-rgb);
      display: inline-block;
      padding: 3px 8px;
      border-radius: 999px;
      background: rgba(var(--c), 0.14);
      color: rgb(var(--c));
      font-size: 12px;
      font-weight: 600;
      white-space: nowrap;
    }
    [data-tone='good'] {
      --c: var(--ion-color-success-rgb);
    }
    [data-tone='bad'] {
      --c: var(--ion-color-danger-rgb);
    }
    [data-tone='warn'] {
      --c: var(--ion-color-warning-rgb);
    }
    .status {
      display: inline-flex;
      align-items: center;
      gap: 5px;
      padding: 2px 8px;
      border-radius: 6px;
      font-size: 11px;
    }
    .status::before {
      width: 6px;
      height: 6px;
      border-radius: 50%;
      background: currentColor;
      content: '';
    }
    .figures {
      display: grid;
      grid-template-columns: auto auto minmax(0, auto);
      gap: 8px;
      margin-top: 14px;
      padding: 10px 12px;
      border-radius: 12px;
      background: rgba(0, 0, 0, 0.22);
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
    .mv {
      font-size: 20px;
      font-weight: 800;
    }
    .change {
      font-size: 12px;
      font-weight: 600;
    }
    .owner {
      display: block;
      color: var(--ion-color-primary-tint);
      text-decoration: none;
    }
    .small {
      color: var(--ion-color-medium);
      font-size: 12px;
    }
    .balance {
      display: flex;
      flex-wrap: wrap;
      align-items: baseline;
      gap: 4px 6px;
      margin-top: 10px;
      font-size: 14px;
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
    .grid {
      display: grid;
      grid-template-columns: repeat(3, 1fr);
      gap: 8px;
      margin: 12px 12px 4px;
    }
    .two {
      grid-template-columns: 1fr 1fr;
    }
    .wide {
      grid-column: 1 / -1;
    }
    .grid > :is(div, a),
    .card,
    ion-list {
      border: 1px solid rgba(255, 255, 255, 0.06);
      border-radius: 14px;
      background: var(--ion-card-background);
    }
    .grid > :is(div, a) {
      padding: 9px 12px;
      border-radius: 12px;
      font-size: 16px;
      font-weight: 700;
    }
    .grid > a {
      align-items: center;
      color: inherit;
      text-decoration: none;
    }
    /* Drei Beträge mit allen Stellen nebeneinander (z. B. −12.345.678) passen so auch auf 360 px. */
    .changes > div {
      padding: 9px 10px;
      font-size: 15px;
    }
    .card {
      margin: 0 12px;
      padding: 14px;
    }
    .chart {
      margin-top: 8px;
      padding: 4px 0;
    }
    ion-list {
      margin: 0 12px;
      padding: 0;
      overflow: hidden;
    }
    ion-item:last-child {
      --border-width: 0;
      --inner-border-width: 0;
    }
    h3 {
      font-weight: 600 !important;
    }
    .fixture {
      display: grid;
      grid-template-columns: 1fr auto 1fr;
      align-items: center;
      gap: 8px;
    }
    .side {
      display: flex;
      flex-direction: column;
      align-items: center;
      gap: 6px;
      min-width: 0;
      font-size: 13px;
      font-weight: 600;
    }
    .kickoff {
      display: flex;
      flex-direction: column;
      align-items: center;
      color: var(--ion-color-medium);
      font-size: 12px;
    }
    .kickoff strong {
      color: var(--ion-text-color);
      font-size: 19px;
    }
    .vs {
      font-size: 10px;
      letter-spacing: 0.08em;
      text-transform: uppercase;
    }
    .odds {
      display: flex;
      gap: 2px;
      height: 6px;
      margin: 14px 0 6px;
      overflow: hidden;
      border-radius: 3px;
    }
    .win {
      background: var(--ion-color-success);
    }
    .draw {
      background: var(--ion-color-medium);
    }
    .loss {
      background: var(--ion-color-danger);
    }
    .spread {
      display: flex;
      justify-content: space-between;
      gap: 6px;
      font-size: 12px;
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
      padding: 1px 6px;
      border-radius: 6px;
      font-size: 13px;
      font-weight: 700;
    }
    .points {
      min-width: 44px;
      padding: 4px 8px;
      border-radius: 8px;
      font-size: 15px;
      font-weight: 800;
      text-align: center;
    }
    .minutes {
      color: var(--ion-color-medium);
      font-size: 13px;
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
    IonIcon,
    LineChartComponent,
    BarChartComponent,
    MarketActionsComponent,
    PlayerAvatarComponent,
    PointsForecastComponent,
    StartProbabilityCardComponent,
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

  /** Gegner je Spieltag aus den nächsten Gegnern und dem Spielplan (der hat auch Wappen und Kürzel). */
  protected readonly opponents = computed(() => {
    const opponents = new Map<number, Opponent>();
    for (const f of this.player.value()?.upcomingFixtures ?? []) {
      opponents.set(f.matchdayNumber, { url: null, teamId: f.opponentTeamId, symbol: null });
    }
    for (const f of this.fixtures.value() ?? []) {
      opponents.set(f.matchdayNumber, { url: f.opponentCrestUrl, teamId: f.opponentTeamId, symbol: f.opponentSymbol });
    }
    return opponents;
  });

  /** Startelf-Prognose 1–5 vorhanden? Sonst bleibt die alte LigaInsider-Meldung als Ersatz. */
  protected readonly hasChance = computed(() => startProbabilityInfo(this.player.value()?.startProbability) !== null);

  /** Letzte Meldung von LigaInsider (Starting, Doubtful, …) oder null. */
  private readonly lineupStatus = computed(() => this.player.value()?.lineupHistory[0]?.status ?? null);
  protected readonly lineupLabel = computed(() => {
    const status = this.lineupStatus();
    return status === null ? '–' : (LINEUP_LABELS[status] ?? status);
  });
  protected readonly lineupTone = computed<Tone>(() => LINEUP_TONES[this.lineupStatus() ?? ''] ?? 'flat');

  protected readonly labels = POSITION_LABELS;
  protected readonly money = money;
  protected readonly signed = signedMoney;
  protected readonly trend = trendClass;
  protected readonly ago = relativeTime;

  constructor() {
    addIcons({ openOutline });
  }

  /** Änderung des Marktwerts über die letzten Tage, aus dem Verlauf. */
  protected change(days: number): number | null {
    return changeSince(this.valuePoints(), days);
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

  protected statusTone(code: number): Tone {
    return code === 0 ? 'good' : code === 2 ? 'bad' : 'warn';
  }

  protected tierLabel(tier: number): string {
    return TIER_LABELS[tier] ?? '–';
  }

  /** 1–2 leicht (grün), 3 mittel, 4–5 schwer (rot). */
  protected tierTone(tier: number): Tone {
    return tier >= 4 ? 'bad' : tier === 3 ? 'warn' : tier >= 1 ? 'good' : 'flat';
  }

  protected outcomeTone(outcome: MatchdayRow['outcome']): Tone {
    return outcome === 'win' ? 'good' : outcome === 'loss' ? 'bad' : 'flat';
  }

  protected pointsTone(points: number): Tone {
    return points > 0 ? 'good' : points < 0 ? 'bad' : 'flat';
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

  /** Anstoßzeit, z. B. "15:30". */
  protected clock(iso: string): string {
    return new Date(iso).toLocaleTimeString('de-DE', { hour: '2-digit', minute: '2-digit' });
  }

  protected async refresh(event: RefresherCustomEvent): Promise<void> {
    await Promise.all([this.player.reload(), this.details.reload(), this.fixtures.reload(), this.marketCard()?.reload()]);
    await event.target.complete();
  }
}
