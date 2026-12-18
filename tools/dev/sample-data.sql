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

INSERT INTO "MarketScanResults" ("LeagueId", "PlayerId", "Price", "OfferCount", "ExpiresAt", "MomentumScore", "LineupScore", "FixtureScore", "OverallScore", "ScannedAt", "MarketValueChangeAbs", "MarketValueChangePercent") VALUES
  ('t1', 'p5', 6400000, 2, now() + interval '3 hours', 70, 80, 60, 74, now(), 120000, 1.9),
  ('t1', 'p6', 11800000, 0, now() + interval '20 hours', 30, 50, 40, 38, now(), -250000, -2.1);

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
