import { registerLocaleData } from '@angular/common';
import localeDe from '@angular/common/locales/de';
import { formatBytes, formatDuration, formatPercent, formatUptime, formatWhen } from './admin-format';

describe('admin-format', () => {
  beforeAll(() => registerLocaleData(localeDe, 'de'));

  const now = new Date(2026, 11, 18, 0, 30).getTime();
  const at = (year: number, month: number, day: number, hour: number) => new Date(year, month - 1, day, hour, 5).toISOString();

  it('nennt nahe Tage beim Namen', () => {
    expect(formatWhen(at(2026, 12, 18, 0), now)).toBe('heute 00:05');
    expect(formatWhen(at(2026, 12, 17, 23), now)).toBe('gestern 23:05');
    expect(formatWhen(at(2026, 12, 19, 4), now)).toBe('morgen 04:05');
  });

  it('zeigt das Jahr nur, wenn es nicht das laufende ist', () => {
    expect(formatWhen(at(2026, 12, 12, 8), now)).toBe('12.12. 08:05');
    expect(formatWhen(at(2025, 12, 12, 8), now)).toBe('12.12.2025 08:05');
  });

  it('verschiebt ein reines Datum nicht über die Zeitzone', () => {
    expect(formatWhen('2026-12-18', now, true)).toBe('heute');
    expect(formatWhen('2026-12-17T00:00:00+00:00', now, true)).toBe('gestern');
  });

  it('rundet Dauer und Größe lesbar', () => {
    expect(formatDuration(450)).toBe('450 ms');
    expect(formatDuration(1_240)).toBe('1,2 s');
    expect(formatDuration(119_700)).toBe('2 Min.');
    expect(formatDuration(125_000)).toBe('2 Min. 5 s');
    expect(formatBytes(8_192)).toBe('8\u00a0kB');
    expect(formatBytes(1_500_000_000)).toBe('1,4\u00a0GB');
    expect(formatPercent(3.44)).toBe('3,4\u00a0%');
    expect(formatPercent(61.6)).toBe('62\u00a0%');
    expect(formatUptime(90 * 60_000)).toBe('1 Std.');
    expect(formatUptime(25 * 3_600_000)).toBe('1 Tag');
  });
});
