using Godot;
using Smorpg.Core;
using Smorpg.Core.Progression;

namespace Smorpg.Game.Presentation;

/// <summary>A player's sprite, name tag and health bar. Purely visual.</summary>
public partial class PlayerView : Node2D
{
    private static readonly int[] WalkCycle = { 1, 0, 2, 0 };

    private readonly bool _isLocal;
    private readonly Sprite2D _sprite;
    private readonly HealthBar _bar;
    private readonly Label _label;
    private readonly string _name;
    private readonly bool _isLocalName;
    private Vector2 _remoteTarget;
    private bool _walking;
    private double _animTime;
    private double _attackTimer;
    private Vector2 _lastPosition;

    // Godot needs a parameterless constructor (for example on hot reload).
    public PlayerView() : this(0, "", false, CharacterClass.Guardian) { }

    public PlayerView(long peerId, string name, bool isLocal, CharacterClass cls)
    {
        _isLocal = isLocal;
        Name = $"Player_{peerId}";

        // Host is always variant 0; other peers get a stable colour from their id.
        int variant = peerId == 1 ? 0 : (int)(1 + (peerId % (Sprites.HeroVariants - 1)));
        _sprite = new Sprite2D
        {
            Texture = Sprites.Hero(cls, variant),
            Hframes = Sprites.HeroColumns,
            Vframes = Sprites.HeroRows,
            Offset = new Vector2(0, -Sprites.FeetOffset),
        };
        AddChild(_sprite);

        _bar = new HealthBar { Position = new Vector2(-14, -62), Width = 28 };
        AddChild(_bar);

        _name = name;
        _isLocalName = isLocal;
        _label = new Label
        {
            Text = isLocal ? $"{name} (you)" : name,
            LabelSettings = Sprites.SmallLabel(isLocal ? new Color("ffe680") : Colors.White),
            HorizontalAlignment = HorizontalAlignment.Center,
            Size = new Vector2(96, 12),
            Position = new Vector2(-48, -76),
        };
        AddChild(_label);
    }

    /// <summary>Shows level and class in the name tag, e.g. "Lv 7 Ely".</summary>
    public void SetInfo(int level, string className)
    {
        _label.Text = $"Lv {level} {_name}{(_isLocalName ? " (you)" : "")}";
        _label.TooltipText = className;
    }

    public Facing Facing { get; set; } = Facing.Down;

    public override void _Ready()
    {
        _remoteTarget = Position;
        _lastPosition = Position;
    }

    public void SetHealth(int health, int max) => _bar.Set(health, max);

    public void SetLocalWalking(bool walking) => _walking = walking;

    public void SetRemoteTarget(Vector2 target, Facing facing)
    {
        _remoteTarget = target;
        if (_attackTimer <= 0) Facing = facing;
    }

    /// <summary>Shows the swing. The host already decided whether it hit.</summary>
    public void PlayAttack(Vector2? target)
    {
        _attackTimer = 0.25;
        if (target is { } t)
            Facing = FacingExtensions.FromDirection((t - Position).ToVec2(), Facing);
    }

    public override void _Process(double delta)
    {
        if (!_isLocal)
        {
            // Smoothly chase the latest host position (snapshots arrive ~20 times a second).
            Position = Position.Lerp(_remoteTarget, 1f - Mathf.Exp(-12f * (float)delta));
            _walking = Position.DistanceSquaredTo(_lastPosition) > 0.05f;
        }
        _lastPosition = Position;

        _animTime += delta;
        _attackTimer -= delta;

        int column;
        if (_attackTimer > 0) column = 3;
        else if (_walking) column = WalkCycle[(int)(_animTime * 8) % WalkCycle.Length];
        else column = 0;

        int row = Facing switch
        {
            Facing.Down => 0,
            Facing.Up => 1,
            _ => 2,
        };
        _sprite.FlipH = Facing == Facing.Left;
        _sprite.Frame = row * Sprites.HeroColumns + column;
    }
}
