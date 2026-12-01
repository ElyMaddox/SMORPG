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

    /// <summary>Damage varies by +/- this fraction so hits do not all look the same.</summary>
    public const float DamageVariance = 0.10f;

    public readonly record struct DamageRoll(int Amount, bool IsCrit);

    public static DamageRoll RollBasicAttack(Stats attacker, Stats defender, Random rng) =>
        RollDamage(attacker, defender, multiplier: 1f, bonusPct: 0f, rng);

    /// <summary>
    /// Damage for a basic attack (multiplier 1) or an ability. Defense is
    /// subtracted once, so big hits stay big; every hit does at least 1.
    /// </summary>
    public static DamageRoll RollDamage(Stats attacker, Stats defender, float multiplier, float bonusPct, Random rng)
    {
        float raw = attacker.Attack * multiplier * (attacker.DamageScale + bonusPct);
        float baseDamage = Math.Max(1, raw - defender.Defense);
        float variance = 1f + ((float)rng.NextDouble() * 2f - 1f) * DamageVariance;
        bool crit = rng.NextDouble() < attacker.CritChance;
        float amount = baseDamage * variance * (crit ? attacker.CritMultiplier : 1f);
        return new DamageRoll(Math.Max(1, (int)MathF.Round(amount)), crit);
    }

    /// <summary>Healing from an ability: a share of heal power plus a share of the target's max health.</summary>
    public static int HealAmount(Stats healer, int targetMaxHealth, float healScale, float pctOfMax) =>
        Math.Max(0, (int)MathF.Round((healer.HealPower * healScale + targetMaxHealth * pctOfMax) * healer.HealingScale));

    public static bool InRange(Vec2 attacker, Vec2 target, float range) =>
        (attacker - target).LengthSquared <= range * range;
}
