-- Erfundene Beispieldaten für die lokale Test-Datenbank (tools/dev/run-local.sh). Passt zu den
-- Konten in fake_kickbase.py: u1 ("Owner Test") ist Mitglied in t1 und t2 und wird beim ersten
-- Login Admin. In t1 gibt es Kader, Transfers, Markt, News, Marktwerte und Spieltage. Der eigene
-- Kader von u1 in t1 (p1-p3, p7-p17) reicht für eine volle Elf und passt zu fake_kickbase.py.

INSERT INTO "Leagues" ("Id", "Name", "CompetitionId", "IsActive") VALUES
  ('t1', 'Bousching', '1', true),
  ('t2', 'Testliga Büro', '1', true);

INSERT INTO "LeagueMembers" ("LeagueId", "UserId", "IsActive") VALUES
  ('t1', 'u1', true),
  ('t2', 'u1', true);

INSERT INTO "Players" ("Id", "Name", "TeamId", "TeamName", "Position", "CompetitionId", "MarketValue", "TotalPoints", "IsInSquad", "LastSeenAt", "AveragePoints", "StatusCode") VALUES
  ('p1', 'Max Torwart', '2', 'Team Nord', 1, 1, 4200000, 820, true, now(), 68, 0),
  ('p2', 'Ben Abwehr', '3', 'Team Süd', 2, 1, 8900000, 1210, true, now(), 101, 0),
  ('p3', 'Leo Mitte', '4', 'Team West', 3, 1, 15300000, 1530, true, now(), 128, 0),
  ('p4', 'Tim Sturm', '5', 'Team Ost', 4, 1, 22100000, 1702, true, now(), 142, 2),
  ('p5', 'Jan Flügel', '2', 'Team Nord', 3, 1, 6400000, 640, false, now(), 53, 0),
  ('p6', 'Ole Knipser', '3', 'Team Süd', 4, 1, 11800000, 990, false, now(), 83, 0),
  -- Restlicher eigener Kader, damit eine volle Elf (z. B. 4-4-2) aufgestellt werden kann.
  ('p7', 'Kai Innen', '4', 'Team West', 2, 1, 5100000, 700, true, now(), 58, 0),
  ('p8', 'Nico Links', '5', 'Team Ost', 2, 1, 3900000, 520, true, now(), 44, 0),
  ('p9', 'Paul Rechts', '2', 'Team Nord', 2, 1, 4600000, 610, true, now(), 51, 0),
  ('p10', 'Felix Libero', '3', 'Team Süd', 2, 1, 2800000, 390, true, now(), 33, 1),
  ('p11', 'Luca Sechser', '4', 'Team West', 3, 1, 7200000, 880, true, now(), 73, 0),
  ('p12', 'Emil Zehner', '5', 'Team Ost', 3, 1, 9800000, 1050, true, now(), 88, 0),
  ('p13', 'Jonas Achter', '2', 'Team Nord', 3, 1, 4400000, 560, true, now(), 47, 0),
  ('p14', 'Moritz Flanke', '3', 'Team Süd', 3, 1, 3300000, 410, true, now(), 35, 0),
  ('p15', 'Finn Spitze', '4', 'Team West', 4, 1, 12600000, 1120, true, now(), 94, 0),
  ('p16', 'Theo Konter', '5', 'Team Ost', 4, 1, 6100000, 690, true, now(), 58, 0),
  ('p17', 'Lars Ersatz', '3', 'Team Süd', 1, 1, 900000, 120, true, now(), 10, 0);

INSERT INTO "SquadMemberships" ("LeagueId", "PlayerId", "ManagerId", "ManagerName") VALUES
  ('t1', 'p1', 'u1', 'Owner Test'),
  ('t1', 'p2', 'u1', 'Owner Test'),
  ('t1', 'p3', 'u1', 'Owner Test'),
  ('t1', 'p7', 'u1', 'Owner Test'),
  ('t1', 'p8', 'u1', 'Owner Test'),
  ('t1', 'p9', 'u1', 'Owner Test'),
  ('t1', 'p10', 'u1', 'Owner Test'),
  ('t1', 'p11', 'u1', 'Owner Test'),
  ('t1', 'p12', 'u1', 'Owner Test'),
  ('t1', 'p13', 'u1', 'Owner Test'),
  ('t1', 'p14', 'u1', 'Owner Test'),
  ('t1', 'p15', 'u1', 'Owner Test'),
  ('t1', 'p16', 'u1', 'Owner Test'),
  ('t1', 'p17', 'u1', 'Owner Test'),
  ('t1', 'p4', 'm2', 'Anna');

INSERT INTO "LeagueTransfers" ("LeagueId", "ManagerId", "ManagerName", "PlayerId", "PlayerName", "Type", "Price", "OtherManagerName", "MarketValueAtTransfer", "OverpayPercent", "OccurredAt") VALUES
  ('t1', 'm2', 'Anna', 'p4', 'Tim Sturm', 'Buy', 23500000, NULL, 22000000, 6.8, now() - interval '2 hours'),
  ('t1', 'm3', 'Chris', 'p6', 'Ole Knipser', 'Sell', 11500000, NULL, 11800000, NULL, now() - interval '5 hours'),
  ('t1', 'u1', 'Owner Test', 'p3', 'Leo Mitte', 'Buy', 14900000, 'Chris', 15000000, -0.7, now() - interval '1 day 3 hours'),
  ('t1', 'u1', 'Owner Test', 'p5', 'Jan Flügel', 'Sell', 9500000, NULL, NULL, NULL, now() - interval '10 days'),
  ('t1', 'u1', 'Owner Test', 'p2', 'Ben Abwehr', 'Buy', 4800000, 'Anna', NULL, NULL, now() - interval '25 days'),
  ('t1', 'm2', 'Anna', 'p2', 'Ben Abwehr', 'Sell', 4800000, 'Owner Test', NULL, NULL, now() - interval '25 days');

INSERT INTO "MarketScanResults" ("LeagueId", "PlayerId", "Price", "OfferCount", "ExpiresAt", "MomentumScore", "LineupScore", "FixtureScore", "OverallScore", "ScannedAt", "MarketValueChangeAbs", "MarketValueChangePercent", "DayChangeAbs", "DayChangePercent") VALUES
  ('t1', 'p5', 6400000, 2, now() + interval '3 hours', 70, 80, 60, 74, now(), 120000, 1.9, 35000, 0.6),
  ('t1', 'p6', 11800000, 0, now() + interval '20 hours', 30, 50, 40, 38, now(), -250000, -2.1, -18000, -0.2),
  -- Neuer Spieler ohne 14 Tage Historie und ein abgelaufenes Angebot (darf nicht erscheinen)
  ('t1', 'p4', 2200000, 0, now() + interval '8 hours', 50, 70, 50, 57, now(), NULL, NULL, 64000, 3.0),
  ('t1', 'p3', 15300000, 1, now() - interval '30 minutes', 60, 60, 60, 60, now() - interval '3 hours', 400000, 2.7, 40000, 0.3);

INSERT INTO "LigaInsiderNews" ("Id", "Title", "Url", "PlayerName", "TeamName", "Category", "PlayerId", "FirstSeenAt") VALUES
  (1, 'Leo Mitte zurück im Mannschaftstraining', 'https://example.org/news/1', 'Leo Mitte', 'Team West', 'Training', 'p3', now() - interval '20 minutes'),
  (2, 'Jan Flügel droht Ausfall', 'https://example.org/news/2', 'Jan Flügel', 'Team Nord', 'Verletzung', 'p5', now() - interval '3 hours'),
  (3, 'Max Torwart steht vor Startelf-Comeback', 'https://example.org/news/3', 'Max Torwart', 'Team Nord', 'Aufstellung', 'p1', now() - interval '5 hours');

INSERT INTO "LeagueManagerStats" ("LeagueId", "ManagerId", "ManagerName", "EstimatedBudget", "AverageOverpayPercent", "TransferCount", "UpdatedAt", "CurrentMatchday", "MatchdayPoints", "MatchdayRank", "SeasonPoints", "SeasonRank") VALUES
  ('t1', 'u1', 'Owner Test', 1200000, 2.1, 14, now(), 14, 812, 1, 14210, 2),
  ('t1', 'm2', 'Anna', -300000, 5.4, 22, now(), 14, 640, 2, 14980, 1),
  ('t1', 'm3', 'Chris', 4500000, 1.0, 9, now(), 14, 455, 3, 12010, 3);

INSERT INTO "LiveManagerScores" ("LeagueId", "ManagerId", "ManagerName", "MatchdayNumber", "Points", "PointsCounted", "MatchdayRank", "SeasonPoints", "SeasonRank", "LineupSyncedAt", "UpdatedAt") VALUES
  ('t1', 'u1', 'Owner Test', 14, 812, false, 1, 14210, 2, now(), now()),
  ('t1', 'm2', 'Anna', 14, 640, false, 2, 14980, 1, now(), now()),
  ('t1', 'm3', 'Chris', 14, 455, false, 3, 12010, 3, now(), now());

-- Gespeicherte Marktwerte der letzten 40 Tage (Rückfall, wenn Kickbase nicht antwortet).
INSERT INTO "MarketValueSnapshots" ("PlayerId", "Date", "MarketValue", "MarketValueChange")
SELECT p.id, current_date - d, (p.base + (40 - d) * p.step + (d % 3) * 60000)::int, p.step
FROM (VALUES ('p1', 2200000, 50000), ('p2', 10100000, -30000), ('p3', 13700000, 40000),
             ('p4', 18900000, 80000), ('p5', 5600000, 20000), ('p6', 12200000, -10000)) p(id, base, step),
     generate_series(0, 40) d;

INSERT INTO "PlayerMatchdayPerformances" ("PlayerId", "SeasonId", "MatchdayNumber", "Points", "MinutesPlayed", "StartedInLineup")
SELECT p, '2026', md,
       CASE WHEN md % 5 = 0 THEN 0 ELSE ((md * 37 + ascii(right(p, 1)) * 7) % 200) - 30 END,
       CASE WHEN md % 5 = 0 THEN 0 WHEN md % 4 = 0 THEN 25 ELSE 90 END,
       md % 5 <> 0 AND md % 4 <> 0
FROM unnest(ARRAY['p1', 'p2', 'p3', 'p4']) p, generate_series(1, 14) md;

INSERT INTO "ManagerMatchdayResults" ("LeagueId", "ManagerId", "ManagerName", "MatchdayNumber", "Points", "PointsCounted", "MatchdayRank", "UpdatedAt")
SELECT 't1', m.id, m.name, md, 400 + ((md * 131 + m.k * 59) % 700), true, 1 + ((md + m.k) % 3), now()
FROM (VALUES ('u1', 'Owner Test', 1), ('m2', 'Anna', 2), ('m3', 'Chris', 3)) m(id, name, k),
     generate_series(1, 14) md;

-- Phase 5 Live: laufender 14. Spieltag für die Live-Hochrechnung in t1. Ein Spiel läuft
-- (West - Ost), eins ist vorbei (Süd - Mitte), eins hat noch nicht begonnen (Nord - Hafen).
-- Spieler ohne Zeile in "LiveMatchPlayers" stehen nicht in der Startelf. Chris bleibt
-- "nicht gewertet", u1 und Anna werden aus den Spielerpunkten gerechnet.
UPDATE "LiveManagerScores" SET "PointsCounted" = true
WHERE "LeagueId" = 't1' AND "MatchdayNumber" = 14 AND "ManagerId" IN ('u1', 'm2');

INSERT INTO "LiveMatches" ("Id", "CompetitionId", "MatchdayNumber", "KickoffAt", "HomeTeamId", "HomeTeamName", "HomeTeamSymbol", "AwayTeamId", "AwayTeamName", "AwayTeamSymbol", "HomeGoals", "AwayGoals", "Status", "Minute", "HomeTeamPoints", "AwayTeamPoints", "PointsUpdatedAt", "FinishedAt") VALUES
  ('lp-m1', '1', 14, now() - interval '73 minutes', '4', 'Team West', 'WES', '5', 'Team Ost', 'OST', 1, 1, 'Live', '58', 66, 148, now(), NULL),
  ('lp-m2', '1', 14, now() - interval '3 hours', '3', 'Team Süd', 'SÜD', '6', 'Team Mitte', 'MIT', 2, 0, 'Finished', NULL, 219, 35, now() - interval '80 minutes', now() - interval '80 minutes'),
  ('lp-m3', '1', 14, now() + interval '2 hours', '2', 'Team Nord', 'NOR', '7', 'Team Hafen', 'HAF', NULL, NULL, 'NotStarted', NULL, NULL, NULL, NULL, NULL);

INSERT INTO "LiveMatchPlayers" ("MatchId", "TeamId", "PlayerId", "PlayerName", "Points", "EventKeys") VALUES
  ('lp-m1', '4', 'p3', 'Leo Mitte', 52, '{}'),
  ('lp-m1', '4', 'p7', 'Kai Innen', 18, '{}'),
  ('lp-m1', '4', 'p11', 'Luca Sechser', -4, '{}'),
  ('lp-m1', '5', 'p4', 'Tim Sturm', 96, '{}'),
  ('lp-m1', '5', 'p8', 'Nico Links', 12, '{}'),
  ('lp-m1', '5', 'p12', 'Emil Zehner', 40, '{}'),
  ('lp-m2', '3', 'p2', 'Ben Abwehr', 134, '{}'),
  ('lp-m2', '3', 'p6', 'Ole Knipser', 77, '{}'),
  ('lp-m2', '3', 'p10', 'Felix Libero', 8, '{}');

INSERT INTO "LiveManagerPlayers" ("LiveManagerScoreId", "PlayerId", "PlayerName", "TeamId", "MatchId", "InLineup")
SELECT s."Id", v.player_id, v.player_name, v.team_id, v.match_id, v.in_lineup
FROM (VALUES
  ('u1', 'p1', 'Max Torwart', '2', 'lp-m3', true),
  ('u1', 'p2', 'Ben Abwehr', '3', 'lp-m2', true),
  ('u1', 'p7', 'Kai Innen', '4', 'lp-m1', true),
  ('u1', 'p8', 'Nico Links', '5', 'lp-m1', true),
  ('u1', 'p9', 'Paul Rechts', '2', 'lp-m3', true),
  ('u1', 'p3', 'Leo Mitte', '4', 'lp-m1', true),
  ('u1', 'p11', 'Luca Sechser', '4', 'lp-m1', true),
  ('u1', 'p12', 'Emil Zehner', '5', 'lp-m1', true),
  ('u1', 'p13', 'Jonas Achter', '2', 'lp-m3', true),
  ('u1', 'p15', 'Finn Spitze', '4', 'lp-m1', true),
  ('u1', 'p16', 'Theo Konter', '5', 'lp-m1', true),
  ('u1', 'p10', 'Felix Libero', '3', 'lp-m2', false),
  ('u1', 'p14', 'Moritz Flanke', '3', 'lp-m2', false),
  ('u1', 'p17', 'Lars Ersatz', '3', 'lp-m2', false),
  ('m2', 'p4', 'Tim Sturm', '5', 'lp-m1', true),
  ('m2', 'p5', 'Jan Flügel', '2', 'lp-m3', true),
  ('m2', 'p6', 'Ole Knipser', '3', 'lp-m2', true),
  ('m2', 'p14', 'Moritz Flanke', '3', 'lp-m2', true),
  ('m2', 'p17', 'Lars Ersatz', '3', 'lp-m2', true),
  ('m3', 'p2', 'Ben Abwehr', '3', 'lp-m2', true),
  ('m3', 'p3', 'Leo Mitte', '4', 'lp-m1', true),
  ('m3', 'p15', 'Finn Spitze', '4', 'lp-m1', true)
) v(manager_id, player_id, player_name, team_id, match_id, in_lineup)
JOIN "LiveManagerScores" s ON s."LeagueId" = 't1' AND s."MatchdayNumber" = 14 AND s."ManagerId" = v.manager_id;

-- Phase 5 Dreamteam: weitere Bundesliga-Spieler ohne Besitzer in t1 (außer d5 bei Chris), damit
-- die Dreamteam-Seite eine Auswahl hat. d9 und d22 sind verletzt und werden nicht vorgeschlagen.
INSERT INTO "Players" ("Id", "Name", "TeamId", "TeamName", "Position", "CompetitionId", "MarketValue", "TotalPoints", "IsInSquad", "LastSeenAt", "AveragePoints", "StatusCode") VALUES
  ('d1', 'Henrik Fänger', '4', 'Team West', 1, 1, 18500000, 1560, false, now(), 120, 0),
  ('d2', 'Malte Halter', '6', 'Team Mitte', 1, 1, 9200000, 1170, false, now(), 90, 0),
  ('d3', 'Sven Parade', '7', 'Team Hafen', 1, 1, 3100000, 780, false, now(), 60, 0),
  ('d4', 'Ole Linie', '5', 'Team Ost', 1, 1, 1200000, 390, false, now(), 30, 0),
  ('d5', 'Arne Turm', '6', 'Team Mitte', 2, 1, 24800000, 1820, false, now(), 140, 0),
  ('d6', 'Bastian Block', '7', 'Team Hafen', 2, 1, 16300000, 1500, false, now(), 115, 0),
  ('d7', 'Cem Grätsche', '2', 'Team Nord', 2, 1, 11400000, 1300, false, now(), 100, 0),
  ('d8', 'Dario Kante', '4', 'Team West', 2, 1, 7700000, 1100, false, now(), 85, 0),
  ('d9', 'Erik Wand', '5', 'Team Ost', 2, 1, 19900000, 1690, false, now(), 130, 2),
  ('d10', 'Fabian Riegel', '6', 'Team Mitte', 2, 1, 5200000, 910, false, now(), 70, 0),
  ('d11', 'Gregor Deckung', '3', 'Team Süd', 2, 1, 2600000, 650, false, now(), 50, 0),
  ('d12', 'Hannes Außen', '7', 'Team Hafen', 2, 1, 1500000, 520, false, now(), 40, 0),
  ('d13', 'Ivo Zweikampf', '2', 'Team Nord', 2, 1, 900000, 260, false, now(), 20, 0),
  ('d14', 'Jannik Rückhalt', '4', 'Team West', 2, 1, 13800000, 1240, false, now(), 95, 1),
  ('d15', 'Kevin Spielmacher', '6', 'Team Mitte', 3, 1, 38500000, 2210, false, now(), 170, 0),
  ('d16', 'Lennard Takt', '7', 'Team Hafen', 3, 1, 27400000, 1950, false, now(), 150, 0),
  ('d17', 'Marco Pass', '2', 'Team Nord', 3, 1, 19100000, 1690, false, now(), 130, 0),
  ('d18', 'Nils Dribbel', '3', 'Team Süd', 3, 1, 12900000, 1430, false, now(), 110, 0),
  ('d19', 'Oskar Lauf', '5', 'Team Ost', 3, 1, 8300000, 1200, false, now(), 92, 0),
  ('d20', 'Philipp Box', '6', 'Team Mitte', 3, 1, 4700000, 940, false, now(), 72, 0),
  ('d21', 'Quirin Ecke', '7', 'Team Hafen', 3, 1, 2200000, 680, false, now(), 52, 0),
  ('d22', 'Robin Schuss', '4', 'Team West', 3, 1, 22600000, 1820, false, now(), 140, 2),
  ('d23', 'Stefan Raum', '2', 'Team Nord', 3, 1, 1100000, 330, false, now(), 25, 0),
  ('d24', 'Tobias Wühler', '5', 'Team Ost', 3, 1, 6000000, 1040, false, now(), 80, 0),
  ('d25', 'Uwe Bomber', '6', 'Team Mitte', 4, 1, 42300000, 2340, false, now(), 180, 0),
  ('d26', 'Vincent Kopfball', '7', 'Team Hafen', 4, 1, 21700000, 1750, false, now(), 135, 0),
  ('d27', 'Willi Abstauber', '3', 'Team Süd', 4, 1, 14200000, 1430, false, now(), 110, 0),
  ('d28', 'Xaver Joker', '2', 'Team Nord', 4, 1, 7900000, 1070, false, now(), 82, 0),
  ('d29', 'Yannick Lupfer', '5', 'Team Ost', 4, 1, 3600000, 780, false, now(), 60, 0),
  ('d30', 'Zeno Strafraum', '4', 'Team West', 4, 1, 1400000, 450, false, now(), 35, 0);

INSERT INTO "SquadMemberships" ("LeagueId", "PlayerId", "ManagerId", "ManagerName") VALUES
  ('t1', 'd5', 'm3', 'Chris');

-- Kontostand von u1 in t1 für "Mein Wert" (Teamwert + Kontostand) auf der Dreamteam-Seite.
INSERT INTO "LeagueBalanceStatuses" ("UserId", "LeagueId", "Balance", "CreditLimit", "Status", "NextMatchdayNumber", "NextKickoffAt", "RosterGaps", "UpdatedAt") VALUES
  ('u1', 't1', 12500000, 0, 'Green', 15, now() + interval '3 days', '{}', now())
ON CONFLICT ("LeagueId", "UserId") DO NOTHING;

-- Dreamteam-Plan von u1 in t1: 4-4-2 mit 200 Mio. Budget, ein Abwehrplatz leer, und "d99" gibt es
-- nicht (mehr) – die App zeigt dafür den Hinweis "Platz geleert".
INSERT INTO "DreamTeamPlans" ("UserId", "LeagueId", "Formation", "Budget", "UseOwnBudget", "IncludeInjured", "SlotPlayerIds", "UpdatedAt") VALUES
  ('u1', 't1', '4-4-2', 200000000, false, false,
   ARRAY['d2', 'd6', 'd7', 'd8', '', 'd15', 'd16', 'd17', 'd18', 'd25', 'd99'], now())
ON CONFLICT ("LeagueId", "UserId") DO NOTHING;

-- Wappen: Vereine der Beispiel-Competition. ImageUrl bleibt NULL, damit die App lokal den
-- Ersatz (Kreis mit Kürzel) zeigt; auf dem Server füllt TransferMarketScanJob die Bilder.
INSERT INTO "Teams" ("Id", "CompetitionId", "Name", "ImageUrl", "UpdatedAt") VALUES
  ('2', '1', 'Team Nord', NULL, now()),
  ('3', '1', 'Team Süd', NULL, now()),
  ('4', '1', 'Team West', NULL, now()),
  ('5', '1', 'Team Ost', NULL, now()),
  ('6', '1', 'Team Mitte', NULL, now()),
  ('7', '1', 'Team Hafen', NULL, now());

-- Beendete Spiele der Spieltage 1-13, damit die Spieltagspunkte auf der Spielerseite einen
-- Gegner mit Wappen, Heim/Auswärts und Ergebnis haben. Drei Paarungsmuster im Wechsel.
WITH t(id, name, sym) AS (VALUES
  ('2', 'Team Nord', 'NOR'), ('3', 'Team Süd', 'SÜD'), ('4', 'Team West', 'WES'),
  ('5', 'Team Ost', 'OST'), ('6', 'Team Mitte', 'MIT'), ('7', 'Team Hafen', 'HAF'))
INSERT INTO "LiveMatches" ("Id", "CompetitionId", "MatchdayNumber", "KickoffAt", "HomeTeamId", "HomeTeamName", "HomeTeamSymbol", "AwayTeamId", "AwayTeamName", "AwayTeamSymbol", "HomeGoals", "AwayGoals", "Status", "Minute", "HomeTeamPoints", "AwayTeamPoints", "PointsUpdatedAt", "FinishedAt")
SELECT 'lp-s' || md || '-' || pr.n, '1', md, now() - (14 - md) * interval '7 days',
       h.id, h.name, h.sym, a.id, a.name, a.sym,
       (md * 3 + pr.n) % 4, (md + pr.n * 2) % 3, 'Finished', NULL, NULL, NULL, NULL,
       now() - (14 - md) * interval '7 days' + interval '2 hours'
FROM generate_series(1, 13) md
CROSS JOIN (VALUES (0, 1, '2', '3'), (0, 2, '4', '5'), (0, 3, '6', '7'),
                   (1, 1, '2', '4'), (1, 2, '3', '6'), (1, 3, '5', '7'),
                   (2, 1, '2', '5'), (2, 2, '3', '7'), (2, 3, '4', '6')) pr(k, n, t1, t2)
JOIN t h ON h.id = CASE WHEN md % 2 = 0 THEN pr.t1 ELSE pr.t2 END
JOIN t a ON a.id = CASE WHEN md % 2 = 0 THEN pr.t2 ELSE pr.t1 END
WHERE pr.k = md % 3;

-- Transfers Bilanz: Einstand je Kaderspieler (TransferLedger.FindAcquisitions) und Gewinn je
-- Verkauf auf der Managerseite. u1/p8: gekauft und verkauft, der Rückkauf ist noch nicht erfasst
-- -> "Kaufpreis unbekannt" statt alter Kaufpreis. u1/p1: Startspieler mit Startwert. Anna: ein
-- Verkauf mit Gewinn, Chris: ein gehaltener Kauf (Bilanz auch bei anderen Managern).
INSERT INTO "LeagueTransfers" ("LeagueId", "ManagerId", "ManagerName", "PlayerId", "PlayerName", "Type", "Price", "OtherManagerName", "MarketValueAtTransfer", "OverpayPercent", "OccurredAt") VALUES
  ('t1', 'u1', 'Owner Test', 'p8', 'Nico Links', 'Buy', 3000000, NULL, NULL, NULL, now() - interval '20 days'),
  ('t1', 'u1', 'Owner Test', 'p8', 'Nico Links', 'Sell', 4000000, NULL, NULL, NULL, now() - interval '5 days'),
  ('t1', 'm2', 'Anna', 'd28', 'Xaver Joker', 'Buy', 6000000, NULL, NULL, NULL, now() - interval '30 days'),
  ('t1', 'm2', 'Anna', 'd28', 'Xaver Joker', 'Sell', 7500000, NULL, NULL, NULL, now() - interval '12 days'),
  ('t1', 'm3', 'Chris', 'd5', 'Arne Turm', 'Buy', 1000000, NULL, NULL, NULL, now() - interval '10 days');

INSERT INTO "AssignedPlayerValues" ("LeagueId", "ManagerId", "PlayerId", "AssignedAt", "MarketValue") VALUES
  ('t1', 'u1', 'p1', now() - interval '90 days', 5000000)
ON CONFLICT ("LeagueId", "ManagerId", "PlayerId") DO NOTHING;

-- Startelf-Wahrscheinlichkeit (LigaInsider, StartProbability 1-5): alle fünf Stufen im eigenen
-- Kader und damit in der Aufstellung, dazu im Transfermarkt. p9 und p10 sind wegen eines Symbols
-- unsicher (Status Doubtful), p8 als Ersatz auf seiner Position (Bench). p3 hat einen Verlauf mit
-- Wiederholungen und einer alten Zeile ohne Stufe; die Spielerseite fasst gleiche Folgen zusammen.
-- p17 hat nur eine Prognose von vor 5 Tagen - zu alt, die Api liefert dafür null.
INSERT INTO "LineupPredictions" ("PlayerId", "MatchdayNumber", "Status", "StartProbability", "Source", "ScrapedAt") VALUES
  ('p1', 0, 'Starting', 1, 'LigaInsider', now() - interval '3 hours'),
  ('p2', 0, 'Starting', 1, 'LigaInsider', now() - interval '3 hours'),
  ('p3', 0, 'Starting', 1, 'LigaInsider', now() - interval '3 hours'),
  ('p3', 0, 'Starting', 1, 'LigaInsider', now() - interval '8 hours'),
  ('p3', 0, 'Starting', 1, 'LigaInsider', now() - interval '1 day'),
  ('p3', 0, 'Doubtful', 3, 'LigaInsider', now() - interval '2 days'),
  ('p3', 0, 'Starting', 2, 'LigaInsider', now() - interval '5 days'),
  ('p3', 0, 'Starting', NULL, 'LigaInsider', now() - interval '6 days'),
  ('p7', 0, 'Starting', 2, 'LigaInsider', now() - interval '3 hours'),
  ('p8', 0, 'Bench', 3, 'LigaInsider', now() - interval '3 hours'),
  ('p9', 0, 'Doubtful', 3, 'LigaInsider', now() - interval '3 hours'),
  ('p10', 0, 'Doubtful', 3, 'LigaInsider', now() - interval '3 hours'),
  ('p11', 0, 'Starting', 2, 'LigaInsider', now() - interval '3 hours'),
  ('p12', 0, 'Starting', 1, 'LigaInsider', now() - interval '3 hours'),
  ('p13', 0, 'Bench', 4, 'LigaInsider', now() - interval '3 hours'),
  ('p14', 0, 'Bench', 4, 'LigaInsider', now() - interval '3 hours'),
  ('p15', 0, 'Starting', 1, 'LigaInsider', now() - interval '3 hours'),
  ('p16', 0, 'Out', 5, 'LigaInsider', now() - interval '3 hours'),
  ('p17', 0, 'Bench', 4, 'LigaInsider', now() - interval '5 days'),
  -- Transfermarkt: p4 verletzt, p5 erwartet, p6 unsicher, d19 sicher, d26 vermutlich Bank.
  ('p4', 0, 'Out', 5, 'LigaInsider', now() - interval '3 hours'),
  ('p5', 0, 'Starting', 2, 'LigaInsider', now() - interval '3 hours'),
  ('p6', 0, 'Bench', 3, 'LigaInsider', now() - interval '3 hours'),
  ('d19', 0, 'Starting', 1, 'LigaInsider', now() - interval '3 hours'),
  ('d26', 0, 'Bench', 4, 'LigaInsider', now() - interval '3 hours');

-- Zwei weitere Angebote von Kickbase, damit der Markt alle fünf Stufen zeigt.
INSERT INTO "MarketScanResults" ("LeagueId", "PlayerId", "Price", "OfferCount", "ExpiresAt", "MomentumScore", "LineupScore", "FixtureScore", "OverallScore", "ScannedAt", "MarketValueChangeAbs", "MarketValueChangePercent", "DayChangeAbs", "DayChangePercent") VALUES
  ('t1', 'd19', 8300000, 1, now() + interval '14 hours', 55, 100, 50, 68, now(), 90000, 1.1, 15000, 0.2),
  ('t1', 'd26', 21700000, 0, now() + interval '1 day', 40, 20, 70, 41, now(), -300000, -1.4, -50000, -0.2);
