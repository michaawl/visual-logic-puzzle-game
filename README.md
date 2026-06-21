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
| 🤖 Roboter-Programmierung | Sequenzierung, Debugging | ✅ Verfügbar |
| 🔁 Schleifen-Werkstatt | Iteration | 🔒 Bald verfügbar |
| 🔀 Bedingungs-Logik | Conditionals | 🔒 Bald verfügbar |
| 🧩 Muster-Puzzle | Mustererkennung | 🔒 Bald verfügbar |