import { inject } from '@angular/core';
import { ActivatedRoute } from '@angular/router';

/** Die Tabs, in denen sich Spieler und Manager öffnen lassen (siehe app.routes.ts). */
export const DETAIL_TABS = ['news', 'liga', 'markt', 'kader', 'live', 'tabelle', 'spieltag'] as const;

/**
 * Links auf die Detailseiten bleiben im aktuellen Tab - so führt "Zurück" dorthin, wo man
 * herkam, und die Tab-Leiste zeigt weiter den richtigen Bereich. Im Injection-Kontext aufrufen.
 */
export function detailLinks() {
  const route = inject(ActivatedRoute);
  const tab = () => {
    const path = route.snapshot.pathFromRoot;
    const tabsIndex = path.findIndex((r) => r.routeConfig?.path === 'tabs');
    const first = path[tabsIndex + 1]?.url[0]?.path;
    return first && (DETAIL_TABS as readonly string[]).includes(first) ? first : 'kader';
  };
  return {
    tab,
    home: () => `/tabs/${tab()}`,
    player: (playerId: string) => ['/tabs', tab(), 'spieler', playerId],
    manager: (managerId: string) => ['/tabs', tab(), 'manager', managerId],
  };
}
