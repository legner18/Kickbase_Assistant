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
  /** Änderung über 14 Kalendertage. */
  marketValueChangeAbs: number | null;
  marketValueChangePercent: number | null;
  /** Änderung seit dem Vortag. */
  dayChangeAbs: number | null;
  dayChangePercent: number | null;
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

export type AlertKind =
  | 'Lineup'
  | 'SellAlert'
  | 'Balance'
  | 'LiveEvent'
  | 'LiveLead'
  | 'DailySummary'
  | 'OfferReceived'
  | 'TransferResult'
  | 'LeagueTransfer';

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

// --- Phase 4: Aktionen auf dem Transfermarkt, vorbereitete Gebote, Aufstellung ---
// Schnittstelle: docs/phase4-schnittstelle.md

/** Kontostand und 33-%-Grenze aus Sicht eines Gebots. */
export interface BudgetInfo {
  balance: number;
  teamValue: number;
  /** Tiefster erlaubter Kontostand (negativ), 33 % von Teamwert plus Kontostand. */
  floor: number;
  /** Summe meiner offenen Gebote bei Kickbase. */
  openOffersTotal: number;
  /** Kontostand, wenn alle offenen Gebote durchgehen. */
  balanceAfterOffers: number;
}

export interface IncomingOffer {
  offerId: string;
  managerId: string | null;
  managerName: string;
  price: number;
}

/** Live-Stand eines Spielers auf dem Transfermarkt, frisch von Kickbase. */
export interface MarketPlayerState {
  playerId: string;
  playerName: string;
  marketValue: number;
  /** Steht der Spieler gerade auf dem Transfermarkt? */
  listed: boolean;
  askingPrice: number | null;
  expiresAt: string | null;
  offerCount: number;
  /** Mein Spieler (Kader oder eigenes Angebot)? */
  isMine: boolean;
  sellerName: string | null;
  myOffer: { offerId: string; price: number } | null;
  /** Gebote anderer Manager auf meinen angebotenen Spieler. */
  incomingOffers: IncomingOffer[];
  budget: BudgetInfo;
}

export type PreparedBidStatus = 'Prepared' | 'Sent' | 'Failed';

export interface PreparedBid {
  id: number;
  playerId: string;
  playerName: string;
  position: number;
  teamName: string | null;
  price: number;
  marketValue: number;
  /** Steht der Spieler noch auf dem Markt? Sonst lässt sich das Gebot nicht abschicken. */
  listed: boolean;
  expiresAt: string | null;
  status: PreparedBidStatus;
  error: string | null;
  sentAt: string | null;
  createdAt: string;
}

export interface PreparedBids {
  items: PreparedBid[];
  budget: BudgetInfo;
  /** Summe der noch nicht abgeschickten Gebote. */
  preparedTotal: number;
  /** Kontostand, wenn offene und alle vorbereiteten Gebote durchgehen. */
  balanceAfterAll: number;
  /** balanceAfterAll liegt nicht unter der 33-%-Grenze. */
  withinLimit: boolean;
}

export interface PreparedBidSendResult {
  id: number;
  ok: boolean;
  error: string | null;
}

export interface LineupPlayer {
  playerId: string;
  name: string;
  /** 1 Torwart, 2 Abwehr, 3 Mittelfeld, 4 Sturm */
  position: number;
  teamName: string | null;
  marketValue: number;
  averagePoints: number | null;
  /** 0 fit; sonst verletzt, angeschlagen usw. (wie Player.status) */
  status: number;
  inLineup: boolean;
}

export interface Lineup {
  /** z. B. "4-4-2" (Abwehr-Mittelfeld-Sturm) */
  formation: string;
  /** Erlaubte Formationen */
  formations: string[];
  /** Spieler-Ids der Startelf: Torwart, dann Abwehr, Mittelfeld, Sturm */
  lineupPlayerIds: string[];
  players: LineupPlayer[];
  matchday: number | null;
  /** Ab hier lässt Kickbase keine Änderung mehr zu */
  lockedAt: string | null;
  isLocked: boolean;
  /** Vorschlag des Optimierers, falls berechenbar */
  suggestion: { formation: string; playerIds: string[]; expectedPoints: number } | null;
}
