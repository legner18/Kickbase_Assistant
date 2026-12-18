"""Nachgebautes Kickbase für lokale Tests - nur die Endpunkte, die Login, Detailseiten und die
Aktionen aus Phase 4 (Transfermarkt, vorbereitete Gebote, Aufstellung) brauchen, dazu Ranking,
Activity-Feed, eigener und fremde Kader und Transferverläufe für den Worker (LiveMarketJob).

Konten (Passwort jeweils "richtig"):
  owner@test.local  -> u1, Ligen t1 "Bousching" und t2 "Testliga Büro" (wird Admin)
  neu@test.local    -> u2, Ligen t2 und t3 (wartet auf Freigabe)

Markt, Kontostand, Kader, Aufstellung und Transfers liegen im Speicher und ändern sich durch die
schreibenden Endpunkte; ein Neustart setzt alles zurück. In t1 stehen p5 und p6 von Kickbase auf dem
Markt (auf p6 bietet u1), p4 von Anna und p2 von u1 mit zwei Geboten (Anna, Chris). Angebote von Managern
laufen wie bei Kickbase nicht ab. Spieler-Ids passen zu sample-data.sql.

Alle anderen Kickbase-Endpunkte antworten mit 404; die App fällt dann auf ihre gespeicherten Daten
zurück. GET /calls zeigt die Logins und die letzten schreibenden Aufrufe mit Zeitstempel.
POST /debug/lineup-lock {"locked": true} legt die Sperrzeit der Aufstellung in die Vergangenheit.
POST /debug/transfer {"league": "t1", "player": "p6", "buyer": "m3", "seller": null, "price": 12000000}
spielt einen Transfer durch (null = Kickbase): Kader, Markt, Transferverlauf und Activity-Feed.
"""

import base64
import json
import math
import re
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, urlparse

PORT = 5199
PASSWORD = "richtig"

USERS = {
    "owner@test.local": {"id": "u1", "name": "Owner Test", "leagues": [("t1", "Bousching"), ("t2", "Testliga Büro")]},
    "neu@test.local": {"id": "u2", "name": "Neu Test", "leagues": [("t2", "Testliga Büro"), ("t3", "Neue Liga")]},
}
BY_ID = {u["id"]: u for u in USERS.values()}
CALLS = {"login": 0, "writes": []}
LOCK = threading.Lock()

MARKET_VALUE = re.compile(r"^/v4/competitions/\w+/players/(\w+)/marketvalue/\d+$")
PERFORMANCE = re.compile(r"^/v4/competitions/\w+/players/(\w+)/performance$")
LEAGUE_PATH = re.compile(r"^/v4/leagues/(\w+)(/.*)?$")

# Spielerdaten wie in sample-data.sql: Name, Verein, Position, Marktwert, Punkte, Ø Punkte.
PLAYERS = {
    "p1": ("Max Torwart", "2", 1, 4200000, 820, 68),
    "p2": ("Ben Abwehr", "3", 2, 8900000, 1210, 101),
    "p3": ("Leo Mitte", "4", 3, 15300000, 1530, 128),
    "p4": ("Tim Sturm", "5", 4, 22100000, 1702, 142),
    "p5": ("Jan Flügel", "2", 3, 6400000, 640, 53),
    "p6": ("Ole Knipser", "3", 4, 11800000, 990, 83),
    "p7": ("Kai Innen", "4", 2, 5100000, 700, 58),
    "p8": ("Nico Links", "5", 2, 3900000, 520, 44),
    "p9": ("Paul Rechts", "2", 2, 4600000, 610, 51),
    "p10": ("Felix Libero", "3", 2, 2800000, 390, 33),
    "p11": ("Luca Sechser", "4", 3, 7200000, 880, 73),
    "p12": ("Emil Zehner", "5", 3, 9800000, 1050, 88),
    "p13": ("Jonas Achter", "2", 3, 4400000, 560, 47),
    "p14": ("Moritz Flanke", "3", 3, 3300000, 410, 35),
    "p15": ("Finn Spitze", "4", 4, 12600000, 1120, 94),
    "p16": ("Theo Konter", "5", 4, 6100000, 690, 58),
    "p17": ("Lars Ersatz", "3", 1, 900000, 120, 10),
}
MANAGERS = {"u1": "Owner Test", "u2": "Neu Test", "m2": "Anna", "m3": "Chris"}
FORMATIONS = {"3-4-3", "3-5-2", "3-6-1", "4-2-4", "4-3-3", "4-4-2", "4-5-1", "5-2-3", "5-3-2", "5-4-1"}
LEAGUES = {}


def b64(data):
    return base64.urlsafe_b64encode(json.dumps(data).encode()).decode().rstrip("=")


def seed(player_id):
    return sum(ord(c) for c in player_id)


def market_value_history(player_id):
    """92 Tage Marktwert, als Tagesindex seit 1970 wie bei Kickbase."""
    today = int(time.time() // 86400)
    base = 3_000_000 + seed(player_id) * 40_000
    return [
        {"dt": today - 91 + i, "mv": int(base * (1 + 0.25 * math.sin((i + seed(player_id)) / 9)))}
        for i in range(92)
    ]


def performance(player_id):
    s = seed(player_id)
    matchdays = []
    for day in range(1, 15):
        played = (day + s) % 6 != 0
        minutes = 90 if (day + s) % 4 else 30
        matchdays.append({"day": day, "p": ((day * 37 + s * 13) % 220) - 30 if played else 0, "mp": f"{minutes}'" if played else None})
    return {"it": [{"sid": "2026", "ti": "2026/2027", "ph": matchdays}]}


def new_league_state(league_id):
    """Startzustand einer Liga; nur t1 hat Daten."""
    now = time.time()
    state = {
        "budget": {}, "squads": {}, "market": {}, "lineups": {}, "lock_at": now + 2 * 86400, "next_offer": 1,
        # Manager der Liga (Ranking), Transferverlauf je Manager (neueste zuerst) und Activity-Feed.
        "managers": [], "transfers": {}, "activities": [],
    }
    if league_id != "t1":
        return state
    state["managers"] = ["u1", "m2", "m3"]
    # Ein älterer Eintrag, damit der Worker den Feed beim ersten Lauf kennenlernt (neu ist erst, was danach kommt).
    state["activities"] = [{"i": "a-0", "t": 15, "dt": iso(now - 2 * 86400), "data": {
        "pi": "p4", "pn": PLAYERS["p4"][0], "trp": 23500000, "byr": MANAGERS["m2"]}}]
    state["budget"] = {"u1": 2_500_000}
    state["squads"] = {
        "u1": ["p1", "p2", "p3", "p7", "p8", "p9", "p10", "p11", "p12", "p13", "p14", "p15", "p16", "p17"],
        "m2": ["p4"],
    }
    # Spieler-Id -> Angebot; "seller" None = Kickbase; "ends" None = ohne Ablauf (Angebote von Managern);
    # "offers": Gebots-Id -> {"u", "uop"}.
    state["market"] = {
        "p5": {"seller": None, "prc": 6400000, "ends": now + 3 * 3600, "offers": {"o-90": {"u": "m3", "uop": 6600000}}},
        "p6": {"seller": None, "prc": 11800000, "ends": now + 20 * 3600, "offers": {"o-93": {"u": "u1", "uop": 12100000}}},
        "p4": {"seller": "m2", "prc": 23000000, "ends": None, "offers": {}},
        "p2": {"seller": "u1", "prc": 9500000, "ends": None, "offers": {
            "o-91": {"u": "m2", "uop": 9100000},
            "o-92": {"u": "m3", "uop": 8800000},
        }},
    }
    state["lineups"] = {"u1": {"type": "4-4-2", "players": ["p1", "p2", "p7", "p8", "p9", "p3", "p11", "p12", "p13", "p15", "p16"]}}
    return state


def league(league_id):
    if league_id not in LEAGUES:
        LEAGUES[league_id] = new_league_state(league_id)
    return LEAGUES[league_id]


def market_item(player_id, listing, user_id):
    """Markt-Eintrag aus Sicht von user_id: eigenes Gebot (uoid/uop) oder Gebote auf den eigenen Spieler (ofs)."""
    name, team, pos, mv, points, avg = PLAYERS.get(player_id, (player_id, "1", 3, 1000000, 0, 0))
    item = {
        "i": player_id, "n": name, "tid": team, "pos": pos, "mv": mv, "prc": listing["prc"], "p": points, "ap": avg,
        "ofc": len(listing["offers"]),
    }
    if listing["ends"]:
        item["exs"] = max(0, int(listing["ends"] - time.time()))
    if listing["seller"]:
        item["u"] = {"i": listing["seller"], "n": MANAGERS.get(listing["seller"], listing["seller"])}
    if listing["seller"] == user_id:
        item["ofs"] = [
            {"u": o["u"], "unm": MANAGERS.get(o["u"], o["u"]), "uoid": oid, "uop": o["uop"]}
            for oid, o in listing["offers"].items()
        ]
    else:
        for oid, o in listing["offers"].items():
            if o["u"] == user_id:
                item["uoid"], item["uop"] = oid, o["uop"]
    return item


def player_item(player_id, id_key, name_key):
    """Spieler im Kader; der eigene Kader nennt die Felder "i"/"n", fremde Kader "pi"/"pn"."""
    name, team, pos, mv, points, avg = PLAYERS.get(player_id, (player_id, "1", 3, 1000000, 0, 0))
    return {id_key: player_id, name_key: name, "tid": team, "pos": pos, "mv": mv, "p": points, "ap": avg, "st": 0}


def record_transfer(state, player_id, buyer, seller, price):
    """Transfer wie bei Kickbase: Kader, Kontostand, Markt, Transferverlauf und Activity-Feed. None = Kickbase."""
    now = iso(time.time())
    name, team = PLAYERS.get(player_id, (player_id, "1"))[:2]
    state["market"].pop(player_id, None)
    # Aus allen Kadern nehmen: Ein Spieler gehört nie zwei Managern, auch wenn kein Verkäufer angegeben ist.
    for squad in state["squads"].values():
        if player_id in squad:
            squad.remove(player_id)
    if seller:
        state["budget"][seller] = state["budget"].get(seller, 0) + price
        lineup = state["lineups"].get(seller)
        if lineup and player_id in lineup["players"]:
            lineup["players"].remove(player_id)
    if buyer:
        state["squads"].setdefault(buyer, []).append(player_id)
        state["budget"][buyer] = state["budget"].get(buyer, 0) - price
    for manager, kind, other in ((buyer, 1, seller), (seller, 2, buyer)):
        if manager:
            entry = {"pi": player_id, "pn": name, "tid": team, "tty": kind, "trp": price, "dt": now}
            if other:
                entry["othnm"] = MANAGERS.get(other, other)
            state["transfers"].setdefault(manager, []).insert(0, entry)
    data = {"pi": player_id, "pn": name, "trp": price}
    if buyer:
        data["byr"] = MANAGERS.get(buyer, buyer)
    if seller:
        data["slr"] = MANAGERS.get(seller, seller)
    state["activities"].insert(0, {"i": f"a-{len(state['activities'])}", "t": 15, "dt": now, "data": data})


def lineup_entries(state, user_id):
    players = state["lineups"].get(user_id, {}).get("players", [])
    return [{"pi": pid, "pos": PLAYERS.get(pid, ("", "", 3))[2], "lo": n + 1} for n, pid in enumerate(players)]


def iso(ts):
    return time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime(ts))


class Handler(BaseHTTPRequestHandler):
    def send(self, code, body=None):
        raw = json.dumps(body or {}).encode()
        self.send_response(code)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(raw)))
        self.end_headers()
        self.wfile.write(raw)

    def error(self, code, message):
        return self.send(code, {"err": code, "errMsg": message})

    def read_body(self):
        # Der .NET-Client schickt den Body ohne Content-Length (chunked).
        if self.headers.get("Content-Length"):
            return self.rfile.read(int(self.headers["Content-Length"]))
        if self.headers.get("Transfer-Encoding", "").lower() != "chunked":
            return b""
        data = b""
        while True:
            size = int(self.rfile.readline().strip(), 16)
            if size == 0:
                self.rfile.readline()
                return data
            data += self.rfile.read(size)
            self.rfile.readline()

    def json_body(self):
        try:
            return json.loads(self.read_body() or b"{}")
        except ValueError:
            return {}

    def user(self):
        token = self.headers.get("Authorization", "").removeprefix("Bearer ")
        try:
            payload = json.loads(base64.urlsafe_b64decode(token.split(".")[1] + "=="))
            return BY_ID.get(payload["sub"])
        except Exception:
            return None

    def do_POST(self):
        if self.path == "/v4/user/login":
            body = json.loads(self.read_body())
            CALLS["login"] += 1
            user = USERS.get(body.get("em", "").lower())
            if not user or body.get("pass") != PASSWORD:
                return self.send(401, {"err": 1})
            token = b64({"alg": "none"}) + "." + b64({"sub": user["id"], "exp": int(time.time()) + 7 * 86400}) + ".sig"
            return self.send(200, {"tkn": token})
        if self.path == "/debug/lineup-lock":
            locked = self.json_body().get("locked", True)
            with LOCK:
                for league_id in ["t1", *LEAGUES]:
                    league(league_id)["lock_at"] = time.time() + (-3600 if locked else 2 * 86400)
            return self.send(200, {"locked": locked})
        if self.path == "/debug/transfer":
            body = self.json_body()
            with LOCK:
                record_transfer(league(body.get("league", "t1")), str(body.get("player")), body.get("buyer"),
                                body.get("seller"), int(body.get("price") or 0))
            return self.send(200, {})
        self.league_request("POST")

    def do_DELETE(self):
        self.league_request("DELETE")

    def do_GET(self):
        if self.path == "/calls":
            return self.send(200, CALLS)
        user = self.user()
        if not user:
            return self.send(401)
        if self.path == "/v4/user/me":
            return self.send(200, {"u": {"id": user["id"], "name": user["name"], "email": "x"}})
        if self.path == "/v4/leagues":
            return self.send(200, {"lins": [{"i": i, "n": n, "cpi": "1"} for i, n in user["leagues"]]})
        if match := MARKET_VALUE.match(self.path):
            return self.send(200, {"it": market_value_history(match.group(1))})
        if match := PERFORMANCE.match(self.path):
            return self.send(200, performance(match.group(1)))
        self.league_request("GET")

    def league_request(self, method):
        user = self.user()
        if not user:
            return self.send(401)
        match = LEAGUE_PATH.match(self.path.split("?")[0])
        if not match or match.group(1) not in [i for i, _ in user["leagues"]]:
            return self.send(404)
        parts = [p for p in (match.group(2) or "").split("/") if p]
        body = self.json_body() if method == "POST" else {}
        if method != "GET":
            CALLS["writes"] = (CALLS["writes"] + [f"{time.time():.3f} {method} {self.path} {json.dumps(body)}"])[-50:]
        with LOCK:
            return self.handle_league(method, parts, body, league(match.group(1)), user["id"])

    def handle_league(self, method, parts, body, state, uid):
        market = state["market"]
        squad = state["squads"].setdefault(uid, [])

        if method == "GET" and parts == ["market"]:
            return self.send(200, {"it": [market_item(pid, listing, uid) for pid, listing in market.items()]})
        if method == "GET" and parts == ["me", "budget"]:
            return self.send(200, {"b": state["budget"].get(uid, 0), "pbas": 0, "bs": 0})
        if method == "GET" and parts == ["squad"]:
            return self.send(200, {"it": [player_item(pid, "i", "n") for pid in squad]})
        if method == "GET" and parts == ["ranking"]:
            return self.send(200, {"il": False, "day": 14, "us": [
                {"i": m, "n": MANAGERS.get(m, m), "sp": 15000 - n * 1000, "mdp": 600 - n * 100, "spl": n + 1, "mdpl": n + 1,
                 "tv": sum(PLAYERS[p][3] for p in state["squads"].get(m, []) if p in PLAYERS)}
                for n, m in enumerate(state["managers"] or [uid])]})
        if method == "GET" and parts == ["activitiesFeed"]:
            return self.send(200, {"af": state["activities"]})
        if method == "GET" and len(parts) == 3 and parts[0] == "managers" and parts[2] in ("squad", "transfer"):
            manager = parts[1]
            if parts[2] == "squad":
                items = [player_item(pid, "pi", "pn") for pid in state["squads"].get(manager, [])]
            else:
                start = int(parse_qs(urlparse(self.path).query).get("start", ["0"])[0])
                items = state["transfers"].get(manager, [])[start:start + 25]
            return self.send(200, {"u": manager, "unm": MANAGERS.get(manager, manager), "it": items})
        if method == "GET" and parts == ["lineup", "overview"]:
            lineup = state["lineups"].get(uid, {})
            return self.send(200, {"t": lineup.get("type"), "lis": iso(state["lock_at"]), "lp": [
                {**entry, "mdln": 15} for entry in lineup_entries(state, uid)]})
        if method == "GET" and parts == ["lineup"]:
            return self.send(200, {"type": state["lineups"].get(uid, {}).get("type"), "it": [
                {"i": e["pi"], "pos": e["pos"], "lo": e["lo"]} for e in lineup_entries(state, uid)]})

        if method == "POST" and parts == ["lineup"]:
            players = body.get("players") or []
            if time.time() >= state["lock_at"]:
                return self.error(400, "Lineup locked")
            if body.get("type") not in FORMATIONS or len(players) != 11 or len(set(players)) != 11 or any(p not in squad for p in players):
                return self.error(400, "Invalid lineup")
            state["lineups"][uid] = {"type": body["type"], "players": players}
            return self.send(200, {})

        if method == "POST" and parts == ["market"]:
            pid, price = str(body.get("pi")), int(body.get("prc") or 0)
            if pid not in squad or pid in market or price <= 0:
                return self.error(400, "Cannot list player")
            market[pid] = {"seller": uid, "prc": price, "ends": None, "offers": {}}
            return self.send(200, {})

        if len(parts) >= 2 and parts[0] == "market":
            pid = parts[1]
            listing = market.get(pid)
            # Sofortverkauf an Kickbase zum Marktwert, mit oder ohne Angebot auf dem Markt.
            if method == "POST" and parts[2:] == ["sell"]:
                if pid not in squad:
                    return self.error(404, "Player not in squad")
                record_transfer(state, pid, None, uid, PLAYERS[pid][3])
                return self.send(200, {})
            if not listing:
                return self.error(404, "Player not on market")
            if method == "DELETE" and len(parts) == 2:
                if listing["seller"] != uid:
                    return self.error(403, "Not your listing")
                del market[pid]
                return self.send(200, {})
            if method == "POST" and parts[2:] == ["offers"]:
                price = int(body.get("price") or 0)
                if listing["seller"] == uid or price <= 0:
                    return self.error(400, "Invalid offer")
                if any(o["u"] == uid for o in listing["offers"].values()):
                    return self.error(400, "Offer already exists")
                oid = f"o-{state['next_offer']}"
                state["next_offer"] += 1
                listing["offers"][oid] = {"u": uid, "uop": price}
                return self.send(200, {"uoid": oid})
            if method == "DELETE" and len(parts) == 4 and parts[2] == "offers":
                offer = listing["offers"].get(parts[3])
                if not offer or offer["u"] != uid:
                    return self.error(404, "Offer not found")
                del listing["offers"][parts[3]]
                return self.send(200, {})
            if len(parts) == 5 and parts[2] == "offers" and parts[4] in ("accept", "decline"):
                if method != "POST":
                    return self.error(405, "Method Not Allowed")
                offer = listing["offers"].get(parts[3])
                if listing["seller"] != uid or not offer:
                    return self.error(404, "Offer not found")
                if parts[4] == "decline":
                    del listing["offers"][parts[3]]
                    return self.send(200, {})
                # Angenommen: Spieler wechselt zum Bieter, Geld zum Verkäufer.
                record_transfer(state, pid, offer["u"], uid, offer["uop"])
                return self.send(200, {})

        self.send(404)

    def log_message(self, *args):
        pass


if __name__ == "__main__":
    print(f"Fake-Kickbase auf http://127.0.0.1:{PORT}", flush=True)
    ThreadingHTTPServer(("127.0.0.1", PORT), Handler).serve_forever()
