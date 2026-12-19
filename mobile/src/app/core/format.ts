export const POSITION_LABELS: Record<number, string> = { 1: 'TW', 2: 'ABW', 3: 'MF', 4: 'ST' };

const whole = new Intl.NumberFormat('de-DE', { maximumFractionDigits: 0 });

/**
 * Betrag in Euro mit allen Stellen, ohne Einheit, auf ganze Euro gerundet:
 * 12345678 → "12.345.678", 850000 → "850.000", −850123 → "−850.123" (typografisches Minus).
 */
export function money(value: number | null | undefined): string {
  if (value === null || value === undefined) {
    return '–';
  }
  const text = whole.format(Math.abs(value));
  // Was auf 0 gerundet wird, bekommt kein Minus ("−0").
  return value < 0 && text !== '0' ? `−${text}` : text;
}

/** Wie {@link money}, aber mit Vorzeichen: "+1.234.567" / "−300.000" / "0". */
export function signedMoney(value: number | null | undefined): string {
  if (value === null || value === undefined) {
    return '–';
  }
  const text = money(Math.abs(value));
  if (text === '0') {
    return text;
  }
  return value > 0 ? `+${text}` : `−${text}`;
}

/** Eingetippter Betrag, nur die Ziffern zählen: "120.000.000" → 120000000; ohne Ziffern null. */
export function parseMoney(text: string | null | undefined): number | null {
  const digits = (text ?? '').replace(/\D/g, '');
  return digits ? Number(digits) : null;
}

/**
 * Setzt beim Tippen die Tausenderpunkte; der Cursor bleibt hinter derselben Ziffer. Führende Nullen
 * bleiben stehen: Löscht man bei "100.000.000" die 1, um eine 2 zu tippen, wäre sonst alles weg.
 */
export function groupWhileTyping(input: HTMLInputElement): void {
  const digitsBefore = input.value.slice(0, input.selectionStart ?? undefined).replace(/\D/g, '').length;
  input.value = input.value.replace(/\D/g, '').replace(/\B(?=(\d{3})+$)/g, '.');
  let caret = 0;
  for (let digits = 0; digits < digitsBefore && caret < input.value.length; caret++) {
    if (input.value[caret] !== '.') {
      digits++;
    }
  }
  input.setSelectionRange(caret, caret);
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

/** "heute 22:00 Uhr", "morgen 22:00 Uhr", danach mit Wochentag: "Mo 22:00 Uhr". */
export function dayAndTime(iso: string, now = Date.now()): string {
  const date = new Date(iso);
  const days = Math.round((new Date(date).setHours(0, 0, 0, 0) - new Date(now).setHours(0, 0, 0, 0)) / 86_400_000);
  const day = ['heute', 'morgen'][days] ?? date.toLocaleDateString('de-DE', { weekday: 'short' });
  return `${day} ${date.toLocaleTimeString('de-DE', { hour: '2-digit', minute: '2-digit' })} Uhr`;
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
