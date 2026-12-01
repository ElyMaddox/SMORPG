using Godot;
using Smorpg.Core.Progression;

namespace Smorpg.Game.Presentation;

/// <summary>
/// An arrow or fireball in flight. Purely visual: it homes in on the target
/// the host chose, and disappears when the host reports the hit (or when it
/// arrives, whichever comes first).
/// </summary>
public partial class ProjectileView : Node2D
{
    private readonly ProjectileKind _kind;
    private readonly float _speed;
    private readonly EnemyView? _target;
    private readonly Sprite2D _sprite;
    private double _life = 3.0;
    private double _time;

    public ProjectileView() : this(ProjectileKind.Arrow, 400, null) { }

    public ProjectileView(ProjectileKind kind, float speed, EnemyView? target)
    {
        _kind = kind;
        _speed = speed;
        _target = target;
        _sprite = new Sprite2D { Texture = Sprites.Projectile(kind) };
        AddChild(_sprite);
    }

    public override void _Process(double delta)
    {
        _time += delta;
        _life -= delta;
        if (_life <= 0 || _target is null || !IsInstanceValid(_target))
        {
            QueueFree();
            return;
        }

        var aim = _target.Position + new Vector2(0, -20);
        var to = aim - Position;
        float step = _speed * (float)delta;
        _sprite.Rotation = to.Angle();
        if (_kind == ProjectileKind.Fireball)
        {
            float pulse = 1f + 0.15f * Mathf.Sin((float)_time * 30f);
            _sprite.Scale = new Vector2(pulse, pulse);
        }

        if (to.Length() <= step)
        {
            Impact();
            return;
        }
        Position += to.Normalized() * step;
    }

    /// <summary>Removes the projectile with a tiny burst.</summary>
    public void Impact()
    {
        if (IsQueuedForDeletion()) return;
        var color = _kind == ProjectileKind.Fireball ? new Color("ff9b3d") : new Color("cbdbfc");
        GetParent()?.AddChild(new RingEffect(_kind == ProjectileKind.Fireball ? 12 : 6, color) { Position = Position });
        QueueFree();
    }
}
