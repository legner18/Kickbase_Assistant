import { MIN_BACKGROUND_MS, shouldReloadOnReturn } from './refresh.service';

describe('shouldReloadOnReturn', () => {
  const now = 1_000_000;

  it('lädt nach längerer Zeit im Hintergrund neu', () => {
    expect(shouldReloadOnReturn(now - MIN_BACKGROUND_MS, now)).toBe(true);
    expect(shouldReloadOnReturn(now - 10 * 60_000, now)).toBe(true);
  });

  it('lädt nach kurzem Wechsel in eine andere App nicht neu', () => {
    expect(shouldReloadOnReturn(now - MIN_BACKGROUND_MS + 1, now)).toBe(false);
    expect(shouldReloadOnReturn(now - 5_000, now)).toBe(false);
  });

  it('lädt nicht neu, wenn die App nie im Hintergrund war', () => {
    expect(shouldReloadOnReturn(null, now)).toBe(false);
  });
});
