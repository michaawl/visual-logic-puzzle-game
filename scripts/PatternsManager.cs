using Godot;
using System.Collections.Generic;

// Patterns - the fourth game mode of the Visual Logic Puzzle prototype.
//
// Concept taught: PATTERN RECOGNITION. A row of shapes follows a hidden rule
// (AB, ABC, AAB, ABBA ...). The last cells are covered with "?" - the player
// has to recognise the rule and fill the gaps from a palette of shapes.
//
// Feedback is deliberately NOT binary: on "Prüfen" every correct cell locks in
// green and stays, only wrong guesses flash red and are cleared. So each
// attempt narrows the problem down instead of throwing everything away -
// exactly the incremental-feedback idea from the project plan.
//
// As in the other modes the whole UI is built programmatically so the scene
// stays self-contained and easy to extend.
public partial class PatternsManager : Control
{
    // ---- Palette (kept in sync with the other modes for a consistent look) ----
    private static readonly Color ColBackground = new("1b1d29");
    private static readonly Color ColPanel = new("242736");
    private static readonly Color ColText = new("eef0f6");
    private static readonly Color ColMuted = new("9aa0b5");
    private static readonly Color ColGood = new("06d6a0");
    private static readonly Color ColWarn = new("ffd166");
    private static readonly Color ColAccent = new("ef476f");
    private static readonly Color ColGoal = new("ffd166");

    // The three shapes the patterns are built from. Distinct symbol AND colour
    // so the pattern is readable regardless of colour perception.
    private static readonly Dictionary<char, (string Symbol, Color Tint)> Shapes = new()
    {
        ['A'] = ("●", new Color("06d6a0")),
        ['B'] = ("■", new Color("ffd166")),
        ['C'] = ("▲", new Color("ef476f")),
    };

    // One puzzle: a shape sequence whose last `Hidden` cells are covered.
    private class PatternLevel
    {
        public string Name { get; }
        public string Hint { get; }
        public string Sequence { get; }
        public int Hidden { get; }

        public PatternLevel(string name, string hint, string sequence, int hidden)
        {
            Name = name;
            Hint = hint;
            Sequence = sequence;
            Hidden = hidden;
        }
    }

    // Ordered by difficulty: longer periods and sneakier rules later.
    private static readonly List<PatternLevel> Levels = new()
    {
        new PatternLevel(
            "Der Wechsel",
            "Zwei Formen wechseln sich immer ab. Welche ist als Nächstes dran?",
            "ABABAB", 1),

        new PatternLevel(
            "Der Dreiklang",
            "Diesmal wiederholen sich DREI Formen im Kreis: ● ■ ▲, ● ■ ▲ …",
            "ABCABCABC", 2),

        new PatternLevel(
            "Doppelt gemoppelt",
            "Nicht jede Form kommt gleich oft vor. Zähle, wie oft ● vor jedem ■ steht.",
            "AABAABAAB", 2),

        new PatternLevel(
            "Das Spiegelbild",
            "Der Baustein ist hier vier Formen lang – und er spiegelt sich selbst.",
            "ABBAABBA", 2),
    };

    // ---- Scene nodes ----
    private Label _levelTitle;
    private Label _hintLabel;
    private Button _hintToggle;
    private Label _feedback;
    private Label _progressLabel;
    private Label _bestLabel;
    private Button _checkButton;
    private Button _nextButton;
    private HBoxContainer _patternRow;
    private Control _helpOverlay;
    private readonly List<Button> _editButtons = new();
    private readonly Dictionary<int, Button> _slotButtons = new(); // sequence index -> slot

    // ---- Level state ----
    private PatternLevel _level;
    private int _levelIndex;
    private char?[] _guess;     // player's picks for hidden cells (by sequence index)
    private bool[] _locked;     // hidden cells already confirmed correct
    private bool _solved;
    private bool _checking;
    private int _attempts;

    // ---- Persistence (separate from the other modes) ----
    private const string SavePath = "user://patterns_progress.json";
    private const string TutorialFlagPath = "user://patterns_tutorial_seen.flag";
    private readonly Dictionary<int, int> _best = new(); // levelIndex -> fewest checks

    private const float TileSize = 84f;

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
    private VBoxContainer _column;

    private void BuildUi()
    {
        var bg = new ColorRect { Color = ColBackground, Size = new Vector2(1280, 720) };
        bg.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(bg);

        const float barH = 66f;
        var bar = new ColorRect
        {
            Color = new Color("20222e"),
            Position = Vector2.Zero,
            Size = new Vector2(1280, barH),
        };
        bar.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(bar);

        var separator = new ColorRect
        {
            Color = new Color("3a3f58"),
            Position = new Vector2(0, barH),
            Size = new Vector2(1280, 2),
        };
        separator.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(separator);

        var backButton = new Button
        {
            Text = "←  Zurück",
            Position = new Vector2(40, (barH - 42) / 2f),
            Size = new Vector2(132, 42),
        };
        StyleGhostButton(backButton);
        backButton.AddThemeFontSizeOverride("font_size", 17);
        backButton.Pressed += () => GetTree().ChangeSceneToFile("res://Main.tscn");
        AddChild(backButton);

        var header = new Label
        {
            Text = "Muster",
            Position = new Vector2(196, 0),
            Size = new Vector2(600, barH),
        };
        header.AddThemeFontSizeOverride("font_size", 28);
        header.AddThemeColorOverride("font_color", ColText);
        header.VerticalAlignment = VerticalAlignment.Center;
        AddChild(header);

        var infoButton = new Button
        {
            Text = "?",
            Position = new Vector2(1280 - 74, (barH - 40) / 2f),
            Size = new Vector2(40, 40),
        };
        StyleGhostButton(infoButton);
        infoButton.AddThemeFontSizeOverride("font_size", 20);
        infoButton.TooltipText = "Anleitung anzeigen";
        infoButton.Pressed += ShowHelp;
        AddChild(infoButton);

        // ---- Centered content column ----
        var center = new CenterContainer
        {
            Position = new Vector2(0, barH + 2),
            Size = new Vector2(1280, 720 - barH - 2),
        };
        AddChild(center);

        _column = new VBoxContainer { CustomMinimumSize = new Vector2(1000, 0) };
        _column.AddThemeConstantOverride("separation", 14);
        _column.Alignment = BoxContainer.AlignmentMode.Center;
        center.AddChild(_column);

        _levelTitle = MakeLabel("", 26, ColText);
        _levelTitle.HorizontalAlignment = HorizontalAlignment.Center;
        _column.AddChild(_levelTitle);

        _hintToggle = new Button { Text = "Tipp anzeigen" };
        StyleGhostButton(_hintToggle);
        _hintToggle.Pressed += ToggleHint;
        var hintWrap = new CenterContainer();
        hintWrap.AddChild(_hintToggle);
        _column.AddChild(hintWrap);

        _hintLabel = MakeLabel("", 15, ColMuted);
        _hintLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _hintLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _hintLabel.CustomMinimumSize = new Vector2(700, 0);
        _hintLabel.Visible = false;
        _column.AddChild(_hintLabel);

        _column.AddChild(Spacer(8));

        // ---- The pattern itself (rebuilt per level) ----
        var rowWrap = new CenterContainer();
        _patternRow = new HBoxContainer();
        _patternRow.AddThemeConstantOverride("separation", 10);
        rowWrap.AddChild(_patternRow);
        _column.AddChild(rowWrap);

        _column.AddChild(Spacer(10));

        // ---- Palette: one button per shape ----
        var palLabel = MakeLabel("Tippe auf die Form, die in das nächste ? gehört:", 15, ColMuted);
        palLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _column.AddChild(palLabel);

        var palWrap = new CenterContainer();
        var palette = new HBoxContainer();
        palette.AddThemeConstantOverride("separation", 14);
        foreach (var kv in Shapes)
        {
            char shape = kv.Key;
            var b = new Button
            {
                Text = kv.Value.Symbol,
                TooltipText = "In das nächste freie ? setzen",
                CustomMinimumSize = new Vector2(96, 72),
            };
            b.AddThemeFontSizeOverride("font_size", 36);
            b.AddThemeColorOverride("font_color", kv.Value.Tint);
            b.AddThemeColorOverride("font_hover_color", ColText);
            StyleTile(b, kv.Value.Tint);
            b.Pressed += () => OnPickShape(shape);
            _editButtons.Add(b);
            palette.AddChild(b);
        }
        palWrap.AddChild(palette);
        _column.AddChild(palWrap);

        _column.AddChild(Spacer(6));

        // ---- Controls ----
        var ctrlWrap = new CenterContainer();
        var controls = new HBoxContainer();
        controls.AddThemeConstantOverride("separation", 10);
        _checkButton = MakeActionButton("✓ Prüfen", ColGood, OnCheck);
        controls.AddChild(_checkButton);
        controls.AddChild(MakeActionButton("Leeren", new Color("4a4f6e"), OnClear));
        ctrlWrap.AddChild(controls);
        _column.AddChild(ctrlWrap);

        _feedback = MakeLabel("", 18, ColText);
        _feedback.HorizontalAlignment = HorizontalAlignment.Center;
        _feedback.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _feedback.CustomMinimumSize = new Vector2(700, 50);
        _column.AddChild(_feedback);

        _nextButton = MakeActionButton("Nächstes Level ▶", ColGoal, OnNext);
        _nextButton.Visible = false;
        var nextWrap = new CenterContainer();
        nextWrap.AddChild(_nextButton);
        _column.AddChild(nextWrap);

        _bestLabel = MakeLabel("", 14, ColMuted);
        _bestLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _column.AddChild(_bestLabel);

        _progressLabel = MakeLabel("", 14, ColMuted);
        _progressLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _column.AddChild(_progressLabel);

        BuildHelpOverlay();
    }

    // ======================================================================
    //  Level loading
    // ======================================================================
    private void LoadLevel(int index)
    {
        _levelIndex = index;
        _level = Levels[index];
        _solved = false;
        _checking = false;
        _attempts = 0;
        _guess = new char?[_level.Sequence.Length];
        _locked = new bool[_level.Sequence.Length];

        BuildPatternRow();

        _levelTitle.Text = $"Level {index + 1}/{Levels.Count}: {_level.Name}";
        _hintLabel.Text = _level.Hint;
        _hintLabel.Visible = false;
        _hintToggle.Text = "Tipp anzeigen";
        SetFeedback("", ColText);
        _nextButton.Visible = false;
        UpdateProgressLabels();
    }

    private void BuildPatternRow()
    {
        foreach (Node child in _patternRow.GetChildren())
            child.QueueFree();
        _slotButtons.Clear();

        int visible = _level.Sequence.Length - _level.Hidden;
        for (int i = 0; i < _level.Sequence.Length; i++)
        {
            if (i < visible)
                _patternRow.AddChild(MakeFixedTile(_level.Sequence[i]));
            else
            {
                var slot = MakeSlotButton(i);
                _slotButtons[i] = slot;
                _patternRow.AddChild(slot);
                RefreshSlot(i);
            }
        }
    }

    // A given (visible) part of the sequence - not interactive.
    private Control MakeFixedTile(char shape)
    {
        var (symbol, tint) = Shapes[shape];
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(TileSize, TileSize) };
        var sb = new StyleBoxFlat { BgColor = new Color("2b2f44"), BorderColor = new Color("3a3f58") };
        sb.SetCornerRadiusAll(12);
        sb.SetBorderWidthAll(1);
        panel.AddThemeStyleboxOverride("panel", sb);

        var l = MakeLabel(symbol, 40, tint);
        l.HorizontalAlignment = HorizontalAlignment.Center;
        l.VerticalAlignment = VerticalAlignment.Center;
        panel.AddChild(l);
        return panel;
    }

    // A hidden cell: shows "?" or the current guess; tapping clears the guess.
    private Button MakeSlotButton(int index)
    {
        var b = new Button
        {
            CustomMinimumSize = new Vector2(TileSize, TileSize),
            TooltipText = "Klick zum Leeren",
        };
        b.AddThemeFontSizeOverride("font_size", 40);
        b.Pressed += () =>
        {
            if (_checking || _locked[index]) return;
            _guess[index] = null;
            if (_solved) { _solved = false; _nextButton.Visible = false; }
            SetFeedback("", ColText);
            RefreshSlot(index);
        };
        _editButtons.Add(b);
        return b;
    }

    private void RefreshSlot(int index)
    {
        var b = _slotButtons[index];

        StyleBoxFlat Box(Color bg, Color border, int width)
        {
            var sb = new StyleBoxFlat { BgColor = bg, BorderColor = border };
            sb.SetCornerRadiusAll(12);
            sb.SetBorderWidthAll(width);
            return sb;
        }

        if (_locked[index])
        {
            // Confirmed correct: locked in green, no longer clickable.
            var (symbol, tint) = Shapes[_level.Sequence[index]];
            b.Text = symbol;
            b.AddThemeColorOverride("font_color", tint);
            b.AddThemeColorOverride("font_hover_color", tint);
            b.AddThemeStyleboxOverride("normal", Box(new Color("173c33"), ColGood, 2));
            b.AddThemeStyleboxOverride("hover", Box(new Color("173c33"), ColGood, 2));
            b.AddThemeStyleboxOverride("pressed", Box(new Color("173c33"), ColGood, 2));
        }
        else if (_guess[index] is char g)
        {
            var (symbol, tint) = Shapes[g];
            b.Text = symbol;
            b.AddThemeColorOverride("font_color", tint);
            b.AddThemeColorOverride("font_hover_color", ColAccent);
            b.AddThemeStyleboxOverride("normal", Box(new Color("2b2f44"), tint, 2));
            b.AddThemeStyleboxOverride("hover", Box(new Color("3a3050"), ColAccent, 2));
            b.AddThemeStyleboxOverride("pressed", Box(new Color("1b1d29"), ColAccent, 2));
        }
        else
        {
            b.Text = "?";
            b.AddThemeColorOverride("font_color", ColMuted);
            b.AddThemeColorOverride("font_hover_color", ColText);
            b.AddThemeStyleboxOverride("normal", Box(new Color("1f2231"), new Color("4a5176"), 2));
            b.AddThemeStyleboxOverride("hover", Box(new Color("262a3d"), ColGood, 2));
            b.AddThemeStyleboxOverride("pressed", Box(new Color("1b1d29"), ColGood, 2));
        }
        b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
    }

    // ======================================================================
    //  Interaction
    // ======================================================================
    private void OnPickShape(char shape)
    {
        if (_checking || _solved) return;

        // Fill the first open "?" from left to right.
        for (int i = 0; i < _guess.Length; i++)
        {
            if (_slotButtons.ContainsKey(i) && !_locked[i] && _guess[i] == null)
            {
                _guess[i] = shape;
                SetFeedback("", ColText);
                RefreshSlot(i);
                Pop(_slotButtons[i]);
                return;
            }
        }
        SetFeedback("Alle ? sind schon gefüllt – prüfe dein Muster oder leere ein Feld.", ColWarn);
    }

    private async void OnCheck()
    {
        if (_checking || _solved) return;

        foreach (var kv in _slotButtons)
        {
            if (!_locked[kv.Key] && _guess[kv.Key] == null)
            {
                SetFeedback("Fülle zuerst alle ?-Felder mit einer Form.", ColWarn);
                return;
            }
        }

        _checking = true;
        _attempts++;
        SetEditingEnabled(false);

        try
        {
            int newlyCorrect = 0;
            var wrong = new List<int>();

            foreach (var kv in _slotButtons)
            {
                int i = kv.Key;
                if (_locked[i]) continue;

                if (_guess[i] == _level.Sequence[i])
                {
                    _locked[i] = true;
                    newlyCorrect++;
                    RefreshSlot(i);
                    Pop(kv.Value);
                }
                else
                    wrong.Add(i);
            }

            if (wrong.Count == 0)
            {
                Win();
                return;
            }

            // Wrong guesses flash red, then clear - correct ones stay locked.
            foreach (int i in wrong)
                _slotButtons[i].Modulate = ColAccent;
            await ToSignal(GetTree().CreateTimer(0.45), SceneTreeTimer.SignalName.Timeout);
            foreach (int i in wrong)
            {
                _guess[i] = null;
                _slotButtons[i].Modulate = Colors.White;
                RefreshSlot(i);
            }

            SetFeedback(newlyCorrect > 0
                ? $"Gut! {newlyCorrect} Feld{(newlyCorrect == 1 ? "" : "er")} stimmt{(newlyCorrect == 1 ? "" : "en")} – die falschen wurden geleert."
                : "Noch nicht – schau dir an, wie sich die Reihe wiederholt.", ColWarn);
        }
        finally
        {
            _checking = false;
            SetEditingEnabled(true);
        }
    }

    private void OnClear()
    {
        if (_checking || _solved) return;
        foreach (var kv in _slotButtons)
        {
            if (_locked[kv.Key]) continue;
            _guess[kv.Key] = null;
            RefreshSlot(kv.Key);
        }
        SetFeedback("", ColText);
    }

    private void OnNext()
    {
        if (_checking) return;
        if (_levelIndex < Levels.Count - 1)
            LoadLevel(_levelIndex + 1);
        else
            GetTree().ChangeSceneToFile("res://Main.tscn");
    }

    private void Win()
    {
        _solved = true;
        SetFeedback($"Muster erkannt – nach {_attempts} Prüfung{(_attempts == 1 ? "" : "en")}!", ColGood);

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
            SetFeedback("Alle Muster gelöst! Du hast ein Auge für Regeln.", ColGood);

        // Celebratory wave across the whole row.
        foreach (var kv in _slotButtons)
            Pop(kv.Value);

        UpdateProgressLabels();
    }

    // ======================================================================
    //  Helpers
    // ======================================================================
    private void Pop(Control c)
    {
        c.PivotOffset = c.Size / 2f;
        var t = CreateTween();
        t.TweenProperty(c, "scale", new Vector2(1.25f, 1.25f), 0.12);
        t.TweenProperty(c, "scale", Vector2.One, 0.12);
    }

    private void SetEditingEnabled(bool enabled)
    {
        if (IsInstanceValid(_checkButton))
            _checkButton.Disabled = !enabled;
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
            ? $"Bestleistung dieses Level: {b} Prüfung{(b == 1 ? "" : "en")}"
            : "Bestleistung dieses Level: –";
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

        box.AddChild(MakeStep("①", "Muster erkennen", "Die Formen-Reihe folgt einer festen Regel."));
        box.AddChild(MakeStep("②", "Lücken füllen", "Tippe unten auf die Form, die ins nächste ? gehört."));
        box.AddChild(MakeStep("③", "Prüfen", "Richtige Felder bleiben grün stehen – falsche werden geleert."));

        var tip = MakeLabel("Auf ein gefülltes ? klicken leert es wieder.", 14, ColMuted);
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

    // Command-card style for the shape palette (mirrors the robot mode's palette).
    private static void StyleTile(Button b, Color tint)
    {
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
    }

    // ---- Factory helpers ----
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

    private static Control Spacer(float h) => new() { CustomMinimumSize = new Vector2(0, h) };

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
