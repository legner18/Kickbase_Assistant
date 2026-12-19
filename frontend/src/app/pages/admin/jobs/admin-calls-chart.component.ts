import { DecimalPipe } from '@angular/common';
import { Component, computed, input, ChangeDetectionStrategy } from '@angular/core';
import { AdminChartBase } from '../admin-chart-base';
import { formatDay } from '../admin-format';
import { KickbaseHour } from '../admin-models';

type SegmentKind = 'ok' | 'failed' | 'blocked';

const HEIGHT = 190;
const PAD_LEFT = 40;
const PAD_RIGHT = 2;
const PAD_TOP = 12;
const PAD_BOTTOM = 24;
const BASELINE = HEIGHT - PAD_BOTTOM;
const PLOT_HEIGHT = BASELINE - PAD_TOP;
const MAX_BAR_WIDTH = 24;
const SEGMENT_GAP = 2;
const MIN_SEGMENT_HEIGHT = 3;

function barPath(x: number, top: number, width: number, height: number, rounded: boolean): string {
  const radius = rounded ? Math.min(4, width / 2, height) : 0;
  return (
    `M${x},${top + height}V${top + radius}Q${x},${top} ${x + radius},${top}` +
    `H${x + width - radius}Q${x + width},${top} ${x + width},${top + radius}V${top + height}Z`
  );
}

/** Kickbase-Aufrufe je Stunde als gestapelte Balken: geklappt, Fehler, geblockt. */
@Component({
  selector: 'app-admin-calls-chart',
  imports: [DecimalPipe],
  templateUrl: './admin-calls-chart.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['../admin-chart.css', './admin-calls-chart.component.css'],
})
export class AdminCallsChartComponent extends AdminChartBase {
  readonly hours = input.required<KickbaseHour[]>();

  protected readonly height = HEIGHT;
  protected readonly plotLeft = PAD_LEFT;
  protected readonly plotTop = PAD_TOP;
  protected readonly plotHeight = PLOT_HEIGHT;

  private readonly axisStep = computed(() => {
    const half = Math.max(2, ...this.hours().map((hour) => hour.calls)) / 2;
    const magnitude = Math.pow(10, Math.floor(Math.log10(half)));
    return [1, 2, 3, 4, 5, 6, 8, 10].map((factor) => factor * magnitude).find((step) => step >= half) ?? half;
  });

  protected readonly yTicks = computed(() =>
    [0, 1, 2].map((factor) => ({ value: factor * this.axisStep(), y: BASELINE - (factor / 2) * PLOT_HEIGHT })),
  );

  protected readonly bars = computed(() => {
    const band = (this.width() - PAD_LEFT - PAD_RIGHT) / Math.max(1, this.hours().length);
    const barWidth = Math.max(2, Math.min(MAX_BAR_WIDTH, band - SEGMENT_GAP));
    const scale = PLOT_HEIGHT / (2 * this.axisStep());

    return this.hours().map((hour, index) => {
      const left = PAD_LEFT + index * band;
      const hourOfDay = new Date(hour.hour).getHours();
      return {
        hour,
        left,
        band,
        center: left + band / 2,
        segments: this.segmentsOf(hour, left + (band - barWidth) / 2, barWidth, scale),
        axisLabel: hourOfDay % 6 === 0 ? `${hourOfDay} Uhr` : null,
      };
    });
  });

  protected readonly centers = computed(() => this.bars().map((bar) => bar.center));

  protected readonly active = computed(() => {
    const index = this.activeIndex();
    const bar = index === null ? undefined : this.bars()[index];
    return bar ? { ...bar, label: this.labelOf(bar.hour) } : null;
  });

  protected readonly tableRows = computed(() =>
    this.hours()
      .map((hour) => ({ ...hour, label: this.labelOf(hour) }))
      .reverse(),
  );

  private labelOf(hour: KickbaseHour): string {
    const start = new Date(hour.hour);
    return `${formatDay(start, Date.now())} ${start.getHours()}–${start.getHours() + 1} Uhr`;
  }

  private segmentsOf(hour: KickbaseHour, x: number, width: number, scale: number): { kind: SegmentKind; path: string }[] {
    const all: { kind: SegmentKind; calls: number }[] = [
      { kind: 'ok', calls: hour.calls - hour.failed - hour.blocked },
      { kind: 'failed', calls: hour.failed },
      { kind: 'blocked', calls: hour.blocked },
    ];
    const parts = all.filter((part) => part.calls > 0);

    // Ein einzelner Fehler unter hunderten Aufrufen soll trotzdem zu sehen sein. Was er dadurch an
    // Höhe zu viel bekommt, geht vom blauen Teil ab, damit die Gesamthöhe stimmt.
    const heights = parts.map((part) => Math.max(MIN_SEGMENT_HEIGHT, part.calls * scale));
    const drawn = heights.reduce((sum, height) => sum + height, 0) + (parts.length - 1) * SEGMENT_GAP;
    if (parts[0]?.kind === 'ok') {
      heights[0] = Math.max(MIN_SEGMENT_HEIGHT, heights[0] - (drawn - hour.calls * scale));
    }

    let bottom = BASELINE;
    return parts.map((part, index) => {
      const top = bottom - heights[index];
      bottom = top - SEGMENT_GAP;
      return { kind: part.kind, path: barPath(x, top, width, heights[index], index === parts.length - 1) };
    });
  }
}
