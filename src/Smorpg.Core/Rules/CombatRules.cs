using System;

namespace Smorpg.Core.Rules;

/// <summary>
/// Combat formulas. Only the host calls these; clients just display results.
/// </summary>
public static class CombatRules
{
    /// <summary>Basic attack reach, measured centre to centre in game pixels.</summary>
    public const float BasicAttackRange = 72f;

    /// <summary>Seconds between basic attacks.</summary>
    public const double BasicAttackCooldown = 0.6;

    public const float CritMultiplier = 1.5f;

    /// <summary>Damage varies by +/- this fraction so hits do not all look the same.</summary>
    public const float DamageVariance = 0.10f;

    public readonly record struct DamageRoll(int Amount, bool IsCrit);

    public static DamageRoll RollBasicAttack(Stats attacker, Stats defender, Random rng)
    {
        float baseDamage = Math.Max(1, attacker.Attack - defender.Defense);
        float variance = 1f + ((float)rng.NextDouble() * 2f - 1f) * DamageVariance;
        bool crit = rng.NextDouble() < attacker.CritChance;
        float amount = baseDamage * variance * (crit ? CritMultiplier : 1f);
        return new DamageRoll(Math.Max(1, (int)MathF.Round(amount)), crit);
    }

    public static bool InRange(Vec2 attacker, Vec2 target, float range) =>
        (attacker - target).LengthSquared <= range * range;
}
