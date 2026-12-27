import { Component, OnDestroy, computed, inject, signal, viewChild } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import {
  IonContent,
  IonItem,
  IonLabel,
  IonList,
  IonRefresher,
  IonRefresherContent,
  IonSegment,
  IonSegmentButton,
  IonSpinner,
  RefresherCustomEvent,
  ViewDidEnter,
  ViewDidLeave,
} from '@ionic/angular';
import { detailLinks } from '../core/links';
import { POSITION_LABELS, relativeTime } from '../core/format';
import { leagueResource } from '../core/league-resource';
import { summarizeEvents } from '../core/live-matches';
import {
  LiveProjectionManager,
  LiveProjectionPlayer,
  LiveProjectionService,
  playerStateLabel,
} from '../core/live-projection';
import { LiveMatchesComponent } from './live-matches.component';
import { LiveTimelineComponent } from './live-timeline.component';
import { PlayerAvatarComponent } from './player-avatar.component';

/** Alle so viele Sekunden neu laden, solange der Tab offen ist. */
const REFRESH_SECONDS = 30;

type RankingMode = 'matchday' | 'season';
type LiveView = 'managers' | 'matches';

const whole = new Intl.NumberFormat('de-DE', { maximumFractionDigits: 0 });
const kickoffFormat = new Intl.DateTimeFormat('de-DE', { weekday: 'short', hour: '2-digit', minute: '2-digit' });

/**
 * Tab 5: Live-Punkte des Spieltags mit Hochrechnung bis Spielende, als Rangliste für Spieltag
 * oder Gesamt. Ein Manager klappt auf und zeigt seine Elf mit Stand, Punkten und Prognose, ein Spieler
 * darin seine Ereignisse ({@link LiveTimelineComponent}).
 * Umschaltbar auf die einzelnen Spiele des Spieltags ({@link LiveMatchesComponent}).
 */
@Component({
  selector: 'app-live',
  template: `
    <ion-content>
      <ion-refresher slot="fixed" (ionRefresh)="refresh($event)">
        <ion-refresher-content></ion-refresher-content>
      </ion-refresher>

      <ion-segment class="view" [value]="view()" (ionChange)="setView($event.detail.value)">
        <ion-segment-button value="managers"><ion-label>Manager</ion-label></ion-segment-button>
        <ion-segment-button value="matches"><ion-label>Spiele</ion-label></ion-segment-button>
      </ion-segment>

      @if (view() === 'matches') {
        <app-live-matches />
      } @else if (live.loading()) {
        <div class="state"><ion-spinner name="crescent"></ion-spinner></div>
      } @else if (live.error()) {
        <div class="state">{{ live.error() }}</div>
      } @else if (live.value(); as projection) {
        <div class="head">
          <span>{{ projection.matchday ? projection.matchday + '. Spieltag' : 'Spieltag' }}</span>
          @if (projection.updatedAt) {
            <span class="updated">aktualisiert {{ time(projection.updatedAt) }}</span>
          }
        </div>

        @if (managers().length === 0) {
          <div class="state">Noch keine Live-Daten der Liga. Sobald ein Spieltag läuft, erscheinen hier alle Manager.</div>
        } @else {
          <ion-segment class="mode" [value]="mode()" (ionChange)="setMode($event.detail.value)">
            <ion-segment-button value="matchday"><ion-label>Spieltag</ion-label></ion-segment-button>
            <ion-segment-button value="season"><ion-label>Gesamt</ion-label></ion-segment-button>
          </ion-segment>
          <p class="hint">
            Hochrechnung: laufende Spiele nach erwarteten Punkten pro Minute, offene Spiele nach der Punkte-Prognose.
          </p>

          <div class="columns">
            <span>Manager</span>
            <span>{{ mode() === 'matchday' ? 'Prognose' : 'Gesamt-Prognose' }}</span>
          </div>
          <ion-list>
            @for (m of managers(); track m.managerId) {
              <ion-item
                button="true"
                detail="false"
                [class.me]="m.isMe"
                [class.open]="isExpanded(m)"
                (click)="toggle(m)"
                [attr.aria-expanded]="isExpanded(m)"
              >
                <div slot="start" class="rank">
                  <span class="badge num" [attr.data-rank]="rankOf(m) <= 3 ? rankOf(m) : null">{{ rankOf(m) }}</span>
                  @if (shiftOf(m); as shift) {
                    <span class="shift num" [class.trend-up]="shift > 0" [class.trend-down]="shift < 0">
                      {{ shift > 0 ? '▲' : '▼' }}{{ abs(shift) }}
                    </span>
                  }
                </div>
                <ion-label>
                  <h3>
                    {{ m.managerName }}
                    @if (!m.pointsCounted) {
                      <span class="pill warn">nicht gewertet</span>
                    }
                  </h3>
                  <p>
                    @if (m.liveCount > 0) {
                      <span class="dot"></span> {{ m.liveCount }} live ·
                    }
                    @if (m.openCount > 0) {
                      {{ m.openCount }} offen ·
                    }
                    jetzt Platz {{ mode() === 'matchday' ? m.matchdayRank : m.seasonRank }}
                  </p>
                </ion-label>
                <div slot="end" class="points">
                  @if (mode() === 'matchday') {
                    <div class="num big">{{ m.projectedPoints }}</div>
                    <div class="num now">jetzt {{ m.points }}</div>
                  } @else {
                    <div class="num big">{{ format(m.projectedSeasonPoints) }}</div>
                    <div class="num now">jetzt {{ format(m.seasonPoints) }}</div>
                  }
                </div>
              </ion-item>

              @if (isExpanded(m)) {
                <div class="detail">
                  <div class="detail-head">
                    <span>Spieler</span>
                    <span class="num">Pkt.</span>
                    <span class="num">Prognose</span>
                  </div>
                  @for (p of m.players; track p.playerId) {
                    <div
                      class="prow"
                      [class.link]="p.hasTimeline || p.hasDetail"
                      [attr.aria-expanded]="p.hasTimeline ? isOpen(m, p) : null"
                      (click)="onPlayer(m, p)"
                    >
                      <app-player-avatar
                        [playerId]="p.playerId"
                        [name]="p.playerName"
                        [position]="p.position"
                        [size]="32"
                      />
                      <div class="pname">
                        <div class="name">
                          {{ p.playerName }}
                          @if (p.hasTimeline) {
                            <span class="chev" [class.open]="isOpen(m, p)">›</span>
                          }
                        </div>
                        <div class="pstate">
                          @if (p.position && labels[p.position]; as pos) {
                            <span [class]="'pill mini pos-' + p.position">{{ pos }}</span>
                          }
                          <span [class]="'sdot ' + p.state"></span>
                          {{ stateLabel(p) }}{{ matchInfo(p) }}
                        </div>
                        <div class="events">
                          @for (e of events(p); track e.label) {
                            <span [class]="'ev ' + e.tone">{{ e.label }}</span>
                          }
                        </div>
                      </div>
                      <span class="num cur" [class.muted]="p.state !== 'Running' && p.state !== 'Finished'">
                        {{ p.state === 'NotStarted' ? '–' : p.points }}
                      </span>
                      <span class="num proj">{{ p.projectedPoints }}</span>
                    </div>
                    @if (p.hasTimeline && p.match && isOpen(m, p)) {
                      <app-live-timeline
                        [matchId]="p.match.matchId"
                        [playerId]="p.playerId"
                        [hasDetail]="p.hasDetail"
                        [version]="projection"
                      />
                    }
                  } @empty {
                    <div class="prow empty">Keine Aufstellung bekannt.</div>
                  }
                  <div class="detail-foot">
                    <span class="num">
                      {{ m.points }} → {{ m.projectedPoints }} Pkt. · Gesamt ≈ {{ format(m.projectedSeasonPoints) }}
                      (Platz {{ m.projectedSeasonRank }})
                    </span>
                    <a [routerLink]="links.manager(m.managerId)" [queryParams]="{ name: m.managerName }">Manager ›</a>
                  </div>
                </div>
              }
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
    .mode {
      margin: 8px 16px 0;
      width: auto;
    }
    .hint {
      margin: 6px 16px 2px;
      color: var(--ion-color-medium);
      font-size: 11px;
      line-height: 1.35;
    }
    .columns {
      display: flex;
      justify-content: space-between;
      padding: 6px 16px 4px;
      color: var(--ion-color-medium);
      font-size: 11px;
      text-transform: uppercase;
    }
    .rank {
      display: flex;
      flex-direction: column;
      align-items: center;
      gap: 2px;
      width: 30px;
      margin-inline-end: 12px;
    }
    .badge {
      display: grid;
      place-items: center;
      width: 28px;
      height: 28px;
      border-radius: 50%;
      background: rgba(255, 255, 255, 0.07);
      color: var(--ion-color-medium-tint);
      font-size: 13px;
      font-weight: 800;
    }
    .badge[data-rank='1'] {
      background: linear-gradient(135deg, #fde68a, #f59e0b);
      color: #422006;
    }
    .badge[data-rank='2'] {
      background: linear-gradient(135deg, #f1f5f9, #94a3b8);
      color: #1e293b;
    }
    .badge[data-rank='3'] {
      background: linear-gradient(135deg, #fdba74, #c2410c);
      color: #431407;
    }
    ion-item.me .badge:not([data-rank]) {
      background: rgba(var(--ion-color-primary-rgb), 0.25);
      color: var(--ion-color-primary-tint);
    }
    .shift {
      font-size: 10px;
      font-weight: 600;
      line-height: 1;
    }
    h3 {
      font-weight: 600 !important;
      overflow: hidden;
      text-overflow: ellipsis;
    }
    .pill.warn {
      min-width: 0;
      margin-left: 4px;
      background: rgba(var(--ion-color-warning-rgb), 0.18);
      color: var(--ion-color-warning);
      font-size: 10px;
      vertical-align: middle;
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
      margin-inline-start: 8px;
      text-align: right;
    }
    .big {
      font-size: 18px;
      font-weight: 800;
    }
    .now {
      color: var(--ion-color-medium);
      font-size: 12px;
    }
    ion-item.open {
      --border-color: transparent;
    }
    .detail {
      padding: 2px 12px 10px 16px;
      background: rgba(255, 255, 255, 0.03);
      border-bottom: 1px solid var(--ion-border-color);
    }
    .detail-head,
    .prow {
      display: grid;
      grid-template-columns: 32px minmax(0, 1fr) 40px 56px;
      align-items: center;
      column-gap: 10px;
    }
    .mini {
      min-width: 0;
      margin-right: 4px;
      padding: 0 5px;
      font-size: 10px;
      line-height: 15px;
    }
    .detail-head {
      padding: 6px 0 4px;
      color: var(--ion-color-medium);
      font-size: 10px;
      text-transform: uppercase;
    }
    .detail-head span:first-child {
      grid-column: 1 / span 2;
    }
    .detail-head .num,
    .prow .num {
      text-align: right;
    }
    .prow {
      padding: 6px 0;
      border-top: 1px solid var(--ion-border-color);
    }
    .prow.link {
      cursor: pointer;
    }
    .prow.empty {
      display: block;
      color: var(--ion-color-medium);
      font-size: 13px;
    }
    .name {
      overflow: hidden;
      font-size: 14px;
      font-weight: 600;
      text-overflow: ellipsis;
      white-space: nowrap;
    }
    .pstate {
      overflow: hidden;
      color: var(--ion-color-medium);
      font-size: 11px;
      text-overflow: ellipsis;
      white-space: nowrap;
    }
    .chev {
      display: inline-block;
      margin-left: 2px;
      color: var(--ion-color-medium);
      transition: transform 0.15s;
    }
    .chev.open {
      transform: rotate(90deg);
    }
    .events {
      display: flex;
      flex-wrap: wrap;
      gap: 4px;
      margin-top: 2px;
    }
    .ev {
      padding: 0 5px;
      border-radius: 5px;
      background: rgba(255, 255, 255, 0.08);
      color: var(--ion-color-medium);
      font-size: 10px;
    }
    .ev.good {
      color: var(--ion-color-success);
    }
    .ev.bad {
      color: var(--ion-color-danger);
    }
    .ev.warn {
      color: var(--ion-color-warning);
    }
    .sdot {
      display: inline-block;
      width: 6px;
      height: 6px;
      margin-right: 2px;
      border-radius: 50%;
      background: var(--ion-color-medium);
      vertical-align: 1px;
    }
    .sdot.Running {
      background: var(--ion-color-danger);
      animation: pulse 1.4s infinite;
    }
    .sdot.Finished {
      background: var(--ion-color-success);
    }
    .sdot.NotStarted {
      background: var(--ion-color-primary);
    }
    .sdot.NotPlaying,
    .sdot.NoMatch {
      background: transparent;
      border: 1px solid var(--ion-color-medium);
    }
    .cur {
      font-size: 14px;
    }
    .muted {
      color: var(--ion-color-medium);
    }
    .proj {
      font-size: 14px;
      font-weight: 700;
    }
    .detail-foot {
      display: flex;
      justify-content: space-between;
      align-items: center;
      gap: 8px;
      padding-top: 8px;
      border-top: 1px solid var(--ion-border-color);
      color: var(--ion-color-medium);
      font-size: 12px;
    }
    .detail-foot .num {
      white-space: normal;
    }
    .detail-foot a {
      flex: none;
      color: var(--ion-color-primary);
      font-weight: 600;
      text-decoration: none;
    }
  `,
  imports: [
    IonContent,
    IonRefresher,
    IonRefresherContent,
    IonList,
    IonItem,
    IonLabel,
    IonSegment,
    IonSegmentButton,
    IonSpinner,
    RouterLink,
    LiveMatchesComponent,
    LiveTimelineComponent,
    PlayerAvatarComponent,
  ],
})
export class LivePage implements ViewDidEnter, ViewDidLeave, OnDestroy {
  private readonly service = inject(LiveProjectionService);
  private readonly router = inject(Router);
  protected readonly links = detailLinks();
  protected readonly labels = POSITION_LABELS;
  private timer?: ReturnType<typeof setInterval>;

  protected readonly live = leagueResource(
    (leagueId) => this.service.get(leagueId),
    'Live-Punkte konnten nicht geladen werden.',
  );

  protected readonly mode = signal<RankingMode>('matchday');
  /** Manager-Hochrechnung (Standard) oder die einzelnen Spiele des Spieltags. */
  protected readonly view = signal<LiveView>('managers');
  private readonly matchesView = viewChild(LiveMatchesComponent);
  /** Aufgeklappte Manager; bleibt beim automatischen Neuladen erhalten. */
  private readonly expanded = signal<ReadonlySet<string>>(new Set());
  /** Spieler mit aufgeklappten Ereignissen, höchstens einer. */
  private readonly openPlayer = signal<string | null>(null);

  protected readonly managers = computed(() => {
    const managers = [...(this.live.value()?.managers ?? [])];
    return this.mode() === 'matchday'
      ? managers.sort((a, b) => a.projectedMatchdayRank - b.projectedMatchdayRank || a.matchdayRank - b.matchdayRank)
      : managers.sort((a, b) => a.projectedSeasonRank - b.projectedSeasonRank || a.seasonRank - b.seasonRank);
  });

  protected readonly time = relativeTime;
  protected readonly stateLabel = playerStateLabel;
  protected readonly abs = Math.abs;
  protected readonly events = (p: LiveProjectionPlayer) => summarizeEvents(p.eventKeys, p.sentOff);

  ionViewDidEnter(): void {
    void this.reloadView();
    clearInterval(this.timer);
    this.timer = setInterval(() => void this.reloadView(), REFRESH_SECONDS * 1000);
  }

  ionViewDidLeave(): void {
    clearInterval(this.timer);
  }

  ngOnDestroy(): void {
    clearInterval(this.timer);
  }

  protected async refresh(event: RefresherCustomEvent): Promise<void> {
    await this.reloadView();
    await event.target.complete();
  }

  /** Lädt nur die sichtbare Ansicht neu; die Spiele laden beim ersten Anzeigen selbst. */
  private async reloadView(): Promise<void> {
    if (this.view() === 'matches') {
      await this.matchesView()?.reload();
    } else {
      await this.live.reload();
    }
  }

  protected setView(value: unknown): void {
    const view: LiveView = value === 'matches' ? 'matches' : 'managers';
    if (view !== this.view()) {
      this.view.set(view);
      if (view === 'managers') {
        void this.live.reload();
      }
    }
  }

  protected setMode(value: unknown): void {
    this.mode.set(value === 'season' ? 'season' : 'matchday');
  }

  protected rankOf(m: LiveProjectionManager): number {
    return this.mode() === 'matchday' ? m.projectedMatchdayRank : m.projectedSeasonRank;
  }

  /** Plätze, die der Manager laut Hochrechnung gewinnt (positiv) oder verliert. */
  protected shiftOf(m: LiveProjectionManager): number {
    return this.mode() === 'matchday'
      ? m.matchdayRank - m.projectedMatchdayRank
      : m.seasonRank > 0
        ? m.seasonRank - m.projectedSeasonRank
        : 0;
  }

  protected isExpanded(m: LiveProjectionManager): boolean {
    return this.expanded().has(m.managerId);
  }

  protected toggle(m: LiveProjectionManager): void {
    const next = new Set(this.expanded());
    if (!next.delete(m.managerId)) {
      next.add(m.managerId);
    }
    this.expanded.set(next);
  }

  protected isOpen(m: LiveProjectionManager, p: LiveProjectionPlayer): boolean {
    return this.openPlayer() === `${m.managerId}:${p.playerId}`;
  }

  /** Ereignisse auf- oder zuklappen; gibt es keine, geht es direkt zur Spielerseite. */
  protected onPlayer(m: LiveProjectionManager, p: LiveProjectionPlayer): void {
    if (p.hasTimeline) {
      this.openPlayer.set(this.isOpen(m, p) ? null : `${m.managerId}:${p.playerId}`);
    } else if (p.hasDetail) {
      void this.router.navigate(this.links.player(p.playerId));
    }
  }

  protected format(value: number): string {
    return whole.format(value);
  }

  /** Gegner und, bei offenen Spielen, die Anstoßzeit: " · gg. Team Nord · Sa., 15:30". */
  protected matchInfo(p: LiveProjectionPlayer): string {
    const match = p.match;
    if (!match) {
      return '';
    }
    const opponent = match.opponent ? ` · ${match.isHome ? 'gg.' : 'bei'} ${match.opponent}` : '';
    const kickoff = p.state === 'NotStarted' ? ` · ${kickoffFormat.format(new Date(match.kickoffAt))}` : '';
    return opponent + kickoff;
  }
}
