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
