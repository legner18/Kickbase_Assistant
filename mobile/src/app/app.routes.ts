import { inject } from '@angular/core';
import { Router, type Routes, type UrlTree } from '@angular/router';

import { AuthService } from './core/auth.service';
import { DETAIL_TABS } from './core/links';
import { SettingsService } from './core/settings.service';

/** Ohne Serveradresse oder Anmeldung geht es zuerst auf "Verbinden". */
const requireServer = async (): Promise<boolean | UrlTree> => {
  const settings = inject(SettingsService);
  const auth = inject(AuthService);
  const router = inject(Router);
  await Promise.all([settings.load(), auth.load()]);
  return settings.serverUrl() && auth.token() ? true : router.parseUrl('/verbinden');
};

export const routes: Routes = [
  {
    path: 'verbinden',
    loadComponent: () => import('./pages/connect.page').then((m) => m.ConnectPage),
  },
  {
    path: 'tabs',
    canActivate: [requireServer],
    loadComponent: () => import('./shell/tabs.page').then((m) => m.TabsPage),
    children: [
      { path: 'news', loadComponent: () => import('./pages/news.page').then((m) => m.NewsPage) },
      { path: 'liga', loadComponent: () => import('./pages/league-feed.page').then((m) => m.LeagueFeedPage) },
      { path: 'markt', loadComponent: () => import('./pages/market.page').then((m) => m.MarketPage) },
      {
        path: 'markt/gebote',
        loadComponent: () => import('./pages/prepared-bids.page').then((m) => m.PreparedBidsPage),
      },
      {
        path: 'markt/dreamteam',
        loadComponent: () => import('./pages/dreamteam.page').then((m) => m.DreamTeamPage),
      },
      { path: 'kader', loadComponent: () => import('./pages/squad.page').then((m) => m.SquadPage) },
      { path: 'live', loadComponent: () => import('./pages/live.page').then((m) => m.LivePage) },
      { path: 'tabelle', loadComponent: () => import('./pages/table.page').then((m) => m.TablePage) },
      // Spieler und Manager öffnen sich im Tab, aus dem man kommt (siehe core/links.ts).
      ...DETAIL_TABS.flatMap((tab) => [
        {
          path: `${tab}/spieler/:playerId`,
          loadComponent: () => import('./pages/player.page').then((m) => m.PlayerPage),
        },
        {
          path: `${tab}/manager/:managerId`,
          loadComponent: () => import('./pages/manager.page').then((m) => m.ManagerPage),
        },
      ]),
      { path: 'spieltag', loadComponent: () => import('./pages/matchday.page').then((m) => m.MatchdayPage) },
      { path: 'mehr', loadComponent: () => import('./pages/settings.page').then((m) => m.SettingsPage) },
      { path: '', redirectTo: 'news', pathMatch: 'full' },
    ],
  },
  { path: '', redirectTo: '/tabs/news', pathMatch: 'full' },
  { path: '**', redirectTo: '/tabs/news' },
];
