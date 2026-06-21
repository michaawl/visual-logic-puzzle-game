using System.Collections.Generic;

// A single visual command the player can place in the program.
public enum CommandType
{
	Forward,
	TurnLeft,
	TurnRight,
}

// One puzzle. The map is a grid of characters:
//   'S' = start cell (robot starts here, walkable)
//   'G' = goal cell  (walkable)
//   '#' = wall       (blocks the robot)
//   '.' = empty walkable cell
// StartDir: 0 = North (up), 1 = East, 2 = South, 3 = West.
public class Level
{
	public string Name { get; }
	public string Hint { get; }
	public string[] Map { get; }
	public int StartDir { get; }

	public Level(string name, string hint, int startDir, params string[] map)
	{
		Name = name;
		Hint = hint;
		StartDir = startDir;
		Map = map;
	}
}

// Ordered list of levels with gradually increasing difficulty.
// This is intentionally easy to extend: add a new Level(...) entry.
public static class LevelLibrary
{
	public static readonly List<Level> Levels = new()
	{
		new Level(
			"Geradeaus",
			"Bring den Roboter mit 'Vorwärts' zum Ziel.",
			1,
			"S...G"),

		new Level(
			"Erste Kurve",
			"Vorwärts reicht nicht – dreh den Roboter mit Links/Rechts.",
			1,
			"S.#",
			"#.#",
			"#.G"),

		new Level(
			"Die Schlange",
			"Plane den ganzen Weg im Voraus. Mehrere Kurven sind nötig.",
			1,
			"S....",
			"####.",
			".....",
			".####",
			"....G"),
	};
}
