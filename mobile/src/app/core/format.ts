export const POSITION_LABELS: Record<number, string> = { 1: 'TW', 2: 'ABW', 3: 'MF', 4: 'ST' };

const compact = new Intl.NumberFormat('de-DE', { maximumFractionDigits: 1 });
const whole = new Intl.NumberFormat('de-DE', { maximumFractionDigits: 0 });

/** 12.345.678 → "12,3 Mio.", 850.000 → "850 Tsd." */
export function money(value: number | null | undefined): string {
  if (value === null || value === undefined) {
    return '–';
  }
  const abs = Math.abs(value);
  const sign = value < 0 ? '−' : '';
  if (abs >= 1_000_000) {
    return `${sign}${compact.format(abs / 1_000_000)} Mio.`;
  }
  if (abs >= 1_000) {
    return `${sign}${whole.format(abs / 1_000)} Tsd.`;
  }
  return `${sign}${whole.format(abs)}`;
}

/** Wie {@link money}, aber mit Vorzeichen: "+1,2 Mio." / "−300 Tsd." */
export function signedMoney(value: number | null | undefined): string {
  if (value === null || value === undefined) {
    return '–';
  }
  const text = money(Math.abs(value));
  return value > 0 ? `+${text}` : value < 0 ? `−${text}` : text;
}

/** CSS-Klasse für grün/rot je nach Vorzeichen. */
export function trendClass(value: number | null | undefined): string {
  if (!value) {
    return 'trend-flat';
  }
  return value > 0 ? 'trend-up' : 'trend-down';
}

/** "vor 5 Min.", "vor 3 Std.", sonst Datum. */
export function relativeTime(iso: string, now = Date.now()): string {
  const minutes = Math.round((now - new Date(iso).getTime()) / 60_000);
  if (minutes < 1) {
    return 'gerade eben';
  }
  if (minutes < 60) {
    return `vor ${minutes} Min.`;
  }
  const hours = Math.round(minutes / 60);
  if (hours < 24) {
    return `vor ${hours} Std.`;
  }
  return new Date(iso).toLocaleDateString('de-DE', { day: '2-digit', month: '2-digit' });
}

/** Verbleibende Zeit bis zum Ablauf, z. B. "3 Std. 12 Min." */
export function remaining(iso: string, now = Date.now()): string {
  const minutes = Math.max(0, Math.round((new Date(iso).getTime() - now) / 60_000));
  if (minutes < 60) {
    return `${minutes} Min.`;
  }
  const hours = Math.floor(minutes / 60);
  if (hours < 24) {
    return `${hours} Std. ${minutes % 60} Min.`;
  }
  return `${Math.floor(hours / 24)} T. ${hours % 24} Std.`;
}
