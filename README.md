# ⚓ Schiffe versenken (Battleship) – API-Game

Ein vollständiges „Schiffe versenken"-Spiel mit **C#/.NET 8 Backend (REST-API)**,
**JWT-Authentifizierung**, **SQLite-Datenbank (EF Core)**, einem **Bot mit
Hunt-&-Target-Strategie** und einem **Web-Frontend** zum direkten Losspielen.

## 1. Die Spielregeln

Schiffe versenken ist ein strategisches Spiel für zwei Spieler. Ziel ist es, die
verborgene Flotte des Gegners vollständig zu zerstören.

* **Spielfeld:** 10x10-Gitter, Zeilen A–J, Spalten 1–10 (z. B. „B4").
* **Flotte pro Spieler:**
  | Schiff | Grösse | Anzahl |
  |---|---|---|
  | Schlachtschiff | 4 Felder | 1 |
  | Kreuzer | 3 Felder | 2 |
  | Zerstörer | 2 Felder | 3 |
  | U-Boot | 1 Feld | 4 |
* **Platzierung:** horizontal oder vertikal; Schiffe dürfen sich weder
  überlappen noch berühren (auch nicht diagonal).
* **Ablauf:** Die Spieler schiessen abwechselnd auf eine Koordinate.
* **Ergebnis:** `Miss` (Wasser), `Hit` (Treffer) oder `Sunk` (versenkt).
* **Sieg:** Wer zuerst alle 20 Schiffssegmente des Gegners trifft, gewinnt.

## 2. Schnellstart

```bash
cd Battleship.Api
dotnet run
```

Danach im Browser öffnen:

* **Spiel:** http://localhost:5058 (Port siehe Konsolenausgabe)
* **Swagger (API-Doku):** http://localhost:5058/swagger

Registrieren → „Neues Spiel gegen den Bot" → Flotte platzieren → losschiessen.

Tests ausführen:

```bash
dotnet test
```

## 3. Architektur & API-Design

Das Backend verwaltet die „Hidden Information": Das Frontend erhält **niemals**
die gegnerischen Schiffspositionen, sondern nur die Ergebnisse der eigenen
Schüsse (versenkte Schiffe werden aufgedeckt, da sie öffentliche Information sind).

### REST-Endpunkte

| Methode | Pfad | Beschreibung |
|---|---|---|
| POST | `/auth/register` | Registrierung, liefert JWT |
| POST | `/auth/login` | Login, liefert JWT |
| POST | `/game/create` | Neue Partie (`{"mode":"bot"}` oder `"pvp"`) |
| POST | `/game/{id}/join` | Offener PvP-Partie beitreten |
| GET | `/game` | Eigene + offene Spiele auflisten |
| POST | `/game/{id}/place-ships` | Komplette Flotte platzieren (einmalig) |
| POST | `/game/{id}/shoot` | Schuss (`{"coordinate":"B4"}`) → `Miss`/`Hit`/`Sunk` |
| GET | `/game/{id}/board` | Eigenes Feld + eigene Schüsse |

Alle `/game`-Endpunkte erfordern `Authorization: Bearer <token>`.
Beispiel-Requests: siehe `Battleship.Api/Battleship.Api.http`.

## 4. Spiellogik & Regel-Engine

`Services/GameService.cs` validiert unerbittlich jeden Zug:

* **Setup-Validierung** (`FleetValidator`): richtige Flottenzusammensetzung,
  alles im 10x10-Raster, keine Überlappung, keine Berührung.
* **Zug-Kontrolle:** Bist du Teilnehmer? Bist du an der Reihe? Wurde die
  Koordinate schon beschossen?
* **Zustands-Updates:** Treffer-Bitmaske pro Schiff, Versenkt-Erkennung,
  Siegbedingung und Rundenwechsel werden nach jedem Schuss persistiert.

## 5. Spieldaten & Datenbank

SQLite via **EF Core** (Datei `battleship.db`, wird beim Start automatisch angelegt).

* **Tabellen:** `Users`, `Games`, `Ships` (mit Spieler- und Spielbezug), `Moves`
  (vollständige Schusshistorie mit Zugnummer).
* **Sicherheit:** Schiffspositionen verlassen die Service-Schicht nie in
  Richtung Gegner. Der Board-Endpunkt liefert ausschliesslich die Sicht des
  authentifizierten Spielers; ein Unique-Index auf `Moves` verhindert doppelte
  Schüsse auch auf DB-Ebene.

## 6. Der Bot-Modus

`Services/BotService.cs` – der Bot antwortet in Bot-Partien direkt im selben Request.

* **Zufällige Platzierung:** legale Flotte per Zufall (grösste Schiffe zuerst,
  Kollisions- und Berührungsprüfung).
* **Hunt & Target:**
  * *Hunt:* Schachbrettmuster – jedes Schiff ab 2 Feldern kreuzt es garantiert.
  * *Target:* Nach einem Treffer werden die Nachbarfelder beschossen; sind zwei
    Treffer in einer Linie, wird die Linie an beiden Enden verlängert, bis das
    Schiff versenkt ist. Danach zurück in den Hunt-Modus.

## 7. Qualitätssicherung

* **23 Unit Tests** (xUnit) in `Battleship.Tests`: Flottenvalidierung
  (Überlappung, Berührung, Spielfeldrand, Zusammensetzung), Spiellogik
  (Hit/Miss/Sunk, Siegbedingung, Zugreihenfolge, Doppelschüsse,
  Fremdzugriff), Bot (legale Platzierung, Target-Verhalten, Effizienz).
* **Exception Handling:** Eine Middleware übersetzt Fehler in konsistente
  JSON-Antworten – `400` (ungültige Eingabe/Doppelschuss), `401` (Token),
  `403` (fremdes Spiel), `404` (unbekanntes Spiel), `409` (nicht an der Reihe,
  Spiel beendet).

## Projektstruktur

```
Battleship/
├── Battleship.sln
├── Battleship.Api/
│   ├── Controllers/   # Auth- und Game-Endpunkte
│   ├── Services/      # GameService (Regel-Engine), BotService, FleetValidator, JWT
│   ├── Domain/        # Entities (User, Game, Ship, Move), Koordinaten
│   ├── Data/          # EF-Core-DbContext
│   ├── Web/           # Exceptions + Error-Middleware
│   ├── Dtos/          # Request-/Response-Modelle
│   └── wwwroot/       # Web-Frontend (index.html)
└── Battleship.Tests/  # xUnit-Tests
```

## Hinweise

* Der JWT-Schlüssel in `appsettings.json` ist nur für die Entwicklung gedacht –
  in Produktion über Umgebungsvariablen/Secrets setzen.
* PvP-Partien sind über die API voll spielbar (create → join → place-ships →
  shoot); das mitgelieferte Frontend fokussiert auf den Bot-Modus.
