import { DestroyRef, inject } from '@angular/core';

/**
 * Lädt sofort und dann im Takt nach, aber nur, solange die Seite zu sehen ist. War sie länger
 * verdeckt, wird gleich beim Zurückkommen geladen. Nur im Injection-Kontext aufrufen.
 */
export function refreshWhileVisible(load: () => Promise<void>, intervalMs: number): void {
  let lastRun = 0;
  let running = false;

  const run = async () => {
    if (document.hidden || running) {
      return;
    }
    running = true;
    lastRun = Date.now();
    try {
      await load();
    } finally {
      running = false;
    }
  };
  const onVisibilityChange = () => {
    if (Date.now() - lastRun >= intervalMs) {
      void run();
    }
  };

  void run();
  const timer = setInterval(() => void run(), intervalMs);
  document.addEventListener('visibilitychange', onVisibilityChange);
  inject(DestroyRef).onDestroy(() => {
    clearInterval(timer);
    document.removeEventListener('visibilitychange', onVisibilityChange);
  });
}
