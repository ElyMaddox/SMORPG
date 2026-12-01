using Godot;

namespace Smorpg.Game.Presentation;

/// <summary>A small pixel health bar drawn above a character.</summary>
public partial class HealthBar : Node2D
{
    private float _fraction = 1f;
    public float Width { get; set; } = 28;

    public void Set(int health, int max)
    {
        float f = max <= 0 ? 0 : Mathf.Clamp((float)health / max, 0, 1);
        if (Mathf.IsEqualApprox(f, _fraction)) return;
        _fraction = f;
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(-1, -1, Width + 2, 5), new Color("140c1c"));
        DrawRect(new Rect2(0, 0, Width, 3), new Color("442434"));
        var fill = _fraction > 0.5f ? new Color("6abe30") : _fraction > 0.25f ? new Color("fbf236") : new Color("d95763");
        DrawRect(new Rect2(0, 0, Mathf.Round(Width * _fraction), 3), fill);
    }
}

/// <summary>Floating damage number that rises and fades out.</summary>
public partial class DamageNumber : Label
{
    // Godot needs a parameterless constructor (for example on hot reload).
    public DamageNumber() : this(0, false, false) { }

    public DamageNumber(int amount, bool crit, bool mine)
    {
        Text = crit ? $"{amount}!" : amount.ToString();
        var color = crit ? new Color("ff9b3d") : mine ? Colors.White : new Color("cbdbfc");
        LabelSettings = Sprites.SmallLabel(color, crit ? 12 : 10);
        HorizontalAlignment = HorizontalAlignment.Center;
        Size = new Vector2(40, 14);
        PivotOffset = Size / 2;
    }

    public override void _Ready()
    {
        Position -= Size / 2;
        var tween = CreateTween().SetParallel();
        tween.TweenProperty(this, "position:y", Position.Y - 18, 0.7)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(this, "modulate:a", 0f, 0.35).SetDelay(0.35);
        tween.Chain().TweenCallback(Callable.From(QueueFree));
    }
}

/// <summary>Floating text (XP, heals, skill names) that rises and fades out.</summary>
public partial class FloatingText : Label
{
    public FloatingText() : this("", Colors.White) { }

    public FloatingText(string text, Color color, int size = 9, double life = 0.9)
    {
        Text = text;
        LabelSettings = Sprites.SmallLabel(color, size);
        HorizontalAlignment = HorizontalAlignment.Center;
        Size = new Vector2(120, 14);
        Life = life;
    }

    public double Life { get; }

    public override void _Ready()
    {
        Position -= Size / 2;
        var tween = CreateTween().SetParallel();
        tween.TweenProperty(this, "position:y", Position.Y - 20, Life)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(this, "modulate:a", 0f, Life / 2).SetDelay(Life / 2);
        tween.Chain().TweenCallback(Callable.From(QueueFree));
    }
}

/// <summary>An expanding circle that shows where an area skill landed.</summary>
public partial class RingEffect : Node2D
{
    private readonly float _radius;
    private readonly Color _color;

    public RingEffect() : this(32, Colors.White) { }

    public RingEffect(float radius, Color color)
    {
        _radius = radius;
        _color = color;
    }

    public override void _Ready()
    {
        Scale = new Vector2(0.6f, 0.6f);
        var tween = CreateTween().SetParallel();
        tween.TweenProperty(this, "scale", Vector2.One, 0.25).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(this, "modulate:a", 0f, 0.35).SetDelay(0.15);
        tween.Chain().TweenCallback(Callable.From(QueueFree));
    }

    public override void _Draw()
    {
        // Squashed vertically to match the 3/4 top-down view.
        DrawSetTransform(Vector2.Zero, 0, new Vector2(1f, 0.6f));
        DrawCircle(Vector2.Zero, _radius, new Color(_color, 0.18f));
        DrawArc(Vector2.Zero, _radius, 0, Mathf.Tau, 48, _color, 2f);
    }
}

/// <summary>A thin horizontal bar (XP, cooldowns).</summary>
public partial class Bar : Control
{
    private float _fraction;
    public Color Fill { get; set; } = new("5fcde4");

    public void Set(float fraction)
    {
        fraction = Mathf.Clamp(fraction, 0, 1);
        if (Mathf.IsEqualApprox(fraction, _fraction)) return;
        _fraction = fraction;
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("140c1c"));
        DrawRect(new Rect2(Vector2.One, Size - Vector2.One * 2), new Color("222034"));
        DrawRect(new Rect2(Vector2.One, new Vector2(Mathf.Round((Size.X - 2) * _fraction), Size.Y - 2)), Fill);
    }
}
