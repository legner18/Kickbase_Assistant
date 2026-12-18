import { registerLocaleData } from '@angular/common';
import localeDe from '@angular/common/locales/de';
import { buildAxis, linePath } from './history-axis';

describe('history-axis', () => {
  beforeAll(() => registerLocaleData(localeDe, 'de'));

  const end = new Date(2026, 11, 18, 16, 20).getTime();
  const labels = (hours: number) => buildAxis([], end, hours, 5).ticks.map((tick) => tick.label);

  it('setzt Striche auf runde Uhrzeiten und Tage', () => {
    expect(labels(1)).toEqual(['15:30', '15:45', '16:00', '16:15']);
    expect(labels(24)).toEqual(['18 Uhr', '0 Uhr', '6 Uhr', '12 Uhr']);
    expect(labels(168)).toEqual(['Sa.', 'So.', 'Mo.', 'Di.', 'Mi.', 'Do.', 'Fr.']);
    expect(labels(336)).toEqual(['07.12.', '10.12.', '13.12.', '16.12.']);
  });

  it('lässt fehlende Messwerte als Lücke', () => {
    const points = [0, 5, 20, 40, 45].map((minute) => ({ time: minute * 60_000, x: minute, y: 1 }));
    const { maxGap } = buildAxis([], end, 1, 5);

    expect(linePath(points, maxGap)).toBe('M0.0,1.0h0L5.0,1.0M20.0,1.0h0M40.0,1.0h0L45.0,1.0');
  });
});
