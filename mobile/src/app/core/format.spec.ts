import { money, signedMoney } from './format';

describe('format', () => {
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
