using System;

namespace Smorpg.Core.Rules;

/// <summary>World-wide constants shared by host and clients.</summary>
public static class WorldRules
{
    /// <summary>Walk speed in game pixels per second.</summary>
    public const float WalkSpeed = 110f;

    /// <summary>Size of the prototype arena in game pixels (a 30 x 20 grid of 32 px tiles).</summary>
    public static readonly Vec2 ArenaSize = new(960, 640);

    /// <summary>Keep feet this far from the arena edge.</summary>
    public const float ArenaMargin = 24f;

    public const int MaxPlayers = 6;
    public const int DefaultPort = 24565;

    /// <summary>How often clients send their position and the host sends snapshots.</summary>
    public const double NetSendInterval = 1.0 / 20.0;

    public static Vec2 ClampToArena(Vec2 p) => new(
        Math.Clamp(p.X, ArenaMargin, ArenaSize.X - ArenaMargin),
        Math.Clamp(p.Y, ArenaMargin, ArenaSize.Y - ArenaMargin));
}
