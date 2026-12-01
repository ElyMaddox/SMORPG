using System;

namespace Smorpg.Core.Progression;

/// <summary>
/// Level, XP and point rules. Tuned to feel generous: early levels come
/// quickly, nothing is ever lost, and every choice can be undone for free.
/// </summary>
public static class ProgressionRules
{
    public const int MaxLevel = 50;

    /// <summary>Free attribute points to place when creating a character.</summary>
    public const int CreationAttributePoints = 5;

    /// <summary>Attribute points gained on every level up.</summary>
    public const int AttributePointsPerLevel = 2;

    /// <summary>A perk point arrives every this many levels (2, 4, 6 ... 50).</summary>
    public const int LevelsPerPerkPoint = 2;

    /// <summary>No single attribute goes above this.</summary>
    public const int MaxAttribute = 99;

    /// <summary>Number of ability hotkeys (1 to 4).</summary>
    public const int AbilitySlots = 4;

    /// <summary>
    /// XP needed to go from <paramref name="level"/> to the next one.
    /// 100 at level 1, about 2,800 at level 10, about 52,000 at level 49.
    /// Zero at the level cap.
    /// </summary>
    public static int XpToNextLevel(int level)
    {
        if (level < 1) level = 1;
        if (level >= MaxLevel) return 0;
        return 20 * level * level + 80 * level;
    }

    /// <summary>Total XP needed to reach <paramref name="level"/> from a fresh level 1 character.</summary>
    public static long TotalXpToReach(int level)
    {
        long total = 0;
        for (int l = 1; l < Math.Min(level, MaxLevel); l++) total += XpToNextLevel(l);
        return total;
    }

    public static int AttributePointsEarned(int level) =>
        CreationAttributePoints + AttributePointsPerLevel * (Math.Clamp(level, 1, MaxLevel) - 1);

    public static int PerkPointsEarned(int level) => Math.Clamp(level, 1, MaxLevel) / LevelsPerPerkPoint;

    public static bool GrantsPerkPoint(int level) => level >= LevelsPerPerkPoint && level % LevelsPerPerkPoint == 0;
}
