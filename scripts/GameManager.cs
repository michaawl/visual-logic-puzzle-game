using Godot;
using System.Collections.Generic;

// Visual Logic Puzzle Game - core prototype controller.
//
// Mechanic: the player builds a sequence of visual commands (Forward / Turn Left /
// Turn Right) and runs it. A robot executes the program step by step on a grid and
// tries to reach the goal. This teaches sequencing, decomposition and debugging
// without any code or syntax - the focus of the IdX project plan.
//
// The whole UI is built programmatically so the prototype is self-contained and
// easy to extend (no scene wiring needed).
public partial class GameManager : Control
{
    // ---- Layout (within the 1280x720 design viewport) ----
    private const float GridAreaX = 40f;
    private const float GridAreaY = 110f;
    private const float GridAreaW = 700f;
    private const float GridAreaH = 540f;
    private const float PanelX = 780f;
    private const float PanelW = 460f;

    // ---- Palette ----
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

    // ---- Scene nodes ----
    private Node2D _board;
    private Polygon2D _robot;
    private VBoxContainer _programList;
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

    private readonly List<CommandType> _program = new();
    private bool _running;

    // Audio feedback (moving, crashing, solving).
    private Sfx _sfx;

    // ---- Persistence (progress across sessions) ----
    private const string SavePath = "user://progress.json";
    private const string TutorialFlagPath = "user://tutorial_seen.flag";
    private readonly Dictionary<int, int> _best = new(); // levelIndex -> fewest commands used

    // Direction deltas: 0=N,1=E,2=S,3=W  ->  (rowDelta, colDelta)
    private static readonly (int dr, int dc)[] Dirs = { (-1, 0), (0, 1), (1, 0), (0, -1) };

    public override void _Ready()
    {
        LoadProgress();
        _sfx = new Sfx();
        AddChild(_sfx);
        BuildUi();
        LoadLevel(0);

        // Show the how-to overlay automatically on the very first launch.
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

        // ---- Header bar over the board column (delineates nav + title) ----
        const float barH = 66f;
        const float barW = 744f; // stops before the right side panel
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
            Text = "Roboter-Programmierung",
            Position = new Vector2(GridAreaX + 156, 0),
            Size = new Vector2(barW - GridAreaX - 156, barH),
        };
        header.AddThemeFontSizeOverride("font_size", 28);
        header.AddThemeColorOverride("font_color", ColText);
        header.VerticalAlignment = VerticalAlignment.Center;
        AddChild(header);

        // Board container (cleared and rebuilt on every level load).
        _board = new Node2D();
        AddChild(_board);

        BuildSidePanel();

        // "?" info button, top-right corner of the panel. Added after the panel so
        // it draws on top. Reopens the how-to overlay at any time.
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

        BuildHelpOverlay(); // hidden by default, drawn on top of everything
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
        panel.AddThemeConstantOverride("separation", 10);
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

        panel.AddChild(MakeSectionHeader("①", "Tippe auf eine der 3 Karten"));

        var palette = new HBoxContainer();
        palette.AddThemeConstantOverride("separation", 10);
        palette.AddChild(MakePaletteButton("▲", "Vorwärts", ColRobot, () => AddCommand(CommandType.Forward)));
        palette.AddChild(MakePaletteButton("↺", "Links", ColGoal, () => AddCommand(CommandType.TurnLeft)));
        palette.AddChild(MakePaletteButton("↻", "Rechts", ColAccent, () => AddCommand(CommandType.TurnRight)));
        panel.AddChild(palette);

        panel.AddChild(MakeSectionHeader("②", "Deine Abfolge"));

        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(PanelW, 190),
        };
        var scrollBg = new ColorRect { Color = new Color("1b1d29"), Size = new Vector2(PanelW, 190) };
        scrollBg.MouseFilter = MouseFilterEnum.Ignore;
        scroll.AddChild(scrollBg);
        _programList = new VBoxContainer { CustomMinimumSize = new Vector2(PanelW - 16, 0) };
        _programList.AddThemeConstantOverride("separation", 4);
        scroll.AddChild(_programList);
        panel.AddChild(scroll);

        panel.AddChild(MakeSectionHeader("③", "Ausführen"));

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

        _bestLabel = MakeLabel("", 14, new Color("9aa0b5"));
        panel.AddChild(_bestLabel);

        _progressLabel = MakeLabel("", 14, new Color("9aa0b5"));
        panel.AddChild(_progressLabel);
    }

    // ======================================================================
    //  Level loading
    // ======================================================================
    private void LoadLevel(int index)
    {
        _levelIndex = index;
        _level = LevelLibrary.Levels[index];
        _solved = false;
        _running = false;
        _program.Clear();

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
        RefreshProgramList();

        _levelTitle.Text = $"Level {index + 1}/{LevelLibrary.Levels.Count}: {_level.Name}";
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
    //  Program editing
    // ======================================================================
    private void AddCommand(CommandType cmd)
    {
        if (_running) return;
        _program.Add(cmd);
        if (_solved) { _solved = false; _nextButton.Visible = false; }
        ResetRobotToStart();
        SetFeedback("", ColText);
        RefreshProgramList();
    }

    private void RefreshProgramList()
    {
        foreach (Node child in _programList.GetChildren())
            child.QueueFree();

        if (_program.Count == 0)
        {
            var empty = MakeLabel("(noch keine Befehle)", 14, new Color("6b7088"));
            _programList.AddChild(empty);
            return;
        }

        for (int i = 0; i < _program.Count; i++)
        {
            int idx = i;
            _programList.AddChild(MakeProgramRow(i + 1, _program[i], () => RemoveCommand(idx)));
        }
    }

    // A single sequence step rendered as a bordered "card": number badge on the
    // left, the command, and an ✕ to remove it. The whole card is clickable.
    private Button MakeProgramRow(int number, CommandType cmd, System.Action onPressed)
    {
        var btn = new Button
        {
            Text = $"   {number}     {Describe(cmd)}",
            TooltipText = "Klick zum Entfernen",
            CustomMinimumSize = new Vector2(PanelW - 24, 42),
        };
        btn.AddThemeFontSizeOverride("font_size", 17);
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
            sb.ContentMarginTop = 6;
            sb.ContentMarginBottom = 6;
            return sb;
        }

        btn.AddThemeStyleboxOverride("normal", Box(new Color("2b2f44"), new Color("3a3f58")));
        btn.AddThemeStyleboxOverride("hover", Box(new Color("3a3050"), ColAccent));
        btn.AddThemeStyleboxOverride("pressed", Box(new Color("1b1d29"), ColAccent));
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        btn.Pressed += onPressed;
        return btn;
    }

    private void RemoveCommand(int index)
    {
        if (_running || index < 0 || index >= _program.Count) return;
        _program.RemoveAt(index);
        if (_solved) { _solved = false; _nextButton.Visible = false; }
        ResetRobotToStart();
        SetFeedback("", ColText);
        RefreshProgramList();
    }

    private static string Describe(CommandType c) => c switch
    {
        CommandType.Forward => "▲ Vorwärts",
        CommandType.TurnLeft => "↺ Links drehen",
        CommandType.TurnRight => "↻ Rechts drehen",
        _ => "?",
    };

    // ======================================================================
    //  Execution (animated, step by step)
    // ======================================================================
    private async void OnRun()
    {
        if (_running) return;
        if (_program.Count == 0)
        {
            SetFeedback("Füge zuerst Befehle hinzu (▲ Vorwärts, ↺ Links, ↻ Rechts).", ColWarn);
            return;
        }

        _running = true;
        SetEditingEnabled(false);
        ResetRobotToStart();
        SetFeedback("Läuft …", ColText);

        try
        {
            bool crashed = false;
            foreach (CommandType cmd in _program)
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
                }
                else
                {
                    int step = cmd == CommandType.TurnRight ? 1 : 3;
                    _robotDir = (_robotDir + step) % 4;
                    float delta = (cmd == CommandType.TurnRight ? 1f : -1f) * (Mathf.Pi / 2f);
                    await Rotate(delta);
                }
            }

            if (crashed)
                SetFeedback("Gegen eine Wand gefahren! Prüfe deine Reihenfolge.", ColAccent);
            else if (_robotRow == _goalRow && _robotCol == _goalCol)
                Win();
            else
            {
                _sfx?.Fail();
                SetFeedback("Fast! Der Roboter hat das Ziel nicht erreicht.", ColWarn);
            }
        }
        finally
        {
            // Always release the lock so the player can keep editing,
            // even if a step was interrupted.
            _running = false;
            SetEditingEnabled(true);
        }
    }

    private async System.Threading.Tasks.Task MoveTo(Vector2 target)
    {
        _sfx?.Move();
        var t = CreateTween();
        t.TweenProperty(_robot, "position", target, 0.25)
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
        SetFeedback($"Geschafft mit {_program.Count} Befehlen!", ColGood);

        if (!_best.TryGetValue(_levelIndex, out int prev) || _program.Count < prev)
        {
            _best[_levelIndex] = _program.Count;
            SaveProgress();
        }

        // After the last level the button leads back to the menu instead.
        bool isLast = _levelIndex >= LevelLibrary.Levels.Count - 1;
        _nextButton.Text = isLast ? "Zurück zum Menü" : "Nächstes Level ▶";
        _nextButton.Visible = true;
        if (isLast)
            SetFeedback($"Alle Level gelöst! Letztes mit {_program.Count} Befehlen.", ColGood);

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

    private void OnClear()
    {
        if (_running) return;
        _program.Clear();
        _solved = false;
        _nextButton.Visible = false;
        ResetRobotToStart();
        SetFeedback("", ColText);
        RefreshProgramList();
    }

    private void OnNext()
    {
        if (_running) return;
        if (_levelIndex < LevelLibrary.Levels.Count - 1)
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
        _progressLabel.Text = $"Gelöste Level: {_best.Count}/{LevelLibrary.Levels.Count}";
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
        // Remember that the player has seen the intro so it won't auto-open again.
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
        dim.MouseFilter = MouseFilterEnum.Stop; // swallow clicks behind the overlay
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

        box.AddChild(MakeStep("①", "Befehle wählen", "▲ Vorwärts · ↺ Links · ↻ Rechts"));
        box.AddChild(MakeStep("②", "Reihenfolge bauen", "Jeder Klick erscheint als nummerierte Zeile."));
        box.AddChild(MakeStep("③", "Ausführen", "▶ startet den Roboter – Ziel ist der Stern ★."));

        var tip = MakeLabel("Auf eine Zeile klicken entfernt sie wieder.", 14, ColMuted);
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
        col.AddChild(MakeLabel(desc, 14, ColMuted));
        row.AddChild(col);

        return row;
    }

    // Flat, rounded "ghost" style that matches the dark UI (used for the back button).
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

        var normal = MakeBox(new Color("2e3350"), new Color("4a5176"));
        var hover = MakeBox(new Color("3a4163"), new Color("06d6a0"));
        var pressed = MakeBox(new Color("1b1d29"), new Color("06d6a0"));

        b.AddThemeStyleboxOverride("normal", normal);
        b.AddThemeStyleboxOverride("hover", hover);
        b.AddThemeStyleboxOverride("pressed", pressed);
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

    // A small numbered section header ("①  Tippe auf …") that breaks the panel
    // into clear, ordered steps.
    private Control MakeSectionHeader(string number, string title)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        var num = MakeLabel(number, 20, ColGoal);
        row.AddChild(num);
        row.AddChild(MakeLabel(title, 18, ColText));
        return row;
    }

    // A command "card": big symbol over its name, in its own accent colour and a
    // matching border so it clearly reads as a tappable button.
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
        b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());

        b.Pressed += onPressed;
        _editButtons.Add(b);
        return b;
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
