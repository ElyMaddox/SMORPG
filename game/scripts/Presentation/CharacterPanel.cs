using System;
using System.Linq;
using Godot;
using Smorpg.Core.Progression;

namespace Smorpg.Game.Presentation;

/// <summary>
/// The character screen (C): attributes, perks and the skill hotbar. It only
/// shows the character and raises intents; the host decides and sends back
/// the updated sheet, which rebuilds the screen.
/// </summary>
public partial class CharacterPanel : CanvasLayer
{
    public event Action<AttributeKind>? SpendRequested;
    public event Action<AttributeKind>? RefundRequested;
    public event Action? AutoSpendRequested;
    public event Action<string>? PerkRequested;
    public event Action? ResetRequested;
    public event Action<int, string?>? SlotRequested;

    private static readonly Color Muted = new("cbdbfc");
    private static readonly Color Gold = new("ffe680");

    private Control _root = null!;
    private Label _header = null!;
    private VBoxContainer _statsTab = null!;
    private VBoxContainer _perksTab = null!;
    private VBoxContainer _skillsTab = null!;
    private Character? _character;
    private bool _resetArmed;

    public bool IsOpen
    {
        get => _root?.Visible ?? false;
        set
        {
            if (_root is null) return;
            _root.Visible = value;
            _resetArmed = false;
            if (value && _character is not null) Rebuild();
        }
    }

    public override void _Ready()
    {
        Layer = 5;

        _root = new PanelContainer
        {
            Visible = false,
            Theme = new Theme { DefaultFontSize = 8 },
            Position = new Vector2(80, 22),
            Size = new Vector2(480, 262),
            CustomMinimumSize = new Vector2(480, 262),
        };
        _root.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color("1d2b3af2"),
            BorderColor = new Color("5b6ee1"),
            BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
            ContentMarginLeft = 6, ContentMarginRight = 6, ContentMarginTop = 4, ContentMarginBottom = 4,
        });
        AddChild(_root);

        var outer = new VBoxContainer();
        outer.AddThemeConstantOverride("separation", 2);
        _root.AddChild(outer);

        var top = new HBoxContainer();
        _header = new Label { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, LabelSettings = Sprites.SmallLabel(Colors.White, 9) };
        top.AddChild(_header);
        var close = new Button { Text = "Close (C)", FocusMode = Control.FocusModeEnum.None };
        close.Pressed += () => IsOpen = false;
        top.AddChild(close);
        outer.AddChild(top);

        var tabs = new TabContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        outer.AddChild(tabs);
        _statsTab = AddTab(tabs, "Stats");
        _perksTab = AddTab(tabs, "Perks");
        _skillsTab = AddTab(tabs, "Skills");

        if (_character is not null) Rebuild();
    }

    private static VBoxContainer AddTab(TabContainer tabs, string name)
    {
        var scroll = new ScrollContainer { Name = name, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var box = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 2);
        scroll.AddChild(box);
        tabs.AddChild(scroll);
        return box;
    }

    public void SetCharacter(Character c)
    {
        _character = c;
        if (IsOpen) Rebuild();
    }

    private void Rebuild()
    {
        var c = _character!;
        string xp = c.IsMaxLevel ? "max level" : $"{c.Xp} / {c.XpToNextLevel} XP";
        _header.Text = $"{c.Name}  ·  Level {c.Level} {c.Def.Name} ({c.Def.Role})  ·  {xp}";
        BuildStats(c);
        BuildPerks(c);
        BuildSkills(c);
    }

    private static void Clear(Node box)
    {
        foreach (var child in box.GetChildren()) child.QueueFree();
    }

    private static Label Text(string text, Color? color = null, bool wrap = false)
    {
        var l = new Label { Text = text, Modulate = color ?? Colors.White };
        if (wrap)
        {
            l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            l.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        }
        return l;
    }

    private static Button SmallButton(string text, bool enabled, Action onPressed)
    {
        var b = new Button { Text = text, Disabled = !enabled, CustomMinimumSize = new Vector2(16, 0), FocusMode = Control.FocusModeEnum.None };
        b.Pressed += onPressed;
        return b;
    }

    // ---------------- Stats tab ----------------

    private void BuildStats(Character c)
    {
        Clear(_statsTab);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 16);
        _statsTab.AddChild(row);

        // Attributes with - / + buttons.
        var left = new VBoxContainer();
        row.AddChild(left);
        left.AddChild(Text($"Attribute points: {c.UnspentAttributePoints}   (+{ProgressionRules.AttributePointsPerLevel} every level)",
            c.UnspentAttributePoints > 0 ? Gold : Muted));

        var grid = new GridContainer { Columns = 5 };
        grid.AddThemeConstantOverride("h_separation", 4);
        grid.AddThemeConstantOverride("v_separation", 0);
        var attrs = c.Attributes;
        foreach (var a in AttributeInfo.All)
        {
            var kind = a;
            grid.AddChild(Text(a.Short(), a == c.Def.PrimaryAttribute ? Gold : Colors.White));
            int added = c.Allocated[a];
            grid.AddChild(Text(added > 0 ? $"{attrs[a]} (+{added})" : attrs[a].ToString()));
            grid.AddChild(SmallButton("-", added > 0, () => RefundRequested?.Invoke(kind)));
            grid.AddChild(SmallButton("+", c.CanSpendAttribute(a), () => SpendRequested?.Invoke(kind)));
            grid.AddChild(Text(a.Effect(), Muted));
        }
        left.AddChild(grid);

        var buttons = new HBoxContainer();
        buttons.AddChild(SmallButton("Auto-assign", c.UnspentAttributePoints > 0, () => AutoSpendRequested?.Invoke()));
        var reset = SmallButton(_resetArmed ? "Click again to reset" : "Reset all points (free)",
            c.Allocated.Total > 0 || c.PerkPointsSpent > 0, () =>
            {
                if (!_resetArmed) { _resetArmed = true; Rebuild(); return; }
                _resetArmed = false;
                ResetRequested?.Invoke();
            });
        buttons.AddChild(reset);
        left.AddChild(buttons);
        left.AddChild(Text($"Your main attribute is {c.Def.PrimaryAttribute.Short()}: 1 point = 1 attack.", Muted));

        // Derived stats.
        var s = c.ComputeStats();
        var right = new VBoxContainer();
        row.AddChild(right);
        right.AddChild(Text("Combat stats", Gold));
        right.AddChild(Text($"Health        {s.MaxHealth}"));
        right.AddChild(Text($"Attack        {s.Attack}"));
        right.AddChild(Text($"Defense       {s.Defense}"));
        right.AddChild(Text($"Damage bonus  {s.DamageScale - 1:+0%;-0%;0%}"));
        right.AddChild(Text($"Crit chance   {s.CritChance * 100:0}%"));
        right.AddChild(Text($"Crit damage   x{s.CritMultiplier:0.##}"));
        right.AddChild(Text($"Heal power    {s.HealPower} ({s.HealingScale - 1:+0%;-0%;+0%})"));
        right.AddChild(Text($"Cooldowns     {1 - s.CooldownScale:0%} shorter"));
        right.AddChild(Text($"Attack range  {s.AttackRange:0}"));
    }

    // ---------------- Perks tab ----------------

    private void BuildPerks(Character c)
    {
        Clear(_perksTab);
        _perksTab.AddChild(Text(
            $"Perk points: {c.UnspentPerkPoints}   (one every {ProgressionRules.LevelsPerPerkPoint} levels, {ProgressionRules.PerkPointsEarned(ProgressionRules.MaxLevel)} by level {ProgressionRules.MaxLevel})",
            c.UnspentPerkPoints > 0 ? Gold : Muted));

        var perks = GameContent.PerksFor(c.Class).OrderBy(p => p.Class is null).ThenBy(p => p.RequiredLevel);
        foreach (var perk in perks)
        {
            int rank = c.PerkRank(perk.Id);
            string? why = c.WhyCannotRankPerk(perk.Id);
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 6);
            var id = perk.Id;
            row.AddChild(SmallButton("+", why is null, () => PerkRequested?.Invoke(id)));
            string tag = perk.Class is null ? "" : $"[{c.Def.Name}] ";
            row.AddChild(Text($"{tag}{perk.Name}  {rank}/{perk.MaxRank}", rank > 0 ? Gold : Colors.White));
            string detail = perk.Description + (why is not null && rank < perk.MaxRank && why != "No perk points left." ? $"  ({why})" : "");
            row.AddChild(Text(detail, Muted, wrap: true));
            _perksTab.AddChild(row);
        }
    }

    // ---------------- Skills tab ----------------

    private void BuildSkills(Character c)
    {
        Clear(_skillsTab);
        _skillsTab.AddChild(Text("Press 1 to 4 to use a skill. Click a number to put a skill in that slot.", Muted));
        var cdScale = c.ComputeStats().CooldownScale;

        foreach (var a in GameContent.AbilitiesFor(c.Class))
        {
            bool unlocked = c.HasUnlocked(a);
            int slot = c.Loadout.ToList().IndexOf(a.Id);
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 4);

            for (int i = 0; i < ProgressionRules.AbilitySlots; i++)
            {
                int s = i;
                var b = SmallButton((i + 1).ToString(), unlocked, () => SlotRequested?.Invoke(s, slot == s ? null : a.Id));
                if (slot == i) b.Modulate = Gold;
                row.AddChild(b);
            }

            var name = unlocked ? a.Name : $"{a.Name} (level {a.UnlockLevel})";
            row.AddChild(Text(name, unlocked ? Colors.White : Muted));
            row.AddChild(Text($"{a.Description}  Cooldown {a.Cooldown * cdScale:0.#}s.", Muted, wrap: true));
            _skillsTab.AddChild(row);
        }
    }
}
