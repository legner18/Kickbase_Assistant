import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import {
  IonButton,
  IonContent,
  IonIcon,
  IonItem,
  IonLabel,
  IonList,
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
          <ion-list>
            @for (m of group.matches; track m.matchId) {
              <ion-item>
                <ion-label>
                  <div class="match">
                    <span class="team home">{{ m.homeTeamName ?? m.homeTeamSymbol }}</span>
                    <span class="score num" [class.live]="m.status === 'Live'">
                      @if (m.status === 'NotStarted') {
                        {{ kickoff(m.kickoffAt) }}
                      } @else {
                        {{ m.homeGoals ?? 0 }} : {{ m.awayGoals ?? 0 }}
                      }
                    </span>
                    <span class="team away">{{ m.awayTeamName ?? m.awayTeamSymbol }}</span>
                  </div>
                  @if (m.status === 'Live' && m.minute) {
                    <p class="minute">{{ m.minute }}'</p>
                  } @else if (m.homeTeamPoints !== null || m.awayTeamPoints !== null) {
                    <p class="minute">{{ m.homeTeamPoints ?? 0 }} Pkt. · {{ m.awayTeamPoints ?? 0 }} Pkt.</p>
                  }
                </ion-label>
              </ion-item>
            }
          </ion-list>
        }
      }
    </ion-content>
  `,
  styles: `
    .pager {
      display: flex;
      align-items: center;
      justify-content: space-between;
      margin: 8px 8px 0;
    }
    .match {
      display: grid;
      grid-template-columns: 1fr 72px 1fr;
      align-items: center;
      gap: 8px;
    }
    .team {
      overflow: hidden;
      font-weight: 600;
      text-overflow: ellipsis;
      white-space: nowrap;
    }
    .home {
      text-align: right;
    }
    .score {
      padding: 4px 0;
      border-radius: 6px;
      background: rgba(255, 255, 255, 0.06);
      font-weight: 700;
      text-align: center;
    }
    .score.live {
      background: rgba(239, 68, 68, 0.18);
      color: var(--ion-color-danger);
    }
    .minute {
      margin-top: 4px !important;
      font-size: 12px !important;
      text-align: center;
    }
  `,
  imports: [
    IonContent,
    IonRefresher,
    IonRefresherContent,
    IonButton,
    IonIcon,
    IonList,
    IonItem,
    IonLabel,
    IonSpinner,
  ],
})
export class MatchdayPage {
  private readonly api = inject(ApiService);
  private readonly leagues = inject(LeagueService);

  protected readonly data = signal<MatchdayOverview | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  private readonly matchday = signal<number | undefined>(undefined);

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

  private async load(leagueId: string | null, matchday: number | undefined): Promise<void> {
    if (!leagueId) {
      return;
    }
    this.loading.set(true);
    try {
      this.data.set(await firstValueFrom(this.api.getMatchday(leagueId, matchday)));
      this.error.set(null);
    } catch {
      this.error.set('Spieltag konnte nicht geladen werden.');
    } finally {
      this.loading.set(false);
    }
  }
}
