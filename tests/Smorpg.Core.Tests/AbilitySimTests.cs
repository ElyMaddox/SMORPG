using System.Linq;
using Smorpg.Core.Net;
using Smorpg.Core.Progression;
using Smorpg.Core.Rules;
using Smorpg.Core.Sim;
using Xunit;

namespace Smorpg.Core.Tests;

public class AbilitySimTests
{
    private static (WorldSim sim, PlayerState p) World(CharacterClass cls, int level = 1, long peer = 1)
    {
        var sim = new WorldSim(seed: 3);
        var c = Character.Create("P", cls);
        c.SetLevel(level);
        var p = sim.AddPlayer(peer, c.ToData());
        sim.TakeChangedCharacters();
        return (sim, p);
    }

    [Fact]
    public void Joining_uses_the_players_own_character()
    {
        var (_, p) = World(CharacterClass.Mystic, level: 7);
        Assert.Equal(CharacterClass.Mystic, p.Character.Class);
        Assert.Equal(7, p.Character.Level);
        Assert.Equal(p.Stats.MaxHealth, p.Health);
    }

    [Fact]
    public void Single_target_ability_fires_at_nearest_and_starts_cooldown()
    {
        var (sim, p) = World(CharacterClass.Ranger);
        var near = sim.SpawnEnemy(EnemyKind.TrainingDummy, p.Position + new Vec2(100, 0));
        sim.SpawnEnemy(EnemyKind.TrainingDummy, p.Position + new Vec2(-150, 0));

        var e = sim.TryUseAbility(1, slot: 0, now: 0);

        Assert.NotNull(e);
        Assert.Equal("ranger.power_shot", e!.AbilityId);
        Assert.Empty(e.Hits); // the arrow is still flying
        var arrow = Assert.Single(e.Projectiles);
        Assert.Equal(ProjectileKind.Arrow, arrow.Kind);
        Assert.Equal(near.Id, arrow.TargetEnemyId);

        var landed = FlyAll(sim, from: 0);
        var hit = Assert.Single(landed);
        Assert.Equal(arrow.Id, hit.ProjectileId);
        Assert.True(hit.Damage > p.Stats.Attack); // 2x multiplier

        Assert.Null(sim.TryUseAbility(1, 0, now: e.Cooldown - 0.01));
        Assert.NotNull(sim.TryUseAbility(1, 0, now: e.Cooldown));
    }

    /// <summary>Ticks in 50 ms steps until every projectile has landed; returns the hits.</summary>
    private static System.Collections.Generic.List<AttackEvent> FlyAll(WorldSim sim, double from)
    {
        var hits = new System.Collections.Generic.List<AttackEvent>();
        double t = from;
        sim.Tick(t);
        for (int i = 0; i < 100 && sim.ProjectilesInFlight > 0; i++)
        {
            t += 0.05;
            hits.AddRange(sim.Tick(t));
        }
        return hits;
    }

    [Fact]
    public void Ability_with_no_target_does_nothing_and_keeps_its_cooldown_ready()
    {
        var (sim, p) = World(CharacterClass.Mystic);
        sim.SpawnEnemy(EnemyKind.TrainingDummy, p.Position + new Vec2(400, 0));

        Assert.Null(sim.TryUseAbility(1, 0, now: 0));
        Assert.Equal(0, p.AbilityReadyTime("mystic.firebolt"));
    }

    [Fact]
    public void Empty_or_out_of_range_slots_do_nothing()
    {
        var (sim, _) = World(CharacterClass.Guardian);
        Assert.Null(sim.TryUseAbility(1, 2, 0));
        Assert.Null(sim.TryUseAbility(1, -1, 0));
        Assert.Null(sim.TryUseAbility(1, 9, 0));
        Assert.Null(sim.TryUseAbility(99, 0, 0));
    }

    [Fact]
    public void Area_ability_hits_everything_in_radius()
    {
        var (sim, p) = World(CharacterClass.Guardian, level: 4);
        var a = sim.SpawnEnemy(EnemyKind.TrainingDummy, p.Position + new Vec2(40, 0));
        var b = sim.SpawnEnemy(EnemyKind.TrainingDummy, p.Position + new Vec2(-50, 20));
        sim.SpawnEnemy(EnemyKind.TrainingDummy, p.Position + new Vec2(0, -200));

        var e = sim.TryUseAbility(1, slot: 1, now: 0); // Whirlwind

        Assert.Equal("guardian.whirlwind", e!.AbilityId);
        Assert.Equal(new[] { a.Id, b.Id }.OrderBy(x => x), e.Hits.Select(h => h.EnemyId).OrderBy(x => x));
    }

    [Fact]
    public void Multi_shot_hits_up_to_three_targets()
    {
        var (sim, p) = World(CharacterClass.Ranger, level: 4);
        for (int i = 0; i < 5; i++) sim.SpawnEnemy(EnemyKind.TrainingDummy, p.Position + new Vec2(30 + i * 20, 0));

        var e = sim.TryUseAbility(1, slot: 1, now: 0);

        Assert.Equal("ranger.multi_shot", e!.AbilityId);
        Assert.Equal(3, e.Projectiles.Length);
        Assert.Equal(3, e.Projectiles.Select(x => x.TargetEnemyId).Distinct().Count());
        Assert.Equal(3, FlyAll(sim, 0).Count);
    }

    [Fact]
    public void Stun_is_recorded_on_enemies_that_survive()
    {
        var (sim, p) = World(CharacterClass.Guardian);
        var d = sim.SpawnEnemy(EnemyKind.TrainingDummy, p.Position + new Vec2(40, 0));
        sim.TryUseAbility(1, 0, now: 5);
        Assert.Equal(5 + 1.5, d.StunnedUntil, 3);
    }

    [Fact]
    public void Healing_circle_heals_nearby_allies_but_not_far_ones()
    {
        var sim = new WorldSim();
        var mystic = Character.Create("M", CharacterClass.Mystic);
        mystic.SetLevel(4);
        var healer = sim.AddPlayer(1, mystic.ToData());
        var near = sim.AddPlayer(2, "Near");
        var far = sim.AddPlayer(3, "Far");
        sim.ApplyMove(3, healer.Position + new Vec2(300, 0), Facing.Down, 0);
        sim.ApplyMove(3, healer.Position + new Vec2(300, 0), Facing.Down, 0.5);
        sim.ApplyMove(3, healer.Position + new Vec2(300, 0), Facing.Down, 1.0);
        near.Health = 10;
        far.Health = 10;

        var e = sim.TryUseAbility(1, slot: 1, now: 2); // Mending Circle

        Assert.Equal("mystic.mending_circle", e!.AbilityId);
        Assert.Contains(e.Heals, h => h.PeerId == 2 && h.HealthAfter > 10);
        Assert.DoesNotContain(e.Heals, h => h.PeerId == 3);
        Assert.Equal(10, far.Health);
    }

    [Fact]
    public void Buff_raises_stats_then_expires()
    {
        var (sim, p) = World(CharacterClass.Ranger, level: 20);
        float before = p.Stats.DamageScale;
        int slot = p.Character.Loadout.ToList().IndexOf(null);
        Assert.True(sim.TrySetAbilitySlot(1, slot >= 0 ? slot : 3, "ranger.focus"));
        slot = p.Character.Loadout.ToList().IndexOf("ranger.focus");

        var e = sim.TryUseAbility(1, slot, now: 0);

        Assert.Equal(new long[] { 1 }, e!.Buffed);
        Assert.True(p.Stats.DamageScale > before);
        sim.Tick(7.9);
        Assert.True(p.Stats.DamageScale > before);
        sim.Tick(8.0);
        Assert.Equal(before, p.Stats.DamageScale);
    }

    [Fact]
    public void Killing_an_enemy_gives_xp_to_everyone_nearby()
    {
        var sim = new WorldSim();
        var a = sim.AddPlayer(1, "A");
        var b = sim.AddPlayer(2, "B");
        var dummy = sim.SpawnEnemy(EnemyKind.TrainingDummy, a.Position + new Vec2(30, 0));
        sim.TakeChangedCharacters();

        double now = 0;
        while (dummy.IsAlive) { sim.TryBasicAttack(1, now); now += 1; }

        Assert.Equal(WorldSim.DummyXp, a.Character.Xp);
        Assert.Equal(WorldSim.DummyXp, b.Character.Xp); // shared, not split
        Assert.Equal(new long[] { 1, 2 }, sim.TakeChangedCharacters());
        Assert.Empty(sim.TakeChangedCharacters());
    }

    [Fact]
    public void Level_up_on_the_host_refills_health_and_raises_max_health()
    {
        var (sim, p) = World(CharacterClass.Guardian);
        int oldMax = p.Stats.MaxHealth;
        p.Health = 5;

        int levels = sim.GrantXp(1, ProgressionRules.XpToNextLevel(1));

        Assert.Equal(1, levels);
        Assert.True(p.Stats.MaxHealth > oldMax);
        Assert.Equal(p.Stats.MaxHealth, p.Health);
    }

    [Fact]
    public void Spending_on_the_host_updates_stats_and_marks_the_sheet_changed()
    {
        var (sim, p) = World(CharacterClass.Guardian, level: 2);
        int health = p.Health;

        Assert.True(sim.TrySpendAttribute(1, AttributeKind.Constitution));
        Assert.Equal(health + 5, p.Health); // gaining max health never looks like damage
        Assert.True(sim.TryRankPerk(1, "any.toughness"));
        Assert.False(sim.TryRankPerk(1, "any.toughness")); // only 1 perk point at level 2
        Assert.Equal(new long[] { 1 }, sim.TakeChangedCharacters());

        Assert.True(sim.ResetPoints(1));
        Assert.True(p.Health <= p.Stats.MaxHealth);
    }

    [Fact]
    public void Clients_see_the_same_stats_as_the_host_from_the_synced_sheet()
    {
        var (sim, p) = World(CharacterClass.Mystic, level: 9);
        sim.AutoSpendAttributes(1);
        sim.TryRankPerk(1, "mystic.healing_hands");

        // What travels over the network...
        var bytes = Codec.Encode(new CharacterSheet(1, p.Character.ToData()));
        // ...rebuilt on a client.
        var clientCopy = Character.FromData(Codec.DecodeSheet(bytes).Data);

        Assert.Equal(p.Character.ComputeStats(), clientCopy.ComputeStats());
        Assert.Equal(p.Stats, clientCopy.ComputeStats()); // no buffs active
    }

    [Fact]
    public void Ability_event_round_trips_through_codec()
    {
        var e = new AbilityEvent(5, "guardian.whirlwind", 7.5,
            new[] { new AbilityHit(1, 20, false, 100, false), new AbilityHit(2, 30, true, 0, true) },
            new[] { new AbilityHeal(5, 12, 90) },
            new long[] { 5, 6 },
            new[] { new ProjectileSpawn(9, 5, ProjectileKind.Fireball, new Vec2(10, 20), 3, 260f) });
        Assert.True(e.SameAs(Codec.DecodeAbility(Codec.Encode(e))));
    }

    [Fact]
    public void Ranger_basic_attack_reaches_further_than_guardian()
    {
        var (sim, p) = World(CharacterClass.Ranger);
        sim.SpawnEnemy(EnemyKind.TrainingDummy, p.Position + new Vec2(120, 0));
        Assert.NotNull(sim.TryAttack(1, 0));

        var (gsim, g) = World(CharacterClass.Guardian);
        gsim.SpawnEnemy(EnemyKind.TrainingDummy, g.Position + new Vec2(120, 0));
        Assert.Null(gsim.TryAttack(1, 0));
    }

    [Theory]
    [InlineData(CharacterClass.Ranger, ProjectileKind.Arrow)]
    [InlineData(CharacterClass.Mystic, ProjectileKind.Fireball)]
    public void Ranged_classes_fire_projectiles_that_land_later(CharacterClass cls, ProjectileKind kind)
    {
        var (sim, p) = World(cls);
        var d = sim.SpawnEnemy(EnemyKind.TrainingDummy, p.Position + new Vec2(110, 0));

        var outcome = sim.TryAttack(1, 0)!.Value;

        Assert.Null(outcome.Hit);
        Assert.Equal(kind, outcome.Projectile!.Value.Kind);
        Assert.Equal(d.Stats.MaxHealth, d.Health); // nothing yet

        sim.Tick(0);
        Assert.Empty(sim.Tick(0.05)); // still flying
        var hits = FlyAll(sim, 0.05);
        var hit = Assert.Single(hits);
        Assert.Equal(outcome.Projectile.Value.Id, hit.ProjectileId);
        Assert.Equal(d.Stats.MaxHealth - hit.Damage, d.Health);
    }

    [Fact]
    public void Guardian_hits_instantly_with_no_projectile()
    {
        var (sim, p) = World(CharacterClass.Guardian);
        sim.SpawnEnemy(EnemyKind.TrainingDummy, p.Position + new Vec2(40, 0));
        var outcome = sim.TryAttack(1, 0)!.Value;
        Assert.NotNull(outcome.Hit);
        Assert.Null(outcome.Projectile);
        Assert.Equal(0, outcome.Hit!.Value.ProjectileId);
    }

    [Fact]
    public void Projectile_fizzles_if_its_target_is_already_down()
    {
        var (sim, p) = World(CharacterClass.Mystic);
        var d = sim.SpawnEnemy(EnemyKind.TrainingDummy, p.Position + new Vec2(120, 0));
        sim.TryAttack(1, 0);
        sim.TryAttack(1, CombatRules.BasicAttackCooldown); // second fireball on the way

        // Something else finishes the dummy before the fireballs arrive.
        var guardian = Character.Create("G", CharacterClass.Guardian);
        guardian.SetLevel(50);
        var g = sim.AddPlayer(2, guardian.ToData());
        for (int i = 0; i < 10; i++) sim.ApplyMove(2, d.Position + new Vec2(-30, 0), Facing.Right, i * 0.5);
        double t = 5;
        while (d.IsAlive) { sim.TryAttack(2, t); t += 1; }

        var hits = FlyAll(sim, t);
        Assert.Empty(hits);
        Assert.Equal(0, sim.ProjectilesInFlight);
    }

    [Fact]
    public void A_killing_projectile_gives_xp()
    {
        var c = Character.Create("R", CharacterClass.Ranger);
        c.SetLevel(30); // big enough to one-shot a dummy with Power Shot
        var sim = new WorldSim(seed: 1);
        var p = sim.AddPlayer(1, c.ToData());
        var d = sim.SpawnEnemy(EnemyKind.TrainingDummy, p.Position + new Vec2(100, 0));
        int xpBefore = p.Character.Xp;

        double t = 0;
        while (d.IsAlive && t < 60)
        {
            sim.TryAttack(1, t);
            FlyAll(sim, t);
            t += 1;
        }

        Assert.False(d.IsAlive);
        Assert.Equal(xpBefore + WorldSim.DummyXp, p.Character.Xp);
    }

    [Fact]
    public void Projectile_and_attack_events_round_trip_through_codec()
    {
        var spawn = new ProjectileSpawn(4, 2, ProjectileKind.Arrow, new Vec2(1.5f, -2), 7, 420f);
        Assert.Equal(spawn, Codec.DecodeProjectile(Codec.Encode(spawn)));
        var hit = new AttackEvent(2, 7, 30, false, 90, false, ProjectileId: 4);
        Assert.Equal(hit, Codec.DecodeAttack(Codec.Encode(hit)));
    }

    [Fact]
    public void Snapshot_carries_each_players_class()
    {
        var (sim, _) = World(CharacterClass.Mystic);
        var snap = Codec.DecodeSnapshot(Codec.Encode(sim.CreateSnapshot()));
        Assert.Equal(CharacterClass.Mystic, snap.Players[0].Class);
    }
}
