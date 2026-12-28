-- Erfundene Beispieldaten für die lokale Test-Datenbank (tools/dev/run-local.sh). Passt zu den
-- Konten in fake_kickbase.py: u1 ("Owner Test") ist Mitglied in t1 und t2 und wird beim ersten
-- Login Admin. In t1 gibt es Kader, Transfers, Markt, News, Marktwerte und Spieltage. Der eigene
-- Kader von u1 in t1 (p1-p3, p7-p17) reicht für eine volle Elf und passt zu fake_kickbase.py.
-- Am Ende stehen Konten, Läufe und Messwerte für den Admin-Bereich.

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

INSERT INTO "MarketScanResults" ("LeagueId", "PlayerId", "Price", "OfferCount", "ExpiresAt", "MomentumScore", "LineupScore", "FixtureScore", "OverallScore", "ScannedAt", "MarketValueChangeAbs", "MarketValueChangePercent", "DayChangeAbs", "DayChangePercent", "SellerId", "SellerName") VALUES
  ('t1', 'p5', 6400000, 1, now() + interval '3 hours', 70, 80, 60, 74, now(), 120000, 1.9, 35000, 0.6, NULL, NULL),
  ('t1', 'p6', 11800000, 1, now() + interval '20 hours', 30, 50, 40, 38, now(), -250000, -2.1, -18000, -0.2, NULL, NULL),
  -- Angebote von Managern laufen nicht ab. Annas Spieler ohne 14 Tage Historie, p2 biete ich selbst an.
  ('t1', 'p4', 23000000, 0, NULL, 50, 70, 50, 57, now(), NULL, NULL, 64000, 3.0, 'm2', 'Anna'),
  ('t1', 'p2', 9500000, 2, NULL, 50, 100, 50, 67, now(), 90000, 1.0, 12000, 0.1, 'u1', 'Owner Test'),
  -- Abgelaufenes Angebot (darf nicht erscheinen)
  ('t1', 'p3', 15300000, 1, now() - interval '30 minutes', 60, 60, 60, 60, now() - interval '3 hours', 400000, 2.7, 40000, 0.3, NULL, NULL);

-- Mein offenes Gebot auf p6, wie in fake_kickbase.py.
INSERT INTO "OwnMarketOffers" ("UserId", "LeagueId", "PlayerId", "PlayerName", "OfferPrice", "MarketValue", "ListingPrice", "ExpiresAt", "UpdatedAt") VALUES
  ('u1', 't1', 'p6', 'Ole Knipser', 12100000, 11800000, 11800000, now() + interval '20 hours', now());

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
  ('lp-m1', '4', 'p3', 'Leo Mitte', 52, '{1}'),
  ('lp-m1', '4', 'p7', 'Kai Innen', 18, '{4}'),
  ('lp-m1', '4', 'p11', 'Luca Sechser', -4, '{}'),
  ('lp-m1', '5', 'p4', 'Tim Sturm', 96, '{1}'),
  ('lp-m1', '5', 'p8', 'Nico Links', 12, '{3}'),
  ('lp-m1', '5', 'p12', 'Emil Zehner', 40, '{}'),
  ('lp-m2', '3', 'p2', 'Ben Abwehr', 134, '{1,3}'),
  ('lp-m2', '3', 'p6', 'Ole Knipser', 77, '{1,9}'),
  ('lp-m2', '3', 'p10', 'Felix Libero', 8, '{4}');

-- Ereignisse, aus denen die Punkte entstehen (Titel erfunden, je Spieler ergeben sie seine Punkte). Rot für
-- Luca Sechser, Gelb-Rot für Felix Libero; bei Emil Zehner fehlen sie, wie kurz nach dem Anpfiff.
INSERT INTO "LiveMatchPlayerEvents" ("LiveMatchPlayerId", "EventId", "EventTypeId", "Title", "Points", "Minute")
SELECT p."Id", v.player_id || '-' || row_number() OVER (PARTITION BY v.player_id ORDER BY v.minute), 0, v.title, v.points, v.minute
FROM (VALUES
  ('p3', 0, 'Anpfiff', 0), ('p3', 9, 'Erfolgreicher Pass', 2), ('p3', 21, 'Ballverlust', -6), ('p3', 34, 'Tor', 60), ('p3', 41, 'Foul', -8), ('p3', 55, 'Zweikampf gewonnen', 4),
  ('p7', 0, 'Anpfiff', 0), ('p7', 12, 'Klärende Aktion', 14), ('p7', 28, 'Gelbe Karte', -12), ('p7', 39, 'Erfolgreicher Pass', 3), ('p7', 51, 'Schuss geblockt', 13),
  ('p11', 0, 'Anpfiff', 0), ('p11', 8, 'Zweikampf gewonnen', 5), ('p11', 19, 'Ball erobert', 21), ('p11', 30, 'Schuss aufs Tor', 20), ('p11', 47, 'Rote Karte', -50),
  ('p4', 0, 'Anpfiff', 0), ('p4', 15, 'Schuss aufs Tor', 18), ('p4', 44, 'Tor', 80), ('p4', 52, 'Abseits', -2),
  ('p8', 0, 'Anpfiff', 0), ('p8', 23, 'Ballverlust', -7), ('p8', 31, 'Fehlpass', -6), ('p8', 44, 'Torvorlage', 25),
  ('p2', 0, 'Anpfiff', 0), ('p2', 18, 'Torvorlage', 25), ('p2', 63, 'Tor', 79), ('p2', 90, 'Zu null gespielt', 30),
  ('p6', 0, 'Anpfiff', 0), ('p6', 18, 'Tor', 70), ('p6', 37, 'Erfolgreicher Pass', 7), ('p6', 78, 'Ausgewechselt', 0),
  ('p10', 0, 'Anpfiff', 0), ('p10', 14, 'Klärende Aktion', 36), ('p10', 26, 'Gelbe Karte', -12), ('p10', 60, 'Ball erobert', 9), ('p10', 81, 'Gelb-Rote Karte', -25)
) v(player_id, minute, title, points)
JOIN "LiveMatchPlayers" p ON p."PlayerId" = v.player_id AND p."MatchId" IN ('lp-m1', 'lp-m2');

UPDATE "LiveMatchPlayers" p SET "TimelineFetchedAt" = now(), "TimelinePoints" = p."Points"
WHERE EXISTS (SELECT 1 FROM "LiveMatchPlayerEvents" e WHERE e."LiveMatchPlayerId" = p."Id");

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

-- Spieltagspunkte der übrigen Spieler, rund um ihren Schnitt: Daraus rechnet die Punkte-Prognose.
INSERT INTO "PlayerMatchdayPerformances" ("PlayerId", "SeasonId", "MatchdayNumber", "Points", "MinutesPlayed", "StartedInLineup")
SELECT p."Id", season, md, p."AveragePoints" + (md * 37 + ascii(right(p."Id", 1)) * 7) % 121 - 60, CASE WHEN md % 7 = 0 THEN 25 ELSE 90 END, md % 7 <> 0
FROM "Players" p, (VALUES ('2025', 34), ('2026', 13)) s(season, last), generate_series(1, last) md
WHERE p."Id" NOT IN ('p1', 'p2', 'p3', 'p4') AND p."AveragePoints" > 0;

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

-- Nächster Spieltag und die übrigen Quellen der Punkte-Prognose: Quoten für ein Spiel, Standardschützen
-- und ein Pokalspiel drei Tage vorher.
INSERT INTO "LiveMatches" ("Id", "CompetitionId", "MatchdayNumber", "KickoffAt", "HomeTeamId", "HomeTeamName", "HomeTeamSymbol", "AwayTeamId", "AwayTeamName", "AwayTeamSymbol", "Status") VALUES
  ('lp-n1', '1', 15, now() + interval '7 days', '3', 'Team Süd', 'SÜD', '2', 'Team Nord', 'NOR', 'NotStarted'),
  ('lp-n2', '1', 15, now() + interval '7 days', '5', 'Team Ost', 'OST', '4', 'Team West', 'WES', 'NotStarted'),
  ('lp-n3', '1', 15, now() + interval '7 days', '7', 'Team Hafen', 'HAF', '6', 'Team Mitte', 'MIT', 'NotStarted');
INSERT INTO "MatchOdds" ("MatchId", "CompetitionId", "HomeOdds", "DrawOdds", "AwayOdds", "HomeWinProbability", "DrawProbability", "AwayWinProbability", "ExpectedHomeGoals", "ExpectedAwayGoals", "BookmakerCount", "SourceHomeTeam", "SourceAwayTeam", "UpdatedAt") VALUES
  ('lp-n2', '1', 3.6, 3.7, 2.0, 0.26, 0.26, 0.48, 1.2, 1.8, 12, 'Team Ost', 'Team West', now() - interval '2 hours');
INSERT INTO "SetPieceTakers" ("PlayerId", "Kind", "IsMain", "UpdatedAt") VALUES
  ('p3', 'Penalty', true, now()), ('p15', 'Penalty', false, now()), ('p11', 'Corner', true, now()),
  ('p3', 'FreeKick', true, now()), ('p6', 'Penalty', true, now()), ('p14', 'Corner', false, now());
INSERT INTO "CupMatches" ("TeamId", "Competition", "OpponentName", "KickoffAt", "UpdatedAt") VALUES
  ('4', 'DFB-Pokal', 'Team Fern', now() + interval '4 days', now());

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

-- Weitere Angebote von Kickbase: Damit zeigt der Markt alle fünf Stufen und zu jeder Uhrzeit zwei
-- Trennlinien "Marktwert-Update" (22 Uhr heute bzw. morgen und am Tag danach).
INSERT INTO "MarketScanResults" ("LeagueId", "PlayerId", "Price", "OfferCount", "ExpiresAt", "MomentumScore", "LineupScore", "FixtureScore", "OverallScore", "ScannedAt", "MarketValueChangeAbs", "MarketValueChangePercent", "DayChangeAbs", "DayChangePercent") VALUES
  ('t1', 'd19', 8300000, 1, now() + interval '14 hours', 55, 100, 50, 68, now(), 90000, 1.1, 15000, 0.2),
  ('t1', 'd26', 21700000, 0, now() + interval '1 day', 40, 20, 70, 41, now(), -300000, -1.4, -50000, -0.2),
  ('t1', 'd29', 3600000, 0, now() + interval '47 hours', 60, 50, 60, 57, now(), 70000, 2.0, 9000, 0.3);

-- Admin-Bereich: weitere Konten mit fehlenden und veralteten Daten. u1 und u2 entstehen erst beim
-- Login. Annas letzte Prüfung schlug fehl, bei Chris lehnt Kickbase das Passwort ab, Dana ist gesperrt.
INSERT INTO "Users" ("Id", "Email", "Name", "EncryptedPassword", "Status", "IsAdmin", "CreatedAt", "LastLoginAt", "CredentialsRejectedAt", "KickbaseCheckedAt", "KickbaseCheckError") VALUES
  ('m2', 'anna@test.local', 'Anna', 'beispiel', 'Approved', false, now() - interval '60 days', now() - interval '2 days', NULL, now() - interval '8 minutes', 'HTTP 503: GET /v4/user/me'),
  ('m3', 'chris@test.local', 'Chris', 'beispiel', 'Approved', false, now() - interval '45 days', now() - interval '20 days', now() - interval '5 hours', now() - interval '5 hours', 'Kickbase lehnt das Passwort ab.'),
  ('m4', 'dana@test.local', 'Dana', 'beispiel', 'Blocked', false, now() - interval '30 days', now() - interval '25 days', NULL, NULL, NULL);

INSERT INTO "LeagueMembers" ("LeagueId", "UserId", "IsActive") VALUES
  ('t1', 'm2', true),
  ('t1', 'm3', true);

INSERT INTO "LeagueBalanceStatuses" ("UserId", "LeagueId", "Balance", "CreditLimit", "Status", "NextMatchdayNumber", "NextKickoffAt", "RosterGaps", "UpdatedAt") VALUES
  ('m2', 't1', 2500000, 0, 'Green', 15, now() + interval '3 days', '{}', now() - interval '30 hours');

-- Token und Schlüssel sind erfunden; .invalid lässt sich nie erreichen.
INSERT INTO "AuthSessions" ("UserId", "TokenHash", "DeviceName", "Client", "CreatedAt", "LastUsedAt", "ExpiresAt") VALUES
  ('m2', md5('anna') || md5('app'), 'Android-App', 'App', now() - interval '40 days', now() - interval '3 hours', now() + interval '170 days'),
  ('m2', md5('anna') || md5('web'), 'Firefox unter Windows', 'Web', now() - interval '2 days', now() - interval '2 days', now() + interval '178 days'),
  ('m3', md5('chris') || md5('web'), 'Chrome unter Android', 'Web', now() - interval '20 days', now() - interval '6 days', now() + interval '170 days');
INSERT INTO "PushDevices" ("UserId", "Channel", "Endpoint", "P256dh", "Auth", "NewsScope", "MutedAlerts", "QuietHoursEnabled", "QuietFromHour", "QuietToHour", "CreatedAt", "LastSeenAt") VALUES
  ('u1', 'WebPush', 'https://push.invalid/owner', 'beispiel', 'beispiel', 'All', 256, false, 23, 7, now() - interval '50 days', now() - interval '1 hour'),
  ('m2', 'Fcm', 'beispiel-geraet-anna', '', '', 'Squad', 352, true, 23, 7, now() - interval '40 days', now() - interval '3 hours');

INSERT INTO "SellAlerts" ("UserId", "PlayerId", "Signal", "Reason", "CreatedAt", "Acknowledged") VALUES
  ('u1', 'p10', 'InjuryNews', 'Felix Libero ist angeschlagen, der Einsatz ist fraglich.', now() - interval '20 hours', false),
  ('u1', 'p2', 'MarketValueDrop', 'Der Marktwert fällt seit drei Tagen.', now() - interval '3 days', true);

INSERT INTO "PreparedBids" ("UserId", "LeagueId", "PlayerId", "Price", "Status", "Error", "CreatedAt", "SentAt") VALUES
  ('u1', 't1', 'p5', 6600000, 'Prepared', NULL, now() - interval '40 minutes', NULL);

INSERT INTO "SquadPlayerScores" ("UserId", "LeagueId", "PlayerId", "MomentumScore", "LineupScore", "FixtureScore", "OverallScore", "ScannedAt")
SELECT "ManagerId", "LeagueId", "PlayerId", 55, 70, 50, 59, now() - interval '1 hour'
FROM "SquadMemberships" WHERE "LeagueId" = 't1' AND "ManagerId" = 'u1';

-- Läufe des Workers. Lokal läuft er nicht: 90 Sekunden nach dem Einspielen zeigt die Seite deshalb,
-- dass er sich nicht mehr meldet.
INSERT INTO "ServiceHeartbeats" ("Service", "StartedAt", "LastSeenAt") VALUES ('Worker', now() - interval '2 days 4 hours', now());

INSERT INTO "JobStatuses" ("JobName", "Label", "Description", "Schedule", "LastStartedAt", "LastDurationMs", "LastOutcome", "LastMessage", "LastSucceededAt", "LastProblemAt", "LastProblem", "NextRunAt")
SELECT name, label, description, schedule, now() - ago, ms, outcome, message,
       CASE WHEN outcome = 'Succeeded' THEN now() - ago ELSE now() - ago - interval '1 day' END,
       now() - problem_ago, problem, now() + next_in
FROM (VALUES
  ('LiveMatchJob', 'Live-Spiele', 'Lädt Punkte, Ereignisse und Zwischenstände laufender Spiele.', 'alle 5 Sekunden', interval '3 seconds', 180, 'Succeeded', NULL, interval '5 hours', 'Live-Spiele: Punkte für Spiel lp-m1 (Team 4) konnten nicht geladen werden. (HTTP 503)', interval '2 seconds'),
  ('LiveMarketJob', 'Live-Transfermarkt', 'Meldet neue Angebote, Gebote und Transfers; nachts ohne Abruf.', 'jede Minute', interval '25 seconds', 640, 'Succeeded', 'Markt-Liste Bousching: 0 neu bewertet (-), 1 nicht mehr auf dem Markt, 2 aktualisiert.', interval '5 hours', 'Kickbase antwortet mit 429 - Pause bis 13:10 Uhr.', interval '35 seconds'),
  ('OwnSquadSyncJob', 'Eigener Kader und Kontostand', 'Hält Kader und Kontostand der Benutzer aktuell; Pause nachts und beim Marktwert-Update.', 'alle 2 Minuten', interval '70 seconds', 910, 'Succeeded', NULL, NULL, NULL, interval '50 seconds'),
  ('KickbaseHealthCheckJob', 'Kickbase-Login prüfen', 'Prüft für jedes Konto, ob die Anmeldung bei Kickbase noch funktioniert.', 'alle 15 Minuten', interval '8 minutes', 1240, 'Warning', 'Kickbase-Healthcheck: Anna konnte nicht geprüft werden. (HTTP 503)', interval '8 minutes', 'Kickbase-Healthcheck: Anna konnte nicht geprüft werden. (HTTP 503)', interval '7 minutes'),
  ('MatchPointsBackfillJob', 'Punkte älterer Spiele', 'Holt nach und nach fehlende Punkte vergangener Spiele nach.', 'alle 10 Minuten', interval '6 minutes', 85, 'Succeeded', NULL, NULL, NULL, interval '4 minutes'),
  ('LigaInsiderNewsJob', 'News von LigaInsider', 'Sucht neue Meldungen und offizielle Aufstellungen und verschickt sie als Push.', '6 bis 24 Uhr alle 5 Minuten', interval '3 minutes', 520, 'Succeeded', 'LigaInsider-News: 1 neue Meldung, 2 Geräte benachrichtigt.', NULL, NULL, interval '2 minutes'),
  ('LeagueAnalysisJob', 'Liga-Analyse', 'Lädt Transfers, Kontostände und Punkte aller Manager.', 'alle 30 Minuten', interval '18 minutes', 4300, 'Succeeded', 'Liga-Analyse: 2 Ligen aktualisiert.', NULL, NULL, interval '12 minutes'),
  ('BalanceGuardJob', 'Kontostand-Wächter', 'Prüft Kontostand und Kreditrahmen und warnt vor dem Anpfiff.', 'stündlich um halb', interval '33 minutes', 1100, 'Succeeded', NULL, NULL, NULL, interval '27 minutes'),
  ('LeagueSyncJob', 'Ligen abgleichen', 'Entdeckt neue Ligen der Benutzer und archiviert verlassene.', 'stündlich zur vollen Stunde', interval '48 minutes', 760, 'Succeeded', NULL, NULL, NULL, interval '12 minutes'),
  ('TransferMarketScanJob', 'Transfermarkt-Scan', 'Bewertet alle Spieler auf dem Transfermarkt und im eigenen Kader.', '8 bis 22 Uhr alle 2 Stunden, 22:30 Uhr', interval '1 hour 10 minutes', 18400, 'Succeeded', 'Transfermarkt-Scan Bousching: 24 Angebote bewertet.', NULL, NULL, interval '50 minutes'),
  ('LeagueSquadSyncJob', 'Kader der Mitspieler', 'Lädt die Kader der anderen Manager.', '22:55 Uhr, 7:50 bis 21:50 Uhr alle 2 Stunden', interval '1 hour 20 minutes', 6200, 'Succeeded', NULL, NULL, NULL, interval '40 minutes'),
  ('LigaInsiderScrapeJob', 'Aufstellungen von LigaInsider', 'Liest die voraussichtlichen Aufstellungen und warnt bei Änderungen im eigenen Kader.', '9, 13 und 18 Uhr', interval '3 hours', 41000, 'Failed', 'Abgebrochen: The request was canceled due to the configured HttpClient.Timeout of 100 seconds elapsing.', interval '3 hours', 'Abgebrochen: The request was canceled due to the configured HttpClient.Timeout of 100 seconds elapsing.', interval '2 hours'),
  ('MarketValueSnapshotJob', 'Marktwerte der eigenen Kader', 'Speichert die neuen Marktwerte, sobald Kickbase sie nach 22 Uhr berechnet hat.', '22:01 bis 22:45 Uhr jede Minute', interval '17 hours', 2300, 'Succeeded', NULL, NULL, NULL, interval '6 hours'),
  ('SellAlertJob', 'Verkaufs-Alarme', 'Meldet Spieler im eigenen Kader, deren Marktwert zu fallen droht.', '22:50 Uhr', interval '17 hours', 340, 'Succeeded', '1 neuer Verkaufs-Alarm.', NULL, NULL, interval '7 hours'),
  ('BundesligaMarketValueJob', 'Marktwerte aller Spieler', 'Lädt Stammdaten und Marktwerte aller Bundesliga-Spieler.', '23:05 Uhr', interval '17 hours', 9800, 'Succeeded', 'Bundesliga-Marktwerte: 18 Vereine, 496 Spieler.', NULL, NULL, interval '7 hours'),
  ('DailySummaryJob', 'Tageszusammenfassung', 'Schickt abends eine Übersicht als Push.', '23:15 Uhr', interval '16 hours', 450, 'Succeeded', NULL, NULL, NULL, interval '8 hours'),
  ('PlayerMatchdayIngestJob', 'Spieltagspunkte der Spieler', 'Ergänzt fehlende Spieltage in der Leistungsübersicht.', '23:20 Uhr', interval '16 hours', 27500, 'Succeeded', NULL, NULL, NULL, interval '8 hours'),
  ('BettingOddsJob', 'Wettquoten', 'Lädt die Quoten der nächsten Spiele; ohne Api-Schlüssel passiert nichts.', '9 und 17 Uhr', NULL, NULL, NULL, NULL, NULL, NULL, interval '1 hour'),
  ('SetPieceTakersJob', 'Standardschützen', 'Lädt, wer bei welchem Verein Elfmeter, Ecken und Freistöße schießt (LigaInsider).', 'einmal am Tag', interval '9 hours', 900, 'Succeeded', NULL, NULL, NULL, interval '15 hours'),
  ('CupMatchesJob', 'Pokal und Europapokal', 'Lädt die Termine der Bundesligisten in DFB-Pokal und Europapokal (OpenLigaDB).', 'einmal am Tag', interval '9 hours', 1400, 'Succeeded', NULL, NULL, NULL, interval '15 hours')
) job(name, label, description, schedule, ago, ms, outcome, message, problem_ago, problem, next_in);

-- Häufige Jobs stehen je Stunde und Ergebnis in einer Zeile, seltene mit jedem Lauf.
INSERT INTO "JobRuns" ("Id", "JobName", "Outcome", "StartedAt", "LastStartedAt", "RunCount", "DurationMs", "MaxDurationMs", "Message")
SELECT gen_random_uuid(), job.name, 'Succeeded', hour, hour + interval '1 hour' - job.every, (extract(epoch FROM interval '1 hour') / extract(epoch FROM job.every))::int,
       job.ms, job.ms * 3, NULL
FROM (VALUES ('LiveMatchJob', interval '5 seconds', 180), ('LiveMarketJob', interval '1 minute', 640), ('OwnSquadSyncJob', interval '2 minutes', 910),
             ('LigaInsiderNewsJob', interval '5 minutes', 520), ('MatchPointsBackfillJob', interval '10 minutes', 85)) job(name, every, ms),
     generate_series(date_trunc('hour', now()) - interval '2 days', date_trunc('hour', now()) - interval '1 hour', interval '1 hour') hour;
INSERT INTO "JobRuns" ("Id", "JobName", "Outcome", "StartedAt", "LastStartedAt", "RunCount", "DurationMs", "MaxDurationMs", "Message") VALUES
  (gen_random_uuid(), 'LiveMarketJob', 'Failed', now() - interval '5 hours 10 minutes', now() - interval '5 hours', 4, 310, 420, 'Kickbase antwortet mit 429 - Pause bis 13:10 Uhr.'),
  (gen_random_uuid(), 'LiveMatchJob', 'Warning', now() - interval '5 hours 10 minutes', now() - interval '5 hours', 37, 900, 2100, 'Live-Spiele: Punkte für Spiel lp-m1 (Team 4) konnten nicht geladen werden. (HTTP 503) … insgesamt 37 Warnungen');
INSERT INTO "JobRuns" ("Id", "JobName", "Outcome", "StartedAt", "LastStartedAt", "RunCount", "DurationMs", "MaxDurationMs", "Message")
SELECT gen_random_uuid(), status."JobName", CASE WHEN n = 0 THEN status."LastOutcome" ELSE 'Succeeded' END,
       status."LastStartedAt" - n * interval '1 day', status."LastStartedAt" - n * interval '1 day', 1,
       status."LastDurationMs" + n * 37, status."LastDurationMs" + n * 37, CASE WHEN n = 0 THEN status."LastMessage" END
FROM "JobStatuses" status, generate_series(0, 6) n
WHERE status."LastStartedAt" IS NOT NULL
  AND status."JobName" NOT IN ('LiveMatchJob', 'LiveMarketJob', 'OwnSquadSyncJob', 'LigaInsiderNewsJob', 'MatchPointsBackfillJob');

-- Aufrufe bei Kickbase: vor fünf Stunden eine Sperre, vor elf Stunden ein paar Fehler.
INSERT INTO "KickbaseCallStats" ("Source", "Hour", "Calls", "Failed", "Blocked", "LastSuccessAt", "LastFailedAt", "LastBlockedAt", "LastProblem")
SELECT 'Worker', hour, 180 + (extract(hour FROM hour)::int * 53) % 140, CASE ago WHEN 5 THEN 9 WHEN 11 THEN 23 ELSE 0 END, CASE ago WHEN 5 THEN 4 ELSE 0 END,
       least(hour + interval '59 minutes', now()), CASE WHEN ago IN (5, 11) THEN hour + interval '12 minutes' END, CASE ago WHEN 5 THEN hour + interval '15 minutes' END,
       CASE ago WHEN 5 THEN 'HTTP 429: GET /v4/leagues/t1/market' WHEN 11 THEN 'HTTP 503: GET /v4/leagues/t1/ranking' END
FROM generate_series(0, 47) ago, LATERAL (SELECT date_trunc('hour', now()) - ago * interval '1 hour' AS hour) h;
INSERT INTO "KickbaseCallStats" ("Source", "Hour", "Calls", "Failed", "Blocked", "LastSuccessAt")
SELECT 'Api', hour, 3 + extract(hour FROM hour)::int % 5, 0, 0, hour + interval '20 minutes'
FROM generate_series(date_trunc('hour', now()) - interval '9 hours', date_trunc('hour', now()) - interval '1 hour', interval '1 hour') hour;

-- Auslastung des Servers: 14 Tage, abends mehr los, heute 40 Minuten ohne Messung.
INSERT INTO "ServerSamples" ("Minute", "CpuPercent", "CpuPeakPercent", "MemoryUsedBytes", "MemoryTotalBytes", "SwapUsedBytes", "DiskUsedBytes", "DiskTotalBytes", "NetworkReceivedBytes", "NetworkSentBytes")
SELECT minute, cpu, least(100, cpu * 1.8 + random() * 25), (2100 + 180 * sin(n / 900.0) + 120 * evening) * 1048576, 3915::bigint * 1048576, 210 * 1048576,
       (16200 - n * 0.06) * 1048576, 38900::bigint * 1048576, (180 + 900 * evening * random() + 260 * random()) * 1024, (90 + 1500 * evening * random() + 140 * random()) * 1024
FROM generate_series(1, 14 * 24 * 60 - 1) n,
     LATERAL (SELECT date_trunc('minute', now()) - n * interval '1 minute' AS minute) m,
     LATERAL (SELECT CASE WHEN extract(hour FROM minute) BETWEEN 18 AND 22 THEN 1 ELSE 0.15 END AS evening) e,
     LATERAL (SELECT round((4 + 22 * evening * random() + 5 * random())::numeric, 1)::float8 AS cpu) c
WHERE n NOT BETWEEN 500 AND 540;

-- Prognosen der letzten drei Spieltage für den Prognose-Check (im Betrieb schreibt sie der
-- ForecastHistoryJob vor dem Anpfiff). Rund um den Schnitt des Spielers, die Chance in fünf Stufen.
INSERT INTO "MatchForecasts" ("MatchId", "PlayerId", "TeamId", "ExpectedPoints", "PointsIfLong", "Low", "High", "LongChance", "ShortChance", "ForecastAt")
SELECT f."MatchId", f."PlayerId", f."TeamId", round((f.points * f.chance)::numeric, 1), f.points, f.points - 45, f.points + 50, f.chance, (1 - f.chance) / 3, f."KickoffAt" - interval '30 minutes'
FROM (
  SELECT m."Id" AS "MatchId", p."Id" AS "PlayerId", p."TeamId", m."KickoffAt", p."AveragePoints" + (m."MatchdayNumber" * 11 + length(p."Name")) % 17 - 8 AS points,
         (ARRAY[0.93, 0.86, 0.7, 0.35, 0.08])[1 + (ascii(right(p."Id", 1)) + m."MatchdayNumber") % 5] AS chance
  FROM "LiveMatches" m
  JOIN "Players" p ON p."TeamId" IN (m."HomeTeamId", m."AwayTeamId") AND p."CompetitionId" = 1
  WHERE m."Status" = 'Finished' AND m."MatchdayNumber" >= 12
) f;
