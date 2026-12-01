using System;
using System.Collections.Generic;
using System.Linq;
using Smorpg.Core.Net;
using Smorpg.Core.Rules;

namespace Smorpg.Core.Sim;

/// <summary>
/// The authoritative world. Only the host runs one. Clients send intents
/// ("I moved here", "I want to attack") and the host decides what happens.
///
/// Time is always passed in (seconds on the host clock) so the simulation is
/// deterministic and easy to test.
/// </summary>
public sealed class WorldSim
{
    /// <summary>How long a defeated training dummy stays down.</summary>
    public const double DummyRespawnSeconds = 3.0;

    /// <summary>Extra distance allowed per move to absorb network jitter.</summary>
    public const float MoveSlack = 12f;

    private readonly Dictionary<long, PlayerState> _players = new();
    private readonly Dictionary<int, EnemyState> _enemies = new();
    private readonly Random _rng;
    private int _nextEnemyId = 1;
    private uint _tick;

    public WorldSim(int seed = 12345) => _rng = new Random(seed);

    public IReadOnlyCollection<PlayerState> Players => _players.Values;
    public IReadOnlyCollection<EnemyState> Enemies => _enemies.Values;

    public PlayerState? GetPlayer(long peerId) => _players.GetValueOrDefault(peerId);
    public EnemyState? GetEnemy(int id) => _enemies.GetValueOrDefault(id);

    public PlayerState AddPlayer(long peerId, string name)
    {
        if (_players.TryGetValue(peerId, out var existing)) return existing;
        if (_players.Count >= WorldRules.MaxPlayers)
            throw new InvalidOperationException("The party is full.");

        var player = new PlayerState(peerId, SanitizeName(name, peerId), NextSpawnPoint(), Stats.StarterHero);
        _players.Add(peerId, player);
        return player;
    }

    public bool RemovePlayer(long peerId) => _players.Remove(peerId);

    public EnemyState SpawnEnemy(EnemyKind kind, Vec2 position)
    {
        var stats = kind switch
        {
            EnemyKind.TrainingDummy => Stats.TrainingDummy,
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        var enemy = new EnemyState(_nextEnemyId++, kind, WorldRules.ClampToArena(position), stats);
        _enemies.Add(enemy.Id, enemy);
        return enemy;
    }

    /// <summary>
    /// Applies a client's reported position. Movement is client-authoritative
    /// among friends, but the host still clamps impossible jumps and keeps
    /// everyone inside the arena. Returns the position the host accepted.
    /// </summary>
    public Vec2 ApplyMove(long peerId, Vec2 requested, Facing facing, double now)
    {
        if (!_players.TryGetValue(peerId, out var p)) return requested;
        if (!requested.IsFinite) return p.Position;

        Vec2 target = WorldRules.ClampToArena(requested);
        if (!double.IsNaN(p.LastMoveTime))
        {
            double elapsed = Math.Clamp(now - p.LastMoveTime, 0, 0.5);
            float allowed = (float)(WorldRules.WalkSpeed * elapsed * 1.5) + MoveSlack;
            target = p.Position + (target - p.Position).ClampLength(allowed);
        }

        p.Position = target;
        p.Facing = Enum.IsDefined(facing) ? facing : p.Facing;
        p.LastMoveTime = now;
        return target;
    }

    /// <summary>
    /// A player asked to basic-attack. The host auto-targets the nearest living
    /// enemy in range, checks the cooldown and rolls damage. Returns null when
    /// nothing happens (cooldown, nobody in range, unknown player).
    /// </summary>
    public AttackEvent? TryBasicAttack(long peerId, double now)
    {
        if (!_players.TryGetValue(peerId, out var p)) return null;
        if (now < p.NextAttackTime) return null;

        var target = FindNearestEnemy(p.Position, CombatRules.BasicAttackRange);
        if (target is null) return null;

        p.NextAttackTime = now + CombatRules.BasicAttackCooldown;
        p.Facing = FacingExtensions.FromDirection(target.Position - p.Position, p.Facing);

        var roll = CombatRules.RollBasicAttack(p.Stats, target.Stats, _rng);
        target.Health = Math.Max(0, target.Health - roll.Amount);
        bool killed = target.Health == 0;
        if (killed) target.RespawnAt = now + DummyRespawnSeconds;

        return new AttackEvent(peerId, target.Id, roll.Amount, roll.IsCrit, target.Health, killed);
    }

    public EnemyState? FindNearestEnemy(Vec2 from, float range) =>
        _enemies.Values
            .Where(e => e.IsAlive && CombatRules.InRange(from, e.Position, range))
            .OrderBy(e => (e.Position - from).LengthSquared)
            .ThenBy(e => e.Id)
            .FirstOrDefault();

    /// <summary>Advances timers (respawns). Call once per host frame.</summary>
    public void Tick(double now)
    {
        foreach (var e in _enemies.Values)
        {
            if (!e.IsAlive && now >= e.RespawnAt)
                e.Health = e.Stats.MaxHealth;
        }
    }

    public WorldSnapshot CreateSnapshot()
    {
        var players = _players.Values
            .OrderBy(p => p.PeerId)
            .Select(p => new PlayerSnapshot(p.PeerId, p.Name, p.Position, p.Facing, p.Health, p.Stats.MaxHealth))
            .ToArray();
        var enemies = _enemies.Values
            .OrderBy(e => e.Id)
            .Select(e => new EnemySnapshot(e.Id, e.Kind, e.Position, e.Health, e.Stats.MaxHealth))
            .ToArray();
        return new WorldSnapshot(++_tick, players, enemies);
    }

    private Vec2 NextSpawnPoint()
    {
        // Spread players in a small ring around the arena centre.
        var centre = WorldRules.ArenaSize * 0.5f;
        int slot = _players.Count;
        double angle = slot * (Math.PI * 2 / WorldRules.MaxPlayers);
        return centre + new Vec2((float)Math.Cos(angle) * 48f, (float)Math.Sin(angle) * 32f + 64f);
    }

    public static string SanitizeName(string? name, long peerId)
    {
        var clean = new string((name ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (clean.Length > 16) clean = clean[..16];
        return clean.Length == 0 ? $"Hero {peerId % 1000}" : clean;
    }
}
