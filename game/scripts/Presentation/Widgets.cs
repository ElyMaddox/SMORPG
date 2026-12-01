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

/// <summary>On-screen status line, controls hint and short messages.</summary>
public partial class Hud : CanvasLayer
{
    private Label _status = null!;
    private Label _toast = null!;
    private double _toastTimer;

    public override void _Ready()
    {
        _status = new Label { Position = new Vector2(6, 4), LabelSettings = Sprites.SmallLabel(Colors.White, 10) };
        AddChild(_status);

        AddChild(new Label
        {
            Text = "WASD move  ·  Space / click attack  ·  Esc leave",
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
    }

    public void SetStatus(bool isHost, int players) =>
        _status.Text = $"{(isHost ? "Hosting" : "Connected")}  ·  {players} player{(players == 1 ? "" : "s")}";

    public void ShowToast(string text)
    {
        if (_toast is null) { CallDeferred(MethodName.ShowToast, text); return; }
        _toast.Text = text;
        _toast.Modulate = Colors.White;
        _toastTimer = 4;
    }

    public override void _Process(double delta)
    {
        if (_toastTimer <= 0) return;
        _toastTimer -= delta;
        if (_toastTimer < 1) _toast.Modulate = new Color(1, 1, 1, (float)Mathf.Max(_toastTimer, 0));
    }
}
