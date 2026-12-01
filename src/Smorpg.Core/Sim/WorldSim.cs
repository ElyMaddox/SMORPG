using System;
using System.Collections.Generic;
using System.Linq;
using Smorpg.Core.Net;
using Smorpg.Core.Progression;
using Smorpg.Core.Rules;

namespace Smorpg.Core.Sim;

/// <summary>
/// The authoritative world. Only the host runs one. Clients send intents
/// ("I moved here", "I want to attack", "put a point in Strength") and the
/// host decides what happens.
///
/// Time is always passed in (seconds on the host clock) so the simulation is
/// deterministic and easy to test.
/// </summary>
public sealed class WorldSim
{
    /// <summary>How long a defeated training dummy stays down.</summary>
    public const double DummyRespawnSeconds = 3.0;

    /// <summary>XP for defeating a training dummy.</summary>
    public const int DummyXp = 25;

    /// <summary>Everyone within this distance of a defeated enemy gets the full XP (no kill stealing).</summary>
    public const float XpShareRadius = 480f;

    /// <summary>Projectile speeds in game pixels per second.</summary>
    public const float ArrowSpeed = 420f;
    public const float FireballSpeed = 260f;

    /// <summary>A projectile that has not landed after this long is dropped.</summary>
    public const double ProjectileLifetime = 3.0;

    /// <summary>Extra distance allowed per move to absorb network jitter.</summary>
    public const float MoveSlack = 12f;

    private readonly Dictionary<long, PlayerState> _players = new();
    private readonly Dictionary<int, EnemyState> _enemies = new();
    private readonly HashSet<long> _changedCharacters = new();
    private readonly Random _rng;
    private readonly List<ProjectileState> _projectiles = new();
    private int _nextEnemyId = 1;
    private int _nextProjectileId = 1;
    private double _lastTick = double.NaN;
    private uint _tick;

    public WorldSim(int seed = 12345) => _rng = new Random(seed);

    public IReadOnlyCollection<PlayerState> Players => _players.Values;
    public IReadOnlyCollection<EnemyState> Enemies => _enemies.Values;
    public int ProjectilesInFlight => _projectiles.Count;

    public PlayerState? GetPlayer(long peerId) => _players.GetValueOrDefault(peerId);
    public EnemyState? GetEnemy(int id) => _enemies.GetValueOrDefault(id);

    /// <summary>Adds a fresh level 1 Guardian. Handy for tests.</summary>
    public PlayerState AddPlayer(long peerId, string name) =>
        AddPlayer(peerId, Character.Create(SanitizeName(name, peerId), CharacterClass.Guardian).ToData());

    /// <summary>
    /// Adds a player with the character they brought from their save. The data
    /// is repaired by <see cref="Character.FromData"/> before it is used.
    /// </summary>
    public PlayerState AddPlayer(long peerId, CharacterData data)
    {
        if (_players.TryGetValue(peerId, out var existing)) return existing;
        if (_players.Count >= WorldRules.MaxPlayers)
            throw new InvalidOperationException("The party is full.");

        var character = Character.FromData(data with { Name = SanitizeName(data.Name, peerId) });
        var player = new PlayerState(peerId, NextSpawnPoint(), character);
        _players.Add(peerId, player);
        _changedCharacters.Add(peerId);
        return player;
    }

    public bool RemovePlayer(long peerId)
    {
        _changedCharacters.Remove(peerId);
        return _players.Remove(peerId);
    }

    public EnemyState SpawnEnemy(EnemyKind kind, Vec2 position)
    {
        var (stats, xp) = kind switch
        {
            EnemyKind.TrainingDummy => (Stats.TrainingDummy, DummyXp),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        var enemy = new EnemyState(_nextEnemyId++, kind, WorldRules.ClampToArena(position), stats) { XpReward = xp };
        _enemies.Add(enemy.Id, enemy);
        return enemy;
    }

    // ---------------- Movement ----------------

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

    // ---------------- Combat ----------------

    /// <summary>
    /// A player asked to basic-attack. The host auto-targets the nearest living
    /// enemy within the player's class range and checks the cooldown. A melee
    /// class hits at once; a Ranger fires an arrow and a Mystic a fireball,
    /// which land in a later <see cref="Tick"/>. Returns null when nothing
    /// happens (cooldown, nobody in range, unknown player).
    /// </summary>
    public AttackOutcome? TryAttack(long peerId, double now)
    {
        if (!_players.TryGetValue(peerId, out var p)) return null;
        if (now < p.NextAttackTime) return null;

        var target = FindNearestEnemy(p.Position, p.Stats.AttackRange);
        if (target is null) return null;

        p.NextAttackTime = now + CombatRules.BasicAttackCooldown;
        p.Facing = FacingExtensions.FromDirection(target.Position - p.Position, p.Facing);

        var kind = p.Character.Def.BasicProjectile;
        if (kind != ProjectileKind.None)
            return new AttackOutcome(null, Fire(p, kind, target, now, 1f, 0f, 0));

        var roll = CombatRules.RollBasicAttack(p.Stats, target.Stats, _rng);
        bool killed = ApplyDamage(target, roll.Amount, now);
        return new AttackOutcome(new AttackEvent(peerId, target.Id, roll.Amount, roll.IsCrit, target.Health, killed), null);
    }

    private ProjectileSpawn Fire(PlayerState p, ProjectileKind kind, EnemyState target, double now,
        float multiplier, float bonusPct, double stunSeconds)
    {
        // Leave from the hands, not the feet.
        var from = p.Position + new Vec2(0, -24);
        var proj = new ProjectileState
        {
            Id = _nextProjectileId++,
            OwnerPeerId = p.PeerId,
            Kind = kind,
            Position = from,
            TargetEnemyId = target.Id,
            Speed = kind == ProjectileKind.Fireball ? FireballSpeed : ArrowSpeed,
            Stats = p.Stats,
            Multiplier = multiplier,
            BonusPct = bonusPct,
            StunSeconds = stunSeconds,
            ExpiresAt = now + ProjectileLifetime,
        };
        _projectiles.Add(proj);
        return new ProjectileSpawn(proj.Id, p.PeerId, kind, from, target.Id, proj.Speed);
    }

    /// <summary>
    /// Moves projectiles towards their targets and resolves the ones that
    /// arrive. A projectile whose target is already down just fizzles.
    /// </summary>
    private List<AttackEvent> AdvanceProjectiles(double now, double dt)
    {
        var hits = new List<AttackEvent>();
        for (int i = _projectiles.Count - 1; i >= 0; i--)
        {
            var proj = _projectiles[i];
            if (!_enemies.TryGetValue(proj.TargetEnemyId, out var target) || !target.IsAlive || now >= proj.ExpiresAt)
            {
                _projectiles.RemoveAt(i);
                continue;
            }

            // Aim at the body, not the feet.
            var aim = target.Position + new Vec2(0, -20);
            var toTarget = aim - proj.Position;
            float step = proj.Speed * (float)dt;
            if (toTarget.Length > step + 6f)
            {
                proj.Position += toTarget.ClampLength(step);
                continue;
            }

            _projectiles.RemoveAt(i);
            var roll = CombatRules.RollDamage(proj.Stats, target.Stats, proj.Multiplier, proj.BonusPct, _rng);
            bool killed = ApplyDamage(target, roll.Amount, now);
            if (!killed && proj.StunSeconds > 0) target.StunnedUntil = Math.Max(target.StunnedUntil, now + proj.StunSeconds);
            hits.Add(new AttackEvent(proj.OwnerPeerId, target.Id, roll.Amount, roll.IsCrit, target.Health, killed, proj.Id));
        }
        hits.Reverse(); // oldest first
        return hits;
    }

    /// <summary>
    /// A player pressed an ability key (slot 0 to 3). Returns null when nothing
    /// happens: empty slot, still cooling down, or no enemy in range for an
    /// ability that needs one. A failed attempt never starts the cooldown.
    /// </summary>
    public AbilityEvent? TryUseAbility(long peerId, int slot, double now)
    {
        if (!_players.TryGetValue(peerId, out var p)) return null;
        var ability = p.Character.AbilityInSlot(slot);
        if (ability is null || !p.Character.HasUnlocked(ability)) return null;
        if (now < p.AbilityReadyTime(ability.Id)) return null;

        // Pick enemies.
        var targets = new List<EnemyState>();
        Vec2 centre = p.Position;
        switch (ability.Targeting)
        {
            case AbilityTargeting.NearestEnemy:
            {
                var inRange = EnemiesNear(p.Position, ability.Range).ToList();
                if (inRange.Count == 0) return null;
                var first = inRange[0];
                p.Facing = FacingExtensions.FromDirection(first.Position - p.Position, p.Facing);
                if (ability.Radius > 0)
                {
                    centre = first.Position;
                    targets.AddRange(EnemiesNear(centre, ability.Radius));
                }
                else
                {
                    targets.AddRange(inRange.Take(Math.Max(1, ability.MaxTargets)));
                }
                break;
            }
            case AbilityTargeting.AroundSelf when ability.DealsDamage:
                targets.AddRange(EnemiesNear(p.Position, ability.Radius));
                break;
        }

        var hits = new List<AbilityHit>();
        var projectiles = new List<ProjectileSpawn>();
        if (ability.DealsDamage && ability.Projectile != ProjectileKind.None)
        {
            // Arrows and fireballs fly; their hits arrive later from Tick.
            float bonus = p.Character.AbilityDamageBonus(ability.Id);
            foreach (var e in targets)
                projectiles.Add(Fire(p, ability.Projectile, e, now, ability.DamageMultiplier, bonus, ability.StunSeconds));
        }
        else if (ability.DealsDamage)
        {
            float bonus = p.Character.AbilityDamageBonus(ability.Id);
            foreach (var e in targets)
            {
                var roll = CombatRules.RollDamage(p.Stats, e.Stats, ability.DamageMultiplier, bonus, _rng);
                bool killed = ApplyDamage(e, roll.Amount, now);
                if (!killed && ability.StunSeconds > 0) e.StunnedUntil = Math.Max(e.StunnedUntil, now + ability.StunSeconds);
                hits.Add(new AbilityHit(e.Id, roll.Amount, roll.IsCrit, e.Health, killed));
            }
        }

        // Pick allies for heals and buffs.
        var allies = ability.Targeting switch
        {
            AbilityTargeting.Self => new List<PlayerState> { p },
            AbilityTargeting.AroundSelf => _players.Values
                .Where(a => CombatRules.InRange(p.Position, a.Position, ability.Radius))
                .OrderBy(a => a.PeerId).ToList(),
            _ => new List<PlayerState>(),
        };

        var heals = new List<AbilityHeal>();
        if (ability.Heals)
        {
            foreach (var a in allies)
            {
                int amount = CombatRules.HealAmount(p.Stats, a.Stats.MaxHealth, ability.HealScale, ability.HealPctOfMax);
                int before = a.Health;
                a.Health = Math.Min(a.Stats.MaxHealth, a.Health + amount);
                heals.Add(new AbilityHeal(a.PeerId, a.Health - before, a.Health));
            }
        }

        var buffed = new List<long>();
        if (ability.Buffs)
        {
            foreach (var a in allies)
            {
                a.BuffList.RemoveAll(b => b.SourceAbilityId == ability.Id);
                a.BuffList.Add(new ActiveBuff(ability.Buff, ability.BuffAmount, now + ability.BuffSeconds, ability.Id));
                RecomputeStats(a);
                buffed.Add(a.PeerId);
            }
        }

        double cooldown = Math.Round(ability.Cooldown * p.Stats.CooldownScale, 2);
        p.AbilityReadyAt[ability.Id] = now + cooldown;
        return new AbilityEvent(peerId, ability.Id, cooldown, hits.ToArray(), heals.ToArray(), buffed.ToArray(), projectiles.ToArray());
    }

    /// <summary>Living enemies within range, nearest first.</summary>
    public IEnumerable<EnemyState> EnemiesNear(Vec2 from, float range) =>
        _enemies.Values
            .Where(e => e.IsAlive && CombatRules.InRange(from, e.Position, range))
            .OrderBy(e => (e.Position - from).LengthSquared)
            .ThenBy(e => e.Id);

    public EnemyState? FindNearestEnemy(Vec2 from, float range) => EnemiesNear(from, range).FirstOrDefault();

    /// <summary>Returns true if this hit defeated the enemy. Awards XP on a kill.</summary>
    private bool ApplyDamage(EnemyState target, int amount, double now)
    {
        if (!target.IsAlive) return false;
        target.Health = Math.Max(0, target.Health - amount);
        if (target.Health > 0) return false;

        target.RespawnAt = now + DummyRespawnSeconds;
        foreach (var p in _players.Values)
        {
            if (CombatRules.InRange(p.Position, target.Position, XpShareRadius))
                GrantXp(p.PeerId, target.XpReward);
        }
        return true;
    }

    // ---------------- Progression (host decides, clients ask) ----------------

    /// <summary>Gives XP to one player. Returns levels gained. Level ups refill health.</summary>
    public int GrantXp(long peerId, int amount)
    {
        if (!_players.TryGetValue(peerId, out var p) || amount <= 0) return 0;
        if (p.Character.IsMaxLevel) return 0;
        int levels = p.Character.AddXp(amount);
        if (levels > 0)
        {
            RecomputeStats(p);
            p.Health = p.Stats.MaxHealth;
        }
        _changedCharacters.Add(peerId);
        return levels;
    }

    /// <summary>Developer shortcut: jump a player up some levels.</summary>
    public int GrantLevels(long peerId, int levels)
    {
        if (!_players.TryGetValue(peerId, out var p) || levels <= 0) return 0;
        int before = p.Character.Level;
        p.Character.SetLevel(before + levels);
        RecomputeStats(p);
        p.Health = p.Stats.MaxHealth;
        _changedCharacters.Add(peerId);
        return p.Character.Level - before;
    }

    public bool TrySpendAttribute(long peerId, AttributeKind a) =>
        Change(peerId, c => c.TrySpendAttribute(a));

    public bool TryRefundAttribute(long peerId, AttributeKind a) =>
        Change(peerId, c => c.TryRefundAttribute(a));

    public bool AutoSpendAttributes(long peerId) =>
        Change(peerId, c => c.AutoSpendAttributes() > 0);

    public bool TryRankPerk(long peerId, string perkId) =>
        Change(peerId, c => c.TryRankPerk(perkId));

    public bool ResetPoints(long peerId) =>
        Change(peerId, c => { c.ResetPoints(); return true; });

    public bool TrySetAbilitySlot(long peerId, int slot, string? abilityId) =>
        Change(peerId, c => c.TrySetSlot(slot, abilityId));

    private bool Change(long peerId, Func<Character, bool> change)
    {
        if (!_players.TryGetValue(peerId, out var p)) return false;
        if (!change(p.Character)) return false;
        RecomputeStats(p);
        _changedCharacters.Add(peerId);
        return true;
    }

    /// <summary>
    /// Recalculates stats after a change. Gaining max health also adds that
    /// much current health, so spending a point in CON never looks like damage.
    /// </summary>
    private static void RecomputeStats(PlayerState p)
    {
        int oldMax = p.Stats.MaxHealth;
        p.Stats = p.Character.ComputeStats(p.BuffList);
        int gained = p.Stats.MaxHealth - oldMax;
        p.Health = Math.Clamp(p.Health + Math.Max(0, gained), 1, p.Stats.MaxHealth);
    }

    /// <summary>
    /// Players whose character sheet changed since the last call (joined,
    /// gained XP, spent points). The host sends their sheets to everyone.
    /// </summary>
    public long[] TakeChangedCharacters()
    {
        var ids = _changedCharacters.Where(_players.ContainsKey).OrderBy(id => id).ToArray();
        _changedCharacters.Clear();
        return ids;
    }

    // ---------------- Time ----------------

    /// <summary>
    /// Advances time: projectiles fly and land, defeated enemies respawn, buffs
    /// expire. Call once per host frame. Returns the projectile hits that
    /// landed, for the host to broadcast.
    /// </summary>
    public IReadOnlyList<AttackEvent> Tick(double now)
    {
        double dt = double.IsNaN(_lastTick) ? 0 : Math.Clamp(now - _lastTick, 0, 0.25);
        _lastTick = now;
        var hits = AdvanceProjectiles(now, dt);

        foreach (var e in _enemies.Values)
        {
            if (!e.IsAlive && now >= e.RespawnAt)
                e.Health = e.Stats.MaxHealth;
        }
        foreach (var p in _players.Values)
        {
            if (p.BuffList.RemoveAll(b => now >= b.ExpiresAt) > 0)
                RecomputeStats(p);
        }
        return hits;
    }

    public WorldSnapshot CreateSnapshot()
    {
        var players = _players.Values
            .OrderBy(p => p.PeerId)
            .Select(p => new PlayerSnapshot(p.PeerId, p.Name, p.Position, p.Facing, p.Health, p.Stats.MaxHealth, p.Character.Class))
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
        if (clean.Length > Character.MaxNameLength) clean = clean[..Character.MaxNameLength];
        return clean.Length == 0 ? $"Hero {peerId % 1000}" : clean;
    }
}
