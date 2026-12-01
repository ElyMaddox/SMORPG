using Smorpg.Core.Rules;

namespace Smorpg.Core.Sim;

/// <summary>Host-side state of one connected player. PeerId 1 is always the host.</summary>
public sealed class PlayerState
{
    public PlayerState(long peerId, string name, Vec2 position, Stats stats)
    {
        PeerId = peerId;
        Name = name;
        Position = position;
        Stats = stats;
        Health = stats.MaxHealth;
    }

    public long PeerId { get; }
    public string Name { get; }
    public Stats Stats { get; }
    public Vec2 Position { get; internal set; }
    public Facing Facing { get; internal set; } = Facing.Down;
    public int Health { get; internal set; }

    /// <summary>Host clock time of the last accepted move, used for speed checks.</summary>
    internal double LastMoveTime { get; set; } = double.NaN;

    internal double NextAttackTime { get; set; }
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
