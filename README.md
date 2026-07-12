# Visual Logic Puzzle – IdX Prototyp

Lernspiel das **algorithmisches Denken durch visuelle Manipulation statt Code** vermittelt.

## Kern-Mechanik (gewählt: Befehls-Sequenzierung)

Der Spieler baut aus Karten eine Befehlsfolge – **Vorwärts**, **Links drehen**,
**Rechts drehen**m und führt sie aus. Ein Roboter arbeitet das Programm Schritt
für Schritt auf einem Gitter ab und versucht, das Ziel (★) zu erreichen.

Das trainiert direkt die im Plan genannten Konzepte:
- **Sequenzierung**: Reihenfolge der Befehle bestimmt das Ergebnis
- **Dekomposition**: den Weg in einzelne Schritte zerlegen
- **Debugging**: bei Fehlschlag (Wand-Kollision / Ziel verfehlt) die Folge anpassen

Feedback ist **nicht binär**: Kollision, "fast geschafft" und Erfolg liefern je
eigene Rückmeldung, plus Animationen (Fahren, Drehen, Bump, Sieges-Pop).

## Starten

1. Godot 4.7 (Mono/.NET) öffnen → **Import** → diese `project.godot` wählen.

## Spielmodi (Menü)

| Modus | Konzept | Status |
|-------|---------|--------|
| Roboter-Programmierung | Sequenzierung, Debugging | Verfügbar |
| Schleifen | Iteration | Verfügbar |
| Bedingungs-Logik | Conditionals | Verfügbar |
| Muster-Puzzle | Mustererkennung | Verfügbar |

### Schleifen (Iteration)

Der Spieler baut einen kurzen Schleifen-Körper und wählt, wie oft er wiederholt
wird. Ein **Körper-Limit pro Level** (kleiner als der Gesamtweg) stellt sicher,
dass Schleifen wirklich gebraucht werden – eine flache Befehlsfolge passt nicht.
Das Ziel zählt, sobald der Roboter es betritt, auch mitten in einem Durchlauf.

### Bedingungen (WENN-DANN)

Der Roboter läuft von selbst immer geradeaus. Der Spieler legt **Regeln für
farbige Felder** fest („WENN rotes Feld → DANN rechts drehen"). Eine Regel gilt
für *alle* Felder ihrer Farbe – das Verhalten hängt von der Situation ab, nicht
von einer festen Position im Plan. Feedback unterscheidet Wand-Kollision,
Umherirren (fehlende/falsche Regel) und Erfolg.

### Muster (Mustererkennung)

Eine Formen-Reihe folgt einer Regel (AB, ABC, AAB, ABBA …); die letzten Felder
sind verdeckt. Der Spieler füllt die Lücken aus einer Formen-Palette. Beim
Prüfen **bleiben richtige Felder grün stehen, nur falsche werden geleert** –
jeder Versuch grenzt die Lösung weiter ein statt binärem richtig/falsch.
