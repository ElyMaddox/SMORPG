using Godot;
using Smorpg.Core.Sim;

namespace Smorpg.Game.Presentation;

/// <summary>An enemy's sprite and health bar. Purely visual.</summary>
public partial class EnemyView : Node2D
{
    private readonly Sprite2D _sprite;
    private readonly HealthBar _bar;
    private double _hitTimer;
    private bool _alive = true;

    // Godot needs a parameterless constructor (for example on hot reload).
    public EnemyView() : this(0, EnemyKind.TrainingDummy) { }

    public EnemyView(int id, EnemyKind kind)
    {
        Name = $"Enemy_{id}";
        _sprite = new Sprite2D
        {
            Texture = Sprites.Dummy,
            Hframes = Sprites.DummyColumns,
            Offset = new Vector2(0, -Sprites.FeetOffset),
        };
        AddChild(_sprite);
        _bar = new HealthBar { Position = new Vector2(-16, -64), Width = 32 };
        AddChild(_bar);
    }

    public void SetState(Vector2 position, int health, int max)
    {
        Position = position;
        _alive = health > 0;
        _bar.Set(health, max);
        _bar.Visible = _alive;
    }

    public void PlayHit(int healthAfter)
    {
        _hitTimer = 0.18;
        _alive = healthAfter > 0;
        // A quick squash makes hits feel solid without extra frames.
        _sprite.Scale = new Vector2(1.15f, 0.88f);
        CreateTween().TweenProperty(_sprite, "scale", Vector2.One, 0.15)
            .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
    }

    public override void _Process(double delta)
    {
        _hitTimer -= delta;
        _sprite.Frame = !_alive ? 2 : _hitTimer > 0 ? 1 : 0;
        _sprite.Position = _hitTimer > 0
            ? new Vector2((float)GD.RandRange(-1.5, 1.5), 0)
            : Vector2.Zero;
    }
}
