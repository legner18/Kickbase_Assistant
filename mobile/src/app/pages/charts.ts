import { Component, computed, input, linkedSignal } from '@angular/core';
import { money, signedMoney, trendClass } from '../core/format';
import { nearestIndex } from '../core/player-detail';

export interface ChartPoint {
  /** Datum als ISO-Text (yyyy-mm-dd). */
  date: string;
  value: number;
}

/**
 * Änderung gegenüber dem letzten Wert, der mindestens `days` Tage vor dem neuesten liegt - nach
 * Datum, nicht nach Position, weil im Verlauf Tage fehlen können. null, wenn der Verlauf nicht
 * so weit zurückreicht.
 */
export function changeSince(points: ChartPoint[], days: number): number | null {
  if (points.length < 2) {
    return null;
  }
  const last = points[points.length - 1];
  const cutoff = new Date(last.date).getTime() - days * 86_400_000;
  const from = [...points].reverse().find((p) => new Date(p.date).getTime() <= cutoff);
  return from ? last.value - from.value : null;
}

const WIDTH = 300;
const HEIGHT = 120;

function shortDate(iso: string): string {
  return new Date(iso).toLocaleDateString('de-DE', { day: '2-digit', month: '2-digit' });
}

function longDate(iso: string): string {
  return new Date(iso).toLocaleDateString('de-DE', { weekday: 'short', day: '2-digit', month: '2-digit', year: '2-digit' });
}

/**
 * Verlaufskurve (Marktwert, Teamwert) mit Höchst- und Tiefstwert; optional eine Bezugslinie.
 * Antippen oder Ziehen (Finger, Maus, Pfeiltasten) zeigt Datum und Wert des nächsten Punkts.
 */
@Component({
  selector: 'app-line-chart',
  template: `
    @if (points().length < 2) {
      <div class="empty">Noch kein Verlauf vorhanden.</div>
    } @else {
      <div class="range">
        @if (selected(); as sel) {
          <span class="tip" [style.left.%]="sel.left" [style.transform]="'translateX(-' + sel.left + '%)'" aria-live="polite">
            {{ sel.date }} · <strong class="num">{{ money(sel.value) }}</strong>
            @if (sel.change !== null) {
              <span class="num change" [class]="trend(sel.change)">{{ signed(sel.change) }}</span>
            }
          </span>
        } @else {
          <span>Hoch <strong class="num">{{ money(max()) }}</strong></span>
          <span>Tief <strong class="num">{{ money(min()) }}</strong></span>
        }
      </div>
      <div
        class="plot"
        tabindex="0"
        [attr.aria-label]="label() + ' – antippen oder mit den Pfeiltasten einen Tag wählen'"
        (pointerdown)="pointer($event, 'down')"
        (pointermove)="pointer($event, 'move')"
        (pointerup)="pointer($event, 'up')"
        (pointercancel)="pointer($event, 'up')"
        (pointerleave)="pointer($event, 'leave')"
        (keydown)="key($event)"
        (blur)="active.set(null)"
      >
        <svg [attr.viewBox]="'0 0 ' + width + ' ' + height" preserveAspectRatio="none" role="img" [attr.aria-label]="label()">
          <path class="area" [attr.d]="area()" />
          @if (referenceY(); as y) {
            <line class="reference" x1="0" [attr.x2]="width" [attr.y1]="y" [attr.y2]="y" />
          }
          <path class="line" [class.down]="falling()" [attr.d]="line()" vector-effect="non-scaling-stroke" />
        </svg>
        @if (selected(); as sel) {
          <span class="cursor" [style.left.%]="sel.left"></span>
          <span class="dot" [style.left.%]="sel.left" [style.top.%]="sel.top"></span>
        }
      </div>
      <div class="axis">
        <span>{{ first() }}</span>
        @if (reference() !== null) {
          <span class="ref-label">– – {{ referenceLabel() }}</span>
        }
        <span>{{ last() }}</span>
      </div>
    }
  `,
  styles: `
    :host {
      display: block;
      padding: 8px 16px 4px;
    }
    .plot {
      position: relative;
      height: 140px;
      outline: none;
      cursor: crosshair;
      touch-action: pan-y;
      user-select: none;
      -webkit-tap-highlight-color: transparent;
    }
    svg {
      display: block;
      width: 100%;
      height: 100%;
      overflow: visible;
    }
    .cursor,
    .dot {
      position: absolute;
      pointer-events: none;
    }
    .cursor {
      top: 0;
      bottom: 0;
      border-left: 1px dashed var(--ion-color-medium);
    }
    .dot {
      width: 10px;
      height: 10px;
      margin: -5px 0 0 -5px;
      border: 2px solid var(--ion-background-color, #000);
      border-radius: 50%;
      background: var(--ion-color-primary);
    }
    .tip {
      position: absolute;
      white-space: nowrap;
    }
    /* Abstand, damit Wert und Änderung nicht wie eine Zahl aussehen. */
    .change {
      margin-left: 5px;
    }
    .line {
      fill: none;
      stroke: var(--ion-color-success);
      stroke-width: 2;
    }
    .line.down {
      stroke: var(--ion-color-danger);
    }
    .area {
      fill: rgba(var(--ion-color-primary-rgb), 0.08);
    }
    .reference {
      stroke: var(--ion-color-medium);
      stroke-dasharray: 4 4;
      vector-effect: non-scaling-stroke;
    }
    .range,
    .axis {
      display: flex;
      justify-content: space-between;
      color: var(--ion-color-medium);
      font-size: 12px;
    }
    .range {
      position: relative;
      height: 18px;
      margin-bottom: 6px;
    }
    .range strong {
      color: var(--ion-text-color);
    }
    .axis {
      margin-top: 4px;
    }
    .empty {
      padding: 24px 0;
      color: var(--ion-color-medium);
      text-align: center;
    }
  `,
})
export class LineChartComponent {
  readonly points = input.required<ChartPoint[]>();
  readonly label = input('Verlauf');
  /** z. B. der Kaufpreis als gestrichelte Linie. */
  readonly reference = input<number | null>(null);
  readonly referenceLabel = input('');

  protected readonly width = WIDTH;
  protected readonly height = HEIGHT;
  protected readonly money = money;
  protected readonly signed = signedMoney;
  protected readonly trend = trendClass;

  /** Gewählter Punkt (Index); neue Daten heben die Auswahl auf. */
  protected readonly active = linkedSignal<ChartPoint[], number | null>({ source: this.points, computation: () => null });
  private pressed = false;

  protected readonly min = computed(() => Math.min(...this.points().map((p) => p.value)));
  protected readonly max = computed(() => Math.max(...this.points().map((p) => p.value)));
  protected readonly falling = computed(() => {
    const p = this.points();
    return p[p.length - 1].value < p[0].value;
  });
  protected readonly first = computed(() => shortDate(this.points()[0].date));
  protected readonly last = computed(() => shortDate(this.points()[this.points().length - 1].date));

  /** Die Skala schließt die Bezugslinie mit ein, damit sie sichtbar bleibt. */
  private readonly scale = computed(() => {
    const ref = this.reference();
    const low = ref === null ? this.min() : Math.min(this.min(), ref);
    const high = ref === null ? this.max() : Math.max(this.max(), ref);
    const span = high - low || 1;
    return (value: number) => HEIGHT - ((value - low) / span) * (HEIGHT - 8) - 4;
  });

  private readonly coords = computed(() => {
    const p = this.points();
    const y = this.scale();
    return p.map((point, i) => [(i / (p.length - 1)) * WIDTH, y(point.value)] as const);
  });

  protected readonly line = computed(() =>
    this.coords()
      .map(([x, y], i) => `${i === 0 ? 'M' : 'L'}${x.toFixed(1)},${y.toFixed(1)}`)
      .join(' '),
  );
  protected readonly area = computed(() => `${this.line()} L${WIDTH},${HEIGHT} L0,${HEIGHT} Z`);
  protected readonly referenceY = computed(() => {
    const ref = this.reference();
    return ref === null ? null : this.scale()(ref);
  });

  protected readonly selected = computed(() => {
    const index = this.active();
    const points = this.points();
    if (index === null || index >= points.length) {
      return null;
    }
    const [x, y] = this.coords()[index];
    return {
      date: longDate(points[index].date),
      value: points[index].value,
      change: index > 0 ? points[index].value - points[index - 1].value : null,
      left: (x / WIDTH) * 100,
      top: (y / HEIGHT) * 100,
    };
  });

  /** Finger: Antippen und waagrecht Ziehen; Maus: Überfahren. Senkrecht scrollt die Seite weiter. */
  protected pointer(event: PointerEvent, kind: 'down' | 'move' | 'up' | 'leave'): void {
    const mouse = event.pointerType === 'mouse';
    if (kind === 'up' || kind === 'leave') {
      this.pressed = false;
      if (kind === 'leave' && mouse) {
        this.active.set(null);
      }
      return;
    }
    if (kind === 'down') {
      this.pressed = true;
    } else if (!mouse && !this.pressed) {
      return;
    }
    const rect = (event.currentTarget as HTMLElement).getBoundingClientRect();
    const index = nearestIndex(this.points().length, (event.clientX - rect.left) / rect.width);
    if (index !== null) {
      this.active.set(index);
    }
  }

  /** Pfeiltasten wählen den vorigen/nächsten Tag, Escape hebt die Auswahl auf. */
  protected key(event: KeyboardEvent): void {
    const last = this.points().length - 1;
    const current = this.active() ?? last;
    if (event.key === 'Escape') {
      this.active.set(null);
    } else if (event.key === 'ArrowLeft' || event.key === 'ArrowRight') {
      const next = current + (event.key === 'ArrowLeft' ? -1 : 1);
      this.active.set(Math.min(last, Math.max(0, next)));
    } else {
      return;
    }
    event.preventDefault();
  }
}

export interface ChartBar {
  label: string;
  value: number;
  /** Ausgegraut, z. B. Spieltage ohne Einsatz. */
  muted?: boolean;
}

/** Balken je Spieltag; negative Werte (Kickbase-Punkte können negativ sein) gehen nach unten. */
@Component({
  selector: 'app-bar-chart',
  template: `
    @if (bars().length === 0) {
      <div class="empty">Noch keine Spieltage.</div>
    } @else {
      <div class="chart" [style.--count]="bars().length">
        @for (bar of bars(); track $index) {
          <div class="column" [title]="bar.label + ': ' + bar.value">
            <div class="up">
              @if (bar.value > 0) {
                <div class="bar" [class.muted]="bar.muted" [style.height.%]="(bar.value / top()) * 100"></div>
              }
            </div>
            <div class="down" [style.flex-grow]="bottom() / top()">
              @if (bar.value < 0) {
                <div class="bar negative" [style.height.%]="(-bar.value / bottom()) * 100"></div>
              }
            </div>
          </div>
        }
      </div>
      <div class="axis">
        <span>{{ bars()[0].label }}</span>
        <span>höchster Wert {{ top() }}</span>
        <span>{{ bars()[bars().length - 1].label }}</span>
      </div>
    }
  `,
  styles: `
    :host {
      display: block;
      padding: 8px 16px 4px;
    }
    .chart {
      display: flex;
      gap: 2px;
      height: 140px;
    }
    .column {
      display: flex;
      flex: 1;
      flex-direction: column;
      min-width: 0;
    }
    .up {
      display: flex;
      flex: 1;
      align-items: flex-end;
      border-bottom: 1px solid var(--ion-border-color);
    }
    .down {
      display: flex;
      flex-basis: 0;
      align-items: flex-start;
    }
    .bar {
      width: 100%;
      border-radius: 2px 2px 0 0;
      background: var(--ion-color-primary);
    }
    .bar.muted {
      background: var(--ion-color-medium-shade);
    }
    .bar.negative {
      border-radius: 0 0 2px 2px;
      background: var(--ion-color-danger);
    }
    .axis {
      display: flex;
      justify-content: space-between;
      margin-top: 4px;
      color: var(--ion-color-medium);
      font-size: 12px;
    }
    .empty {
      padding: 24px 0;
      color: var(--ion-color-medium);
      text-align: center;
    }
  `,
})
export class BarChartComponent {
  readonly bars = input.required<ChartBar[]>();

  protected readonly top = computed(() => Math.max(1, ...this.bars().map((b) => b.value)));
  protected readonly bottom = computed(() => Math.max(0, ...this.bars().map((b) => -b.value)));
}
