using Godot;

// Main menu: pick a game mode. Visual hierarchy is intentional:
//  - big app title
//  - one prominent "hero" card for the recommended starting mode
//  - small tiles for the other modes
// This keeps the screen calm and guides the eye to the natural entry point.
public partial class MainMenu : Control
{
    private static readonly Color ColBackground = new("1b1d29");
    private static readonly Color ColText = new("eef0f6");
    private static readonly Color ColMuted = new("9aa0b5");
    private static readonly Color ColFaint = new("6b7088");
    private static readonly Color ColGood = new("06d6a0");
    private static readonly Color ColGoal = new("ffd166");

    private const float ColWidth = 620f;

    // Icon, Title, Concept, Scene (empty = not yet implemented).
    private static readonly (string Icon, string Title, string Concept, string Scene)[] Modes =
    {
        ("🤖", "Roboter-Programmierung", "Sequenzierung & Debugging", "res://Game.tscn"),
        ("↻", "Schleifen", "Iteration", "res://Loops.tscn"),
        ("◆", "Bedingungen", "Conditionals", "res://Conditionals.tscn"),
        ("●", "Muster", "Mustererkennung", "res://Patterns.tscn"),
    };

    private Label _status;

    public override void _Ready()
    {
        var bg = new ColorRect { Color = ColBackground, Size = new Vector2(1280, 720) };
        bg.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(bg);

        var center = new CenterContainer();
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var col = new VBoxContainer { CustomMinimumSize = new Vector2(ColWidth, 0) };
        col.AddThemeConstantOverride("separation", 8);
        col.Alignment = BoxContainer.AlignmentMode.Center;
        center.AddChild(col);

        // ---- Title block ----
        var title = MakeLabel("Visual Logic Puzzle", 48, ColText);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(title);

        var subtitle = MakeLabel("Lerne algorithmisches Denken – ganz ohne Code", 16, ColMuted);
        subtitle.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(subtitle);

        col.AddChild(Spacer(28));

        // ---- Playable mode (hero) ----
        col.AddChild(MakeSectionLabel("JETZT SPIELEN"));
        col.AddChild(MakeHeroCard(Modes[0]));

        col.AddChild(Spacer(22));

        // ---- Further modes (small cards) ----
        col.AddChild(MakeSectionLabel("WEITERE MODI"));

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 14);
        for (int i = 1; i < Modes.Length; i++)
            row.AddChild(MakeSmallCard(Modes[i]));
        col.AddChild(row);

        col.AddChild(Spacer(18));

        _status = MakeLabel("", 15, ColMuted);
        _status.HorizontalAlignment = HorizontalAlignment.Center;
        _status.CustomMinimumSize = new Vector2(ColWidth, 22);
        col.AddChild(_status);
    }

    // ---- Cards ----------------------------------------------------------
    private Button MakeHeroCard((string Icon, string Title, string Concept, string Scene) mode)
    {
        var card = new Button { CustomMinimumSize = new Vector2(ColWidth, 104) };
        StyleCard(card, accent: true);
        card.Pressed += () => GetTree().ChangeSceneToFile(mode.Scene);

        var inner = FullRectMargins(22, 16);
        card.AddChild(inner);

        var rowBox = new HBoxContainer();
        rowBox.AddThemeConstantOverride("separation", 20);
        rowBox.MouseFilter = MouseFilterEnum.Ignore;
        rowBox.Alignment = BoxContainer.AlignmentMode.Begin;
        inner.AddChild(rowBox);

        var icon = MakeLabel(mode.Icon, 44, ColText);
        icon.MouseFilter = MouseFilterEnum.Ignore;
        icon.VerticalAlignment = VerticalAlignment.Center;
        rowBox.AddChild(icon);

        var textCol = new VBoxContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        textCol.MouseFilter = MouseFilterEnum.Ignore;
        textCol.AddChild(NoMouse(MakeLabel(mode.Title, 26, ColText)));
        textCol.AddChild(NoMouse(MakeLabel(mode.Concept, 15, ColMuted)));
        rowBox.AddChild(textCol);

        var play = MakeLabel("▶", 30, ColGood);
        play.MouseFilter = MouseFilterEnum.Ignore;
        play.HorizontalAlignment = HorizontalAlignment.Right;
        play.VerticalAlignment = VerticalAlignment.Center;
        play.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        rowBox.AddChild(play);

        return card;
    }

    private Button MakeSmallCard((string Icon, string Title, string Concept, string Scene) mode)
    {
        float w = (ColWidth - 2 * 14) / 3f;
        bool playable = !string.IsNullOrEmpty(mode.Scene);
        var card = new Button { CustomMinimumSize = new Vector2(w, 112) };
        StyleCard(card, accent: false);
        card.Modulate = new Color(1, 1, 1, playable ? 1f : 0.7f);
        if (playable)
            card.Pressed += () => GetTree().ChangeSceneToFile(mode.Scene);
        else
            card.Pressed += () =>
                _status.Text = $"„{mode.Title}“ ({mode.Concept}) ist in Arbeit – bald verfügbar.";

        var inner = FullRectMargins(12, 12);
        card.AddChild(inner);

        var box = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        box.MouseFilter = MouseFilterEnum.Ignore;
        box.AddThemeConstantOverride("separation", 4);
        inner.AddChild(box);

        var icon = MakeLabel(mode.Icon, 30, ColText);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        box.AddChild(NoMouse(icon));

        var name = MakeLabel(mode.Title, 16, ColText);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        box.AddChild(NoMouse(name));

        var badge = playable
            ? MakeLabel("▶ spielen", 12, ColGood)
            : MakeLabel("bald verfügbar", 12, ColFaint);
        badge.HorizontalAlignment = HorizontalAlignment.Center;
        box.AddChild(NoMouse(badge));

        return card;
    }

    // ---- Styling helpers ------------------------------------------------
    private static void StyleCard(Button b, bool accent)
    {
        StyleBoxFlat Box(Color bg, Color border, int borderW)
        {
            var sb = new StyleBoxFlat { BgColor = bg, BorderColor = border };
            sb.SetCornerRadiusAll(12);
            sb.SetBorderWidthAll(borderW);
            return sb;
        }

        Color baseBg = accent ? new Color("2a2f48") : new Color("242736");
        Color hoverBg = accent ? new Color("333a59") : new Color("2c3047");
        Color border = accent ? ColGood : new Color("3a3f58");

        b.AddThemeStyleboxOverride("normal", Box(baseBg, border, accent ? 2 : 1));
        b.AddThemeStyleboxOverride("hover", Box(hoverBg, ColGood, 2));
        b.AddThemeStyleboxOverride("pressed", Box(baseBg, ColGood, 2));
        b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
    }

    private static MarginContainer FullRectMargins(int h, int v)
    {
        var m = new MarginContainer();
        m.SetAnchorsPreset(LayoutPreset.FullRect);
        m.MouseFilter = MouseFilterEnum.Ignore;
        m.AddThemeConstantOverride("margin_left", h);
        m.AddThemeConstantOverride("margin_right", h);
        m.AddThemeConstantOverride("margin_top", v);
        m.AddThemeConstantOverride("margin_bottom", v);
        return m;
    }

    private Label MakeSectionLabel(string text)
    {
        var l = MakeLabel(text, 13, ColGoal);
        l.HorizontalAlignment = HorizontalAlignment.Left;
        return l;
    }

    private static Control Spacer(float h) => new() { CustomMinimumSize = new Vector2(0, h) };

    private static Label NoMouse(Label l)
    {
        l.MouseFilter = MouseFilterEnum.Ignore;
        return l;
    }

    private static Label MakeLabel(string text, int size, Color color)
    {
        var l = new Label { Text = text };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color);
        return l;
    }
}
