# Kickbase Assistant – Hinweise für Claude

Persönliches Kickbase-Werkzeug mit mehreren Benutzern. Sprache mit dem Benutzer, in der App, in
Commits und Doku: **Deutsch**.

- `backend/` – .NET 10: Domain, Infrastructure (EF Core, Postgres, Kickbase-Client), Api, Worker
  (Quartz-Jobs), Tests in `backend/tests`.
- `frontend/` – Web-App, Angular 22 (PWA mit Web-Push).
- `mobile/` – Android-App, Ionic + Angular + Capacitor, Push über Firebase (FCM).
- `docs/plan-app-umbau.md` – Phasenplan der Android-App.

## Regeln

- **Das Repo ist öffentlich.** Nie committen oder ausgeben: VAPID-/Firebase-Schlüssel,
  `google-services.json`, Keystores, `.env`, `deploy/deploy.local.env`, Server-Adresse, den
  versteckten Pfad der Web-App, `Accounts__EncryptionKey` oder Inhalte der Server-Env-Dateien.
  Der Dev-Schlüssel in `appsettings.Development.json` ist absichtlich öffentlich und nur lokal.
- Keine echten Passwörter eintippen. Lokal nur die Testkonten aus `tools/dev/fake_kickbase.py`.
- Smart App Control unter Windows nicht abschalten – stattdessen in WSL bauen (siehe unten).
- Nicht committete Änderungen des Benutzers nicht anfassen oder mitcommitten; vor einem Commit
  `git status` prüfen und nur eigene Dateien stagen. `.claude/` gehört nicht ins Repo.
- Commit, Push, PR und Deploy nur, wenn der Benutzer es sagt. Mergen macht der Benutzer.
- Kickbase-API sparsam nutzen (inoffiziell, zu viele Requests gefährden das Konto); kein
  automatisches Bieten oder Aufstellen.

## Bauen und Testen

Unter Windows blockt Smart App Control selbst gebaute .NET-DLLs. Deshalb laufen Backend, lokale
Testumgebung, APK und Deploy in **WSL Ubuntu** über die Skripte in `tools/` und `deploy/`. Liegt
das Repo unter `/mnt/c/...`, bauen sie automatisch in einer Linux-Kopie
(`~/.cache/kickbase-assistant`); liegt es in Linux, direkt im Repo.

Aufruf aus einer Windows-Sitzung (Git Bash):

```bash
MSYS_NO_PATHCONV=1 wsl.exe -d Ubuntu -u root -- bash -c 'cd /mnt/c/<Pfad zum Repo> && tools/backend.sh test' 2>&1 | tr -d '\0'
```

`-u root`, weil Android-SDK, SSH-Zugang und Postgres-Rechte unter root eingerichtet sind. In einer
Sitzung, die schon in WSL läuft, einfach `tools/backend.sh test`.

| Zweck | Befehl |
|---|---|
| Backend bauen / testen | `tools/backend.sh build` / `tools/backend.sh test` |
| Migration anlegen | `tools/backend.sh migration <Name>` – danach die Migration lesen |
| Web-App bauen | `cd frontend && npx ng build` (läuft auch unter Windows) |
| Android-App (Web-Teil) | `cd mobile && npm run build` |
| APK (Debug / signiert) | `tools/android/build-apk.sh [--release] [--copy-to /mnt/c/Users/<name>/Downloads]` – Release-Schlüssel liegt außerhalb des Repos (`~/.config/kickbase-assistant/`, als root), nie neu erzeugen |
| Lokale Testumgebung | `tools/dev/run-local.sh [--reset]` |
| Deploy | `deploy/deploy.sh` (siehe unten) |

Die Api-Tests (`KickbaseAssistant.Api.Tests`) laufen gegen eine eigene, frisch angelegte Datenbank;
`tools/backend.sh test` richtet dafür in Postgres das Konto `kbtest` ein. Ohne Postgres werden sie
übersprungen (`Skipped`).

Git Bash unter Windows schreibt Argumente wie `/pfad/` in Windows-Pfade um –
`MSYS_NO_PATHCONV=1` davor setzen. `gh` läuft unter Windows über PowerShell.

### Lokale Testumgebung

`tools/dev/run-local.sh` startet Postgres (DB `kb_dev`), spielt Migrationen und erfundene
Beispieldaten ein (`tools/dev/sample-data.sql`), startet ein nachgebautes Kickbase auf Port 5199
und die Api auf **http://localhost:5181**.

- Login `owner@test.local` / `richtig` → Admin, Ligen „Bousching“ (t1, mit Daten) und
  „Testliga Büro“ (t2). `neu@test.local` / `richtig` → wartet auf Freigabe. Anna, Chris und Dana sind
  nur Beispielkonten für den Admin-Bereich (Daten fehlen, Passwort abgelehnt, gesperrt), ohne Login.
- Web-App: `cd frontend && npm start` (4200). Android-App im Browser:
  `cd mobile && npm start -- --port 4300`, Serveradresse `http://localhost:5181`, Handy-Ansicht.
  Beide sind in `.claude/launch.json` als Preview „frontend“ und „mobile“ eingetragen.
- Ohne Browser reicht oft curl: `POST /api/auth/login` mit
  `{"email","password","client":"app","deviceName"}` liefert `token` für `Authorization: Bearer`.
- Der Worker läuft lokal nicht; Daten kommen aus `sample-data.sql`. Neue Tabellen dort ergänzen,
  wenn eine Seite sie braucht. Unter „Läufe“ steht deshalb nach 90 Sekunden „meldet sich nicht“.

## Deploy

`deploy/deploy.sh` macht alles in einem Lauf: Backend-Tests → Publish von Api und Worker →
SQL-Skript für neue Migrationen (ab dem Stand auf dem Server) → Web-App mit dem richtigen
Basis-Pfad → Upload → auf dem Server (`deploy/server.sh apply`): Sicherung von Programm, Web-App,
Konfiguration und Datenbank nach `/opt/kickbaseassistant-backup-<Zeit>`, Dienste stoppen,
migrieren, ersetzen, fehlende Konfiguration ergänzen, starten, Log prüfen → HTTP-Check.

- Braucht `deploy/deploy.local.env` (gitignored; Vorlage `deploy.local.env.example`) und
  SSH-Zugang als root ohne Passwortabfrage. Ohne eigenen Schlüssel in WSL nimmt das Skript
  Windows' `ssh.exe`.
- `--build-only` baut nur, `--skip-tests` lässt die Tests aus.
- Der versteckte Pfad erscheint in der Ausgabe als `<pfad>`; nie ausgeschrieben wiedergeben.
- Nicht committete Änderungen werden mit ausgerollt – das Skript weist darauf hin.
- Server: Dienste `kickbaseassistant-api` (127.0.0.1:5011, hinter Apache) und
  `kickbaseassistant-worker`, Programm unter `/opt/kickbaseassistant`, Konfiguration in
  `/etc/kickbaseassistant/*.env` (Modus 600).
- Tägliche Sicherung der Datenbank: `deploy/backup-database.sh`, vom Deploy als systemd-Timer
  `kickbaseassistant-backup` eingerichtet (2:30 Uhr UTC, 14 Stück in `/var/backups/kickbaseassistant`).
  `deploy/fetch-backup.sh <Ordner>` holt die neueste auf den eigenen Rechner, in einen Ordner außerhalb des
  Repos.
- Zurückrollen: Dienste stoppen, `api`/`worker` aus der Sicherung zurückkopieren, bei
  Migrationen `pg_restore --clean -d <db> database.dump`, `frontend.tgz` ins Web-Verzeichnis
  entpacken, Dienste starten.

## Fachliches

- Mehrere Benutzer: Anmeldung mit dem eigenen Kickbase-Konto. `AppUser` (Status Pending /
  Approved, erster Benutzer wird Admin), Kickbase-Passwort verschlüsselt (`CredentialProtector`,
  `Accounts:EncryptionKey`). Ligen gehören über `LeagueMember` zu Benutzern; `LeagueAccessFilter`
  gibt 404 für fremde Ligen. Kickbase-Aufrufe für einen Benutzer laufen in
  `KickbaseAccountContext.Use(userId)`.
- `Kickbase:OnlyLeagueId` (Worker) gilt nur für Admin-Konten.
- Die Api spricht nur für die Detailseiten (Marktwertverlauf, Leistung) live mit Kickbase,
  gecacht und mit Rückfall auf die DB; alles andere holt der Worker.
- Spieltagspunkte (`PlayerMatchdayPerformances`, `MatchdayPointsSyncService`): Kickbase liefert immer die
  ganze Saison, künftige Spieltage mit 0 – Quoten deshalb nur über beendete Spiele rechnen. Ob etwas
  fehlt, zeigt die Spielansicht (`PlayersWithPoints()`): Punkte dort, aber 0 Minuten hier. Laufende
  Saison ist überall `PlayerMatchdayPerformance.CurrentSeasonId`. Nachts kommen alle Spieler aus Kadern
  und Markt, frühere und jeder mit Einsatz in dieser Saison dazu, nach Abpfiff nur die mit leerem Spieltag.
- Kickbase nennt meist nur den Nachnamen. Teilen sich zwei Spieler eines Vereins den Namen, entscheidet
  `Player.FirstName`; er kommt vom Transfermarkt oder einzeln nachgeladen (`PlayerFirstNameService`).
- War der Worker zu einer Laufzeit aus, holt er den Lauf nach dem Start nach (`MissedRuns`). Ob ein Job das
  darf, steht an seinem `[JobInfo(…, MissedRun = …)]`; Jobs, die unter dem heutigen Datum schreiben, nur am
  selben Tag (UTC).
- Punkte-Prognose: eine Rechnung für alle Seiten (`PointsForecastService` holt die Daten,
  `PointsForecastCalculator` rechnet). Die Gewichte sind an den Spieltagen 4–14 der Saison 2026/27 gemessen –
  nicht nach Gefühl ändern. Wettquoten zählen nur von vor dem Anpfiff. Die Markt-Empfehlung
  (`MarketPlayerScorer`) rechnet bewusst eigenständig, die Prognose steht im Markt nur daneben.
- Prognose-Check: `ForecastHistoryJob` speichert die Prognosen vor dem Anpfiff (`MatchForecasts`), danach nie
  mehr. `ForecastReviewService` vergleicht sie mit den echten Punkten.
- Jedes Jahr zum Saisonstart anpassen: `LigaInsiderClient.SetPiecesPath` (Übersicht der Standardschützen, sonst
  warnt der `SetPieceTakersJob`), `OpenLigaTeamMap` und `LigaInsiderTeamMap`.
- Admin-Bereich (`frontend/src/app/pages/admin`, Api `api/admin/*`, immer mit `AdminPolicy`): liest nur
  aus der eigenen Datenbank und `/proc`, löst keine Kickbase-Aufrufe aus und ändert außer
  Freigeben/Sperren nichts. Läufe hält der Worker zentral fest (`RecordingJobFactory`); ein neuer Job
  braucht `[JobInfo("Name", "Beschreibung")]` und den Zeitplan in Worten am Trigger (`WithDescription`).
- Datenbank-Seite: eigene Postgres-Rolle (`ConnectionStrings:ReadOnly`) aus
  `Infrastructure/Database/readonly-role.sql`, die das Deploy nach jeder Migration auffrischt. Eine neue
  Spalte mit einem Geheimnis muss zum Namensmuster dort und in `ReadOnlyDatabase` passen; die Liste der
  gesperrten Spalten steht in `AdminDatabaseTests`.
- Android-App: Detailseiten `/tabs/<tab>/spieler/:id` und `/tabs/<tab>/manager/:id`; Links
  über `detailLinks()` aus `mobile/src/app/core/links.ts`.

## Stil

- Zeilenenden LF (`.gitattributes`); nur `.bat`/`.cmd`/`.ps1` CRLF.
- Commit-Nachrichten auf Deutsch, Betreff beschreibt die Wirkung für den Benutzer.
