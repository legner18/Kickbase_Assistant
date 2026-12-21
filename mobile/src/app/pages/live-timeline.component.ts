import { Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { IonSpinner } from '@ionic/angular';
import { LeagueService } from '../core/league.service';
import { detailLinks } from '../core/links';
import { LiveMatchesService, LivePlayerTimeline, isBigEvent } from '../core/live-matches';

const clock = new Intl.DateTimeFormat('de-DE', { hour: '2-digit', minute: '2-digit', second: '2-digit' });

/**
 * Wie die Live-Punkte eines Spielers zusammenkommen: jedes Ereignis mit Minute und Punkten, das neueste
 * zuerst. Die vielen kleinen (Pässe, Zweikämpfe) lassen sich ausblenden. Klappt im Live-Tab unter dem
 * Spieler auf und lädt neu, sobald die Liste darüber neu geladen hat (`version`).
 */
@Component({
  selector: 'app-live-timeline',
  template: `
    @if (timeline(); as data) {
      <div class="bar">
        <span>
          <strong class="num" [class.neg]="sum() < 0">{{ signed(sum()) }}</strong> aus {{ scoring() }}
          {{ scoring() === 1 ? 'Ereignis' : 'Ereignissen' }}
        </span>
        @if (small().count > 0) {
          <button type="button" (click)="bigOnly.set(!bigOnly())">{{ bigOnly() ? 'Alle zeigen' : 'Nur große' }}</button>
        }
      </div>
      @for (e of visible(); track e.eventId) {
        <div class="event" [class.big]="big(e)">
          <span class="num minute">{{ e.minute }}′</span>
          <span class="title">{{ e.title ?? 'Ereignis' }}</span>
          <span class="num pts" [class.neg]="e.points < 0">{{ e.points !== 0 ? signed(e.points) : '' }}</span>
        </div>
      } @empty {
        @if (data.events.length === 0) {
          <div class="note">Noch keine Ereignisse.</div>
        }
      }
      @if (bigOnly() && small().count > 0) {
        <div class="note">{{ small().count }} kleinere ausgeblendet (zusammen {{ signed(small().points) }})</div>
      }
      @if (data.points !== sum()) {
        <div class="note">Kickbase zählt schon {{ data.points }} Punkte – die Ereignisse dazu folgen gleich.</div>
      }
    } @else if (failed()) {
      <div class="note">Ereignisse konnten nicht geladen werden.</div>
    } @else {
      <div class="note"><ion-spinner name="dots"></ion-spinner></div>
    }
    <div class="foot">
      <span>{{ stand() }}</span>
      @if (hasDetail()) {
        <a [routerLink]="links.player(playerId())">Spielerseite ›</a>
      }
    </div>
  `,
  styles: `
    :host {
      display: block;
      padding: 6px 8px 8px 42px;
      background: rgba(255, 255, 255, 0.03);
      font-size: 12px;
    }
    .bar,
    .foot {
      display: flex;
      justify-content: space-between;
      align-items: center;
      gap: 8px;
    }
    .bar {
      padding-bottom: 4px;
    }
    strong {
      color: var(--ion-color-success);
      font-size: 14px;
    }
    button {
      padding: 4px 8px;
      border: 0;
      border-radius: 8px;
      background: rgba(255, 255, 255, 0.08);
      color: var(--ion-color-primary);
      font: inherit;
      font-weight: 600;
    }
    .event {
      display: grid;
      grid-template-columns: 30px minmax(0, 1fr) auto;
      column-gap: 8px;
      padding: 3px 0;
      color: var(--ion-color-medium-tint);
    }
    .event.big {
      color: var(--ion-text-color);
      font-weight: 700;
    }
    .minute {
      color: var(--ion-color-medium);
      font-weight: 400;
      text-align: right;
    }
    .pts {
      color: var(--ion-color-success);
      text-align: right;
    }
    strong.neg,
    .pts.neg {
      color: var(--ion-color-danger);
    }
    .note {
      padding: 4px 0;
      color: var(--ion-color-medium);
    }
    .foot {
      margin-top: 4px;
      color: var(--ion-color-medium);
      font-size: 11px;
    }
    a {
      padding: 4px 0;
      color: var(--ion-color-primary);
      font-size: 12px;
      font-weight: 600;
      text-decoration: none;
    }
  `,
  imports: [IonSpinner, RouterLink],
})
export class LiveTimelineComponent {
  readonly matchId = input.required<string>();
  readonly playerId = input.required<string>();
  /** Es gibt eine Spielerseite, auf die verlinkt werden kann. */
  readonly hasDetail = input(false);
  /** Ändert sich, wenn die Liste darüber neu geladen hat. */
  readonly version = input<unknown>();

  private readonly service = inject(LiveMatchesService);
  private readonly leagues = inject(LeagueService);
  protected readonly links = detailLinks();

  protected readonly timeline = signal<LivePlayerTimeline | null>(null);
  protected readonly failed = signal(false);
  protected readonly bigOnly = signal(false);

  private readonly events = computed(() => this.timeline()?.events ?? []);
  protected readonly visible = computed(() => (this.bigOnly() ? this.events().filter(isBigEvent) : this.events()));
  protected readonly sum = computed(() => this.events().reduce((sum, e) => sum + e.points, 0));
  protected readonly scoring = computed(() => this.events().filter((e) => e.points !== 0).length);
  protected readonly small = computed(() => {
    const small = this.events().filter((e) => !isBigEvent(e));
    return { count: small.length, points: small.reduce((sum, e) => sum + e.points, 0) };
  });
  protected readonly stand = computed(() => {
    const fetchedAt = this.timeline()?.fetchedAt;
    return fetchedAt ? `Stand ${clock.format(new Date(fetchedAt))} Uhr` : '';
  });
  protected readonly big = isBigEvent;

  constructor() {
    effect((onCleanup) => {
      this.version();
      const matchId = this.matchId();
      const playerId = this.playerId();
      const leagueId = untracked(this.leagues.selectedId);
      if (!leagueId) {
        return;
      }
      // Beim Neuladen bleiben die alten Ereignisse stehen, auch wenn es schiefgeht.
      const request = untracked(() => this.service.timeline(leagueId, matchId, playerId)).subscribe({
        next: (timeline) => {
          this.timeline.set(timeline);
          this.failed.set(false);
        },
        error: () => this.failed.set(true),
      });
      onCleanup(() => request.unsubscribe());
    });
  }

  protected signed(points: number): string {
    return points > 0 ? `+${points}` : points < 0 ? `−${-points}` : '0';
  }
}
