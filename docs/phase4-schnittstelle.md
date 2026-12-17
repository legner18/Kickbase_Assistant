# Phase 4 – Schnittstelle zwischen Api und Android-App

Stand 17.12.2026. Die TypeScript-Typen stehen in `mobile/src/app/core/models.ts` (Abschnitt
„Phase 4“), die Aufrufe in `mobile/src/app/core/api.service.ts`. Alle Routen liegen unter
`api/leagues/{leagueId}/…`, verlangen den Login und gelten nur für aktive Mitglieder der Liga
(`LeagueMember.IsActive`, sonst 404). Antworten in camelCase. Fehler: 400/409/502 mit
`{ "error": "<deutscher Text für die App>" }`.

Jede schreibende Aktion löst die App erst nach einer Bestätigung mit Spieler und Betrag aus. Die
Api schreibt nie von selbst (kein Job verschickt Gebote).

## Transfermarkt

| Methode | Route | Body | Antwort |
|---|---|---|---|
| GET | `market/{playerId}/state` | – | `MarketPlayerState` |
| POST | `market/{playerId}/offer` | `{ price }` | `MarketPlayerState` |
| DELETE | `market/{playerId}/offer` | – | `MarketPlayerState` |
| POST | `market/{playerId}/listing` | `{ price }` | `MarketPlayerState` |
| DELETE | `market/{playerId}/listing` | – | `MarketPlayerState` |
| POST | `market/{playerId}/offers/{offerId}/accept` | – | `MarketPlayerState` |
| POST | `market/{playerId}/offers/{offerId}/decline` | – | `MarketPlayerState` |

`MarketPlayerState` wird jedes Mal frisch von Kickbase gelesen (`GET /v4/leagues/{l}/market` und
`GET /v4/leagues/{l}/me/budget`), auch nach einer Aktion – die Antworten der Schreib-Endpunkte sind
nicht dokumentiert. Steht der Spieler nicht auf dem Markt: `listed: false`, `askingPrice`/
`expiresAt` null, `myOffer` null, `incomingOffers` leer; Name und Marktwert dann aus der DB.

Prüfungen vor dem Schreiben:
- Gebot: Spieler steht auf dem Markt, gehört nicht mir, `price` > 0. Ein Gebot, das den Kontostand
  nach allen offenen Geboten unter die 33-%-Grenze drückt, wird mit 409 abgelehnt.
- Gebot ändern = vorhandenes eigenes Gebot zurückziehen, dann neu bieten (einen Ändern-Endpunkt
  gibt es nicht).
- Anbieten: Spieler ist in meinem Kader (SquadMemberships des Benutzers), `price` > 0.
- Annehmen/Ablehnen: `offerId` gehört zu einem Gebot auf meinen angebotenen Spieler.

`BudgetInfo`: `balance` und `teamValue` live, `floor = −CreditLimit` aus
`BalanceGuardCalculator.CreditLimit(teamValue, balance)`, `openOffersTotal` = Summe meiner `uop` auf
dem Markt, `balanceAfterOffers = balance − openOffersTotal`.

## Vorbereitete Gebote

Werden in der DB gespeichert (Tabelle `PreparedBids`: Id, UserId, LeagueId, PlayerId, Price,
Status Prepared/Sent/Failed, Error, CreatedAt, SentAt; eindeutig je Benutzer, Liga und Spieler).

| Methode | Route | Body | Antwort |
|---|---|---|---|
| GET | `prepared-bids` | – | `PreparedBids` |
| POST | `prepared-bids` | `{ playerId, price }` | `PreparedBids` (legt an oder ersetzt den Preis) |
| PUT | `prepared-bids/{id}` | `{ price }` | `PreparedBids` (setzt Status wieder auf Prepared) |
| DELETE | `prepared-bids/{id}` | – | `PreparedBids` |
| POST | `prepared-bids/send` | `{ ids: number[] \| null }` | `{ results: PreparedBidSendResult[], bids: PreparedBids }` |

`send` schickt nacheinander mit ≥ 0,3 s Abstand, je Gebot wie `POST market/{playerId}/offer`
(gleiche Prüfungen). Erfolg → Status Sent, sonst Failed mit Fehlertext; die übrigen laufen weiter.
`listed`, `expiresAt`, `marketValue` kommen aus dem Live-Markt (ein Abruf für die ganze Liste).

## Aufstellung

| Methode | Route | Body | Antwort |
|---|---|---|---|
| GET | `lineup` | – | `Lineup` |
| PUT | `lineup` | `{ formation, playerIds }` | `Lineup` (danach frisch gelesen) |

- Lesen: `GET /v4/leagues/{l}/lineup/overview` (`t` Formation, `lis` Sperrzeit, `lp[]` mit `pi`,
  `pos`, `lo` Platz, `mdln` Spieltag); fehlt etwas, `GET /v4/leagues/{l}/lineup` (`it[]` mit `i`,
  `pos`, `lo`). Spielerdaten (Name, Verein, Marktwert, Status, Ø Punkte) aus der DB ergänzen.
- `formations`: die Standardformationen aus `LineupOptimizer.StandardFormations`.
- `suggestion`: aus `LineupOptimizer.FindBestLineup` wie in `LineupController`.
- Speichern: genau 11 verschiedene Spieler aus meinem Kader, 1 Torwart und Abwehr/Mittelfeld/Sturm
  passend zur Formation, sonst 400. Nicht nach der Sperrzeit (409). Kickbase:
  `POST /v4/leagues/{l}/lineup` mit `{ "type": "4-4-2", "players": [ids: Torwart, Abwehr, Mittelfeld, Sturm] }`.

## Kickbase-Endpunkte (inoffiziell, nicht live geprüft)

Quellen: kevinskyba/kickbase-api-doc (Spec 4.5.0) und mehrere Open-Source-Clients.

| Aktion | Kickbase |
|---|---|
| Bieten | `POST /v4/leagues/{l}/market/{p}/offers` `{ "price": int }` |
| Gebot zurückziehen | `DELETE /v4/leagues/{l}/market/{p}/offers/{uoid}` |
| Anbieten | `POST /v4/leagues/{l}/market` `{ "pi": "<id>", "prc": int }` |
| Angebot zurücknehmen | `DELETE /v4/leagues/{l}/market/{p}` |
| Gebot annehmen / ablehnen | `DELETE /v4/leagues/{l}/market/{p}/offers/{offerId}/accept` bzw. `/decline` |
| Aufstellung speichern | `POST /v4/leagues/{l}/lineup` `{ "type", "players" }` |

Markt-Einträge (`it[]`): `i` Spieler-Id, `n` Name, `prc` Preis, `mv` Marktwert, `exs` Sekunden bis
Ablauf, `ofc` Anzahl Gebote, `uoid`/`uop` mein Gebot, `u` Verkäufer (`i`, `n`; fehlt = Kickbase),
`ofs[]` Gebote auf meine Spieler (`u`, `unm`, `uoid`, `uop`). Budget: `b` Kontostand.

Vorsicht: Kickbase blockt viele Anfragen kurz hintereinander (Cloudflare 1015, HTTP 429) – kein
Dauerfeuer, Fehlertext von Kickbase protokollieren und als `error` an die App geben.

Nicht in Phase 4: direkt an Kickbase verkaufen (Quellen widersprechen sich), „überboten“-Push
(Gebote sind verdeckt).
