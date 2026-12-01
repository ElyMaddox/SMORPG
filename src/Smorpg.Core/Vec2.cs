using System;

namespace Smorpg.Core;

/// <summary>
/// A tiny 2D vector so the rules layer never depends on Godot's Vector2.
/// Units are game pixels (the game renders at 640x360).
/// </summary>
public readonly record struct Vec2(float X, float Y)
{
    public static readonly Vec2 Zero = new(0, 0);

    public float Length => MathF.Sqrt(X * X + Y * Y);
    public float LengthSquared => X * X + Y * Y;

    public static Vec2 operator +(Vec2 a, Vec2 b) => new(a.X + b.X, a.Y + b.Y);
    public static Vec2 operator -(Vec2 a, Vec2 b) => new(a.X - b.X, a.Y - b.Y);
    public static Vec2 operator *(Vec2 a, float s) => new(a.X * s, a.Y * s);

    public static float Distance(Vec2 a, Vec2 b) => (a - b).Length;

    public Vec2 Normalized()
    {
        float len = Length;
        return len < 1e-6f ? Zero : new Vec2(X / len, Y / len);
    }

    public Vec2 ClampLength(float max)
    {
        float len = Length;
        return len <= max || len < 1e-6f ? this : this * (max / len);
    }

    public bool IsFinite => float.IsFinite(X) && float.IsFinite(Y);
}

/// <summary>Which way a character faces. Left is drawn by mirroring Right.</summary>
public enum Facing : byte
{
    Down = 0,
    Up = 1,
    Left = 2,
    Right = 3,
}

public static class FacingExtensions
{
    /// <summary>Picks the facing that best matches a direction (down is +Y).</summary>
    public static Facing FromDirection(Vec2 dir, Facing fallback)
    {
        if (dir.LengthSquared < 1e-6f) return fallback;
        if (MathF.Abs(dir.X) > MathF.Abs(dir.Y))
            return dir.X < 0 ? Facing.Left : Facing.Right;
        return dir.Y < 0 ? Facing.Up : Facing.Down;
    }
}
