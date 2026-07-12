using Godot;
using System.Collections.Generic;

// Conditionals - the third game mode of the Visual Logic Puzzle prototype.
//
// Concept taught: CONDITIONALS (if/then). The robot walks forward on its own,
// step by step. The player does not write a sequence - instead they define
// RULES for coloured tiles: "IF the robot stands on a red tile THEN turn
// right". While running, the robot checks its current tile before every step
// and applies the matching rule. One rule fires everywhere its colour appears,
// which is the core "aha" of conditionals: behaviour depends on the situation,
// not on a fixed position in a plan.
//
// As in the other modes the whole UI is built programmatically so the scene
// stays self-contained and easy to extend.
public partial class ConditionalsManager : Control
{
    // ---- Layout (within the 1280x720 design viewport) ----
    private const float GridAreaX = 40f;
    private const float GridAreaY = 110f;
    private const float GridAreaW = 700f;
    private const float GridAreaH = 540f;
    private const float PanelX = 780f;
    private const float PanelW = 460f;

    // ---- Palette (kept in sync with the other modes for a consistent look) ----
    private static readonly Color ColBackground = new("1b1d29");
    private static readonly Color ColEmpty = new("3a3f58");
    private static readonly Color ColWall = new("12131c");
    private static readonly Color ColGoal = new("ffd166");
    private static readonly Color ColStart = new("4a4f6e");
    private static readonly Color ColRobot = new("06d6a0");
    private static readonly Color ColAccent = new("ef476f");
    private static readonly Color ColPanel = new("242736");
    private static readonly Color ColText = new("eef0f6");
    private static readonly Color ColGood = new("06d6a0");
    private static readonly Color ColWarn = new("ffd166");
    private static readonly Color ColMuted = new("9aa0b5");
    private static readonly Color ColRedTile = new("d9536b");  // condition tile "rot"
    private static readonly Color ColBlueTile = new("4d96ff"); // condition tile "blau"

    // What a rule can do when the robot stands on a coloured tile.
    private enum RuleAction { Straight, TurnLeft, TurnRight }

    // ---- Scene nodes ----
    private Node2D _board;
    private Polygon2D _robot;
    private VBoxContainer _rulesBox;
    private Label _levelTitle;
    private Label _hintLabel;
    private Button _hintToggle;
    private Label _feedback;
    private Label _progressLabel;
    private Label _bestLabel;
    private Button _runButton;
    private Button _nextButton;
    private Control _helpOverlay;
    private readonly List<Button> _editButtons = new();
    // color char -> its three rule-toggle buttons, so selection can be restyled.
    private readonly Dictionary<char, Dictionary<RuleAction, Button>> _ruleButtons = new();

    // ---- Grid geometry ----
    private float _cellSize;
    private Vector2 _gridOrigin;
    private int _rows, _cols;

    // ---- Level / robot state ----
    private Level _level;
    private int _levelIndex;
    private int _startRow, _startCol, _startDir;
    private int _goalRow, _goalCol;
    private int _robotRow, _robotCol, _robotDir;
    private bool _solved;
    private bool _running;
    private int _attempts;

    // Audio feedback (moving, crashing, solving).
    private Sfx _sfx;

    // The player's rules: colour char ('r'/'b') -> chosen action.
    private readonly Dictionary<char, RuleAction> _rules = new();

    // Safety cap so a wrong rule set can't run forever (and doubles as the
    // "the robot is wandering" teaching moment).
    private const int MaxSteps = 40;

    // ---- Persistence (separate from the other modes) ----
    private const string SavePath = "user://conditionals_progress.json";
    private const string TutorialFlagPath = "user://conditionals_tutorial_seen.flag";
    private readonly Dictionary<int, int> _best = new(); // levelIndex -> fewest attempts

    // Direction deltas: 0=N,1=E,2=S,3=W  ->  (rowDelta, colDelta)
    private static readonly (int dr, int dc)[] Dirs = { (-1, 0), (0, 1), (1, 0), (0, -1) };

    // ---- Levels. Extra map chars: 'r' = red tile, 'b' = blue tile (walkable). ----
    private static readonly List<Level> Levels = new()
    {
        new Level(
            "Die erste Regel",
            "Der Roboter läuft von allein geradeaus. Am roten Feld muss er abbiegen – gib ihm die passende Regel.",
            1, // facing East
            "S..r",
            "###.",
            "###G"),

        new Level(
            "Zwei Farben",
            "Jede Farbe bekommt ihre eigene Regel. Rot und Blau verlangen unterschiedliche Drehungen.",
            1,
            "S.r##",
            "##.##",
            "##b.G"),

        new Level(
            "Eine Regel, viele Felder",
            "Dieselbe Regel gilt für ALLE Felder ihrer Farbe. Finde ein Paar aus Rot- und Blau-Regel, das überall passt.",
            1,
            "S..r#",
            "###.#",
            "#b.r#",
            "#.###",
            "#G###"),
    };

    public override void _Ready()
    {
        LoadProgress();
        _sfx = new Sfx();
        AddChild(_sfx);
        BuildUi();
        LoadLevel(0);

        if (!FileAccess.FileExists(TutorialFlagPath))
            ShowHelp();
    }

    // ======================================================================
    //  UI construction
    // ======================================================================
    private void BuildUi()
    {
        var bg = new ColorRect { Color = ColBackground, Size = new Vector2(1280, 720) };
        bg.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(bg);

        const float barH = 66f;
        const float barW = 744f;
        var bar = new ColorRect
        {
            Color = new Color("20222e"),
            Position = Vector2.Zero,
            Size = new Vector2(barW, barH),
        };
        bar.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(bar);

        var separator = new ColorRect
        {
            Color = new Color("3a3f58"),
            Position = new Vector2(0, barH),
            Size = new Vector2(barW, 2),
        };
        separator.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(separator);

        var backButton = new Button
        {
            Text = "←  Zurück",
            Position = new Vector2(GridAreaX, (barH - 42) / 2f),
            Size = new Vector2(132, 42),
        };
        StyleGhostButton(backButton);
        backButton.AddThemeFontSizeOverride("font_size", 17);
        backButton.Pressed += () => GetTree().ChangeSceneToFile("res://Main.tscn");
        AddChild(backButton);

        var header = new Label
        {
            Text = "Bedingungen",
            Position = new Vector2(GridAreaX + 156, 0),
            Size = new Vector2(barW - GridAreaX - 156, barH),
        };
        header.AddThemeFontSizeOverride("font_size", 28);
        header.AddThemeColorOverride("font_color", ColText);
        header.VerticalAlignment = VerticalAlignment.Center;
        AddChild(header);

        _board = new Node2D();
        AddChild(_board);

        BuildSidePanel();

        var infoButton = new Button
        {
            Text = "?",
            Position = new Vector2(1280 - 74, 30),
            Size = new Vector2(40, 40),
        };
        StyleGhostButton(infoButton);
        infoButton.AddThemeFontSizeOverride("font_size", 20);
        infoButton.TooltipText = "Anleitung anzeigen";
        infoButton.Pressed += ShowHelp;
        AddChild(infoButton);

        BuildHelpOverlay();
    }

    private void BuildSidePanel()
    {
        var panelBg = new ColorRect
        {
            Color = ColPanel,
            Position = new Vector2(PanelX - 20, 20),
            Size = new Vector2(PanelW + 40, 680),
        };
        panelBg.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(panelBg);

        var panel = new VBoxContainer
        {
            Position = new Vector2(PanelX, 36),
            CustomMinimumSize = new Vector2(PanelW, 0),
        };
        panel.AddThemeConstantOverride("separation", 12);
        AddChild(panel);

        _levelTitle = MakeLabel("", 24, ColText);
        panel.AddChild(_levelTitle);

        // Per-level hint is collapsed by default (info on demand, less clutter).
        _hintToggle = new Button { Text = "Tipp anzeigen" };
        StyleGhostButton(_hintToggle);
        _hintToggle.Alignment = HorizontalAlignment.Left;
        _hintToggle.Pressed += ToggleHint;
        panel.AddChild(_hintToggle);

        _hintLabel = MakeLabel("", 15, ColMuted);
        _hintLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _hintLabel.CustomMinimumSize = new Vector2(PanelW, 0);
        _hintLabel.Visible = false;
        panel.AddChild(_hintLabel);

        panel.AddChild(MakeSectionHeader("①", "Lege die Regeln fest"));

        // Rebuilt on every level load with one row per colour in the map.
        _rulesBox = new VBoxContainer();
        _rulesBox.AddThemeConstantOverride("separation", 10);
        panel.AddChild(_rulesBox);

        panel.AddChild(MakeSectionHeader("②", "Ausführen & beobachten"));

        var explain = MakeLabel(
            "Der Roboter läuft immer geradeaus. Auf einem farbigen Feld führt er deine Regel aus.",
            14, ColMuted);
        explain.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        explain.CustomMinimumSize = new Vector2(PanelW, 0);
        panel.AddChild(explain);

        var controls = new HBoxContainer();
        controls.AddThemeConstantOverride("separation", 10);
        _runButton = MakeActionButton("▶ Ausführen", ColGood, OnRun);
        controls.AddChild(_runButton);
        controls.AddChild(MakeActionButton("↺ Zurücksetzen", new Color("4a4f6e"), OnReset));
        panel.AddChild(controls);

        _feedback = MakeLabel("", 18, ColText);
        _feedback.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _feedback.CustomMinimumSize = new Vector2(PanelW, 50);
        panel.AddChild(_feedback);

        _nextButton = MakeActionButton("Nächstes Level ▶", ColGoal, OnNext);
        _nextButton.Visible = false;
        panel.AddChild(_nextButton);

        _bestLabel = MakeLabel("", 14, new Color("9aa0b5"));
        panel.AddChild(_bestLabel);

        _progressLabel = MakeLabel("", 14, new Color("9aa0b5"));
        panel.AddChild(_progressLabel);
    }

    // One rule row per colour: swatch + "WENN … DANN" + three toggle buttons.
    private void BuildRuleRows()
    {
        foreach (Node child in _rulesBox.GetChildren())
            child.QueueFree();
        _ruleButtons.Clear();
        _editButtons.Clear();

        foreach (char color in ColorsInLevel())
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 8);

            var swatch = new ColorRect
            {
                Color = TileColor(color),
                CustomMinimumSize = new Vector2(26, 26),
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
            };
            row.AddChild(swatch);

            var when = MakeLabel($"WENN {ColorName(color)}  →", 15, ColText);
            when.CustomMinimumSize = new Vector2(130, 0);
            when.VerticalAlignment = VerticalAlignment.Center;
            row.AddChild(when);

            var buttons = new Dictionary<RuleAction, Button>();
            buttons[RuleAction.TurnLeft] = MakeRuleToggle("↺ Links", color, RuleAction.TurnLeft);
            buttons[RuleAction.Straight] = MakeRuleToggle("▲ Weiter", color, RuleAction.Straight);
            buttons[RuleAction.TurnRight] = MakeRuleToggle("↻ Rechts", color, RuleAction.TurnRight);
            foreach (var b in buttons.Values)
                row.AddChild(b);

            _ruleButtons[color] = buttons;
            _rulesBox.AddChild(row);
            RestyleRuleRow(color);
        }
    }

    private Button MakeRuleToggle(string text, char color, RuleAction action)
    {
        var b = new Button { Text = text, CustomMinimumSize = new Vector2(92, 40) };
        b.AddThemeFontSizeOverride("font_size", 14);
        b.Pressed += () =>
        {
            if (_running) return;
            _rules[color] = action;
            if (_solved) { _solved = false; _nextButton.Visible = false; }
            ResetRobotToStart();
            SetFeedback("", ColText);
            RestyleRuleRow(color);
        };
        _editButtons.Add(b);
        return b;
    }

    // The selected action is drawn filled in the tile colour; the others stay flat.
    private void RestyleRuleRow(char color)
    {
        Color tint = TileColor(color);
        foreach (var kv in _ruleButtons[color])
        {
            bool selected = _rules[color] == kv.Key;
            var b = kv.Value;

            StyleBoxFlat Box(Color bg, Color border)
            {
                var sb = new StyleBoxFlat { BgColor = bg, BorderColor = border };
                sb.SetCornerRadiusAll(8);
                sb.SetBorderWidthAll(2);
                sb.SetContentMarginAll(6);
                return sb;
            }

            if (selected)
            {
                b.AddThemeStyleboxOverride("normal", Box(tint.Darkened(0.25f), tint));
                b.AddThemeStyleboxOverride("hover", Box(tint.Darkened(0.15f), tint));
                b.AddThemeStyleboxOverride("pressed", Box(tint.Darkened(0.4f), tint));
                b.AddThemeColorOverride("font_color", ColText);
                b.AddThemeColorOverride("font_hover_color", ColText);
            }
            else
            {
                b.AddThemeStyleboxOverride("normal", Box(new Color("2b2f44"), new Color("3a3f58")));
                b.AddThemeStyleboxOverride("hover", Box(new Color("2c3047"), tint));
                b.AddThemeStyleboxOverride("pressed", Box(new Color("1b1d29"), tint));
                b.AddThemeColorOverride("font_color", ColMuted);
                b.AddThemeColorOverride("font_hover_color", ColText);
            }
            b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        }
    }

    // ======================================================================
    //  Level loading
    // ======================================================================
    private void LoadLevel(int index)
    {
        _levelIndex = index;
        _level = Levels[index];
        _solved = false;
        _running = false;
        _attempts = 0;

        _rows = _level.Map.Length;
        _cols = _level.Map[0].Length;
        _startDir = _level.StartDir;

        for (int r = 0; r < _rows; r++)
        {
            for (int c = 0; c < _cols; c++)
            {
                char ch = _level.Map[r][c];
                if (ch == 'S') { _startRow = r; _startCol = c; }
                else if (ch == 'G') { _goalRow = r; _goalCol = c; }
            }
        }

        // Every colour starts with "go straight" so the first run shows the
        // problem before the player fixes it - debugging by observation.
        _rules.Clear();
        foreach (char color in ColorsInLevel())
            _rules[color] = RuleAction.Straight;

        BuildBoard();
        ResetRobotToStart();
        BuildRuleRows();

        _levelTitle.Text = $"Level {index + 1}/{Levels.Count}: {_level.Name}";
        _hintLabel.Text = _level.Hint;
        _hintLabel.Visible = false;
        _hintToggle.Text = "Tipp anzeigen";
        SetFeedback("", ColText);
        _nextButton.Visible = false;
        UpdateProgressLabels();
    }

    private void BuildBoard()
    {
        foreach (Node child in _board.GetChildren())
            child.QueueFree();

        _cellSize = Mathf.Floor(Mathf.Min(GridAreaW / _cols, GridAreaH / _rows));
        float gridW = _cellSize * _cols;
        float gridH = _cellSize * _rows;
        _gridOrigin = new Vector2(
            GridAreaX + (GridAreaW - gridW) / 2f,
            GridAreaY + (GridAreaH - gridH) / 2f);

        for (int r = 0; r < _rows; r++)
        {
            for (int c = 0; c < _cols; c++)
            {
                char ch = _level.Map[r][c];
                Color color = ch switch
                {
                    '#' => ColWall,
                    'G' => ColGoal,
                    'S' => ColStart,
                    'r' => ColRedTile,
                    'b' => ColBlueTile,
                    _ => ColEmpty,
                };

                var cell = new ColorRect
                {
                    Color = color,
                    Position = _gridOrigin + new Vector2(c * _cellSize + 2, r * _cellSize + 2),
                    Size = new Vector2(_cellSize - 4, _cellSize - 4),
                };
                _board.AddChild(cell);

                if (ch == 'G')
                {
                    var star = new Label { Text = "★", Position = cell.Position };
                    star.AddThemeFontSizeOverride("font_size", (int)(_cellSize * 0.5f));
                    star.AddThemeColorOverride("font_color", new Color("b8860b"));
                    star.HorizontalAlignment = HorizontalAlignment.Center;
                    star.VerticalAlignment = VerticalAlignment.Center;
                    star.Size = cell.Size;
                    _board.AddChild(star);
                }
            }
        }

        // Robot drawn last so it sits on top.
        float s = _cellSize * 0.30f;
        _robot = new Polygon2D
        {
            Polygon = new Vector2[]
            {
                new(0, -s),
                new(-s * 0.85f, s * 0.75f),
                new(s * 0.85f, s * 0.75f),
            },
            Color = ColRobot,
        };
        _board.AddChild(_robot);
    }

    // ======================================================================
    //  Execution (animated, step by step)
    // ======================================================================
    private async void OnRun()
    {
        if (_running) return;

        _running = true;
        _attempts++;
        SetEditingEnabled(false);
        ResetRobotToStart();
        SetFeedback("Läuft …", ColText);

        try
        {
            bool crashed = false;
            bool reachedGoal = false;

            for (int step = 0; step < MaxSteps; step++)
            {
                // 1) The robot checks its current tile: does a rule fire?
                char here = _level.Map[_robotRow][_robotCol];
                if (_rules.TryGetValue(here, out RuleAction action) && action != RuleAction.Straight)
                {
                    int turn = action == RuleAction.TurnRight ? 1 : 3;
                    _robotDir = (_robotDir + turn) % 4;
                    float delta = (action == RuleAction.TurnRight ? 1f : -1f) * (Mathf.Pi / 2f);
                    await Rotate(delta);
                }

                // 2) Then it walks one step forward - always.
                var (dr, dc) = Dirs[_robotDir];
                int nr = _robotRow + dr;
                int nc = _robotCol + dc;

                if (!InBounds(nr, nc) || IsWall(nr, nc))
                {
                    await Bump();
                    crashed = true;
                    break;
                }

                _robotRow = nr;
                _robotCol = nc;
                await MoveTo(CellCenter(nr, nc));

                if (nr == _goalRow && nc == _goalCol)
                {
                    reachedGoal = true;
                    break;
                }
            }

            if (crashed)
                SetFeedback("Gegen eine Wand gefahren! Welche Regel hätte hier drehen müssen?", ColAccent);
            else if (reachedGoal)
                Win();
            else
            {
                _sfx?.Fail();
                SetFeedback("Der Roboter irrt umher und findet kein Ende. Prüfe deine Regeln.", ColWarn);
            }
        }
        finally
        {
            _running = false;
            SetEditingEnabled(true);
        }
    }

    private async System.Threading.Tasks.Task MoveTo(Vector2 target)
    {
        _sfx?.Move();
        var t = CreateTween();
        t.TweenProperty(_robot, "position", target, 0.22)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        await ToSignal(t, Tween.SignalName.Finished);
    }

    private async System.Threading.Tasks.Task Rotate(float delta)
    {
        _sfx?.Turn();
        var t = CreateTween();
        t.TweenProperty(_robot, "rotation", _robot.Rotation + delta, 0.2)
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
        await ToSignal(t, Tween.SignalName.Finished);
    }

    private async System.Threading.Tasks.Task Bump()
    {
        var (dr, dc) = Dirs[_robotDir];
        Vector2 here = CellCenter(_robotRow, _robotCol);
        Vector2 into = CellCenter(_robotRow + dr, _robotCol + dc);
        Vector2 partial = here.Lerp(into, 0.35f);

        _sfx?.Bump();
        _robot.Modulate = ColAccent;
        var t = CreateTween();
        t.TweenProperty(_robot, "position", partial, 0.1);
        t.TweenProperty(_robot, "position", here, 0.1);
        await ToSignal(t, Tween.SignalName.Finished);
        _robot.Modulate = Colors.White;
    }

    private void Win()
    {
        _solved = true;
        _sfx?.Win();
        SetFeedback($"Geschafft nach {_attempts} Versuch{(_attempts == 1 ? "" : "en")}!", ColGood);

        if (!_best.TryGetValue(_levelIndex, out int prev) || _attempts < prev)
        {
            _best[_levelIndex] = _attempts;
            SaveProgress();
        }

        // After the last level the button leads back to the menu instead.
        bool isLast = _levelIndex >= Levels.Count - 1;
        _nextButton.Text = isLast ? "Zurück zum Menü" : "Nächstes Level ▶";
        _nextButton.Visible = true;
        if (isLast)
            SetFeedback("Alle Level gelöst! Du beherrschst WENN-DANN-Regeln.", ColGood);

        // Little celebratory pop.
        var t = CreateTween();
        t.TweenProperty(_robot, "scale", new Vector2(1.4f, 1.4f), 0.15);
        t.TweenProperty(_robot, "scale", new Vector2(1f, 1f), 0.15);

        UpdateProgressLabels();
    }

    // ======================================================================
    //  Buttons
    // ======================================================================
    private void OnReset()
    {
        if (_running) return;
        ResetRobotToStart();
        SetFeedback("", ColText);
    }

    private void OnNext()
    {
        if (_running) return;
        if (_levelIndex < Levels.Count - 1)
            LoadLevel(_levelIndex + 1);
        else
            GetTree().ChangeSceneToFile("res://Main.tscn");
    }

    // ======================================================================
    //  Helpers
    // ======================================================================
    private IEnumerable<char> ColorsInLevel()
    {
        var seen = new HashSet<char>();
        foreach (string row in _level.Map)
            foreach (char ch in row)
                if ((ch == 'r' || ch == 'b') && seen.Add(ch))
                    yield return ch;
    }

    private static Color TileColor(char c) => c == 'r' ? ColRedTile : ColBlueTile;

    private static string ColorName(char c) => c == 'r' ? "ROT" : "BLAU";

    private void ResetRobotToStart()
    {
        _robotRow = _startRow;
        _robotCol = _startCol;
        _robotDir = _startDir;
        if (_robot != null)
        {
            _robot.Position = CellCenter(_startRow, _startCol);
            _robot.Rotation = _robotDir * (Mathf.Pi / 2f);
            _robot.Scale = Vector2.One;
            _robot.Modulate = Colors.White;
        }
    }

    private Vector2 CellCenter(int row, int col) =>
        _gridOrigin + new Vector2((col + 0.5f) * _cellSize, (row + 0.5f) * _cellSize);

    private bool InBounds(int r, int c) => r >= 0 && r < _rows && c >= 0 && c < _cols;

    private bool IsWall(int r, int c) => _level.Map[r][c] == '#';

    private void SetEditingEnabled(bool enabled)
    {
        if (IsInstanceValid(_runButton))
            _runButton.Disabled = !enabled;
        foreach (Button b in _editButtons)
            if (IsInstanceValid(b))
                b.Disabled = !enabled;
    }

    private void SetFeedback(string text, Color color)
    {
        _feedback.Text = text;
        _feedback.AddThemeColorOverride("font_color", color);
    }

    private void UpdateProgressLabels()
    {
        _progressLabel.Text = $"Gelöste Level: {_best.Count}/{Levels.Count}";
    }

    // ======================================================================
    //  Onboarding / help
    // ======================================================================
    private void ToggleHint()
    {
        _hintLabel.Visible = !_hintLabel.Visible;
        _hintToggle.Text = _hintLabel.Visible ? "Tipp ausblenden" : "Tipp anzeigen";
    }

    private void ShowHelp() => _helpOverlay.Visible = true;

    private void HideHelp()
    {
        _helpOverlay.Visible = false;
        if (!FileAccess.FileExists(TutorialFlagPath))
        {
            using var f = FileAccess.Open(TutorialFlagPath, FileAccess.ModeFlags.Write);
            f?.StoreString("1");
        }
    }

    private void BuildHelpOverlay()
    {
        _helpOverlay = new Control { Visible = false };
        _helpOverlay.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_helpOverlay);

        var dim = new ColorRect { Color = new Color(0, 0, 0, 0.65f) };
        dim.SetAnchorsPreset(LayoutPreset.FullRect);
        dim.MouseFilter = MouseFilterEnum.Stop;
        _helpOverlay.AddChild(dim);

        var center = new CenterContainer();
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        _helpOverlay.AddChild(center);

        var card = new PanelContainer();
        var cardStyle = new StyleBoxFlat { BgColor = ColPanel, BorderColor = new Color("3a3f58") };
        cardStyle.SetCornerRadiusAll(14);
        cardStyle.SetBorderWidthAll(1);
        cardStyle.SetContentMarginAll(30);
        card.AddThemeStyleboxOverride("panel", cardStyle);
        center.AddChild(card);

        var box = new VBoxContainer { CustomMinimumSize = new Vector2(540, 0) };
        box.AddThemeConstantOverride("separation", 16);
        card.AddChild(box);

        var title = MakeLabel("So spielst du", 30, ColText);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        box.AddChild(title);

        box.AddChild(MakeStep("①", "Regeln festlegen", "WENN Farbfeld → DANN ↺ Links, ▲ Weiter oder ↻ Rechts."));
        box.AddChild(MakeStep("②", "Ausführen", "Der Roboter läuft von selbst und wendet deine Regeln an."));
        box.AddChild(MakeStep("③", "Beobachten & anpassen", "Fährt er falsch? Ändere die Regel – Ziel ist der Stern ★."));

        var tip = MakeLabel("Eine Regel gilt für ALLE Felder ihrer Farbe.", 14, ColMuted);
        tip.HorizontalAlignment = HorizontalAlignment.Center;
        box.AddChild(tip);

        var ok = new Button { Text = "Verstanden", CustomMinimumSize = new Vector2(200, 46) };
        ok.AddThemeFontSizeOverride("font_size", 18);
        ok.AddThemeColorOverride("font_color", ColGood);
        ok.Pressed += HideHelp;
        var okWrap = new CenterContainer();
        okWrap.AddChild(ok);
        box.AddChild(okWrap);
    }

    private Control MakeStep(string number, string title, string desc)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 16);

        var num = MakeLabel(number, 32, ColGoal);
        num.CustomMinimumSize = new Vector2(44, 0);
        row.AddChild(num);

        var col = new VBoxContainer();
        col.AddChild(MakeLabel(title, 18, ColText));
        var d = MakeLabel(desc, 14, ColMuted);
        d.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        d.CustomMinimumSize = new Vector2(440, 0);
        col.AddChild(d);
        row.AddChild(col);

        return row;
    }

    // Flat, rounded "ghost" style that matches the dark UI.
    private static void StyleGhostButton(Button b)
    {
        b.AddThemeFontSizeOverride("font_size", 15);
        b.AddThemeColorOverride("font_color", new Color("9aa0b5"));
        b.AddThemeColorOverride("font_hover_color", ColText);
        b.AddThemeColorOverride("font_pressed_color", ColText);

        StyleBoxFlat MakeBox(Color bg, Color border)
        {
            var sb = new StyleBoxFlat { BgColor = bg, BorderColor = border };
            sb.SetCornerRadiusAll(8);
            sb.SetBorderWidthAll(1);
            sb.SetContentMarginAll(6);
            return sb;
        }

        b.AddThemeStyleboxOverride("normal", MakeBox(new Color("2e3350"), new Color("4a5176")));
        b.AddThemeStyleboxOverride("hover", MakeBox(new Color("3a4163"), new Color("06d6a0")));
        b.AddThemeStyleboxOverride("pressed", MakeBox(new Color("1b1d29"), new Color("06d6a0")));
        b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
    }

    // ---- Factory helpers ----
    private static Label MakeLabel(string text, int size, Color color)
    {
        var l = new Label { Text = text };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color);
        return l;
    }

    private Control MakeSectionHeader(string number, string title)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        var num = MakeLabel(number, 20, ColGoal);
        row.AddChild(num);
        row.AddChild(MakeLabel(title, 18, ColText));
        return row;
    }

    private Button MakeActionButton(string text, Color tint, System.Action onPressed)
    {
        var b = new Button { Text = text, CustomMinimumSize = new Vector2(146, 44) };
        b.AddThemeFontSizeOverride("font_size", 16);
        b.AddThemeColorOverride("font_color", tint);
        b.Pressed += onPressed;
        return b;
    }

    // ======================================================================
    //  Persistence
    // ======================================================================
    private void LoadProgress()
    {
        if (!FileAccess.FileExists(SavePath)) return;
        using var f = FileAccess.Open(SavePath, FileAccess.ModeFlags.Read);
        if (f == null) return;

        Variant parsed = Json.ParseString(f.GetAsText());
        if (parsed.VariantType != Variant.Type.Dictionary) return;

        var dict = parsed.AsGodotDictionary();
        foreach (Variant key in dict.Keys)
        {
            if (int.TryParse(key.ToString(), out int lvl))
                _best[lvl] = (int)dict[key];
        }
    }

    private void SaveProgress()
    {
        var dict = new Godot.Collections.Dictionary();
        foreach (var kv in _best)
            dict[kv.Key.ToString()] = kv.Value;

        using var f = FileAccess.Open(SavePath, FileAccess.ModeFlags.Write);
        f?.StoreString(Json.Stringify(dict));
    }
}
