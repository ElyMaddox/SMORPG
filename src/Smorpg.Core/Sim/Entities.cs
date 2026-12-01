using System.Collections.Generic;
using Smorpg.Core.Progression;
using Smorpg.Core.Rules;

namespace Smorpg.Core.Sim;

/// <summary>Host-side state of one connected player. PeerId 1 is always the host.</summary>
public sealed class PlayerState
{
    public PlayerState(long peerId, Vec2 position, Character character)
    {
        PeerId = peerId;
        Position = position;
        Character = character;
        Stats = character.ComputeStats();
        Health = Stats.MaxHealth;
    }

    public long PeerId { get; }
    public string Name => Character.Name;

    /// <summary>Class, level, points and hotbar. The host is the only one that changes it.</summary>
    public Character Character { get; }

    /// <summary>Current combat stats: character plus active buffs.</summary>
    public Stats Stats { get; internal set; }

    public Vec2 Position { get; internal set; }
    public Facing Facing { get; internal set; } = Facing.Down;
    public int Health { get; internal set; }

    public IReadOnlyList<ActiveBuff> Buffs => BuffList;
    internal List<ActiveBuff> BuffList { get; } = new();

    /// <summary>Host clock time at which each ability is ready again.</summary>
    internal Dictionary<string, double> AbilityReadyAt { get; } = new();

    /// <summary>Host clock time of the last accepted move, used for speed checks.</summary>
    internal double LastMoveTime { get; set; } = double.NaN;

    internal double NextAttackTime { get; set; }

    public double AbilityReadyTime(string abilityId) => AbilityReadyAt.GetValueOrDefault(abilityId);
}

public enum EnemyKind : byte
{
    TrainingDummy = 0,
}

/// <summary>Host-side state of one enemy.</summary>
public sealed class EnemyState
{
    public EnemyState(int id, EnemyKind kind, Vec2 position, Stats stats)
    {
        Id = id;
        Kind = kind;
        Position = position;
        Stats = stats;
        Health = stats.MaxHealth;
    }

    public int Id { get; }
    public EnemyKind Kind { get; }
    public Stats Stats { get; }
    public Vec2 Position { get; internal set; }
    public int Health { get; internal set; }
    public bool IsAlive => Health > 0;

    /// <summary>XP every nearby player gets when this enemy is defeated.</summary>
    public int XpReward { get; init; }

    /// <summary>Host clock time until which the enemy is stunned (no AI uses it yet).</summary>
    public double StunnedUntil { get; internal set; }

    /// <summary>Host clock time at which a defeated enemy comes back.</summary>
    internal double RespawnAt { get; set; }
}

/// <summary>A resolved hit, broadcast by the host so every client can show it.</summary>
public readonly record struct AttackEvent(
    long AttackerPeerId,
    int TargetEnemyId,
    int Damage,
    bool IsCrit,
    int TargetHealthAfter,
    bool Killed);

/// <summary>One enemy hit by an ability.</summary>
public readonly record struct AbilityHit(int EnemyId, int Damage, bool IsCrit, int HealthAfter, bool Killed);

/// <summary>One ally healed by an ability.</summary>
public readonly record struct AbilityHeal(long PeerId, int Amount, int HealthAfter);

/// <summary>A resolved ability use, broadcast by the host so every client can show it.</summary>
public sealed record AbilityEvent(
    long CasterPeerId,
    string AbilityId,
    double Cooldown,
    AbilityHit[] Hits,
    AbilityHeal[] Heals,
    long[] Buffed)
{
    public bool SameAs(AbilityEvent o) =>
        CasterPeerId == o.CasterPeerId && AbilityId == o.AbilityId && Cooldown == o.Cooldown
        && System.Linq.Enumerable.SequenceEqual(Hits, o.Hits)
        && System.Linq.Enumerable.SequenceEqual(Heals, o.Heals)
        && System.Linq.Enumerable.SequenceEqual(Buffed, o.Buffed);
}
