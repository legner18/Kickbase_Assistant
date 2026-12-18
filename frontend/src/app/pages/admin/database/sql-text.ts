import { DbTable } from '../admin-models';

/** Die Tabellen heißen wie die Klassen im Backend, also mit Großbuchstaben - ohne Anführungszeichen findet Postgres sie nicht. */
export function quoteIdentifier(name: string): string {
  return `"${name.replaceAll('"', '""')}"`;
}

/** Fertiges SELECT mit allen lesbaren Spalten; ein `SELECT *` scheitert an den geheimen. */
export function buildSelect(table: DbTable, sort: string | null, descending: boolean): string {
  const columns = table.columns.filter((column) => column.readable).map((column) => quoteIdentifier(column.name));
  return [
    `SELECT ${columns.join(', ')}`,
    `FROM ${quoteIdentifier(table.name)}`,
    ...(sort ? [`ORDER BY ${quoteIdentifier(sort)}${descending ? ' DESC' : ''}`] : []),
    'LIMIT 100',
  ].join('\n');
}

export interface SqlPlace {
  line: number;
  column: number;
  /** Die betroffene Zeile, darunter ein ^ an der Stelle. */
  marked: string;
}

/** Rechnet die Stelle aus einer Postgres-Fehlermeldung (1-basiert) in Zeile und Zeichen um. */
export function locate(sql: string, position: number): SqlPlace {
  const before = sql.slice(0, position - 1);
  const line = before.split('\n').length;
  const column = before.length - before.lastIndexOf('\n');
  const text = sql.split('\n')[line - 1] ?? '';
  const indent = text.slice(0, column - 1).replace(/[^\t]/g, ' ');
  return { line, column, marked: `${text}\n${indent}^` };
}

export const EXAMPLE_QUERIES: { label: string; sql: string }[] = [
  {
    label: 'Größte Marktwert-Gewinner',
    sql: `SELECT p."Name", p."TeamName", s."Date", s."MarketValue", s."MarketValueChange"
FROM "MarketValueSnapshots" s
JOIN "Players" p ON p."Id" = s."PlayerId"
WHERE s."Date" = (SELECT max("Date") FROM "MarketValueSnapshots")
ORDER BY s."MarketValueChange" DESC
LIMIT 20`,
  },
  {
    label: 'Letzte Transfers aller Ligen',
    sql: `SELECT t."OccurredAt", l."Name" AS "Liga", t."ManagerName", t."Type", t."PlayerName", t."Price", t."OverpayPercent"
FROM "LeagueTransfers" t
JOIN "Leagues" l ON l."Id" = t."LeagueId"
ORDER BY t."OccurredAt" DESC
LIMIT 50`,
  },
  {
    label: 'Kontostände je Benutzer',
    sql: `SELECT u."Name", l."Name" AS "Liga", b."Balance", b."CreditLimit", b."Status", b."NextKickoffAt", b."UpdatedAt"
FROM "LeagueBalanceStatuses" b
JOIN "Users" u ON u."Id" = b."UserId"
JOIN "Leagues" l ON l."Id" = b."LeagueId"
ORDER BY u."Name", l."Name"`,
  },
  {
    label: 'Verkaufs-Alarme der Woche',
    sql: `SELECT u."Name", a."Signal", count(*) AS "Anzahl", max(a."CreatedAt") AS "Zuletzt"
FROM "SellAlerts" a
JOIN "Users" u ON u."Id" = a."UserId"
WHERE a."CreatedAt" > now() - interval '7 days'
GROUP BY u."Name", a."Signal"
ORDER BY "Zuletzt" DESC`,
  },
];
