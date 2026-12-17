// Antworten der Kickbase-Assistant-Api. Die Felder entsprechen denen der Web-App
// (frontend/src/app/core/models.ts); hier steht nur, was die Android-App braucht.

export interface League {
  id: string;
  name: string;
  competitionId: string;
  ownUserId: string;
  isActive: boolean;
}

export interface NewsItem {
  id: number;
  title: string;
  url: string;
  playerId: string | null;
  playerName: string | null;
  teamName: string | null;
  category: string | null;
  firstSeenAt: string;
  isOwnPlayer: boolean;
}

export interface LeagueTransfer {
  id: number;
  leagueId: string;
  managerId: string;
  managerName: string;
  playerId: string;
  playerName: string;
  type: 'Buy' | 'Sell';
  price: number;
  otherManagerName: string | null;
  marketValueAtTransfer: number | null;
  overpayPercent: number | null;
  occurredAt: string;
}

export interface MarketScanEntry {
  playerId: string;
  playerName: string;
  teamId: string;
  teamName: string | null;
  position: number;
  price: number;
  offerCount: number;
  expiresAt: string;
  momentumScore: number;
  lineupScore: number;
  fixtureScore: number;
  overallScore: number;
  marketValueChangeAbs: number | null;
  marketValueChangePercent: number | null;
  ownerManagerName: string | null;
  scannedAt: string;
}

export interface Player {
  id: string;
  name: string;
  teamId: string;
  teamName: string | null;
  position: number;
  marketValue: number;
  totalPoints: number;
  averagePoints: number;
  statusCode: number;
  lastSeenAt: string;
  latestLineupStatus: string | null;
  latestMarketValueChange: number | null;
  sellScore: number | null;
  purchasePrice: number | null;
}

export interface LiveManagerStanding {
  managerId: string;
  managerName: string;
  isMe: boolean;
  points: number;
  pointsCounted: boolean;
  matchdayRank: number;
  seasonPoints: number;
  seasonRank: number;
  lineupCount: number;
  startedCount: number;
  liveCount: number;
}

export interface LiveManagerStandings {
  matchday: number | null;
  updatedAt: string | null;
  managers: LiveManagerStanding[];
}

export interface LeagueOverviewManager {
  managerId: string;
  managerName: string;
  isMe: boolean;
  seasonPoints: number;
  seasonRank: number;
  teamValue: number;
  squadSize: number;
  marketValueChangeToday: number | null;
  marketValueChangeCoverage: number;
  averageMatchdayPoints: number | null;
  transferCount: number | null;
  averageOverpayPercent: number | null;
}

export interface LeagueOverview {
  matchdays: number[];
  marketValueDate: string | null;
  managers: LeagueOverviewManager[];
}

export interface MatchdayMatch {
  matchId: string;
  kickoffAt: string;
  status: 'NotStarted' | 'Live' | 'Finished';
  minute: string | null;
  homeTeamId: string;
  homeTeamName: string | null;
  homeTeamSymbol: string | null;
  awayTeamId: string;
  awayTeamName: string | null;
  awayTeamSymbol: string | null;
  homeGoals: number | null;
  awayGoals: number | null;
  homeTeamPoints: number | null;
  awayTeamPoints: number | null;
}

export interface MatchdayOverview {
  matchdayNumber: number | null;
  /** Fehlt, solange der Server noch keine Spiele kennt; dann fehlen auch die Spiele. */
  currentMatchday?: number;
  availableMatchdays: number[];
  matches?: MatchdayMatch[];
}

export type NewsPushScope = 'All' | 'Squad' | 'Off';

export type AlertKind = 'Lineup' | 'SellAlert' | 'Balance' | 'LiveEvent' | 'LiveLead' | 'DailySummary';

export interface QuietHours {
  enabled: boolean;
  from: number;
  to: number;
}

export interface PushSettings {
  newsScope: NewsPushScope;
  alerts: AlertKind[];
  quietHours: QuietHours;
}

/** Nicht mitgeschickte Einstellungen lässt der Server unverändert. */
export interface PushSubscriptionRequest {
  endpoint: string;
  channel: 'Fcm';
  newsScope?: NewsPushScope;
  alerts?: AlertKind[];
  quietHours?: QuietHours;
}

// --- Phase 3: Detailseiten -------------------------------------------------

export interface MatchOddsInfo {
  homeWinProbability: number;
  drawProbability: number;
  awayWinProbability: number;
}

export interface PlayerNextMatch {
  matchdayNumber: number;
  kickoffAt: string;
  isHome: boolean;
  opponentTeamName: string | null;
  odds: MatchOddsInfo | null;
}

export interface UpcomingFixture {
  matchdayNumber: number;
  opponentTeamId: string;
  opponentTeamName: string | null;
  isHome: boolean;
  /** 1 (leicht) bis 5 (schwer). */
  difficultyTier: number;
}

/** GET api/players/{id}: alles, was nicht von der Liga abhängt. */
export interface PlayerDetail {
  id: string;
  name: string;
  teamId: string;
  teamName: string | null;
  position: number;
  marketValue: number;
  totalPoints: number;
  averagePoints: number;
  statusCode: number;
  medianPoints: number | null;
  startingXiQuota: number | null;
  lineupHistory: { status: string; scrapedAt: string; source: string }[];
  upcomingFixtures: UpcomingFixture[];
  nextMatch: PlayerNextMatch | null;
  predictedChangePercent: number;
  predictedNextValue: number;
}

export interface MatchdayPoints {
  matchdayNumber: number;
  points: number;
  minutesPlayed: number;
  startedInLineup: boolean;
}

export interface PlayerTransfer {
  managerId: string;
  managerName: string;
  type: 'Buy' | 'Sell';
  price: number;
  otherManagerName: string | null;
  occurredAt: string;
}

export interface MarketValueDay {
  date: string;
  marketValue: number;
}

/** GET api/leagues/{leagueId}/players/{id}/details: alles zu dem Spieler in dieser Liga. */
export interface PlayerLeagueDetails {
  owner: { managerId: string; managerName: string; isMe: boolean } | null;
  purchase: { price: number; boughtAt: string; profit: number } | null;
  listing: { price: number; expiresAt: string; offerCount: number } | null;
  marketValueHistory: MarketValueDay[];
  performance: MatchdayPoints[];
  transfers: PlayerTransfer[];
  news: { id: number; title: string; url: string; category: string | null; firstSeenAt: string }[];
}

export interface ManagerTransfer {
  playerId: string;
  playerName: string;
  type: 'Buy' | 'Sell';
  price: number;
  otherManagerName: string | null;
  overpayPercent: number | null;
  occurredAt: string;
}

/** GET api/leagues/{leagueId}/managers/{managerId}/details */
export interface ManagerDetails {
  managerId: string;
  managerName: string;
  isMe: boolean;
  seasonPoints: number | null;
  seasonRank: number | null;
  teamValue: number;
  squadSize: number;
  /** Beim eigenen Konto exakt, sonst geschätzt. */
  balance: { amount: number; isExact: boolean; updatedAt: string } | null;
  transferCount: number;
  transferBalance: number;
  averageOverpayPercent: number | null;
  teamValueHistory: { date: string; teamValue: number; playerCount: number; missingPlayers: number }[];
  matchdays: { matchdayNumber: number; points: number; rank: number }[];
  transfers: ManagerTransfer[];
}
