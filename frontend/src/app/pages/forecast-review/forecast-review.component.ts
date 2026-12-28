import { DecimalPipe, PercentPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, of } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { LeagueContextService } from '../../core/league-context.service';
import { ForecastReview, ForecastReviewPlayer, POSITION_LABELS } from '../../core/models';
import { SignedNumberPipe } from '../../shared/signed-number.pipe';

type SortKey = 'playerName' | 'points' | 'deviation' | 'startProbability';

/** Wie gut die Punkte-Prognose war: gespeichert vor dem Anpfiff, verglichen mit den echten Punkten. */
@Component({
  selector: 'app-forecast-review',
  imports: [DecimalPipe, PercentPipe, SignedNumberPipe],
  templateUrl: './forecast-review.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './forecast-review.component.css',
})
export class ForecastReviewComponent {
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);
  private readonly leagueContext = inject(LeagueContextService);

  readonly review = signal<ForecastReview | null>(null);
  readonly loading = signal(true);
  readonly failed = signal(false);
  readonly onlyMine = signal(false);
  readonly sortKey = signal<SortKey>('points');
  readonly sortDesc = signal(true);
  readonly positionLabels = POSITION_LABELS;

  readonly shown = computed(() => {
    const review = this.review();
    return review?.matchdays.find((row) => row.matchdayNumber === review.matchday)?.quality ?? null;
  });

  readonly players = computed(() => {
    const key = this.sortKey();
    const direction = this.sortDesc() ? -1 : 1;
    const players = (this.review()?.players ?? []).filter((player) => !this.onlyMine() || player.isMine);
    if (key === 'playerName') {
      return players.sort((a, b) => direction * a.playerName.localeCompare(b.playerName, 'de'));
    }
    // Ohne langen Einsatz gibt es keine Abweichung; diese Spieler stehen in beiden Richtungen am Ende.
    const value = (player: ForecastReviewPlayer) => (key === 'deviation' ? this.deviation(player) : player[key]);
    return players.sort((a, b) => {
      const [left, right] = [value(a), value(b)];
      return left === null || right === null
        ? Number(left === null) - Number(right === null)
        : direction * (left - right);
    });
  });

  constructor() {
    this.leagueContext.ensureLoaded();
    effect(() => {
      const leagueId = this.leagueContext.selectedLeagueId();
      if (leagueId) {
        this.load(leagueId);
      }
    });
  }

  onMatchdayChange(event: Event): void {
    this.showMatchday(Number((event.target as HTMLSelectElement).value));
  }

  showMatchday(matchday: number): void {
    const leagueId = this.leagueContext.selectedLeagueId();
    if (leagueId) {
      this.load(leagueId, matchday);
    }
  }

  setSort(key: SortKey): void {
    if (this.sortKey() === key) {
      this.sortDesc.update((descending) => !descending);
    } else {
      this.sortKey.set(key);
      this.sortDesc.set(key !== 'playerName');
    }
  }

  openPlayer(playerId: string): void {
    this.router.navigate(['/spieler', playerId]);
  }

  /** Echte minus erwartete Punkte; null, wenn er keine 60 Minuten gespielt hat. */
  deviation(player: ForecastReviewPlayer): number | null {
    return player.playedLong ? player.points - player.pointsIfPlaying : null;
  }

  private load(leagueId: string, matchday?: number): void {
    this.loading.set(true);
    this.api
      .getForecastReview(leagueId, matchday)
      .pipe(catchError(() => of(null)))
      .subscribe((review) => {
        this.failed.set(review === null);
        this.review.set(review);
        this.loading.set(false);
      });
  }
}
