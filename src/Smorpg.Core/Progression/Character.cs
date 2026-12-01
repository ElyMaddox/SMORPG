using System;
using System.Collections.Generic;
using System.Linq;
using Smorpg.Core.Rules;

namespace Smorpg.Core.Progression;

public readonly record struct PerkRank(string Id, int Rank);

/// <summary>
/// Plain data for one character: what gets saved to disk and sent over the
/// network. Untrusted on arrival; turn it into a <see cref="Character"/> with
/// <see cref="Character.FromData"/>, which repairs anything invalid.
/// </summary>
public sealed record CharacterData(
    string Name,
    CharacterClass Class,
    int Level,
    int Xp,
    int[] Allocated,
    PerkRank[] Perks,
    string[] Loadout)
{
    /// <summary>Value equality (records compare arrays by reference).</summary>
    public bool SameAs(CharacterData o) =>
        Name == o.Name && Class == o.Class && Level == o.Level && Xp == o.Xp
        && Allocated.SequenceEqual(o.Allocated) && Perks.SequenceEqual(o.Perks) && Loadout.SequenceEqual(o.Loadout);
}

/// <summary>A buff on a player, tracked by the host.</summary>
public readonly record struct ActiveBuff(BuffKind Kind, float Amount, double ExpiresAt, string SourceAbilityId);

/// <summary>
/// One character's progression: class, level, XP, spent attribute and perk
/// points, and the ability hotbar. All the rules for spending points live
/// here. On the host this is authoritative; clients hold copies for display.
/// </summary>
public sealed class Character
{
    public const int MaxNameLength = 16;

    private AttributeSet _allocated;
    private readonly Dictionary<string, int> _perks = new();
    private readonly string?[] _loadout = new string?[ProgressionRules.AbilitySlots];

    private Character(string name, CharacterClass cls)
    {
        Name = name;
        Class = cls;
        Def = GameContent.Class(cls);
        Level = 1;
    }

    public string Name { get; }
    public CharacterClass Class { get; }
    public ClassDef Def { get; }
    public int Level { get; private set; }

    /// <summary>XP earned towards the next level.</summary>
    public int Xp { get; private set; }

    public int XpToNextLevel => ProgressionRules.XpToNextLevel(Level);
    public bool IsMaxLevel => Level >= ProgressionRules.MaxLevel;

    public AttributeSet Allocated => _allocated;
    public AttributeSet Attributes => Def.BaseAttributes + _allocated;

    public int AttributePointsEarned => ProgressionRules.AttributePointsEarned(Level);
    public int UnspentAttributePoints => AttributePointsEarned - _allocated.Total;

    public int PerkPointsEarned => ProgressionRules.PerkPointsEarned(Level);
    public int PerkPointsSpent => _perks.Values.Sum();
    public int UnspentPerkPoints => PerkPointsEarned - PerkPointsSpent;

    public int PerkRank(string id) => _perks.GetValueOrDefault(id);
    public IReadOnlyDictionary<string, int> PerkRanks => _perks;

    public IReadOnlyList<string?> Loadout => _loadout;

    public IEnumerable<AbilityDef> UnlockedAbilities =>
        GameContent.AbilitiesFor(Class).Where(a => a.UnlockLevel <= Level);

    public bool HasUnlocked(AbilityDef a) => a.Class == Class && a.UnlockLevel <= Level;

    // ---------------- Creation ----------------

    public static Character Create(string? name, CharacterClass cls)
    {
        if (!GameContent.IsValidClass(cls)) cls = CharacterClass.Guardian;
        var c = new Character(SanitizeName(name), cls);
        c.FillEmptySlots();
        return c;
    }

    public static string SanitizeName(string? name)
    {
        var clean = new string((name ?? "").Where(ch => !char.IsControl(ch)).ToArray()).Trim();
        if (clean.Length > MaxNameLength) clean = clean[..MaxNameLength].TrimEnd();
        return clean.Length == 0 ? "Hero" : clean;
    }

    // ---------------- XP and levels ----------------

    /// <summary>Adds XP and levels up as many times as it covers. Returns the number of levels gained.</summary>
    public int AddXp(int amount)
    {
        if (amount <= 0 || IsMaxLevel) return 0;
        int gained = 0;
        long xp = (long)Xp + amount;
        while (!IsMaxLevel && xp >= XpToNextLevel)
        {
            xp -= XpToNextLevel;
            Level++;
            gained++;
        }
        Xp = IsMaxLevel ? 0 : (int)xp;
        if (gained > 0) FillEmptySlots();
        return gained;
    }

    /// <summary>Jumps straight to a level (developer shortcut and tests). Keeps spent points.</summary>
    public void SetLevel(int level)
    {
        Level = Math.Clamp(level, 1, ProgressionRules.MaxLevel);
        Xp = 0;
        FillEmptySlots();
    }

    // ---------------- Attributes ----------------

    public bool CanSpendAttribute(AttributeKind a) =>
        Enum.IsDefined(a) && UnspentAttributePoints > 0 && Attributes[a] < ProgressionRules.MaxAttribute;

    public bool TrySpendAttribute(AttributeKind a)
    {
        if (!CanSpendAttribute(a)) return false;
        _allocated = _allocated.With(a, _allocated[a] + 1);
        return true;
    }

    /// <summary>Takes back one point placed in an attribute. Free, any time.</summary>
    public bool TryRefundAttribute(AttributeKind a)
    {
        if (!Enum.IsDefined(a) || _allocated[a] <= 0) return false;
        _allocated = _allocated.With(a, _allocated[a] - 1);
        return true;
    }

    /// <summary>Spends every unspent attribute point using the class's recommended pattern.</summary>
    public int AutoSpendAttributes()
    {
        int spent = 0;
        var pattern = Def.AutoSpendPattern;
        int i = _allocated.Total;
        int guard = 0;
        while (UnspentAttributePoints > 0 && guard++ < 1000)
        {
            var a = pattern[i++ % pattern.Length];
            if (TrySpendAttribute(a)) spent++;
            else if (!AttributeInfo.All.Any(CanSpendAttribute)) break;
        }
        return spent;
    }

    // ---------------- Perks ----------------

    /// <summary>Null when the perk can be ranked up, otherwise a short reason to show the player.</summary>
    public string? WhyCannotRankPerk(string id)
    {
        var perk = GameContent.Perk(id);
        if (perk is null) return "Unknown perk.";
        if (perk.Class is { } c && c != Class) return $"{GameContent.Class(c).Name} only.";
        if (Level < perk.RequiredLevel) return $"Needs level {perk.RequiredLevel}.";
        if (PerkRank(id) >= perk.MaxRank) return "Already at max rank.";
        if (UnspentPerkPoints <= 0) return "No perk points left.";
        return null;
    }

    public bool TryRankPerk(string id)
    {
        if (WhyCannotRankPerk(id) is not null) return false;
        _perks[id] = PerkRank(id) + 1;
        return true;
    }

    /// <summary>Refunds every attribute and perk point. Free, any time.</summary>
    public void ResetPoints()
    {
        _allocated = AttributeSet.Zero;
        _perks.Clear();
    }

    // ---------------- Ability hotbar ----------------

    /// <summary>
    /// Puts an unlocked ability in a hotbar slot (0 to 3), or clears the slot
    /// when <paramref name="abilityId"/> is null. If the ability is already in
    /// another slot the two slots swap.
    /// </summary>
    public bool TrySetSlot(int slot, string? abilityId)
    {
        if (slot < 0 || slot >= _loadout.Length) return false;
        if (abilityId is null)
        {
            _loadout[slot] = null;
            return true;
        }
        var ability = GameContent.Ability(abilityId);
        if (ability is null || !HasUnlocked(ability)) return false;

        int existing = Array.IndexOf(_loadout, abilityId);
        if (existing >= 0) _loadout[existing] = _loadout[slot];
        _loadout[slot] = abilityId;
        return true;
    }

    /// <summary>Newly unlocked abilities go straight into empty slots, so nothing needs managing.</summary>
    private void FillEmptySlots()
    {
        foreach (var a in UnlockedAbilities)
        {
            if (Array.IndexOf(_loadout, a.Id) >= 0) continue;
            int empty = Array.IndexOf(_loadout, null);
            if (empty < 0) return;
            _loadout[empty] = a.Id;
        }
    }

    public AbilityDef? AbilityInSlot(int slot) =>
        slot >= 0 && slot < _loadout.Length ? GameContent.Ability(_loadout[slot]) : null;

    // ---------------- Derived stats ----------------

    private float SumMods(ModKind kind, string? abilityId = null)
    {
        float total = 0;
        foreach (var (id, rank) in _perks)
        {
            var perk = GameContent.Perk(id);
            if (perk is null) continue;
            foreach (var m in perk.PerRank)
                if (m.Kind == kind && (abilityId is null || m.AbilityId == abilityId))
                    total += m.Amount * rank;
        }
        return total;
    }

    /// <summary>Extra damage fraction perks give one specific ability.</summary>
    public float AbilityDamageBonus(string abilityId) => SumMods(ModKind.AbilityDamagePct, abilityId);

    /// <summary>
    /// Combat stats from class, level, attributes and perks, plus any active
    /// buffs. The formulas are linear on purpose so players can predict them:
    /// one point of your main attribute is one point of attack.
    /// </summary>
    public Stats ComputeStats(IEnumerable<ActiveBuff>? buffs = null)
    {
        var a = Attributes;
        float attackBuff = 0, defenseBuff = 0;
        if (buffs is not null)
        {
            // Buffs of the same kind do not stack; the strongest one counts.
            foreach (var b in buffs)
            {
                if (b.Kind == BuffKind.AttackPct) attackBuff = Math.Max(attackBuff, b.Amount);
                if (b.Kind == BuffKind.DefensePct) defenseBuff = Math.Max(defenseBuff, b.Amount);
            }
        }

        float health = Def.BaseHealth + Def.HealthPerLevel * (Level - 1) + 5 * a.Con;
        health *= 1f + SumMods(ModKind.MaxHealthPct);

        int attack = Math.Max(1, Level + a[Def.PrimaryAttribute] - 3);
        float defense = (a.Con / 4 + Def.ArmorBonus + SumMods(ModKind.DefenseFlat)) * (1f + defenseBuff);

        float crit = 0.03f + 0.005f * a.Dex + SumMods(ModKind.CritChance);
        float charismaCdr = Math.Clamp(0.01f * (a.Cha - 10), 0f, 0.25f);
        float cooldownScale = Math.Max(0.5f, 1f - charismaCdr - SumMods(ModKind.CooldownPct));

        return new Stats(
            MaxHealth: (int)MathF.Round(health),
            Attack: attack,
            Defense: (int)MathF.Round(defense),
            CritChance: Math.Clamp(crit, 0f, 0.6f))
        {
            CritMultiplier = 1.5f + SumMods(ModKind.CritDamage),
            DamageScale = 1f + SumMods(ModKind.DamagePct) + attackBuff,
            HealPower = Level + a.Wis,
            HealingScale = 1f + SumMods(ModKind.HealingPct),
            CooldownScale = cooldownScale,
            AttackRange = Def.BasicAttackRange * (1f + SumMods(ModKind.AttackRangePct)),
        };
    }

    // ---------------- Save / network data ----------------

    public CharacterData ToData() => new(
        Name, Class, Level, Xp,
        _allocated.ToArray(),
        _perks.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => new PerkRank(p.Key, p.Value)).ToArray(),
        _loadout.Select(s => s ?? "").ToArray());

    public Character Clone() => FromData(ToData());

    /// <summary>
    /// Builds a character from saved or received data, repairing anything that
    /// breaks the rules: levels are clamped, overspent points are refunded,
    /// unknown perks and abilities are dropped. Never throws on bad data.
    /// </summary>
    public static Character FromData(CharacterData? d)
    {
        if (d is null) return Create(null, CharacterClass.Guardian);
        var c = new Character(SanitizeName(d.Name), GameContent.IsValidClass(d.Class) ? d.Class : CharacterClass.Guardian);
        c.Level = Math.Clamp(d.Level, 1, ProgressionRules.MaxLevel);
        c.Xp = c.IsMaxLevel ? 0 : Math.Clamp(d.Xp, 0, Math.Max(0, c.XpToNextLevel - 1));

        // Attributes: all non-negative, within the cap, and not more than earned.
        var alloc = AttributeSet.FromArray(d.Allocated);
        bool allocOk = alloc.ToArray().All(v => v >= 0)
            && AttributeInfo.All.All(k => (c.Def.BaseAttributes + alloc)[k] <= ProgressionRules.MaxAttribute)
            && alloc.Total <= c.AttributePointsEarned;
        c._allocated = allocOk ? alloc : AttributeSet.Zero;

        // Perks: rank them one at a time through the normal rules; if anything
        // is invalid, refund all perks rather than guess.
        foreach (var p in d.Perks ?? Array.Empty<PerkRank>())
        {
            bool ok = p.Rank > 0 && p.Rank <= 10;
            for (int r = 0; ok && r < p.Rank; r++) ok = c.TryRankPerk(p.Id);
            if (!ok) { c._perks.Clear(); break; }
        }

        var loadout = d.Loadout ?? Array.Empty<string>();
        for (int i = 0; i < Math.Min(loadout.Length, c._loadout.Length); i++)
        {
            if (!string.IsNullOrEmpty(loadout[i]) && Array.IndexOf(c._loadout, loadout[i]) < 0)
                c.TrySetSlot(i, loadout[i]);
        }
        c.FillEmptySlots();
        return c;
    }
}
