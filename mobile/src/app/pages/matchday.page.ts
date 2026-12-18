import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import {
  IonButton,
  IonContent,
  IonIcon,
  IonRefresher,
  IonRefresherContent,
  IonSpinner,
  RefresherCustomEvent,
} from '@ionic/angular';
import { addIcons } from 'ionicons';
import { chevronBack, chevronForward } from 'ionicons/icons';
import { firstValueFrom } from 'rxjs';
import { ApiService } from '../core/api.service';
import { LeagueService } from '../core/league.service';
import { MatchdayMatch, MatchdayOverview } from '../core/models';
import { onRefresh } from '../core/refresh.service';
import { TeamCrestComponent } from './team-crest.component';

interface DayGroup {
  label: string;
  matches: MatchdayMatch[];
}

/** Tab 8: Spiele des Spieltags; startet beim aktuellen und blättert vor und zurück. */
@Component({
  selector: 'app-matchday',
  template: `
    <ion-content>
      <ion-refresher slot="fixed" (ionRefresh)="refresh($event)">
        <ion-refresher-content></ion-refresher-content>
      </ion-refresher>

      @if (data(); as day) {
        @if (day.matchdayNumber ?? day.currentMatchday) {
          <div class="pager">
            <ion-button fill="clear" [disabled]="!previous()" (click)="go(previous())" aria-label="Vorheriger Spieltag">
              <ion-icon slot="icon-only" name="chevron-back"></ion-icon>
            </ion-button>
            <strong>{{ day.matchdayNumber ?? day.currentMatchday }}. Spieltag</strong>
            <ion-button fill="clear" [disabled]="!next()" (click)="go(next())" aria-label="Nächster Spieltag">
              <ion-icon slot="icon-only" name="chevron-forward"></ion-icon>
            </ion-button>
          </div>
        }
      }

      @if (loading()) {
        <div class="state"><ion-spinner name="crescent"></ion-spinner></div>
      } @else if (error()) {
        <div class="state">{{ error() }}</div>
      } @else if (groups().length === 0) {
        <div class="state">Noch keine Spiele für diesen Spieltag.</div>
      } @else {
        @for (group of groups(); track group.label) {
          <div class="section-title">{{ group.label }}</div>
          <div class="card">
            @for (m of group.matches; track m.matchId) {
              <div class="match" [class.live]="m.status === 'Live'">
                <div class="row">
                  <span class="team home">{{ m.homeTeamName ?? m.homeTeamSymbol }}</span>
                  <app-team-crest
                    [teamId]="m.homeTeamId"
                    [name]="m.homeTeamName"
                    [symbol]="m.homeTeamSymbol"
                    [size]="26"
                  />
                  <span class="score num">
                    @if (m.status === 'NotStarted') {
                      {{ kickoff(m.kickoffAt) }}
                    } @else {
                      {{ m.homeGoals ?? 0 }} : {{ m.awayGoals ?? 0 }}
                    }
                  </span>
                  <app-team-crest
                    [teamId]="m.awayTeamId"
                    [name]="m.awayTeamName"
                    [symbol]="m.awayTeamSymbol"
                    [size]="26"
                  />
                  <span class="team">{{ m.awayTeamName ?? m.awayTeamSymbol }}</span>
                </div>
                @if (m.status === 'Live' && m.minute) {
                  <div class="row sub">
                    <span class="minute"><span class="dot"></span>{{ m.minute }}'</span>
                  </div>
                } @else if (m.homeTeamPoints !== null || m.awayTeamPoints !== null) {
                  <div class="row sub num">
                    <span class="home">{{ m.homeTeamPoints ?? 0 }} Pkt.</span>
                    <span class="away">{{ m.awayTeamPoints ?? 0 }} Pkt.</span>
                  </div>
                }
              </div>
            }
          </div>
        }
      }
    </ion-content>
  `,
  styles: `
    .pager {
      display: flex;
      align-items: center;
      justify-content: space-between;
      margin: 10px 12px 0;
      border: 1px solid rgba(255, 255, 255, 0.06);
      border-radius: 14px;
      background: var(--ion-card-background);
      font-size: 16px;
    }
    .card {
      margin: 0 12px;
      overflow: hidden;
      border: 1px solid rgba(255, 255, 255, 0.06);
      border-radius: 14px;
      background: var(--ion-card-background);
    }
    .match {
      padding: 10px 12px;
      border-top: 1px solid var(--ion-border-color);
    }
    .match:first-child {
      border-top: 0;
    }
    .match.live {
      background: rgba(239, 68, 68, 0.06);
    }
    .row {
      display: grid;
      grid-template-columns: minmax(0, 1fr) 26px 64px 26px minmax(0, 1fr);
      align-items: center;
      gap: 6px;
    }
    .team {
      overflow: hidden;
      font-size: 14px;
      font-weight: 600;
      text-overflow: ellipsis;
      white-space: nowrap;
    }
    .home {
      text-align: right;
    }
    .score {
      padding: 4px 0;
      border-radius: 8px;
      background: rgba(255, 255, 255, 0.06);
      font-weight: 800;
      text-align: center;
    }
    .live .score {
      background: rgba(239, 68, 68, 0.18);
      color: var(--ion-color-danger);
    }
    .sub {
      margin-top: 4px;
      color: var(--ion-color-medium);
      font-size: 12px;
    }
    .away {
      grid-column: 5;
    }
    .minute {
      grid-column: 3;
      color: var(--ion-color-danger);
      font-weight: 700;
      text-align: center;
    }
    .dot {
      display: inline-block;
      width: 6px;
      height: 6px;
      margin: 0 4px 1px 0;
      border-radius: 50%;
      background: currentColor;
      animation: pulse 1.4s infinite;
    }
    @keyframes pulse {
      50% {
        opacity: 0.3;
      }
    }
  `,
  imports: [IonContent, IonRefresher, IonRefresherContent, IonButton, IonIcon, IonSpinner, TeamCrestComponent],
})
export class MatchdayPage {
  private readonly api = inject(ApiService);
  private readonly leagues = inject(LeagueService);

  protected readonly data = signal<MatchdayOverview | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  private readonly matchday = signal<number | undefined>(undefined);
  private request = 0;

  protected readonly previous = computed(() => this.neighbour(-1));
  protected readonly next = computed(() => this.neighbour(1));

  protected readonly groups = computed<DayGroup[]>(() => {
    const matches = [...(this.data()?.matches ?? [])].sort((a, b) => a.kickoffAt.localeCompare(b.kickoffAt));
    const groups: DayGroup[] = [];
    for (const match of matches) {
      const label = new Date(match.kickoffAt).toLocaleDateString('de-DE', {
        weekday: 'long',
        day: '2-digit',
        month: '2-digit',
      });
      const group = groups.at(-1);
      if (group?.label === label) {
        group.matches.push(match);
      } else {
        groups.push({ label, matches: [match] });
      }
    }
    return groups;
  });

  constructor() {
    addIcons({ chevronBack, chevronForward });
    effect(() => {
      const leagueId = this.leagues.selectedId();
      const matchday = this.matchday();
      untracked(() => void this.load(leagueId, matchday));
    });
    onRefresh(() => {
      // Lädt gerade ein anderer Spieltag, kommt er ohnehin frisch.
      if (!this.loading()) {
        void this.load(this.leagues.selectedId(), this.matchday(), true);
      }
    });
  }

  protected go(matchday: number | null): void {
    if (matchday) {
      this.matchday.set(matchday);
    }
  }

  protected kickoff(iso: string): string {
    return new Date(iso).toLocaleTimeString('de-DE', { hour: '2-digit', minute: '2-digit' });
  }

  protected async refresh(event: RefresherCustomEvent): Promise<void> {
    await this.load(this.leagues.selectedId(), this.matchday());
    await event.target.complete();
  }

  private neighbour(step: -1 | 1): number | null {
    const day = this.data();
    if (!day) {
      return null;
    }
    const current = day.matchdayNumber ?? day.currentMatchday;
    if (!current) {
      return null;
    }
    const index = day.availableMatchdays.indexOf(current);
    return day.availableMatchdays[index + step] ?? null;
  }

  /** `silent`: ohne Ladeanzeige und Fehlermeldung, der alte Stand bleibt stehen, bis der neue da ist. */
  private async load(leagueId: string | null, matchday: number | undefined, silent = false): Promise<void> {
    if (!leagueId) {
      return;
    }
    const current = ++this.request;
    if (!silent) {
      this.loading.set(true);
    }
    try {
      const data = await firstValueFrom(this.api.getMatchday(leagueId, matchday));
      if (current === this.request) {
        this.data.set(data);
        this.error.set(null);
      }
    } catch {
      if (current === this.request && !(silent && this.data())) {
        this.error.set('Spieltag konnte nicht geladen werden.');
      }
    } finally {
      if (current === this.request) {
        this.loading.set(false);
      }
    }
  }
}
