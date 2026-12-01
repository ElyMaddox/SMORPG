using System;
using System.Collections.Generic;
using System.Linq;

namespace Smorpg.Core.Progression;

public enum CharacterClass : byte
{
    Guardian = 0,
    Ranger = 1,
    Mystic = 2,
}

/// <summary>What a ranged attack fires. Melee attacks hit instantly.</summary>
public enum ProjectileKind : byte
{
    None = 0,
    Arrow = 1,
    Fireball = 2,
}

public sealed record ClassDef(
    CharacterClass Id,
    string Name,
    string Role,
    string Description,
    AttributeSet BaseAttributes,
    AttributeKind PrimaryAttribute,
    int BaseHealth,
    int HealthPerLevel,
    int ArmorBonus,
    float BasicAttackRange,
    AttributeKind[] AutoSpendPattern,
    ProjectileKind BasicProjectile = ProjectileKind.None);

/// <summary>Who or what an ability affects.</summary>
public enum AbilityTargeting : byte
{
    /// <summary>Only the caster (self heal, self buff).</summary>
    Self = 0,

    /// <summary>The nearest enemy in Range (or several, or an area around it when Radius &gt; 0). Needs a target.</summary>
    NearestEnemy = 1,

    /// <summary>Everything within Radius of the caster: enemies take damage, allies get heals and buffs.</summary>
    AroundSelf = 2,
}

public enum BuffKind : byte
{
    None = 0,
    AttackPct = 1,
    DefensePct = 2,
}

public sealed record AbilityDef(
    string Id,
    string Name,
    CharacterClass Class,
    int UnlockLevel,
    string Description,
    AbilityTargeting Targeting,
    double Cooldown,
    float Range = 0,
    float Radius = 0,
    int MaxTargets = 1,
    float DamageMultiplier = 0,
    double StunSeconds = 0,
    float HealScale = 0,
    float HealPctOfMax = 0,
    BuffKind Buff = BuffKind.None,
    float BuffAmount = 0,
    double BuffSeconds = 0,
    ProjectileKind Projectile = ProjectileKind.None)
{
    public bool DealsDamage => DamageMultiplier > 0;
    public bool Heals => HealScale > 0 || HealPctOfMax > 0;
    public bool Buffs => Buff != BuffKind.None && BuffAmount > 0;
}

/// <summary>What a perk rank changes. Amounts are fractions (0.05 = 5%) unless noted.</summary>
public enum ModKind : byte
{
    MaxHealthPct = 0,
    DamagePct = 1,
    /// <summary>Flat defense points.</summary>
    DefenseFlat = 2,
    CritChance = 3,
    /// <summary>Added to the crit multiplier (0.25 makes crits 1.75x instead of 1.5x).</summary>
    CritDamage = 4,
    HealingPct = 5,
    /// <summary>Shorter cooldowns on every ability.</summary>
    CooldownPct = 6,
    AttackRangePct = 7,
    /// <summary>Extra damage for one ability (StatMod.AbilityId).</summary>
    AbilityDamagePct = 8,
}

public readonly record struct StatMod(ModKind Kind, float Amount, string? AbilityId = null);

public sealed record PerkDef(
    string Id,
    string Name,
    string Description,
    CharacterClass? Class,
    int MaxRank,
    int RequiredLevel,
    StatMod[] PerRank);

/// <summary>
/// All classes, abilities and perks. Plain C# data for now so it is type
/// checked and testable; it can move to JSON or Godot resources later
/// without changing the rules that read it.
/// </summary>
public static class GameContent
{
    // ---------------- Classes ----------------

    public static readonly ClassDef Guardian = new(
        CharacterClass.Guardian, "Guardian", "Tank",
        "Sword and shield. Stands in front, soaks hits and smashes groups.",
        new AttributeSet(Str: 13, Dex: 9, Con: 13, Int: 7, Wis: 8, Cha: 10),
        AttributeKind.Strength, BaseHealth: 60, HealthPerLevel: 12, ArmorBonus: 3, BasicAttackRange: 72f,
        new[] { AttributeKind.Strength, AttributeKind.Constitution, AttributeKind.Strength, AttributeKind.Constitution, AttributeKind.Charisma });

    public static readonly ClassDef Ranger = new(
        CharacterClass.Ranger, "Ranger", "Ranged damage",
        "Bow. Hits hard from a safe distance and lands lots of critical hits.",
        new AttributeSet(Str: 9, Dex: 14, Con: 10, Int: 8, Wis: 9, Cha: 10),
        AttributeKind.Dexterity, BaseHealth: 45, HealthPerLevel: 9, ArmorBonus: 1, BasicAttackRange: 150f,
        new[] { AttributeKind.Dexterity, AttributeKind.Dexterity, AttributeKind.Constitution, AttributeKind.Dexterity, AttributeKind.Charisma },
        ProjectileKind.Arrow);

    public static readonly ClassDef Mystic = new(
        CharacterClass.Mystic, "Mystic", "Healer",
        "Staff. Heals and buffs the party, and burns groups with fire.",
        new AttributeSet(Str: 7, Dex: 9, Con: 9, Int: 13, Wis: 13, Cha: 9),
        AttributeKind.Intelligence, BaseHealth: 40, HealthPerLevel: 8, ArmorBonus: 0, BasicAttackRange: 130f,
        new[] { AttributeKind.Wisdom, AttributeKind.Intelligence, AttributeKind.Constitution, AttributeKind.Wisdom, AttributeKind.Intelligence },
        ProjectileKind.Fireball);

    public static readonly IReadOnlyList<ClassDef> Classes = new[] { Guardian, Ranger, Mystic };

    public static ClassDef Class(CharacterClass id) => id switch
    {
        CharacterClass.Guardian => Guardian,
        CharacterClass.Ranger => Ranger,
        CharacterClass.Mystic => Mystic,
        _ => throw new ArgumentOutOfRangeException(nameof(id)),
    };

    public static bool IsValidClass(CharacterClass id) => Enum.IsDefined(id);

    // ---------------- Abilities ----------------
    // Six per class, unlocked at levels 1, 4, 8, 13, 20 and 30. Four fit on the hotbar.

    public static readonly IReadOnlyList<AbilityDef> Abilities = new AbilityDef[]
    {
        // Guardian
        new("guardian.shield_bash", "Shield Bash", CharacterClass.Guardian, 1,
            "Bash the nearest enemy for big damage and stun it briefly.",
            AbilityTargeting.NearestEnemy, Cooldown: 6, Range: 80, DamageMultiplier: 1.6f, StunSeconds: 1.5),
        new("guardian.whirlwind", "Whirlwind", CharacterClass.Guardian, 4,
            "Spin and hit every enemy around you.",
            AbilityTargeting.AroundSelf, Cooldown: 8, Radius: 90, DamageMultiplier: 1.2f),
        new("guardian.rally_cry", "Rally Cry", CharacterClass.Guardian, 8,
            "You and nearby allies take less damage for 8 seconds.",
            AbilityTargeting.AroundSelf, Cooldown: 20, Radius: 200, Buff: BuffKind.DefensePct, BuffAmount: 0.5f, BuffSeconds: 8),
        new("guardian.ground_slam", "Ground Slam", CharacterClass.Guardian, 13,
            "Slam the ground, hitting and stunning everything near you.",
            AbilityTargeting.AroundSelf, Cooldown: 14, Radius: 110, DamageMultiplier: 1.6f, StunSeconds: 1),
        new("guardian.second_wind", "Second Wind", CharacterClass.Guardian, 20,
            "Heal yourself for 30% of your max health.",
            AbilityTargeting.Self, Cooldown: 30, HealPctOfMax: 0.3f),
        new("guardian.earthshaker", "Earthshaker", CharacterClass.Guardian, 30,
            "A huge quake that crushes every enemy in a wide circle.",
            AbilityTargeting.AroundSelf, Cooldown: 30, Radius: 140, DamageMultiplier: 2.5f, StunSeconds: 1.5),

        // Ranger
        new("ranger.power_shot", "Power Shot", CharacterClass.Ranger, 1,
            "A charged arrow that hits the nearest enemy very hard.",
            AbilityTargeting.NearestEnemy, Cooldown: 5, Range: 200, DamageMultiplier: 2.0f, Projectile: ProjectileKind.Arrow),
        new("ranger.multi_shot", "Multi-Shot", CharacterClass.Ranger, 4,
            "Fire at the three nearest enemies at once.",
            AbilityTargeting.NearestEnemy, Cooldown: 7, Range: 180, MaxTargets: 3, DamageMultiplier: 1.0f, Projectile: ProjectileKind.Arrow),
        new("ranger.volley", "Volley", CharacterClass.Ranger, 8,
            "Arrows rain down around the nearest enemy.",
            AbilityTargeting.NearestEnemy, Cooldown: 10, Range: 200, Radius: 70, DamageMultiplier: 1.3f),
        new("ranger.snare_trap", "Snare Trap", CharacterClass.Ranger, 13,
            "Snap a trap on a group, holding them in place.",
            AbilityTargeting.NearestEnemy, Cooldown: 14, Range: 200, Radius: 60, DamageMultiplier: 0.8f, StunSeconds: 2),
        new("ranger.focus", "Focus", CharacterClass.Ranger, 20,
            "Steady your aim: +40% attack for 8 seconds.",
            AbilityTargeting.Self, Cooldown: 25, Buff: BuffKind.AttackPct, BuffAmount: 0.4f, BuffSeconds: 8),
        new("ranger.rain_of_arrows", "Rain of Arrows", CharacterClass.Ranger, 30,
            "Blanket a wide area around the nearest enemy.",
            AbilityTargeting.NearestEnemy, Cooldown: 30, Range: 220, Radius: 120, DamageMultiplier: 2.2f),

        // Mystic
        new("mystic.firebolt", "Firebolt", CharacterClass.Mystic, 1,
            "Hurl a bolt of fire at the nearest enemy.",
            AbilityTargeting.NearestEnemy, Cooldown: 4, Range: 180, DamageMultiplier: 1.8f, Projectile: ProjectileKind.Fireball),
        new("mystic.mending_circle", "Mending Circle", CharacterClass.Mystic, 4,
            "Heal yourself and every ally near you.",
            AbilityTargeting.AroundSelf, Cooldown: 10, Radius: 140, HealScale: 1.5f),
        new("mystic.frost_nova", "Frost Nova", CharacterClass.Mystic, 8,
            "Freeze enemies around you for a moment.",
            AbilityTargeting.AroundSelf, Cooldown: 10, Radius: 100, DamageMultiplier: 1.0f, StunSeconds: 1),
        new("mystic.blessing", "Blessing", CharacterClass.Mystic, 13,
            "You and nearby allies deal 25% more damage for 10 seconds.",
            AbilityTargeting.AroundSelf, Cooldown: 25, Radius: 200, Buff: BuffKind.AttackPct, BuffAmount: 0.25f, BuffSeconds: 10),
        new("mystic.fire_burst", "Fire Burst", CharacterClass.Mystic, 20,
            "An explosion of flame around the nearest enemy.",
            AbilityTargeting.NearestEnemy, Cooldown: 12, Range: 180, Radius: 80, DamageMultiplier: 2.0f),
        new("mystic.renewal", "Renewal", CharacterClass.Mystic, 30,
            "A huge heal for the whole party nearby.",
            AbilityTargeting.AroundSelf, Cooldown: 40, Radius: 220, HealScale: 3f, HealPctOfMax: 0.2f),
    };

    private static readonly Dictionary<string, AbilityDef> AbilityById = Abilities.ToDictionary(a => a.Id);

    public static AbilityDef? Ability(string? id) => id is null ? null : AbilityById.GetValueOrDefault(id);

    public static IEnumerable<AbilityDef> AbilitiesFor(CharacterClass c) =>
        Abilities.Where(a => a.Class == c).OrderBy(a => a.UnlockLevel);

    // ---------------- Perks ----------------
    // 25 perk points by level 50 (one every 2 levels). Each class can buy 28 ranks,
    // so there is a little choice, and you can reset perks for free at any time.

    public static readonly IReadOnlyList<PerkDef> Perks = new PerkDef[]
    {
        // Anyone
        new("any.toughness", "Toughness", "+5% max health per rank.", null, 5, 1,
            new[] { new StatMod(ModKind.MaxHealthPct, 0.05f) }),
        new("any.might", "Might", "+4% damage per rank.", null, 5, 1,
            new[] { new StatMod(ModKind.DamagePct, 0.04f) }),
        new("any.keen_eye", "Keen Eye", "+2% critical hit chance per rank.", null, 3, 1,
            new[] { new StatMod(ModKind.CritChance, 0.02f) }),
        new("any.quick_recovery", "Quick Recovery", "Skill cooldowns 4% shorter per rank.", null, 3, 1,
            new[] { new StatMod(ModKind.CooldownPct, 0.04f) }),

        // Guardian
        new("guardian.iron_skin", "Iron Skin", "+2 defense per rank.", CharacterClass.Guardian, 5, 1,
            new[] { new StatMod(ModKind.DefenseFlat, 2) }),
        new("guardian.heavy_bash", "Heavy Bash", "Shield Bash deals 15% more damage per rank.", CharacterClass.Guardian, 3, 1,
            new[] { new StatMod(ModKind.AbilityDamagePct, 0.15f, "guardian.shield_bash") }),
        new("guardian.cyclone", "Cyclone", "Whirlwind and Earthshaker deal 10% more damage per rank.", CharacterClass.Guardian, 3, 4,
            new[]
            {
                new StatMod(ModKind.AbilityDamagePct, 0.10f, "guardian.whirlwind"),
                new StatMod(ModKind.AbilityDamagePct, 0.10f, "guardian.earthshaker"),
            }),
        new("guardian.unbreakable", "Unbreakable", "Capstone: +15% max health and +5 defense.", CharacterClass.Guardian, 1, 30,
            new[] { new StatMod(ModKind.MaxHealthPct, 0.15f), new StatMod(ModKind.DefenseFlat, 5) }),

        // Ranger
        new("ranger.eagle_eye", "Eagle Eye", "+8% basic attack range per rank.", CharacterClass.Ranger, 3, 1,
            new[] { new StatMod(ModKind.AttackRangePct, 0.08f) }),
        new("ranger.sharpshooter", "Sharpshooter", "Power Shot deals 15% more damage per rank.", CharacterClass.Ranger, 3, 1,
            new[] { new StatMod(ModKind.AbilityDamagePct, 0.15f, "ranger.power_shot") }),
        new("ranger.hunters_instinct", "Hunter's Instinct", "+3% critical hit chance per rank.", CharacterClass.Ranger, 5, 4,
            new[] { new StatMod(ModKind.CritChance, 0.03f) }),
        new("ranger.deadeye", "Deadeye", "Capstone: critical hits deal 50% more damage.", CharacterClass.Ranger, 1, 30,
            new[] { new StatMod(ModKind.CritDamage, 0.5f) }),

        // Mystic
        new("mystic.healing_hands", "Healing Hands", "+10% healing per rank.", CharacterClass.Mystic, 5, 1,
            new[] { new StatMod(ModKind.HealingPct, 0.10f) }),
        new("mystic.pyromancy", "Pyromancy", "Firebolt and Fire Burst deal 10% more damage per rank.", CharacterClass.Mystic, 3, 1,
            new[]
            {
                new StatMod(ModKind.AbilityDamagePct, 0.10f, "mystic.firebolt"),
                new StatMod(ModKind.AbilityDamagePct, 0.10f, "mystic.fire_burst"),
            }),
        new("mystic.arcane_flow", "Arcane Flow", "Skill cooldowns 5% shorter per rank.", CharacterClass.Mystic, 3, 4,
            new[] { new StatMod(ModKind.CooldownPct, 0.05f) }),
        new("mystic.archmage", "Archmage", "Capstone: +15% damage and +15% healing.", CharacterClass.Mystic, 1, 30,
            new[] { new StatMod(ModKind.DamagePct, 0.15f), new StatMod(ModKind.HealingPct, 0.15f) }),
    };

    private static readonly Dictionary<string, PerkDef> PerkById = Perks.ToDictionary(p => p.Id);

    public static PerkDef? Perk(string? id) => id is null ? null : PerkById.GetValueOrDefault(id);

    public static IEnumerable<PerkDef> PerksFor(CharacterClass c) =>
        Perks.Where(p => p.Class is null || p.Class == c);
}
