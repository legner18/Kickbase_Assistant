import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { ForecastFactor, PointsForecast } from '../../core/models';
import { SignedNumberPipe } from '../signed-number.pipe';

/** Erwartete Punkte eines Spielers mit Spanne, Einsatzchancen und Gründen. */
@Component({
  selector: 'app-points-forecast',
  imports: [DecimalPipe, SignedNumberPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let f = forecast();
    <div class="card-header">
      <h2>Punkte-Prognose</h2>
      @if (f.match; as match) {
        <span class="muted">
          ST {{ match.matchdayNumber }} · {{ match.isHome ? 'gegen' : 'bei' }} {{ match.opponentTeamName ?? '–' }}
        </span>
      }
    </div>
    <div class="numbers">
      <div>
        <div class="stat-label">Erwartet</div>
        <div class="stat">{{ f.expectedPoints | number: '1.0-0' : 'de' }}</div>
        <div class="stat-sub">mit Einsatzchance verrechnet</div>
      </div>
      <div>
        <div class="stat-label">Wenn er spielt</div>
        <div class="stat">{{ f.low }} bis {{ f.high }}</div>
        <div class="stat-sub">in zwei von drei Spielen</div>
      </div>
      <div>
        <div class="stat-label">Einsatz</div>
        <div class="stat">{{ f.startProbability * 100 | number: '1.0-0' : 'de' }} %</div>
        <div class="stat-sub">
          mindestens 60 Minuten; kürzer {{ f.substituteProbability * 100 | number: '1.0-0' : 'de' }} %, dann etwa
          {{ f.substitutePoints | number: '1.0-0' : 'de' }} Punkte
        </div>
      </div>
    </div>
    <dl>
      @for (factor of f.factors; track factor.key) {
        <div>
          <dt>
            {{ factor.label }}
            @if (reason(factor); as text) {
              <span>{{ text }}</span>
            }
          </dt>
          @if (factor.key === 'form') {
            <dd>{{ factor.points | number: '1.0-0' : 'de' }}</dd>
          } @else {
            <dd [class.positive]="factor.points > 0" [class.negative]="factor.points < 0">
              {{ rounded(factor) | signedNumber }}
            </dd>
          }
        </div>
      }
      <div class="total">
        <dt>Im Mittel, wenn er spielt</dt>
        <dd>{{ f.pointsIfPlaying | number: '1.0-0' : 'de' }}</dd>
      </div>
    </dl>
  `,
  styles: `
    .numbers {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(150px, 1fr));
      gap: 1rem;
    }

    dl {
      margin: 1rem 0 0;
      font-size: 0.9rem;
    }

    dl > div {
      display: flex;
      align-items: baseline;
      justify-content: space-between;
      gap: 1rem;
      padding: 0.5rem 0;
      border-top: 1px solid var(--gridline);
    }

    dt span {
      display: block;
      color: var(--text-muted);
      font-size: 0.8125rem;
    }

    dd {
      margin: 0;
      font-variant-numeric: tabular-nums;
    }

    .total {
      font-weight: 700;
    }
  `,
})
export class PointsForecastComponent {
  readonly forecast = input.required<PointsForecast>();

  private readonly reasons = computed<Record<string, string>>(() => ({
    form: 'Einsätze ab 60 Minuten aus dieser und der letzten Saison',
    opponent: this.forecast().match?.hasOdds ? 'Siegchance laut Wettquoten' : 'Siegchance nach den bisherigen Ergebnissen',
    chances: 'Tore im Vergleich zu seinen Torchancen',
    penalties: 'Wie oft er künftig schießt, statt wie viele er schon hatte',
    setPieces: 'Tritt Ecken oder Freistöße',
    midweek: 'Sein Verein hat wenige Tage vorher gespielt',
  }));

  protected reason(factor: ForecastFactor): string | undefined {
    return this.reasons()[factor.key];
  }

  protected rounded(factor: ForecastFactor): number {
    return Math.round(factor.points);
  }
}
