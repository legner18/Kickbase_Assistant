import { Routes } from '@angular/router';
import { adminGuard } from './core/admin.guard';
import { AppSettingsComponent } from './pages/app-settings/app-settings.component';
import { ArchivedLeaguesComponent } from './pages/archived-leagues/archived-leagues.component';
import { DashboardComponent } from './pages/dashboard/dashboard.component';
import { DreamTeamComponent } from './pages/dream-team/dream-team.component';
import { ForecastReviewComponent } from './pages/forecast-review/forecast-review.component';
import { LeagueAnalysisComponent } from './pages/league-analysis/league-analysis.component';
import { LineupOptimizerComponent } from './pages/lineup-optimizer/lineup-optimizer.component';
import { LiveComponent } from './pages/live/live.component';
import { MarketReportComponent } from './pages/market-report/market-report.component';
import { MarketScanComponent } from './pages/market-scan/market-scan.component';
import { MatchdayComponent } from './pages/matchday/matchday.component';
import { NewsComponent } from './pages/news/news.component';
import { PlayerDetailComponent } from './pages/player-detail/player-detail.component';
import { SellAlertsComponent } from './pages/sell-alerts/sell-alerts.component';
import { SellPlanComponent } from './pages/sell-plan/sell-plan.component';
import { SimulatorComponent } from './pages/simulator/simulator.component';
import { SquadComponent } from './pages/squad/squad.component';
import { TransferBalanceComponent } from './pages/transfer-balance/transfer-balance.component';
import { ValueRankingComponent } from './pages/value-ranking/value-ranking.component';

export const routes: Routes = [
  { path: '', component: DashboardComponent },
  { path: 'kader', component: SquadComponent },
  { path: 'verkaufs-alarm', component: SellAlertsComponent },
  { path: 'verkaufsplaner', component: SellPlanComponent },
  { path: 'simulator', component: SimulatorComponent },
  { path: 'transfer-bilanz', component: TransferBalanceComponent },
  { path: 'aufstellung', component: LineupOptimizerComponent },
  { path: 'dreamteam', component: DreamTeamComponent },
  { path: 'transfermarkt', component: MarketScanComponent },
  { path: 'marktbericht', component: MarketReportComponent },
  { path: 'liga-analyse', component: LeagueAnalysisComponent },
  { path: 'live', component: LiveComponent },
  { path: 'spieltag', component: MatchdayComponent },
  { path: 'prognose-check', component: ForecastReviewComponent },
  { path: 'preis-leistung', component: ValueRankingComponent },
  { path: 'spieler/:id', component: PlayerDetailComponent },
  { path: 'news', component: NewsComponent },
  { path: 'app', component: AppSettingsComponent },
  { path: 'archiv', component: ArchivedLeaguesComponent },
  {
    path: 'admin',
    canMatch: [adminGuard],
    loadChildren: () => import('./pages/admin/admin.routes').then((m) => m.adminRoutes),
  },
  { path: '**', redirectTo: '' },
];
