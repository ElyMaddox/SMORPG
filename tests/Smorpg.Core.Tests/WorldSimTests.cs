using System;
using System.Linq;
using Smorpg.Core;
using Smorpg.Core.Net;
using Smorpg.Core.Rules;
using Smorpg.Core.Sim;
using Xunit;

namespace Smorpg.Core.Tests;

public class WorldSimTests
{
    private static (WorldSim sim, PlayerState host, EnemyState dummy) NewWorldWithDummyNextToHost()
    {
        var sim = new WorldSim(seed: 1);
        var host = sim.AddPlayer(1, "Host");
        var dummy = sim.SpawnEnemy(EnemyKind.TrainingDummy, host.Position + new Vec2(40, 0));
        return (sim, host, dummy);
    }

    [Fact]
    public void Attack_hits_dummy_in_range_and_lowers_health()
    {
        var (sim, _, dummy) = NewWorldWithDummyNextToHost();

        var hit = sim.TryBasicAttack(1, now: 0);

        Assert.NotNull(hit);
        Assert.Equal(dummy.Id, hit!.Value.TargetEnemyId);
        Assert.True(hit.Value.Damage > 0);
        Assert.Equal(dummy.Stats.MaxHealth - hit.Value.Damage, dummy.Health);
    }

    [Fact]
    public void Attack_respects_cooldown()
    {
        var (sim, _, _) = NewWorldWithDummyNextToHost();

        Assert.NotNull(sim.TryBasicAttack(1, now: 0));
        Assert.Null(sim.TryBasicAttack(1, now: CombatRules.BasicAttackCooldown / 2));
        Assert.NotNull(sim.TryBasicAttack(1, now: CombatRules.BasicAttackCooldown));
    }

    [Fact]
    public void Attack_does_nothing_when_no_enemy_in_range()
    {
        var sim = new WorldSim();
        var host = sim.AddPlayer(1, "Host");
        sim.SpawnEnemy(EnemyKind.TrainingDummy, host.Position + new Vec2(CombatRules.BasicAttackRange + 20, 0));

        Assert.Null(sim.TryBasicAttack(1, now: 0));
    }

    [Fact]
    public void Attack_auto_targets_nearest_enemy()
    {
        var sim = new WorldSim();
        var host = sim.AddPlayer(1, "Host");
        sim.SpawnEnemy(EnemyKind.TrainingDummy, host.Position + new Vec2(60, 0));
        var near = sim.SpawnEnemy(EnemyKind.TrainingDummy, host.Position + new Vec2(0, -30));

        var hit = sim.TryBasicAttack(1, now: 0);

        Assert.Equal(near.Id, hit!.Value.TargetEnemyId);
        Assert.Equal(Facing.Up, host.Facing);
    }

    [Fact]
    public void Defeated_dummy_respawns_with_full_health()
    {
        var (sim, _, dummy) = NewWorldWithDummyNextToHost();
        double now = 0;
        AttackEvent? last = null;
        for (int i = 0; i < 100 && dummy.IsAlive; i++, now += CombatRules.BasicAttackCooldown)
            last = sim.TryBasicAttack(1, now);

        Assert.False(dummy.IsAlive);
        Assert.True(last!.Value.Killed);
        Assert.Null(sim.TryBasicAttack(1, now + 10)); // nothing alive to hit

        sim.Tick(now + WorldSim.DummyRespawnSeconds);
        Assert.True(dummy.IsAlive);
        Assert.Equal(dummy.Stats.MaxHealth, dummy.Health);
    }

    [Fact]
    public void Move_is_clamped_to_plausible_speed()
    {
        var sim = new WorldSim();
        var p = sim.AddPlayer(2, "Client");
        var start = p.Position;
        sim.ApplyMove(2, start, Facing.Down, now: 0);

        // Teleport request 500 px away after 0.1 s.
        var accepted = sim.ApplyMove(2, start + new Vec2(300, 0), Facing.Right, now: 0.1);

        float maxStep = (float)(WorldRules.WalkSpeed * 0.1 * 1.5) + WorldSim.MoveSlack;
        Assert.True(Vec2.Distance(start, accepted) <= maxStep + 0.01f);
        Assert.Equal(Facing.Right, p.Facing);
    }

    [Fact]
    public void Move_is_kept_inside_arena_and_rejects_nan()
    {
        var sim = new WorldSim();
        var p = sim.AddPlayer(2, "Client");

        var accepted = sim.ApplyMove(2, new Vec2(-1000, -1000), Facing.Up, now: 0);
        Assert.Equal(WorldRules.ArenaMargin, accepted.X);
        Assert.Equal(WorldRules.ArenaMargin, accepted.Y);

        var kept = sim.ApplyMove(2, new Vec2(float.NaN, 5), Facing.Up, now: 0.05);
        Assert.Equal(accepted, kept);
    }

    [Fact]
    public void Party_is_capped_at_max_players()
    {
        var sim = new WorldSim();
        for (int i = 1; i <= WorldRules.MaxPlayers; i++) sim.AddPlayer(i, $"P{i}");
        Assert.Throws<InvalidOperationException>(() => sim.AddPlayer(99, "Late"));
    }

    [Theory]
    [InlineData(null, 7, "Hero 7")]
    [InlineData("   ", 7, "Hero 7")]
    [InlineData("Ely", 7, "Ely")]
    [InlineData("AVeryLongNameThatKeepsGoing", 7, "AVeryLongNameTha")]
    public void Names_are_sanitized(string? input, long peer, string expected) =>
        Assert.Equal(expected, WorldSim.SanitizeName(input, peer));

    [Fact]
    public void Snapshot_round_trips_through_codec()
    {
        var (sim, _, _) = NewWorldWithDummyNextToHost();
        sim.AddPlayer(42, "Friend");
        sim.TryBasicAttack(1, 0);

        var snap = sim.CreateSnapshot();
        var decoded = Codec.DecodeSnapshot(Codec.Encode(snap));

        Assert.Equal(snap.Tick, decoded.Tick);
        Assert.Equal(snap.Players, decoded.Players);
        Assert.Equal(snap.Enemies, decoded.Enemies);
    }

    [Fact]
    public void Attack_event_round_trips_through_codec()
    {
        var e = new AttackEvent(3, 9, 17, true, 40, false);
        Assert.Equal(e, Codec.DecodeAttack(Codec.Encode(e)));
    }

    [Fact]
    public void Damage_rolls_stay_within_variance_and_crit_bounds()
    {
        var rng = new Random(7);
        var rolls = Enumerable.Range(0, 2000)
            .Select(_ => CombatRules.RollBasicAttack(Stats.StarterHero, Stats.TrainingDummy, rng))
            .ToList();

        float baseDmg = Stats.StarterHero.Attack;
        Assert.All(rolls.Where(r => !r.IsCrit), r =>
            Assert.InRange(r.Amount, (int)MathF.Floor(baseDmg * 0.9f), (int)MathF.Ceiling(baseDmg * 1.1f)));
        Assert.Contains(rolls, r => r.IsCrit);
        Assert.Contains(rolls, r => !r.IsCrit);
    }
}

internal static class WorldSimTestExtensions
{
    /// <summary>Basic attack for melee tests: the immediate hit, if any.</summary>
    public static AttackEvent? TryBasicAttack(this WorldSim sim, long peerId, double now) =>
        sim.TryAttack(peerId, now)?.Hit;
}
