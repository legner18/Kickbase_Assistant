import { formatDate } from '@angular/common';

/** Gemeinsame Zeitachse aller Verlaufsdiagramme. */
export interface HistoryAxis {
  start: number;
  end: number;
  /** Größter Abstand, über den noch eine Linie gezogen wird. */
  maxGap: number;
  times: number[];
  ticks: { time: number; label: string }[];
}

const HOUR_MS = 3_600_000;

export function buildAxis(times: number[], end: number, hours: number, stepMinutes: number): HistoryAxis {
  const start = Math.min(end - hours * HOUR_MS, times[0] ?? end);
  return { start, end, maxGap: stepMinutes * 60_000 * 1.5, times, ticks: buildTicks(start, end, hours) };
}

/** Striche auf runden Uhrzeiten, bei Tagen um Mitternacht - gerechnet in Ortszeit, also auch richtig über die Zeitumstellung. */
function buildTicks(start: number, end: number, hours: number): { time: number; label: string }[] {
  const tick = new Date(start);
  let advance: () => void;
  let label: () => string;

  if (hours <= 1) {
    tick.setMinutes(Math.floor(tick.getMinutes() / 15) * 15, 0, 0);
    advance = () => tick.setMinutes(tick.getMinutes() + 15);
    label = () => formatDate(tick, 'HH:mm', 'en-US');
  } else if (hours <= 24) {
    tick.setHours(Math.floor(tick.getHours() / 6) * 6, 0, 0, 0);
    advance = () => tick.setHours(tick.getHours() + 6);
    label = () => `${tick.getHours()} Uhr`;
  } else {
    const days = hours > 168 ? 3 : 1;
    tick.setHours(0, 0, 0, 0);
    advance = () => tick.setDate(tick.getDate() + days);
    label = () => formatDate(tick, days > 1 ? 'dd.MM.' : 'EEEEEE', 'de');
  }

  const ticks: { time: number; label: string }[] = [];
  for (; tick.getTime() <= end; advance()) {
    if (tick.getTime() >= start) {
      ticks.push({ time: tick.getTime(), label: label() });
    }
  }
  return ticks;
}

/** Linie durch die Punkte; fehlen dazwischen Messwerte, bleibt eine Lücke. */
export function linePath(points: { time: number; x: number; y: number }[], maxGap: number): string {
  return points
    .map((point, index) => {
      const connected = index > 0 && point.time - points[index - 1].time <= maxGap;
      const position = `${point.x.toFixed(1)},${point.y.toFixed(1)}`;
      // Mit h0 wird auch ein einzelner Punkt zwischen zwei Lücken gezeichnet.
      return connected ? `L${position}` : `M${position}h0`;
    })
    .join('');
}
