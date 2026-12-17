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

### Phase 2 – Login (klein, Pflicht vor Phase 4)

Die Api hat heute keinen Login. Solange sie nur liest, ist das unschön; sobald die App bieten oder
verkaufen kann, könnte jeder mit der Adresse deine Spieler verkaufen.

- Ein App-Passwort aus der `.env` des Servers, danach ein langlebiges Cookie pro Gerät
- In der App: Login-Feld auf der Verbinden-Seite, das Passwort speichert das Handy sicher
  (Android-Keystore), damit man es nur einmal eingibt
- Alle `/api`-Routen außer Health verlangen den Login, auch für die Web-App

### Phase 3 – Spieler- und Manager-Detail (mittel)

- **Spieler** mit Unter-Tabs: Übersicht (Punkte, Ø, Startelf-Quote, Status, nächste Gegner mit
  Quoten, LigaInsider-Prognose, News), Leistung (Balken je Spieltag), Marktwert (Verlauf, Kaufpreis,
  Gewinn), Transfers
- **Manager:** zusätzlich Teamwert-Verlauf, Kontostand-Schätzung, Transfer-Historie

### Phase 4 – Markt und Kader mit Aktionen (groß)

- Kickbase-Schreibzugriff in der Api; jeden Endpunkt der Community-Doku
  (kevinskyba/kickbase-api-doc) einzeln prüfen, weil die Doku nicht offiziell ist
- **Markt:** bieten, Gebot ändern/zurückziehen, eigene Spieler anbieten, Angebote annehmen.
  Jede Aktion nur nach Bestätigung mit Spieler und Betrag, nie automatisch.
- **Vorbereitete Gebote:** mehrere mit Spieler und Betrag anlegen, Kontostand nach allen Geboten
  sehen, später einzeln oder gesammelt mit einem Tippen abschicken
- **Kader:** Spielfeld-Ansicht, Aufstellung tauschen und speichern, Vorschlag aus dem Optimierer
- Neue Pushes: Gebot überboten, Angebot auf meinen Spieler, Transfer in meiner Liga

### Phase 5 – Live, Dreamteam, Verkaufs-Simulator (mittel)

- Live: Gesamtpunkte während der Spiele hochrechnen, Detail je Manager
- Dreamteam: Formation, Spieler aus der ganzen Bundesliga, Gesamtpreis und erwartete Punkte
- Verkaufs-Simulator wie in der Web-App

## Entscheidungen (17.12.2026)

1. **Plattform:** native Android-App mit Ionic + Angular + Capacitor, die Web-App bleibt unverändert.
2. **Tab-Leiste:** oben.
3. **Push:** Firebase gleich in der ersten Version.
4. **Login:** ein Passwort, das das Handy speichert.
5. **Bieten:** manuell mit Bestätigung, dazu vorbereitete Gebote zum späteren Abschicken.
