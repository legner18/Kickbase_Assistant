import { dayAndTime, groupWhileTyping, money, parseMoney, signedMoney } from './format';

describe('format', () => {
  it('nennt den Tag kurz: heute, morgen, danach den Wochentag', () => {
    const now = new Date(2026, 11, 18, 23, 40).getTime();
    expect(dayAndTime(new Date(2026, 11, 18, 23, 59).toISOString(), now)).toBe('heute 23:59 Uhr');
    expect(dayAndTime(new Date(2026, 11, 19, 22, 0).toISOString(), now)).toBe('morgen 22:00 Uhr');
    expect(dayAndTime(new Date(2026, 11, 20, 22, 0).toISOString(), now)).toBe('So 22:00 Uhr');
  });

  it('zeigt Beträge mit allen Stellen und Tausenderpunkten', () => {
    expect(money(12_345_678)).toBe('12.345.678');
    expect(money(123_456_789)).toBe('123.456.789');
    expect(money(850_000)).toBe('850.000');
    expect(money(1_000)).toBe('1.000');
    expect(money(999)).toBe('999');
    expect(money(0)).toBe('0');
  });

  it('setzt vor negative Beträge das typografische Minus', () => {
    expect(money(-850_123)).toBe('−850.123');
    expect(money(-12_345_678)).toBe('−12.345.678');
    expect(money(-999)).toBe('−999');
  });

  it('rundet auf ganze Euro', () => {
    expect(money(1_234.4)).toBe('1.234');
    expect(money(1_234.5)).toBe('1.235');
    expect(money(-1_234.6)).toBe('−1.235');
    expect(money(-0.4)).toBe('0');
  });

  it('zeigt fehlende Werte als Strich', () => {
    expect(money(null)).toBe('–');
    expect(money(undefined)).toBe('–');
    expect(signedMoney(null)).toBe('–');
    expect(signedMoney(undefined)).toBe('–');
  });

  it('zeigt Änderungen mit Vorzeichen und allen Stellen', () => {
    expect(signedMoney(1_234_567)).toBe('+1.234.567');
    expect(signedMoney(-300_000)).toBe('−300.000');
    expect(signedMoney(-12_345_678)).toBe('−12.345.678');
    expect(signedMoney(999)).toBe('+999');
    expect(signedMoney(0)).toBe('0');
    expect(signedMoney(0.3)).toBe('0');
    expect(signedMoney(-0.3)).toBe('0');
  });
});

describe('Betrag eintippen', () => {
  /** Feld mit Text, der Cursor steht an der Stelle von "|". */
  const field = (text: string) => {
    const input = document.createElement('input');
    document.body.append(input);
    input.value = text.replace('|', '');
    input.setSelectionRange(text.indexOf('|'), text.indexOf('|'));
    return input;
  };
  const typed = (text: string) => {
    const input = field(text);
    groupWhileTyping(input);
    const caret = input.selectionStart ?? 0;
    return `${input.value.slice(0, caret)}|${input.value.slice(caret)}`;
  };

  it('zählt nur die Ziffern', () => {
    expect(parseMoney('120.000.000')).toBe(120_000_000);
    expect(parseMoney(' 1 500 000 €')).toBe(1_500_000);
    expect(parseMoney('')).toBeNull();
    expect(parseMoney('abc')).toBeNull();
    expect(parseMoney(undefined)).toBeNull();
  });

  it('setzt die Tausenderpunkte und lässt den Cursor hinter derselben Ziffer', () => {
    expect(typed('1200|')).toBe('1.200|');
    expect(typed('1.2000|')).toBe('12.000|');
    expect(typed('1|.200.000')).toBe('1|.200.000');
    expect(typed('19|.200.000')).toBe('19|.200.000');
    expect(typed('12|0.000')).toBe('12|0.000');
    expect(typed('|')).toBe('|');
    expect(typed('12a|')).toBe('12|');
  });

  it('lässt führende Nullen stehen, bis die neue erste Ziffer da ist', () => {
    expect(typed('|00.000.000')).toBe('|00.000.000');
    expect(typed('2|00.000.000')).toBe('2|00.000.000');
    expect(typed('|05.000.000')).toBe('|05.000.000');
    expect(typed('0|')).toBe('0|');
    expect(parseMoney('00.000.000')).toBe(0);
  });
});
