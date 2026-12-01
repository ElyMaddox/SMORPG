using Godot;

namespace Smorpg.Game.Presentation;

/// <summary>
/// Sprite sheet locations and layout, matching the style guide:
/// 64 x 64 character frames, 32 x 32 tiles.
/// </summary>
public static class Sprites
{
    public const int FrameSize = 64;

    /// <summary>Pixels from the frame's centre down to the character's feet.</summary>
    public const float FeetOffset = 28f;

    // Hero sheet: 4 columns x 3 rows.
    // Columns: 0 idle, 1 walk A, 2 walk B, 3 attack. Rows: 0 down, 1 up, 2 side (faces right).
    public const int HeroColumns = 4;
    public const int HeroRows = 3;
    public const int HeroVariants = 6;

    // Dummy sheet: 3 columns x 1 row. Columns: 0 idle, 1 hit, 2 broken.
    public const int DummyColumns = 3;

    private static readonly Texture2D?[] HeroCache = new Texture2D?[HeroVariants];
    private static Texture2D? _dummy;
    private static Texture2D? _floor;

    public static Texture2D Hero(int variant)
    {
        variant = Mathf.PosMod(variant, HeroVariants);
        return HeroCache[variant] ??= GD.Load<Texture2D>($"res://assets/sprites/hero_{variant}.png");
    }

    public static Texture2D Dummy => _dummy ??= GD.Load<Texture2D>("res://assets/sprites/training_dummy.png");
    public static Texture2D FloorTile => _floor ??= GD.Load<Texture2D>("res://assets/sprites/floor_grass.png");

    /// <summary>Shared small pixel-friendly label style.</summary>
    public static LabelSettings SmallLabel(Color color, int size = 8) => new()
    {
        FontSize = size,
        FontColor = color,
        OutlineSize = 3,
        OutlineColor = new Color(0.08f, 0.06f, 0.1f),
    };
}
