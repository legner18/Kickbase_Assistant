# Kickbase Assistant

Persönliches Tool-Set rund um Kickbase: Marktwert-Tracker, Aufstellungs-Wächter (LigaInsider),
Verkaufs-Alarm, Live-Punkte, Transfermarkt-Scanner und Liga-Analyse. Nutzt die inoffizielle,
community-dokumentierte Kickbase API v4 ([kevinskyba/kickbase-api-doc](https://github.com/kevinskyba/kickbase-api-doc)).

**Nur für den privaten Gebrauch.** Die Kickbase-API ist nicht offiziell, kann sich jederzeit
ändern, und zu viele/zu häufige Requests können den Account gefährden. Automatisches Bieten
oder Aufstellen ist bewusst nicht implementiert. LigaInsider-Daten (sobald Phase 4 dazu kommt)
dürfen nicht öffentlich angezeigt werden — die Seite gehört hinter einen Login.

## Architektur

```
backend/
  src/
    KickbaseAssistant.Domain          Entities (Player, MarketValueSnapshot, LineupPrediction, SellAlert, League)
    KickbaseAssistant.Infrastructure  EF Core (Postgres) + Kickbase-HTTP-Client (Login, Token-Refresh)
    KickbaseAssistant.Api             REST-API fürs Frontend, liest nur aus der DB, spricht nie direkt mit Kickbase
    KickbaseAssistant.Worker          Quartz.NET-Jobs, einziger Dienst mit Kickbase-Zugangsdaten
docker-compose.yml                    Postgres + Api + Worker
```

Das Frontend (später Angular) spricht ausschließlich mit der Api. Kickbase-Login und Token
bleiben serverseitig im Worker.

## Setup (lokal, ohne Docker)

1. Postgres lokal bereitstellen (oder `docker compose up postgres`).
2. ConnectionString per User Secrets setzen (niemals in appsettings.json committen). Das
   Kickbase-Konto meldest du einfach in der Web-App an; optional übernimmt der Worker es aus
   `Kickbase:Email`/`Kickbase:Password` beim Start:
   ```
   cd backend/src/KickbaseAssistant.Worker
   dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Port=5432;Database=kickbase_assistant;Username=kickbase;Password=..."
   ```
   Für die Api ebenso:
   ```
   cd backend/src/KickbaseAssistant.Api
   dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Port=5432;Database=kickbase_assistant;Username=kickbase;Password=..."
   ```
3. Datenbank migrieren:
   ```
   cd backend
   dotnet ef database update --project src/KickbaseAssistant.Infrastructure --startup-project src/KickbaseAssistant.Api
   ```
4. Starten:
   ```
   dotnet run --project src/KickbaseAssistant.Api      # Swagger unter /swagger
   dotnet run --project src/KickbaseAssistant.Worker    # läuft den KickbaseHealthCheckJob alle 15 Min
   ```

## Login

Web-App und Android-App melden sich mit dem **Kickbase-Konto** an (E-Mail + Passwort wie in der
Kickbase-App). Jeder sieht nur seine eigenen Ligen, Kader, Markierungen und Alarme.

- Die Api prüft die Zugangsdaten bei Kickbase und speichert das Passwort AES-256-GCM-verschlüsselt
  (Tabelle `Users`), weil Kickbase-Tokens nach 7 Tagen ablaufen und der Worker sich dann je Konto
  neu anmelden muss. Lehnt Kickbase ein gespeichertes Passwort ab, pausiert das Konto bis zur
  nächsten Anmeldung in der App.
- Den Schlüssel bei **Api und Worker** als `Accounts__EncryptionKey` setzen (32 Byte, Base64,
  `openssl rand -base64 32`; Docker Compose: `ACCOUNTS_ENCRYPTION_KEY`). Nie ändern, sonst müssen
  sich alle neu anmelden. Lokal gilt der öffentliche Entwicklungsschlüssel aus
  `appsettings.Development.json`.
- Freigabe: Das erste Konto wird Admin (bei bestehenden Daten nur das Konto, dem sie gehören).
  Alle weiteren warten, bis ein Admin sie freigibt (Web-App „Admin“, Android-App „Mehr“).
- Stehen `Kickbase__Email`/`Kickbase__Password` noch beim Worker, übernimmt er dieses Konto beim
  Start einmal wie eine Anmeldung in der App; danach können die Werte weg.
- Optional: `Auth__CookiePath` auf den Pfad setzen, unter dem die Web-App läuft, damit andere Seiten
  derselben Domain das Login-Cookie nicht bekommen.

## Admin-Bereich

Admins haben in der Web-App den Punkt „Admin“: **Benutzer** (freigeben, sperren, Geräte, Zustand des
Kickbase-Logins), **Daten** (was zu wem da ist, was fehlt oder veraltet ist), **Läufe** (Worker-Jobs und
Aufrufe bei Kickbase), **Server** (Auslastung und Dienste) und **Datenbank** (Tabellen ansehen, eigene
SELECT-Abfragen). Außer beim Freigeben und Sperren wird dort nur gelesen, und nichts davon ruft Kickbase auf.

Die Seite „Datenbank“ braucht bei der **Api** einen zweiten Zugang, `ConnectionStrings__ReadOnly`: eine
eigene Postgres-Rolle, die nur lesen darf und an Passwörter, Tokens und Push-Schlüssel nicht herankommt.
`deploy/deploy.sh` und `tools/dev/run-local.sh` richten sie ein. Von Hand geht es als Superuser, nach jeder
Migration erneut, damit auch neue Tabellen lesbar sind:

```
psql -d kickbase_assistant <<'SQL'
SELECT set_config('kb.readonly_role', 'kickbase_readonly', false);
\i backend/src/KickbaseAssistant.Infrastructure/Database/readonly-role.sql
ALTER ROLE kickbase_readonly PASSWORD '...';
SQL
```

Fehlt der Zugang oder darf er mehr als lesen, bleibt nur diese eine Seite aus.

## Setup (Docker Compose)

1. `.env` aus `.env.example` anlegen und ausfüllen (DB-Passwort, `ACCOUNTS_ENCRYPTION_KEY`).
2. `docker compose up --build`.
3. Api erreichbar unter `http://localhost:5080`.

## Handy-App und Push

Das Frontend ist eine installierbare Web-App (PWA). Der Worker holt alle 5 Minuten die
LigaInsider-Übersicht (`LigaInsiderNewsJob`) und schickt neue News sowie alle Kickbase-Alarme per
Web-Push an die eingerichteten Geräte.

1. Schlüsselpaar einmalig erzeugen: `npx web-push generate-vapid-keys`
2. Denselben Satz bei **Api und Worker** setzen (Umgebungsvariablen oder User Secrets):
   `WebPush__PublicKey`, `WebPush__PrivateKey`, `WebPush__Subject` (z. B. `mailto:du@example.com`).
   Mit Docker Compose reichen die `WEB_PUSH_*`-Werte in der `.env`.
3. Datenbank migrieren (siehe oben), Api, Worker und Frontend neu ausliefern.
4. Seite am Handy öffnen, unter „App & Push“ installieren und Benachrichtigungen einschalten.

Für die **Android-App** (`mobile/`, siehe [mobile/README.md](mobile/README.md)) kommt Push über
Firebase Cloud Messaging: den Dienstkonto-Schlüssel aus der Firebase-Konsole bei Api und Worker als
`Firebase__CredentialsJson` (Inhalt) oder `Firebase__CredentialsPath` (Datei) setzen, mit Docker
Compose über `FIREBASE_CREDENTIALS_JSON` in der `.env`. Alarm-Arten und Ruhezeit gelten für beide
Wege gleich.

Web-Push braucht HTTPS und den Produktions-Build, mit `ng serve` ist der Service Worker aus. Beim
allerersten Lauf füllt der News-Job nur die Datenbank, Pushes kommen ab der nächsten neuen News.

## Stand / offene Punkte

Dies ist das **Grundgerüst (Phase 1)**: Solution-Struktur, DB-Schema, Kickbase-Login mit
Token-Refresh, ein Healthcheck-Job als Vorlage, Api mit Health-/Players-Endpoint und
SignalR-Hub-Platzhalter für Live-Punkte.

Die genauen JSON-Feldnamen der Kickbase-Antworten sind in der Community-Spec nur grob
paraphrasiert (kein `components.schemas`-Abschnitt vorhanden) und daher **nicht verifiziert**.
`KickbaseApiClient` gibt deshalb aktuell rohes `JsonElement` zurück. Bevor Phase 2
(Marktwert-Tracker) startet: einmal mit echten Zugangsdaten gegen den `KickbaseHealthCheckJob`
laufen lassen, die echten Feldnamen aus den Logs/einer echten Antwort ablesen und daraus
typisierte DTOs bauen.

Geplante Phasen (siehe Projektverlauf):
2. Marktwert-Tracker · 3. Deployment · 4. LigaInsider + Aufstellungs-Wächter ·
5. Verkaufs-Alarm · 6. Live-Punkte (SignalR) · 7. Transfermarkt-Scanner ·
8. Liga-Analyse (inkl. Gebotsverhalten-Analyse) · 9. Punkteprognose + Aufstellungs-Optimierer
