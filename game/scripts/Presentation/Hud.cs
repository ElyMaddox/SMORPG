using System.Collections.Generic;
using Godot;
using Smorpg.Core.Progression;

namespace Smorpg.Game.Presentation;

/// <summary>
/// On-screen status line, level and XP bar, ability hotbar with cooldowns,
/// controls hint and short messages. Display only.
/// </summary>
public partial class Hud : CanvasLayer
{
    private const float SlotWidth = 64;
    private const float SlotHeight = 26;

    private Label _status = null!;
    private Label _toast = null!;
    private Label _level = null!;
    private Label _pointsHint = null!;
    private Bar _xpBar = null!;
    private readonly SlotView[] _slots = new SlotView[ProgressionRules.AbilitySlots];
    private readonly Dictionary<string, (double Start, double End)> _cooldowns = new();
    private Character? _character;
    private double _toastTimer;
    private double _time;

    private sealed class SlotView
    {
        public ColorRect Background = null!;
        public Label Name = null!;
        public ColorRect Shade = null!;
        public Label Seconds = null!;
        public string? AbilityId;
    }

    public override void _Ready()
    {
        _status = new Label { Position = new Vector2(6, 4), LabelSettings = Sprites.SmallLabel(Colors.White, 10) };
        AddChild(_status);

        AddChild(new Label
        {
            Text = "WASD move  ·  Space / click attack  ·  1-4 skills  ·  C character  ·  Esc leave",
            LabelSettings = Sprites.SmallLabel(new Color("cbdbfc"), 8),
            Position = new Vector2(6, 344),
        });

        _toast = new Label
        {
            LabelSettings = Sprites.SmallLabel(new Color("ffe680"), 10),
            HorizontalAlignment = HorizontalAlignment.Center,
            Size = new Vector2(640, 14),
            Position = new Vector2(0, 24),
        };
        AddChild(_toast);

        // Level and XP, bottom left.
        _level = new Label { Position = new Vector2(6, 306), LabelSettings = Sprites.SmallLabel(Colors.White, 9) };
        AddChild(_level);
        _xpBar = new Bar { Position = new Vector2(6, 322), Size = new Vector2(150, 6), Fill = new Color("9bd4ff") };
        AddChild(_xpBar);
        _pointsHint = new Label
        {
            Position = new Vector2(6, 290),
            LabelSettings = Sprites.SmallLabel(new Color("ffe680"), 9),
            Text = "Points to spend! Press C",
            Visible = false,
        };
        AddChild(_pointsHint);

        // Ability hotbar, bottom centre.
        float left = (640 - SlotWidth * _slots.Length - 4 * (_slots.Length - 1)) / 2;
        for (int i = 0; i < _slots.Length; i++)
        {
            var origin = new Vector2(left + i * (SlotWidth + 4), 306);
            var s = new SlotView
            {
                Background = new ColorRect { Position = origin, Size = new Vector2(SlotWidth, SlotHeight), Color = new Color("222034e0") },
                Shade = new ColorRect { Position = origin, Size = new Vector2(SlotWidth, 0), Color = new Color("000000a0") },
                Name = new Label
                {
                    Position = origin + new Vector2(0, 9),
                    Size = new Vector2(SlotWidth, 12),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    LabelSettings = Sprites.SmallLabel(Colors.White, 8),
                    ClipText = true,
                },
                Seconds = new Label
                {
                    Position = origin + new Vector2(SlotWidth - 22, -1),
                    Size = new Vector2(20, 12),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    LabelSettings = Sprites.SmallLabel(new Color("ffe680"), 8),
                },
            };
            AddChild(s.Background);
            AddChild(s.Name);
            AddChild(s.Shade);
            AddChild(s.Seconds);
            AddChild(new Label
            {
                Text = (i + 1).ToString(),
                Position = origin + new Vector2(2, -1),
                LabelSettings = Sprites.SmallLabel(new Color("cbdbfc"), 7),
            });
            _slots[i] = s;
        }

        if (_character is not null) SetCharacter(_character);
    }

    public void SetStatus(bool isHost, int players) =>
        _status.Text = $"{(isHost ? "Hosting" : "Connected")}  ·  {players} player{(players == 1 ? "" : "s")}";

    public void SetCharacter(Character c)
    {
        _character = c;
        if (_level is null) return; // not ready yet; _Ready applies it

        _level.Text = c.IsMaxLevel
            ? $"Lv {c.Level} {c.Def.Name}  ·  max level"
            : $"Lv {c.Level} {c.Def.Name}  ·  {c.Xp} / {c.XpToNextLevel} XP";
        _xpBar.Set(c.IsMaxLevel ? 1 : (float)c.Xp / c.XpToNextLevel);
        _pointsHint.Visible = c.UnspentAttributePoints > 0 || c.UnspentPerkPoints > 0;

        for (int i = 0; i < _slots.Length; i++)
        {
            var ability = c.AbilityInSlot(i);
            _slots[i].AbilityId = ability?.Id;
            _slots[i].Name.Text = ability?.Name ?? "";
            _slots[i].Background.Color = ability is null ? new Color("22203480") : new Color("323c5ae0");
        }
    }

    public void StartCooldown(string abilityId, double seconds) =>
        _cooldowns[abilityId] = (_time, _time + seconds);

    /// <summary>True while the ability in this slot is cooling down (saves sending pointless requests).</summary>
    public bool IsCoolingDown(int slot)
    {
        var id = _slots[slot]?.AbilityId;
        return id is not null && _cooldowns.TryGetValue(id, out var cd) && _time < cd.End - 0.05;
    }

    public void ShowToast(string text)
    {
        if (_toast is null) { CallDeferred(MethodName.ShowToast, text); return; }
        _toast.Text = text;
        _toast.Modulate = Colors.White;
        _toastTimer = 5;
    }

    public override void _Process(double delta)
    {
        _time += delta;

        foreach (var s in _slots)
        {
            float remaining = 0, fraction = 0;
            if (s.AbilityId is not null && _cooldowns.TryGetValue(s.AbilityId, out var cd) && _time < cd.End)
            {
                remaining = (float)(cd.End - _time);
                fraction = (float)((cd.End - _time) / System.Math.Max(0.01, cd.End - cd.Start));
            }
            s.Shade.Size = new Vector2(SlotWidth, Mathf.Round(SlotHeight * fraction));
            s.Seconds.Text = remaining > 0 ? Mathf.CeilToInt(remaining).ToString() : "";
        }

        if (_toastTimer <= 0) return;
        _toastTimer -= delta;
        if (_toastTimer < 1) _toast.Modulate = new Color(1, 1, 1, (float)Mathf.Max(_toastTimer, 0));
    }
}
