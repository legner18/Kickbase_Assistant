import { Component, computed, input, ChangeDetectionStrategy } from '@angular/core';
import { AdminChartBase } from '../admin-chart-base';
import { formatBytes, formatPercent, formatWhen } from '../admin-format';
import { HistoryAxis, linePath } from './history-axis';

export interface HistorySeries {
  label: string;
  /** peak: dieselbe Farbe wie main, aber dezent. */
  css: 'main' | 'second' | 'peak';
  values: number[];
}

const HEIGHT = 150;
const PAD_LEFT = 52;
const PAD_RIGHT = 6;
const PAD_TOP = 10;
const PAD_BOTTOM = 22;
const BASELINE = HEIGHT - PAD_BOTTOM;
const PLOT_HEIGHT = BASELINE - PAD_TOP;

/** Verlauf einer Größe als Linie: Prozentwerte immer von 0 bis 100, Datenmengen nach dem höchsten Wert. */
@Component({
  selector: 'app-admin-history-chart',
  templateUrl: './admin-history-chart.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['../admin-chart.css', './admin-history-chart.component.css'],
})
export class AdminHistoryChartComponent extends AdminChartBase {
  readonly label = input.required<string>();
  readonly unit = input.required<'percent' | 'rate'>();
  readonly series = input.required<HistorySeries[]>();
  readonly axis = input.required<HistoryAxis>();

  protected readonly height = HEIGHT;
  protected readonly plotLeft = PAD_LEFT;
  protected readonly plotTop = PAD_TOP;
  protected readonly baseline = BASELINE;

  private readonly axisStep = computed(() => {
    if (this.unit() === 'percent') {
      return 50;
    }
    const half = Math.max(1024, ...this.series().flatMap((entry) => entry.values)) / 2;
    const unit = Math.pow(1024, Math.floor(Math.log(half) / Math.log(1024)));
    return ([1, 2, 5, 10, 20, 50, 100, 200, 500].find((factor) => factor * unit >= half) ?? 1024) * unit;
  });

  protected readonly yTicks = computed(() =>
    [0, 1, 2].map((factor) => {
      const value = factor * this.axisStep();
      return { label: this.unit() === 'percent' ? `${value} %` : formatBytes(value), y: this.yOf(value) };
    }),
  );

  protected readonly xTicks = computed(() => this.axis().ticks.map((tick) => ({ ...tick, x: this.xOf(tick.time) })));
  protected readonly centers = computed(() => this.axis().times.map((time) => this.xOf(time)));

  /** Die Hauptlinie kommt zuletzt und liegt damit obenauf. */
  protected readonly lines = computed(() =>
    this.series()
      .map(({ css, values }) => ({
        css,
        path: linePath(
          this.axis().times.map((time, index) => ({ time, x: this.centers()[index], y: this.yOf(values[index]) })),
          this.axis().maxGap,
        ),
      }))
      .reverse(),
  );

  protected readonly active = computed(() => {
    const index = this.activeIndex();
    const x = this.activeCenter();
    if (index === null || x === null) {
      return null;
    }
    return {
      x,
      label: formatWhen(new Date(this.axis().times[index]).toISOString(), this.axis().end),
      values: this.series().map(({ label, css, values }) => ({
        label,
        css,
        y: this.yOf(values[index]),
        text: this.unit() === 'percent' ? formatPercent(values[index]) : `${formatBytes(values[index])}/s`,
      })),
    };
  });

  private xOf(time: number): number {
    const { start, end } = this.axis();
    return PAD_LEFT + ((time - start) / (end - start)) * (this.width() - PAD_LEFT - PAD_RIGHT);
  }

  private yOf(value: number): number {
    return BASELINE - Math.min(1, value / (2 * this.axisStep())) * PLOT_HEIGHT;
  }
}
