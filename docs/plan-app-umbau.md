# Plan: Kickbase Assistant als Android-App

Stand: 17.12.2026 · Grundlage: Code auf `master` nach PR #1 (App & Push)

## Ziel

Eine eigene Android-App fürs Handy (Ionic + Angular + Capacitor, Ordner `mobile/`), die sich wie
eine Manager-App bedient: oben eine Tab-Leiste mit den Bereichen, jeder Spieler und jeder Manager
antippbar, später auch Gebote, Verkäufe und Aufstellung direkt aus der App. Push kommt über
Firebase Cloud Messaging. Die Web-App (`frontend/`) bleibt, wie sie ist.

Optik: Aufbau wie in Manager-Apps üblich (Listenzeilen mit Preis und Unterzeile, Tabs oben), aber
eigene Farben, Icons und Logos. Kickbase-Logos und -Grafiken bauen wir nicht nach.

## Aufbau

- **App:** `mobile/`, Ionic 9 / Angular 22 / Capacitor 9, Paket `de.lukasegner.kickbaseassistant`
- **Server:** dieselbe Api wie die Web-App. Die Adresse (mit dem versteckten Pfad) gibt man beim
  ersten Start ein; sie wird nur auf dem Handy gespeichert, nie im öffentlichen Repo.
- **Anfragen:** über CapacitorHttp (nativer HTTP-Stack), daher braucht der Server kein CORS.
- **Push:** Firebase Cloud Messaging. Das Backend kennt pro Gerät einen Kanal (`WebPush` oder
  `Fcm`); `PushDispatcher` schickt an beide. Alarm-Arten und Ruhezeit gelten für beide gleich.
  Android-Kanäle: `alerts` (mit Ton) und `quiet` (Ruhezeit, ohne Ton).
- **Geheim, nie ins Repo:** `mobile/android/app/google-services.json`, der Firebase-Dienstkonto-
  Schlüssel für den Server (`Firebase__CredentialsPath` bzw. `Firebase__CredentialsJson`),
  Signier-Schlüssel (`*.jks`).

## Phasen

Jede Phase endet mit einem eigenen PR, Tests grün und einem Blick aufs Handy.

### Phase 1 – App-Gerüst, Lese-Tabs, Push ✅ gebaut

- Verbinden-Seite mit Serveradresse
- Tab-Leiste oben (seitlich scrollbar), Liga-Auswahl in der Kopfzeile
- Tabs: **News** (LigaInsider, Alle/Mein Kader) · **Liga** (Käufe und Verkäufe nach Tagen) ·
  **Markt** (Suche, Positionsfilter, Sortierung) · **Kader** (Kaderwert, MW heute, Bilanz rot/grün,
  sortierbar) · **Live** (Spieltagspunkte und Gesamtpunkte, lädt alle 30 s neu) · **Tabelle**
  (Gesamtpunkte, Teamwert, MW-Änderung; Manager antippen zeigt seinen Kader) · **Spieltag**
  (Spiele, vor/zurück blättern) · **Mehr** (Benachrichtigungen, Ruhezeit, Server)
- Backend: Alarm-Arten und Ruhezeit je Gerät (Migration `PushAlertKindsAndQuietHours`),
  FCM-Versand (`FcmPushService`, Migration `AddPushChannel`)

### Phase 2 – Login ✅ gebaut

- Anmeldung mit dem Kickbase-Konto, jedes Kickbase-Konto kann mitmachen; jeder sieht nur seine
  Ligen und Daten (Migration `MultiUserKickbaseLogin`: Tabellen `Users`, `LeagueMembers`,
  `AuthSessions`, `UserId` an allen persönlichen Tabellen, bisherige Daten gehen an den bisherigen
  Besitzer)
- Kickbase-Passwörter AES-verschlüsselt auf dem Server (`Accounts__EncryptionKey`), der Worker
  meldet sich je Konto selbst neu an; Jobs laufen je Konto bzw. je Liga über ein Mitglied
- Neue Konten warten auf Freigabe durch den Admin (das bisherige Konto wird Admin)
- Jede Anmeldung ist eine eigene Sitzung, 180 Tage gültig und bei Benutzung verlängert; einzelne
  Geräte lassen sich abmelden
- Web-App: Login-Seite, HttpOnly-Cookie (SameSite=Strict), Abmelden, Geräteliste und Konten-Freigabe
  unter „App & Push“
- Android-App: Login auf der Verbinden-Seite, Token und auf Wunsch E-Mail + Passwort verschlüsselt
  im Android-Keystore; läuft die Sitzung ab, meldet sich die App damit selbst an. Konten-Freigabe
  unter „Mehr“
- Live-Hub schickt Markt- und Kader-Updates nur an Mitglieder der Liga
- Alle Api-Routen und der Live-Hub verlangen den Login, außer `/api/health` und
  `/api/auth/status|login|logout`; der Worker kommt am Live-Hub weiter mit dem PublishKey rein
- Höchstens 5 Login-Versuche pro Minute und Adresse

### Phase 3 – Spieler- und Manager-Detail ✅ gebaut

- Spieler und Manager lassen sich aus Kader, Markt, Liga, Live, Tabelle und den Detailseiten selbst
  antippen; die Seite öffnet sich im aktuellen Tab (`<tab>/spieler/:id`, `<tab>/manager/:id`)
- **Spieler** mit Unter-Tabs: Übersicht (Status, Startelf-Quote, Median, LigaInsider, MW-Prognose,
  Angebot auf dem Markt, nächstes Spiel mit Quoten, nächste Gegner, News), Leistung (Balken je
  Spieltag), Marktwert (Verlauf über 3 Monate mit Kaufpreis-Linie, Gewinn), Transfers in der Liga
- **Manager:** Teamwert, Kontostand (beim eigenen Konto exakt, sonst geschätzt), Punkte und Platz;
  Unter-Tabs Kader, Teamwert-Verlauf, Punkte je Spieltag, Transfers mit Bilanz und Ø Aufpreis
- Api: `GET api/leagues/{leagueId}/players/{playerId}/details` und
  `GET api/leagues/{leagueId}/managers/{managerId}/details`
- Der Marktwert-Verlauf kommt für jeden Spieler direkt von Kickbase (92 Tage, zwischengespeichert
  bis zum Marktwert-Update gegen 22 Uhr, höchstens sechs Stunden), weil der Server täglich nur die
  Kader der App-Benutzer speichert. Den Teamwert-Verlauf rechnet `TeamValueHistoryCalculator` aus
  dem heutigen Kader und den Transfers zurück; Kickbase selbst liefert keinen.

### Phase 4 – Markt und Kader mit Aktionen ✅ gebaut (Schreibzugriffe noch nicht live geprüft)

- Kickbase-Schreibzugriff in der Api; jeden Endpunkt der Community-Doku
  (kevinskyba/kickbase-api-doc) einzeln prüfen, weil die Doku nicht offiziell ist
- **Markt:** bieten, Gebot ändern/zurückziehen, eigene Spieler anbieten, Angebote annehmen.
  Jede Aktion nur nach Bestätigung mit Spieler und Betrag, nie automatisch.
- **Vorbereitete Gebote:** mehrere mit Spieler und Betrag anlegen, Kontostand nach allen Geboten
  sehen, später einzeln oder gesammelt mit einem Tippen abschicken
- **Kader:** Spielfeld-Ansicht, Aufstellung tauschen und speichern, Vorschlag aus dem Optimierer
- **Neue Pushes** (aus LiveMarketJob, ohne zusätzliche Kickbase-Aufrufe, je Gerät abschaltbar; nur nach
  einem neuen Transfer lädt er vorher Kader und Transfers der Beteiligten nach):
  - *Gebot auf meinen Spieler* (`OfferReceived`): neues Gebot eines Managers auf einen eigenen
    Spieler auf dem Markt, mit Betrag und Marktwert
  - *Ergebnis meines Gebots* (`TransferResult`): Listung mit eigenem Gebot ist zu Ende →
    „Transfer geschafft“ oder „Kein Zuschlag“, entschieden über den Transfer im Activity-Feed,
    sonst über den Kader. Selbst zurückgezogene Gebote lösen nichts aus. „Überboten“ gibt es
    nicht: Gebote sind verdeckt, man sieht erst am Ende, wer den Spieler bekommt.
  - *Transfers in der Liga* (`LeagueTransfer`): Käufe und Verkäufe der anderen Manager, ein Push
    je Lauf mit allen neuen Transfers; standardmäßig aus, in der Android-App einschaltbar
  - Nach einem Neustart des Workers merkt sich der erste Lauf nur den Stand und pusht nichts

### Phase 5 – Live, Dreamteam, Verkaufs-Simulator ✅ gebaut

- Live: Gesamtpunkte während der Spiele hochrechnen, Detail je Manager
- Dreamteam: Formation, Spieler aus der ganzen Bundesliga, Gesamtpreis und erwartete Punkte
- Verkaufs-Simulator wie in der Web-App

## Entscheidungen (17.12.2026)

1. **Plattform:** native Android-App mit Ionic + Angular + Capacitor, die Web-App bleibt unverändert.
2. **Tab-Leiste:** oben.
3. **Push:** Firebase gleich in der ersten Version.
4. **Login:** ein Passwort, das das Handy speichert.
5. **Bieten:** manuell mit Bestätigung, dazu vorbereitete Gebote zum späteren Abschicken.
