namespace Smorpg.Core.Rules;

/// <summary>
/// Combat stats used by the combat formulas. For players these are derived
/// from class, level, attributes, perks and active buffs (see
/// <see cref="Progression.Character.ComputeStats"/>); enemies use fixed values.
/// </summary>
public readonly record struct Stats(int MaxHealth, int Attack, int Defense, float CritChance)
{
    /// <summary>Damage multiplier on a critical hit.</summary>
    public float CritMultiplier { get; init; } = 1.5f;

    /// <summary>All outgoing damage is multiplied by this (perks, buffs).</summary>
    public float DamageScale { get; init; } = 1f;

    /// <summary>Base amount for heals (level + Wisdom).</summary>
    public int HealPower { get; init; } = 0;

    /// <summary>All outgoing healing is multiplied by this.</summary>
    public float HealingScale { get; init; } = 1f;

    /// <summary>Ability cooldowns are multiplied by this (1 = normal, 0.8 = 20% shorter).</summary>
    public float CooldownScale { get; init; } = 1f;

    /// <summary>Basic attack reach in game pixels.</summary>
    public float AttackRange { get; init; } = CombatRules.BasicAttackRange;

    public static readonly Stats StarterHero = new(MaxHealth: 100, Attack: 12, Defense: 2, CritChance: 0.10f);
    public static readonly Stats TrainingDummy = new(MaxHealth: 120, Attack: 0, Defense: 0, CritChance: 0f);
}
