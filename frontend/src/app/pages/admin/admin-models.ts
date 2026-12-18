export type AccountStatus = 'Pending' | 'Approved' | 'Blocked';

/** Paused: Konto nicht freigegeben. Outdated: Die letzte Prüfung ist zu lange her. */
export type KickbaseLoginState = 'Ok' | 'Failed' | 'PasswordRejected' | 'Outdated' | 'NotChecked' | 'Paused';

export interface AdminUser {
  id: string;
  name: string;
  email: string;
  status: AccountStatus;
  isAdmin: boolean;
  createdAt: string;
  lastLoginAt: string | null;
  lastActiveAt: string | null;
  passwordRejected: boolean;
  leagueCount: number;
  kickbaseLogin: KickbaseLoginState;
  kickbaseCheckedAt: string | null;
  kickbaseError: string | null;
  sessions: AdminUserSession[];
  pushDevices: AdminPushDevice[];
}

export interface AdminUserSession {
  deviceName: string;
  client: 'Web' | 'App';
  createdAt: string;
  lastUsedAt: string;
}

export interface AdminPushDevice {
  channel: 'WebPush' | 'Fcm';
  newsScope: 'All' | 'Squad' | 'Off';
  alertsEnabled: number;
  alertsTotal: number;
  createdAt: string;
  lastSeenAt: string;
}

/** Info: ohne Erwartung, wird nur angezeigt. */
export type DataState = 'Ok' | 'Stale' | 'Missing' | 'Info';

export interface DataItem {
  key: string;
  label: string;
  count: number;
  latest: string | null;
  latestIsDate: boolean;
  state: DataState;
  note: string | null;
}

export interface AdminDataOverview {
  checkedAt: string;
  users: AdminUserData[];
  leagues: AdminLeagueData[];
  shared: DataItem[];
}

export interface AdminUserData {
  id: string;
  name: string;
  status: AccountStatus;
  note: string | null;
  items: DataItem[];
  leagues: { id: string; name: string; isActive: boolean; items: DataItem[] }[];
}

export interface AdminLeagueData {
  id: string;
  name: string;
  isActive: boolean;
  members: string[];
  items: DataItem[];
}

export type JobOutcome = 'Succeeded' | 'Warning' | 'Failed';

export interface AdminJobsOverview {
  worker: { state: 'Running' | 'Silent' | 'Unknown'; startedAt: string | null; lastSeenAt: string | null };
  kickbase: KickbaseHealth;
  jobs: AdminJob[];
}

export interface KickbaseHealth {
  state: 'Ok' | 'Failing' | 'Blocked' | 'Unknown';
  lastSuccessAt: string | null;
  lastProblemAt: string | null;
  lastProblem: string | null;
  livePausedUntil: string | null;
  /** Immer 24, die älteste zuerst; die letzte läuft noch. */
  hours: KickbaseHour[];
}

/** failed und blocked sind Teil von calls und überschneiden sich nicht. */
export interface KickbaseHour {
  hour: string;
  calls: number;
  failed: number;
  blocked: number;
}

export interface AdminJob {
  name: string;
  label: string;
  description: string;
  schedule: string;
  state: 'Ok' | 'Warning' | 'Failed' | 'Running' | 'Never';
  runningSince: string | null;
  lastStartedAt: string | null;
  lastDurationMs: number | null;
  lastOutcome: JobOutcome | null;
  lastMessage: string | null;
  lastSucceededAt: string | null;
  lastProblemAt: string | null;
  lastProblem: string | null;
  nextRunAt: string | null;
}

/** Häufige Jobs sind je Stunde und Ergebnis zusammengefasst; durationMs ist dann die Dauer des letzten Laufs. */
export interface AdminJobRun {
  id: string;
  outcome: JobOutcome;
  startedAt: string;
  lastStartedAt: string;
  runCount: number;
  durationMs: number;
  maxDurationMs: number;
  message: string | null;
}

export type ServerLevel = 'Ok' | 'Warning' | 'Critical';

export interface AdminServer {
  checkedAt: string;
  /** false: Messwerte gibt es nur unter Linux; die Datenbank kommt trotzdem. */
  available: boolean;
  host: { os: string | null; cores: number; startedAt: string | null; rebootRequired: boolean } | null;
  /** null in den ersten Sekunden nach dem Start der Api. */
  now: ServerLoad | null;
  disks: { mount: string; usedBytes: number; totalBytes: number; level: ServerLevel }[];
  /** Leer, wenn systemd nicht erreichbar ist. */
  services: ServerService[];
  database: { sizeBytes: number; connections: number; maxConnections: number };
  /** Älteste zuerst, in gleichen Abständen. Fehlende Punkte heißen, dass die Api da nicht lief. */
  history: ServerHistoryPoint[];
  historyStepMinutes: number;
}

export interface ServerLoad {
  cpuPercent: number;
  cpuLevel: ServerLevel;
  load1: number;
  load5: number;
  load15: number;
  memoryUsedBytes: number;
  memoryTotalBytes: number;
  memoryLevel: ServerLevel;
  swapUsedBytes: number;
  /** 0: kein Swap eingerichtet. */
  swapTotalBytes: number;
  networkReceivedPerSecond: number;
  networkSentPerSecond: number;
}

export interface ServerService {
  key: string;
  label: string;
  state: 'Active' | 'Inactive' | 'Failed' | 'Unknown';
  since: string | null;
  memoryBytes: number | null;
  /** 100 heißt: ein Kern ist voll ausgelastet. */
  cpuPercent: number | null;
}

export interface ServerHistoryPoint {
  time: string;
  cpuPercent: number;
  cpuPeakPercent: number;
  memoryPercent: number;
  diskPercent: number;
  networkReceivedPerSecond: number;
  networkSentPerSecond: number;
}

export interface DbOverview {
  databaseBytes: number;
  maxRows: number;
  timeoutSeconds: number;
  tables: DbTable[];
}

export interface DbTable {
  name: string;
  rowCount: number;
  rowCountExact: boolean;
  sizeBytes: number;
  columns: DbTableColumn[];
}

/** readable ist bei geheimen Spalten false, ihre Werte liefert die Api nie. */
export interface DbTableColumn {
  name: string;
  type: string;
  readable: boolean;
  primaryKey: boolean;
}

export interface DbColumn {
  name: string;
  type: string;
}

export type DbFilterOperator = 'Contains' | 'Equals' | 'NotEquals' | 'Greater' | 'Less' | 'Empty' | 'NotEmpty';

export interface DbFilter {
  column: string;
  operator: DbFilterOperator;
  value: string | null;
}

export interface DbRowsRequest {
  page: number;
  pageSize: number;
  sort: string | null;
  descending: boolean;
  filters: DbFilter[];
}

export interface DbRows {
  columns: DbColumn[];
  rows: (string | null)[][];
  total: number | null;
  page: number;
  pageSize: number;
  sort: string | null;
  descending: boolean;
  durationMs: number;
}

export interface DbQueryResult {
  columns: DbColumn[];
  rows: (string | null)[][];
  truncated: boolean;
  durationMs: number;
}
