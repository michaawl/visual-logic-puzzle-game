using Godot;
using System.Collections.Generic;

// Loops - the second game mode of the Visual Logic Puzzle prototype.
//
// Concept taught: ITERATION. Instead of writing a long flat sequence, the player
// builds a short *loop body* (a few commands) and chooses how often it repeats.
// The robot then runs the body N times on a grid. Every level has a perfectly
// periodic path (corridor, staircase, zig-zag), so a tiny body repeated many
// times solves a large maze - the core "aha" of loops.
//
// As in the robot mode the whole UI is built programmatically so the scene stays
// self-contained and easy to extend.
public partial class LoopsManager : Control
{
    // ---- Layout (within the 1280x720 design viewport) ----
    private const float GridAreaX = 40f;
    private const float GridAreaY = 110f;
    private const float GridAreaW = 700f;
    private const float GridAreaH = 540f;
    private const float PanelX = 780f;
    private const float PanelW = 460f;

    // ---- Palette (kept in sync with the robot mode for a consistent look) ----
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
    private static readonly Color ColLoop = new("8a7dff"); // distinct accent for the loop frame

    // ---- Scene nodes ----
    private Node2D _board;
    private Polygon2D _robot;
    private VBoxContainer _bodyList;
    private Label _levelTitle;
    private Label _hintLabel;
    private Button _hintToggle;
    private Label _feedback;
    private Label _progressLabel;
    private Label _bestLabel;
    private Label _countLabel;
    private Label _loopHeader;
    private Label _bodyCountLabel;
    private Button _runButton;
    private Button _nextButton;
    private Control _helpOverlay;
    private readonly List<Button> _editButtons = new();
    private readonly List<Button> _paletteButtons = new();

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

    // ---- Program: a single loop = body repeated _repeatCount times ----
    private readonly List<CommandType> _body = new();
    private int _repeatCount = 2;
    private const int MinRepeat = 1;
    private const int MaxRepeat = 20;
    private bool _running;

    // ---- Persistence (separate from the robot mode) ----
    private const string SavePath = "user://loops_progress.json";
    private const string TutorialFlagPath = "user://loops_tutorial_seen.flag";
    private readonly Dictionary<int, int> _best = new(); // levelIndex -> smallest loop body used

    // Direction deltas: 0=N,1=E,2=S,3=W  ->  (rowDelta, colDelta)
    private static readonly (int dr, int dc)[] Dirs = { (-1, 0), (0, 1), (1, 0), (0, -1) };

    // ---- Levels: every path is periodic so body x N reaches the goal exactly ----
    private static readonly List<Level> Levels = new()
    {
        new Level(
            "Der lange Gang",
            "Statt 'Vorwärts' siebenmal zu schreiben: ein ▲ in die Schleife und 7× wiederholen.",
            1, // facing East
            "S......G"),

        new Level(
            "Die Treppe",
            "Ein Treppenschritt wiederholt sich: ▲ ↺ ▲ ↻ ergibt eine Stufe. Wie oft brauchst du sie?",
            1,
            "####G",
            "###..",
            "##..#",
            "#..##",
            "S.###"),

        new Level(
            "Großer Zickzack",
            "Dieselbe kurze Schleife – nur öfter wiederholt. So lösen Schleifen auch große Wege.",
            1,
            "S.#####",
            "#..####",
            "##..###",
            "###..##",
            "####..#",
            "#####..",
            "######G"),
    };

    // Per-level cap on the body size. It is deliberately smaller than the full
    // path, so a flat, loop-free solution cannot fit - the repetitions are the
    // only way to the goal.
    private static readonly int[] BodyLimits = { 2, 4, 4 };
    private int BodyLimit => BodyLimits[_levelIndex];

    public override void _Ready()
    {
        LoadProgress();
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
            Text = "Schleifen",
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

        // Compact layout: everything must fit into the 720px viewport, otherwise
        // the feedback and the next-level button end up below the screen edge.
        var panel = new VBoxContainer
        {
            Position = new Vector2(PanelX, 36),
            CustomMinimumSize = new Vector2(PanelW, 0),
        };
        panel.AddThemeConstantOverride("separation", 8);
        AddChild(panel);

        _levelTitle = MakeLabel("", 24, ColText);
        panel.AddChild(_levelTitle);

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

        // Step 1: pick the commands that go inside the loop.
        panel.AddChild(MakeSectionHeader("①", "Baue den Schleifen-Körper"));

        var palette = new HBoxContainer();
        palette.AddThemeConstantOverride("separation", 10);
        palette.AddChild(MakePaletteButton("▲", "Vorwärts", ColRobot, () => AddCommand(CommandType.Forward)));
        palette.AddChild(MakePaletteButton("↺", "Links", ColGoal, () => AddCommand(CommandType.TurnLeft)));
        palette.AddChild(MakePaletteButton("↻", "Rechts", ColAccent, () => AddCommand(CommandType.TurnRight)));
        panel.AddChild(palette);

        // The loop frame: a header + the body rows inside a coloured box, so the
        // "repeat wraps these commands" idea is visible at a glance.
        var loopFrame = new PanelContainer();
        var frameStyle = new StyleBoxFlat { BgColor = new Color("1b1d29"), BorderColor = ColLoop };
        frameStyle.SetCornerRadiusAll(10);
        frameStyle.SetBorderWidthAll(2);
        frameStyle.SetContentMarginAll(12);
        loopFrame.AddThemeStyleboxOverride("panel", frameStyle);
        loopFrame.CustomMinimumSize = new Vector2(PanelW, 0);
        panel.AddChild(loopFrame);

        var frameBox = new VBoxContainer();
        frameBox.AddThemeConstantOverride("separation", 6);
        loopFrame.AddChild(frameBox);

        // Header row of the loop box: "Wiederhole [−] 2× [+]" plus the body
        // counter - the repeat count sits directly on the loop it controls.
        var headerRow = new HBoxContainer();
        headerRow.AddThemeConstantOverride("separation", 8);
        frameBox.AddChild(headerRow);

        _loopHeader = MakeLabel("Wiederhole", 17, ColLoop);
        _loopHeader.VerticalAlignment = VerticalAlignment.Center;
        headerRow.AddChild(_loopHeader);

        headerRow.AddChild(MakeStepperButton("−", () => ChangeCount(-1)));
        _countLabel = MakeLabel("2×", 20, ColText);
        _countLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _countLabel.VerticalAlignment = VerticalAlignment.Center;
        _countLabel.CustomMinimumSize = new Vector2(52, 40);
        headerRow.AddChild(_countLabel);
        headerRow.AddChild(MakeStepperButton("+", () => ChangeCount(1)));

        _bodyCountLabel = MakeLabel("", 14, ColMuted);
        _bodyCountLabel.HorizontalAlignment = HorizontalAlignment.Right;
        _bodyCountLabel.VerticalAlignment = VerticalAlignment.Center;
        _bodyCountLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        headerRow.AddChild(_bodyCountLabel);

        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(PanelW - 24, 130) };
        _bodyList = new VBoxContainer { CustomMinimumSize = new Vector2(PanelW - 40, 0) };
        _bodyList.AddThemeConstantOverride("separation", 4);
        scroll.AddChild(_bodyList);
        frameBox.AddChild(scroll);

        // Step 2: run.
        panel.AddChild(MakeSectionHeader("②", "Ausführen"));

        var controls = new HBoxContainer();
        controls.AddThemeConstantOverride("separation", 10);
        _runButton = MakeActionButton("▶ Ausführen", ColGood, OnRun);
        controls.AddChild(_runButton);
        controls.AddChild(MakeActionButton("↺ Zurücksetzen", new Color("4a4f6e"), OnReset));
        controls.AddChild(MakeActionButton("Leeren", new Color("4a4f6e"), OnClear));
        panel.AddChild(controls);

        _feedback = MakeLabel("", 17, ColText);
        _feedback.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _feedback.CustomMinimumSize = new Vector2(PanelW, 44);
        panel.AddChild(_feedback);

        _nextButton = MakeActionButton("Nächstes Level ▶", ColGoal, OnNext);
        _nextButton.Visible = false;
        panel.AddChild(_nextButton);

        _bestLabel = MakeLabel("", 14, ColMuted);
        panel.AddChild(_bestLabel);

        _progressLabel = MakeLabel("", 14, ColMuted);
        panel.AddChild(_progressLabel);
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
        _body.Clear();
        _repeatCount = 2;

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

        BuildBoard();
        ResetRobotToStart();
        RefreshLoopView();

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
    //  Program editing
    // ======================================================================
    private void AddCommand(CommandType cmd)
    {
        if (_running) return;
        if (_body.Count >= BodyLimit)
        {
            SetFeedback(
                $"Der Körper darf hier höchstens {BodyLimit} Befehle haben – erhöhe stattdessen die Wiederholungen.",
                ColWarn);
            return;
        }
        _body.Add(cmd);
        OnProgramChanged();
    }

    private void RemoveCommand(int index)
    {
        if (_running || index < 0 || index >= _body.Count) return;
        _body.RemoveAt(index);
        OnProgramChanged();
    }

    private void ChangeCount(int delta)
    {
        if (_running) return;
        int next = Mathf.Clamp(_repeatCount + delta, MinRepeat, MaxRepeat);
        if (next == _repeatCount) return;
        _repeatCount = next;
        OnProgramChanged();
    }

    // Any edit invalidates a previous solve and re-parks the robot at the start.
    private void OnProgramChanged()
    {
        if (_solved) { _solved = false; _nextButton.Visible = false; }
        ResetRobotToStart();
        SetFeedback("", ColText);
        RefreshLoopView();
    }

    private void RefreshLoopView()
    {
        _countLabel.Text = $"{_repeatCount}×";
        _bodyCountLabel.Text = $"Körper: {_body.Count}/{BodyLimit}";

        foreach (Node child in _bodyList.GetChildren())
            child.QueueFree();

        if (_body.Count == 0)
            _bodyList.AddChild(MakeLabel("(Schleifen-Körper ist leer)", 14, new Color("6b7088")));

        for (int i = 0; i < _body.Count; i++)
        {
            int idx = i;
            _bodyList.AddChild(MakeBodyRow(i + 1, _body[i], () => RemoveCommand(idx)));
        }

        RefreshPaletteState();
    }

    // Grey the command cards out once the body is full, so the limit is
    // visible before the player even clicks.
    private void RefreshPaletteState()
    {
        bool full = _body.Count >= BodyLimit;
        foreach (Button b in _paletteButtons)
            if (IsInstanceValid(b))
                b.Disabled = full;
    }

    private static string Describe(CommandType c) => c switch
    {
        CommandType.Forward => "▲ Vorwärts",
        CommandType.TurnLeft => "↺ Links drehen",
        CommandType.TurnRight => "↻ Rechts drehen",
        _ => "?",
    };

    // ======================================================================
    //  Execution (animated; body runs _repeatCount times)
    // ======================================================================
    private async void OnRun()
    {
        if (_running) return;
        if (_body.Count == 0)
        {
            SetFeedback("Lege zuerst Befehle in die Schleife (▲ ↺ ↻).", ColWarn);
            return;
        }

        _running = true;
        SetEditingEnabled(false);
        ResetRobotToStart();
        SetFeedback("Läuft …", ColText);

        try
        {
            bool crashed = false;
            bool reachedGoal = false;
            for (int rep = 0; rep < _repeatCount && !crashed && !reachedGoal; rep++)
            {
                SetFeedback($"Durchlauf {rep + 1} von {_repeatCount} …", ColText);
                foreach (CommandType cmd in _body)
                {
                    if (cmd == CommandType.Forward)
                    {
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

                        // Reaching the star counts immediately - the loop does
                        // not have to end exactly on the goal cell.
                        if (nr == _goalRow && nc == _goalCol)
                        {
                            reachedGoal = true;
                            break;
                        }
                    }
                    else
                    {
                        int step = cmd == CommandType.TurnRight ? 1 : 3;
                        _robotDir = (_robotDir + step) % 4;
                        float delta = (cmd == CommandType.TurnRight ? 1f : -1f) * (Mathf.Pi / 2f);
                        await Rotate(delta);
                    }
                }
            }

            if (crashed)
                SetFeedback("Gegen eine Wand gefahren! Passt der Schleifen-Körper zum Muster?", ColAccent);
            else if (reachedGoal)
                Win();
            else if (_repeatCount < MaxRepeat && WouldReachGoalWithMoreReps())
                SetFeedback("Fast! Der Körper stimmt – erhöhe die Anzahl der Wiederholungen.", ColWarn);
            else
                SetFeedback("Fast! Ziel nicht erreicht – passe Körper oder Anzahl an.", ColWarn);
        }
        finally
        {
            _running = false;
            SetEditingEnabled(true);
            RefreshPaletteState(); // keep a full body greyed out after the run
        }
    }

    // Pedagogical hint helper: if the same body run more often would land on the
    // goal, nudge the player towards the repeat counter instead of the body.
    private bool WouldReachGoalWithMoreReps()
    {
        int r = _startRow, c = _startCol, dir = _startDir;
        for (int rep = 0; rep < MaxRepeat; rep++)
        {
            foreach (CommandType cmd in _body)
            {
                if (cmd == CommandType.Forward)
                {
                    var (dr, dc) = Dirs[dir];
                    int nr = r + dr, nc = c + dc;
                    if (!InBounds(nr, nc) || IsWall(nr, nc)) return false;
                    r = nr; c = nc;
                    if (r == _goalRow && c == _goalCol) return rep + 1 > _repeatCount;
                }
                else
                {
                    dir = (dir + (cmd == CommandType.TurnRight ? 1 : 3)) % 4;
                }
            }
        }
        return false;
    }

    private async System.Threading.Tasks.Task MoveTo(Vector2 target)
    {
        var t = CreateTween();
        t.TweenProperty(_robot, "position", target, 0.22)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        await ToSignal(t, Tween.SignalName.Finished);
    }

    private async System.Threading.Tasks.Task Rotate(float delta)
    {
        var t = CreateTween();
        t.TweenProperty(_robot, "rotation", _robot.Rotation + delta, 0.18)
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
        await ToSignal(t, Tween.SignalName.Finished);
    }

    private async System.Threading.Tasks.Task Bump()
    {
        var (dr, dc) = Dirs[_robotDir];
        Vector2 here = CellCenter(_robotRow, _robotCol);
        Vector2 into = CellCenter(_robotRow + dr, _robotCol + dc);
        Vector2 partial = here.Lerp(into, 0.35f);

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
        SetFeedback($"Gelöst! {_body.Count} Befehle × {_repeatCount} Wiederholungen.", ColGood);

        // "Best" rewards the tightest loop body (the essence of iteration).
        if (!_best.TryGetValue(_levelIndex, out int prev) || _body.Count < prev)
        {
            _best[_levelIndex] = _body.Count;
            SaveProgress();
        }

        // After the last level the button leads back to the menu instead.
        bool isLast = _levelIndex >= Levels.Count - 1;
        _nextButton.Text = isLast ? "Zurück zum Menü" : "Nächstes Level ▶";
        _nextButton.Visible = true;
        if (isLast)
            SetFeedback("Alle Schleifen-Level gelöst!", ColGood);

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

    private void OnClear()
    {
        if (_running) return;
        _body.Clear();
        _repeatCount = 2;
        _solved = false;
        _nextButton.Visible = false;
        ResetRobotToStart();
        SetFeedback("", ColText);
        RefreshLoopView();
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
        _bestLabel.Text = _best.TryGetValue(_levelIndex, out int b)
            ? $"Kürzeste Schleife: {b} Befehle"
            : "Kürzeste Schleife: –";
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

        var box = new VBoxContainer { CustomMinimumSize = new Vector2(560, 0) };
        box.AddThemeConstantOverride("separation", 16);
        card.AddChild(box);

        var title = MakeLabel("So funktionieren Schleifen", 30, ColText);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        box.AddChild(title);

        var intro = MakeLabel(
            "Eine Schleife wiederholt dieselben Befehle mehrmals – so musst du sie nur einmal bauen.",
            15, ColMuted);
        intro.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        intro.HorizontalAlignment = HorizontalAlignment.Center;
        box.AddChild(intro);

        box.AddChild(MakeStep("①", "Schleifen-Körper bauen", "Tippe ▲ ↺ ↻ – der Platz im Körper ist begrenzt!"));
        box.AddChild(MakeStep("②", "Wiederholungen wählen", "Mit − und + im Kasten festlegen, wie oft der Körper läuft."));
        box.AddChild(MakeStep("③", "Ausführen", "▶ startet den Roboter – erreicht er den Stern ★, ist das Level gelöst."));

        var tip = MakeLabel("Auf eine Zeile im Kasten klicken entfernt sie wieder.", 14, ColMuted);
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

        var num = MakeLabel(number, 32, ColLoop);
        num.CustomMinimumSize = new Vector2(44, 0);
        row.AddChild(num);

        var col = new VBoxContainer();
        col.AddChild(MakeLabel(title, 18, ColText));
        col.AddChild(MakeLabel(desc, 14, ColMuted));
        row.AddChild(col);

        return row;
    }

    // ======================================================================
    //  Factory / styling helpers
    // ======================================================================
    private Control MakeSectionHeader(string number, string title)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        row.AddChild(MakeLabel(number, 20, ColGoal));
        row.AddChild(MakeLabel(title, 18, ColText));
        return row;
    }

    private Button MakePaletteButton(string symbol, string label, Color tint, System.Action onPressed)
    {
        var b = new Button
        {
            Text = $"{symbol}\n{label}",
            TooltipText = label,
            CustomMinimumSize = new Vector2(146, 72),
        };
        b.AddThemeFontSizeOverride("font_size", 24);
        b.AddThemeColorOverride("font_color", tint);
        b.AddThemeColorOverride("font_hover_color", ColText);
        b.AddThemeColorOverride("font_pressed_color", ColText);

        StyleBoxFlat Box(Color bg, Color border)
        {
            var sb = new StyleBoxFlat { BgColor = bg, BorderColor = border };
            sb.SetCornerRadiusAll(12);
            sb.SetBorderWidthAll(2);
            sb.SetContentMarginAll(8);
            return sb;
        }

        b.AddThemeStyleboxOverride("normal", Box(new Color("2b2f44"), tint));
        b.AddThemeStyleboxOverride("hover", Box(tint.Darkened(0.35f), tint));
        b.AddThemeStyleboxOverride("pressed", Box(new Color("1b1d29"), tint));
        b.AddThemeStyleboxOverride("disabled", Box(new Color("232636"), new Color("3a3f58")));
        b.AddThemeColorOverride("font_disabled_color", new Color("6b7088"));
        b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());

        b.Pressed += onPressed;
        _editButtons.Add(b);
        _paletteButtons.Add(b);
        return b;
    }

    private Button MakeStepperButton(string text, System.Action onPressed)
    {
        var b = new Button { Text = text, CustomMinimumSize = new Vector2(44, 40) };
        b.AddThemeFontSizeOverride("font_size", 22);
        b.AddThemeColorOverride("font_color", ColText);

        StyleBoxFlat Box(Color bg, Color border)
        {
            var sb = new StyleBoxFlat { BgColor = bg, BorderColor = border };
            sb.SetCornerRadiusAll(12);
            sb.SetBorderWidthAll(2);
            return sb;
        }

        b.AddThemeStyleboxOverride("normal", Box(new Color("2b2f44"), ColLoop));
        b.AddThemeStyleboxOverride("hover", Box(ColLoop.Darkened(0.35f), ColLoop));
        b.AddThemeStyleboxOverride("pressed", Box(new Color("1b1d29"), ColLoop));
        b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());

        b.Pressed += onPressed;
        _editButtons.Add(b);
        return b;
    }

    private Button MakeBodyRow(int number, CommandType cmd, System.Action onPressed)
    {
        var btn = new Button
        {
            Text = $"   {number}     {Describe(cmd)}",
            TooltipText = "Klick zum Entfernen",
            CustomMinimumSize = new Vector2(PanelW - 60, 38),
        };
        btn.AddThemeFontSizeOverride("font_size", 16);
        btn.Alignment = HorizontalAlignment.Left;
        btn.AddThemeColorOverride("font_color", ColText);
        btn.AddThemeColorOverride("font_hover_color", ColText);

        StyleBoxFlat Box(Color bg, Color border)
        {
            var sb = new StyleBoxFlat { BgColor = bg, BorderColor = border };
            sb.SetCornerRadiusAll(8);
            sb.SetBorderWidthAll(1);
            sb.ContentMarginLeft = 12;
            sb.ContentMarginRight = 12;
            sb.ContentMarginTop = 5;
            sb.ContentMarginBottom = 5;
            return sb;
        }

        btn.AddThemeStyleboxOverride("normal", Box(new Color("2b2f44"), new Color("3a3f58")));
        btn.AddThemeStyleboxOverride("hover", Box(new Color("3a3050"), ColAccent));
        btn.AddThemeStyleboxOverride("pressed", Box(new Color("1b1d29"), ColAccent));
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        btn.Pressed += onPressed;
        return btn;
    }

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

    private static Label MakeLabel(string text, int size, Color color)
    {
        var l = new Label { Text = text };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color);
        return l;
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
