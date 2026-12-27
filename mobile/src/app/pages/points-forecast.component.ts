import { Component, computed, input } from '@angular/core';

import { forecastReason, type PointsForecast } from '../core/points-forecast';

/** Erwartete Punkte auf der Spielerseite: Spanne, Einsatzchancen und Gründe. */
@Component({
  selector: 'app-points-forecast',
  template: `
    @let f = forecast();
    <div class="numbers">
      <div>
        <div class="label">Erwartet</div>
        <div class="value num">{{ round(f.expectedPoints) }}</div>
        <div class="sub">mit Einsatzchance</div>
      </div>
      <div>
        <div class="label">Wenn er spielt</div>
        <div class="value num">{{ f.low }} bis {{ f.high }}</div>
        <div class="sub">in 2 von 3 Spielen</div>
      </div>
      <div>
        <div class="label">Einsatz</div>
        <div class="value num">{{ round(f.startProbability * 100) }} %</div>
        <div class="sub">ab 60 Minuten</div>
      </div>
    </div>
    <dl>
      @for (row of rows(); track row.key) {
        <div>
          <dt>
            {{ row.label }}
            @if (row.reason) {
              <span class="sub">{{ row.reason }}</span>
            }
          </dt>
          <dd class="num" [class]="row.trend">{{ row.points }}</dd>
        </div>
      }
      <div class="total">
        <dt>Im Mittel, wenn er spielt</dt>
        <dd class="num">{{ round(f.pointsIfPlaying) }}</dd>
      </div>
    </dl>
    @if (f.substituteProbability > 0) {
      <p class="sub">
        Kürzerer Einsatz: {{ round(f.substituteProbability * 100) }} %, dann etwa {{ round(f.substitutePoints) }} Punkte
      </p>
    }
  `,
  styles: `
    :host {
      display: block;
      margin: 0 12px;
      padding: 12px;
      border: 1px solid rgba(255, 255, 255, 0.06);
      border-radius: 14px;
      background: var(--ion-card-background);
    }
    .numbers {
      display: grid;
      grid-template-columns: auto auto auto;
      justify-content: space-between;
      gap: 8px;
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
    .sub {
      display: block;
      color: var(--ion-color-medium);
      font-size: 12px;
    }
    dl {
      margin: 10px 0 0;
      font-size: 14px;
    }
    dl > div {
      display: flex;
      align-items: baseline;
      justify-content: space-between;
      gap: 12px;
      padding: 7px 0;
      border-top: 1px solid rgba(255, 255, 255, 0.06);
    }
    dd {
      margin: 0;
      font-weight: 600;
    }
    .total {
      font-weight: 700;
    }
    p {
      margin: 0;
    }
  `,
})
export class PointsForecastComponent {
  readonly forecast = input.required<PointsForecast>();

  protected readonly rows = computed(() =>
    this.forecast().factors.map((factor) => {
      const points = Math.round(factor.points);
      const isBase = factor.key === 'form';
      return {
        key: factor.key,
        label: factor.label,
        reason: forecastReason(factor, this.forecast()),
        points: isBase || points === 0 ? `${points}` : points > 0 ? `+${points}` : `−${-points}`,
        trend: isBase || points === 0 ? '' : points > 0 ? 'trend-up' : 'trend-down',
      };
    }),
  );

  protected round(value: number): number {
    return Math.round(value);
  }
}
