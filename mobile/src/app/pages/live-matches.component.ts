import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { Router } from '@angular/router';
import { IonSpinner } from '@ionic/angular';
import { firstValueFrom } from 'rxjs';
import { POSITION_LABELS } from '../core/format';
import { leagueResource } from '../core/league-resource';
import { LeagueService } from '../core/league.service';
import { detailLinks } from '../core/links';
import {
  LiveMatch,
  LiveMatchTeam,
  LiveMatchday,
  LiveMatchesService,
  LiveTeamPlayer,
  LiveTeamPoints,
  canOpenMatch,
  isMatchStale,
  matchStatusLabel,
  pointChanges,
  pointsByKey,
  summarizeEvents,
  teamKey,
} from '../core/live-matches';
import { onRefresh } from '../core/refresh.service';
import { LiveTimelineComponent } from './live-timeline.component';
import { PlayerAvatarComponent } from './player-avatar.component';
import { TeamCrestComponent } from './team-crest.component';

interface TeamPanel {
  loading: boolean;
  error: boolean;
  data: LiveTeamPoints | null;
  /** Punkteänderung je Spieler seit dem letzten Neuladen. */
  deltas: ReadonlyMap<string, number>;
}

const whole = new Intl.NumberFormat('de-DE', { maximumFractionDigits: 0 });
const clock = new Intl.DateTimeFormat('de-DE', { hour: '2-digit', minute: '2-digit' });
const kickoff = new Intl.DateTimeFormat('de-DE', { weekday: 'short', hour: '2-digit', minute: '2-digit' });

function teamEntries(matchday: LiveMatchday | null): [string, number | null][] {
  return (matchday?.matches ?? []).flatMap((m) => [
    [teamKey(m.matchId, m.home.teamId), m.home.points] as [string, number | null],
    [teamKey(m.matchId, m.away.teamId), m.away.points] as [string, number | null],
  ]);
}

/**
 * Die Bundesliga-Spiele des laufenden Spieltags im Live-Tab, wie in der Web-App: Stand, Tore und
 * Kickbase-Punkte je Mannschaft. Eine Mannschaft klappt auf und zeigt ihre Spieler mit Live-Punkten,
 * ein Spieler klappt auf und zeigt seine Ereignisse ({@link LiveTimelineComponent}).
 * Neu geladen wird über {@link reload} aus der Live-Seite (alle 30 s, solange der Tab offen ist).
 */
@Component({
  selector: 'app-live-matches',
  template: `
    @if (data.loading()) {
      <div class="state"><ion-spinner name="crescent"></ion-spinner></div>
    } @else if (data.error() && !data.value()) {
      <div class="state">{{ data.error() }}</div>
    } @else if (matches().length === 0) {
      <div class="state">Noch keine Spiele. Sobald der Spielplan geladen ist, erscheinen hier die Spiele des Spieltags.</div>
    } @else {
      <div class="head">
        <span>{{ data.value()?.matchday ? data.value()?.matchday + '. Spieltag' : 'Spieltag' }}</span>
        @if (liveCount() > 0) {
          <span class="live-tag"><span class="dot"></span>{{ liveCount() }} live</span>
        } @else if (data.value()?.nextKickoffAt; as next) {
          <span class="sub">Nächster Anpfiff {{ kickoffText(next) }}</span>
        }
      </div>

      @for (match of matches(); track match.matchId) {
        <div class="match" [class.live]="match.status === 'Live'">
          <div class="meta">
            <span [class]="'status ' + match.status">
              @if (match.status === 'Live') {
                <span class="dot"></span>
              }
              {{ statusLabel(match) }}
              @if (match.stale) {
                <span class="pill warn">Stand {{ clockText(match.pointsUpdatedAt) }}</span>
              }
            </span>
            @if (match.status !== 'NotStarted') {
              <span class="cols"><span>Pkt.</span><span>Tore</span></span>
            }
          </div>

          @for (team of [match.home, match.away]; track team.teamId) {
            <button
              type="button"
              class="team"
              [class.sel]="isSelected(match, team)"
              [disabled]="!canOpen(match)"
              [attr.aria-expanded]="isSelected(match, team)"
              (click)="toggle(match, team)"
            >
              <app-team-crest [teamId]="team.teamId" [name]="team.name" [symbol]="team.symbol" [size]="30" />
              <span class="tname">
                <span class="name">{{ team.name ?? team.symbol ?? team.teamId }}</span>
                @if (team.ownPlayerCount > 0) {
                  <span class="own">{{ team.ownPlayerCount }} eigene · {{ format(team.ownPoints) }} Punkte</span>
                }
              </span>
              @if (teamDelta(match, team); as delta) {
                <span class="delta num" [class.down]="delta < 0">{{ signed(delta) }}</span>
              }
              <span class="num tpts" [class.neg]="(team.points ?? 0) < 0">
                {{ team.points !== null ? format(team.points) : '' }}
              </span>
              <span class="num goals">{{ team.goals ?? '–' }}</span>
            </button>
          }

          @if (panelOf(match); as panel) {
            <div class="panel">
              @if (panel.loading && !panel.data) {
                <div class="pstate"><ion-spinner name="dots"></ion-spinner></div>
              } @else if (panel.error && !panel.data) {
                <div class="pstate">Spielerpunkte konnten nicht geladen werden.</div>
              } @else if (panel.data; as team) {
                @for (p of team.players; track p.playerId) {
                  <div
                    class="prow"
                    [class.me]="p.isMine"
                    [class.link]="p.hasTimeline || p.hasDetail"
                    [attr.aria-expanded]="p.hasTimeline ? isOpen(match, p) : null"
                    (click)="onPlayer(match, p)"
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
                          <span class="chev" [class.open]="isOpen(match, p)">›</span>
                        }
                      </div>
                      <div class="pmeta">
                        @if (p.position && labels[p.position]; as pos) {
                          <span [class]="'pill mini pos-' + p.position">{{ pos }}</span>
                        }
                        @if (p.isMine) {
                          <span class="pill mini primary">Ich</span>
                        } @else if (p.ownerManagerName) {
                          <span>{{ p.ownerManagerName }}</span>
                        }
                        @for (e of events(p); track e.label) {
                          <span [class]="'ev ' + e.tone">{{ e.label }}</span>
                        }
                      </div>
                    </div>
                    <span class="ppts num">
                      @if (panel.deltas.get(p.playerId); as d) {
                        <span class="delta" [class.down]="d < 0">{{ signed(d) }}</span>
                      }
                      <span [class.neg]="p.points < 0">{{ format(p.points) }}</span>
                    </span>
                  </div>
                  @if (p.hasTimeline && isOpen(match, p)) {
                    <app-live-timeline
                      [matchId]="match.matchId"
                      [playerId]="p.playerId"
                      [hasDetail]="p.hasDetail"
                      [version]="team"
                    />
                  }
                } @empty {
                  <div class="pstate">Noch keine Spielerpunkte für diese Mannschaft.</div>
                }
                @if (team.pointsUpdatedAt) {
                  <div class="pfoot">Stand {{ clockText(team.pointsUpdatedAt) }} Uhr</div>
                }
              }
            </div>
          }
        </div>
      }
    }
  `,
  styles: `
    .head{display:flex;justify-content:space-between;align-items:baseline;gap:8px;margin:14px 16px 8px;font-weight:700}
    .sub{color:var(--ion-color-medium);font-size:12px;font-weight:400;text-align:right}
    .live-tag{color:var(--ion-color-danger);font-size:12px}
    .dot{display:inline-block;width:7px;height:7px;margin-right:4px;border-radius:50%;background:var(--ion-color-danger);animation:pulse 1.4s infinite}
    @keyframes pulse{50%{opacity:.3}}
    .match{margin:0 12px 10px;padding:8px 4px 4px;border:1px solid rgba(255,255,255,.06);border-radius:14px;background:var(--ion-card-background)}
    .match.live{border-color:rgba(var(--ion-color-danger-rgb),.35);background:linear-gradient(180deg,rgba(var(--ion-color-danger-rgb),.08),transparent 56px),var(--ion-card-background)}
    .meta{display:flex;justify-content:space-between;align-items:center;padding:0 8px 4px;min-height:22px}
    .status{display:inline-flex;align-items:center;gap:4px;color:var(--ion-color-medium);font-size:12px;font-weight:600}
    .status.Live{color:var(--ion-color-danger)}
    .meta .pill,.mini{min-width:0}
    .mini{padding:0 5px;font-size:10px;line-height:15px}
    .pill.warn{background:rgba(var(--ion-color-warning-rgb),.18);color:var(--ion-color-warning);font-size:10px}
    .cols{display:flex;color:var(--ion-color-medium);font-size:10px;text-transform:uppercase}
    .cols span{width:44px;text-align:right}
    .cols span+span{width:30px}
    .team{display:flex;align-items:center;gap:10px;width:100%;padding:6px 8px;border:0;border-radius:10px;background:transparent;color:inherit;font:inherit;text-align:left}
    .team.sel{background:rgba(var(--ion-color-primary-rgb),.12)}
    .team:disabled{opacity:1}
    .tname{display:flex;flex:1;flex-direction:column;min-width:0}
    .name{overflow:hidden;font-size:14px;font-weight:600;text-overflow:ellipsis;white-space:nowrap}
    .own{color:var(--ion-color-success);font-size:11px}
    .delta{color:var(--ion-color-success);font-size:11px;font-weight:700}
    .delta.down,.neg{color:var(--ion-color-danger)}
    .tpts{width:44px;color:var(--ion-color-medium-tint);font-size:14px;text-align:right}
    .goals{width:30px;font-size:20px;font-weight:800;text-align:right}
    .panel{margin:4px 4px 2px;border-top:1px solid var(--ion-border-color)}
    .pstate,.pfoot{padding:10px 8px;color:var(--ion-color-medium);font-size:12px;text-align:center}
    .pfoot{padding:6px 8px 2px;text-align:right;font-size:11px}
    .prow{display:grid;grid-template-columns:32px minmax(0,1fr) auto;align-items:center;column-gap:10px;padding:6px;border-bottom:1px solid var(--ion-border-color)}
    .prow.me{background:rgba(var(--ion-color-primary-rgb),.1)}
    .prow.link{cursor:pointer}
    .pmeta{display:flex;flex-wrap:wrap;align-items:center;gap:4px;margin-top:1px;color:var(--ion-color-medium);font-size:11px}
    .ev{padding:0 5px;border-radius:5px;background:rgba(255,255,255,.08);font-size:10px}
    .ev.good{color:var(--ion-color-success)}
    .ev.bad{color:var(--ion-color-danger)}
    .ev.warn{color:var(--ion-color-warning)}
    .chev{display:inline-block;margin-left:2px;color:var(--ion-color-medium);transition:transform .15s}
    .chev.open{transform:rotate(90deg)}
    .ppts{display:flex;align-items:baseline;gap:6px;font-size:15px;font-weight:700}
  `,
  imports: [IonSpinner, LiveTimelineComponent, PlayerAvatarComponent, TeamCrestComponent],
})
export class LiveMatchesComponent {
  private readonly service = inject(LiveMatchesService);
  private readonly leagues = inject(LeagueService);
  private readonly router = inject(Router);
  private readonly links = detailLinks();
  protected readonly labels = POSITION_LABELS;

  protected readonly data = leagueResource(
    (leagueId) => this.service.matchday(leagueId),
    'Spiele konnten nicht geladen werden.',
    { autoRefresh: false },
  );

  /** Aufgeklappte Mannschaft je Spiel (Spiel-Id → Mannschafts-Id). */
  private readonly selected = signal<ReadonlyMap<string, string>>(new Map());
  /** Spieler mit aufgeklappten Ereignissen, höchstens einer. */
  private readonly openPlayer = signal<string | null>(null);
  private readonly panels = signal<ReadonlyMap<string, TeamPanel>>(new Map());
  /** Punkteänderung je Mannschaft seit dem letzten Neuladen. */
  private readonly teamDeltas = signal<ReadonlyMap<string, number>>(new Map());

  protected readonly matches = computed(() => {
    const now = Date.now();
    return (this.data.value()?.matches ?? []).map((m) => ({ ...m, stale: isMatchStale(m, now) }));
  });

  protected readonly liveCount = computed(() => this.matches().filter((m) => m.status === 'Live').length);

  protected readonly statusLabel = matchStatusLabel;
  protected readonly canOpen = canOpenMatch;
  protected readonly events = (p: LiveTeamPlayer) => summarizeEvents(p.eventKeys, p.sentOff);

  constructor() {
    // Andere Liga: Aufgeklapptes und Änderungen gehören zur alten Liga.
    effect(() => {
      this.leagues.selectedId();
      untracked(() => {
        this.selected.set(new Map());
        this.panels.set(new Map());
        this.teamDeltas.set(new Map());
      });
    });
    // Nicht nur die Spiele, auch aufgeklappte Mannschaften und die Änderungen dazu.
    onRefresh(() => void this.reload());
  }

  /** Spiele und aufgeklappte Mannschaften neu laden; die alten Daten bleiben bis dahin stehen. */
  async reload(): Promise<void> {
    const leagueId = this.leagues.selectedId();
    if (!leagueId) {
      return;
    }
    const before = pointsByKey(teamEntries(this.data.value()));
    const teams = [...this.selected()].map(([matchId, teamId]) => this.loadTeam(leagueId, matchId, teamId, true));
    await Promise.all([this.data.reload(), ...teams]);
    if (this.leagues.selectedId() === leagueId) {
      this.teamDeltas.set(pointChanges(before, teamEntries(this.data.value())));
    }
  }

  protected isSelected(match: LiveMatch, team: LiveMatchTeam): boolean {
    return this.selected().get(match.matchId) === team.teamId;
  }

  protected panelOf(match: LiveMatch): TeamPanel | null {
    const teamId = this.selected().get(match.matchId);
    return teamId ? (this.panels().get(teamKey(match.matchId, teamId)) ?? null) : null;
  }

  protected teamDelta(match: LiveMatch, team: LiveMatchTeam): number {
    return this.teamDeltas().get(teamKey(match.matchId, team.teamId)) ?? 0;
  }

  protected toggle(match: LiveMatch, team: LiveMatchTeam): void {
    const leagueId = this.leagues.selectedId();
    if (!leagueId || !canOpenMatch(match)) {
      return;
    }
    const next = new Map(this.selected());
    if (next.get(match.matchId) === team.teamId) {
      next.delete(match.matchId);
      this.selected.set(next);
      return;
    }
    next.set(match.matchId, team.teamId);
    this.selected.set(next);
    void this.loadTeam(leagueId, match.matchId, team.teamId, false);
  }

  protected isOpen(match: LiveMatch, p: LiveTeamPlayer): boolean {
    return this.openPlayer() === teamKey(match.matchId, p.playerId);
  }

  /** Ereignisse auf- oder zuklappen; gibt es keine, geht es direkt zur Spielerseite. */
  protected onPlayer(match: LiveMatch, p: LiveTeamPlayer): void {
    if (p.hasTimeline) {
      this.openPlayer.set(this.isOpen(match, p) ? null : teamKey(match.matchId, p.playerId));
    } else if (p.hasDetail) {
      void this.router.navigate(this.links.player(p.playerId));
    }
  }

  protected format(value: number): string {
    return whole.format(value);
  }

  protected signed(value: number): string {
    return value > 0 ? `+${whole.format(value)}` : `−${whole.format(-value)}`;
  }

  protected clockText(iso: string | null): string {
    return iso ? clock.format(new Date(iso)) : '';
  }

  protected kickoffText(iso: string): string {
    return kickoff.format(new Date(iso));
  }

  private async loadTeam(leagueId: string, matchId: string, teamId: string, silent: boolean): Promise<void> {
    const key = teamKey(matchId, teamId);
    const previous = this.panels().get(key);
    if (!silent || !previous) {
      this.setPanel(key, { loading: true, error: false, data: previous?.data ?? null, deltas: new Map() });
    }
    try {
      const data = await firstValueFrom(this.service.team(leagueId, matchId, teamId));
      if (this.leagues.selectedId() !== leagueId) {
        return;
      }
      const entries = data.players.map((p) => [p.playerId, p.points] as const);
      const before = previous?.data ? pointsByKey(previous.data.players.map((p) => [p.playerId, p.points] as const)) : null;
      const deltas = silent && before ? pointChanges(before, entries) : new Map<string, number>();
      this.setPanel(key, { loading: false, error: false, data, deltas });
    } catch {
      if (this.leagues.selectedId() === leagueId) {
        const current = this.panels().get(key);
        this.setPanel(key, { loading: false, error: true, data: current?.data ?? null, deltas: new Map() });
      }
    }
  }

  private setPanel(key: string, panel: TeamPanel): void {
    const next = new Map(this.panels());
    next.set(key, panel);
    this.panels.set(next);
  }
}
