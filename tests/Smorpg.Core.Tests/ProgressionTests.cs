using System.Linq;
using Smorpg.Core.Progression;
using Xunit;

namespace Smorpg.Core.Tests;

public class ProgressionTests
{
    [Fact]
    public void New_character_starts_at_level_1_with_creation_points_and_first_ability()
    {
        var c = Character.Create("Ely", CharacterClass.Ranger);

        Assert.Equal(1, c.Level);
        Assert.Equal(0, c.Xp);
        Assert.Equal(ProgressionRules.CreationAttributePoints, c.UnspentAttributePoints);
        Assert.Equal(0, c.UnspentPerkPoints);
        Assert.Equal("ranger.power_shot", c.Loadout[0]);
        Assert.All(c.Loadout.Skip(1), s => Assert.Null(s));
    }

    [Fact]
    public void Xp_curve_starts_small_grows_and_stops_at_cap()
    {
        Assert.Equal(100, ProgressionRules.XpToNextLevel(1));
        for (int l = 1; l < ProgressionRules.MaxLevel - 1; l++)
            Assert.True(ProgressionRules.XpToNextLevel(l + 1) > ProgressionRules.XpToNextLevel(l));
        Assert.Equal(0, ProgressionRules.XpToNextLevel(ProgressionRules.MaxLevel));
    }

    [Fact]
    public void Adding_xp_levels_up_and_carries_over_the_remainder()
    {
        var c = Character.Create("A", CharacterClass.Guardian);

        int gained = c.AddXp(ProgressionRules.XpToNextLevel(1) + ProgressionRules.XpToNextLevel(2) + 7);

        Assert.Equal(2, gained);
        Assert.Equal(3, c.Level);
        Assert.Equal(7, c.Xp);
    }

    [Fact]
    public void Level_cap_is_50_and_extra_xp_is_ignored()
    {
        var c = Character.Create("A", CharacterClass.Mystic);

        c.AddXp(int.MaxValue);
        c.AddXp((int)System.Math.Min(int.MaxValue, ProgressionRules.TotalXpToReach(60)));

        Assert.Equal(50, c.Level);
        Assert.True(c.IsMaxLevel);
        Assert.Equal(0, c.Xp);
        Assert.Equal(0, c.AddXp(1000));
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    [InlineData(3, 1)]
    [InlineData(4, 2)]
    [InlineData(49, 24)]
    [InlineData(50, 25)]
    public void Perk_points_arrive_every_two_levels(int level, int expected)
    {
        var c = Character.Create("A", CharacterClass.Guardian);
        c.SetLevel(level);
        Assert.Equal(expected, c.PerkPointsEarned);
        Assert.Equal(level % 2 == 0 && level >= 2, ProgressionRules.GrantsPerkPoint(level));
    }

    [Fact]
    public void Each_level_gives_two_attribute_points()
    {
        var c = Character.Create("A", CharacterClass.Guardian);
        c.SetLevel(50);
        Assert.Equal(ProgressionRules.CreationAttributePoints + 2 * 49, c.UnspentAttributePoints);
    }

    [Fact]
    public void Spending_and_refunding_attributes_changes_stats()
    {
        var c = Character.Create("A", CharacterClass.Guardian);
        var before = c.ComputeStats();

        Assert.True(c.TrySpendAttribute(AttributeKind.Strength));
        Assert.True(c.TrySpendAttribute(AttributeKind.Constitution));

        var after = c.ComputeStats();
        Assert.Equal(before.Attack + 1, after.Attack);
        Assert.Equal(before.MaxHealth + 5, after.MaxHealth);
        Assert.Equal(ProgressionRules.CreationAttributePoints - 2, c.UnspentAttributePoints);

        Assert.True(c.TryRefundAttribute(AttributeKind.Strength));
        Assert.False(c.TryRefundAttribute(AttributeKind.Wisdom)); // nothing placed there
        Assert.Equal(before.Attack, c.ComputeStats().Attack);
    }

    [Fact]
    public void Cannot_spend_more_attribute_points_than_earned()
    {
        var c = Character.Create("A", CharacterClass.Ranger);
        for (int i = 0; i < ProgressionRules.CreationAttributePoints; i++)
            Assert.True(c.TrySpendAttribute(AttributeKind.Dexterity));
        Assert.False(c.TrySpendAttribute(AttributeKind.Dexterity));
        Assert.Equal(0, c.UnspentAttributePoints);
    }

    [Fact]
    public void Auto_spend_uses_every_point_on_class_attributes()
    {
        var c = Character.Create("A", CharacterClass.Mystic);
        c.SetLevel(10);

        int spent = c.AutoSpendAttributes();

        Assert.Equal(ProgressionRules.AttributePointsEarned(10), spent);
        Assert.Equal(0, c.UnspentAttributePoints);
        Assert.True(c.Allocated.Wis > 0 && c.Allocated.Int > 0);
        Assert.Equal(0, c.Allocated.Str);
    }

    [Fact]
    public void Main_attribute_drives_attack_for_each_class()
    {
        foreach (var cls in GameContent.Classes)
        {
            var c = Character.Create("A", cls.Id);
            int before = c.ComputeStats().Attack;
            c.TrySpendAttribute(cls.PrimaryAttribute);
            Assert.Equal(before + 1, c.ComputeStats().Attack);
        }
    }

    [Fact]
    public void Ranged_classes_reach_further_than_the_guardian()
    {
        float guardian = Character.Create("A", CharacterClass.Guardian).ComputeStats().AttackRange;
        Assert.True(Character.Create("A", CharacterClass.Ranger).ComputeStats().AttackRange > guardian);
        Assert.True(Character.Create("A", CharacterClass.Mystic).ComputeStats().AttackRange > guardian);
    }

    [Fact]
    public void Starting_stats_are_close_to_the_prototype_hero()
    {
        // Keeps the first fights feeling like the prototype: about 11 to 12 attack.
        foreach (var cls in GameContent.Classes)
        {
            var s = Character.Create("A", cls.Id).ComputeStats();
            Assert.InRange(s.Attack, 10, 13);
            Assert.InRange(s.MaxHealth, 80, 130);
        }
    }

    [Fact]
    public void Perks_need_points_level_and_matching_class()
    {
        var c = Character.Create("A", CharacterClass.Guardian);
        Assert.Equal("No perk points left.", c.WhyCannotRankPerk("any.toughness"));

        c.SetLevel(2);
        Assert.Equal("Ranger only.", c.WhyCannotRankPerk("ranger.eagle_eye"));
        Assert.Equal("Needs level 30.", c.WhyCannotRankPerk("guardian.unbreakable"));
        Assert.Null(c.WhyCannotRankPerk("guardian.iron_skin"));

        int defense = c.ComputeStats().Defense;
        Assert.True(c.TryRankPerk("guardian.iron_skin"));
        Assert.Equal(defense + 2, c.ComputeStats().Defense);
        Assert.Equal(0, c.UnspentPerkPoints);
        Assert.False(c.TryRankPerk("any.toughness"));
    }

    [Fact]
    public void Perks_stop_at_max_rank()
    {
        var c = Character.Create("A", CharacterClass.Ranger);
        c.SetLevel(50);
        var perk = GameContent.Perk("any.keen_eye")!;
        for (int i = 0; i < perk.MaxRank; i++) Assert.True(c.TryRankPerk(perk.Id));
        Assert.Equal("Already at max rank.", c.WhyCannotRankPerk(perk.Id));
    }

    [Fact]
    public void Reset_refunds_every_point()
    {
        var c = Character.Create("A", CharacterClass.Mystic);
        c.SetLevel(12);
        c.AutoSpendAttributes();
        c.TryRankPerk("mystic.healing_hands");

        c.ResetPoints();

        Assert.Equal(c.AttributePointsEarned, c.UnspentAttributePoints);
        Assert.Equal(c.PerkPointsEarned, c.UnspentPerkPoints);
    }

    [Fact]
    public void Every_class_has_six_abilities_and_all_unlock_by_level_30()
    {
        foreach (var cls in GameContent.Classes)
        {
            var abilities = GameContent.AbilitiesFor(cls.Id).ToList();
            Assert.Equal(6, abilities.Count);
            Assert.Equal(1, abilities[0].UnlockLevel);
            Assert.All(abilities, a => Assert.InRange(a.UnlockLevel, 1, 30));
        }
    }

    [Fact]
    public void Leveling_fills_empty_hotbar_slots_with_new_abilities()
    {
        var c = Character.Create("A", CharacterClass.Guardian);
        c.AddXp((int)ProgressionRules.TotalXpToReach(8));

        Assert.Equal(8, c.Level);
        Assert.Equal(new[] { "guardian.shield_bash", "guardian.whirlwind", "guardian.rally_cry", null }, c.Loadout);
    }

    [Fact]
    public void Hotbar_only_takes_unlocked_abilities_of_your_class_and_swaps_duplicates()
    {
        var c = Character.Create("A", CharacterClass.Guardian);
        c.SetLevel(4);

        Assert.False(c.TrySetSlot(2, "guardian.earthshaker")); // locked
        Assert.False(c.TrySetSlot(2, "ranger.power_shot")); // other class
        Assert.False(c.TrySetSlot(7, "guardian.whirlwind")); // bad slot

        Assert.True(c.TrySetSlot(0, "guardian.whirlwind"));
        Assert.Equal("guardian.whirlwind", c.Loadout[0]);
        Assert.Equal("guardian.shield_bash", c.Loadout[1]);

        Assert.True(c.TrySetSlot(1, null));
        Assert.Null(c.Loadout[1]);
    }

    [Fact]
    public void Charisma_shortens_cooldowns_and_never_below_half()
    {
        var c = Character.Create("A", CharacterClass.Guardian);
        float before = c.ComputeStats().CooldownScale;
        c.TrySpendAttribute(AttributeKind.Charisma);
        Assert.True(c.ComputeStats().CooldownScale < before);

        c.SetLevel(50);
        c.ResetPoints();
        while (c.TrySpendAttribute(AttributeKind.Charisma)) { }
        foreach (var p in new[] { "any.quick_recovery", "any.quick_recovery", "any.quick_recovery" }) c.TryRankPerk(p);
        Assert.True(c.ComputeStats().CooldownScale >= 0.5f);
    }

    [Fact]
    public void Buffs_raise_damage_and_defense_but_do_not_stack_with_themselves()
    {
        var c = Character.Create("A", CharacterClass.Guardian);
        var plain = c.ComputeStats();
        var buffed = c.ComputeStats(new[]
        {
            new ActiveBuff(BuffKind.AttackPct, 0.25f, 10, "x"),
            new ActiveBuff(BuffKind.AttackPct, 0.40f, 10, "y"),
            new ActiveBuff(BuffKind.DefensePct, 0.5f, 10, "z"),
        });

        Assert.Equal(plain.DamageScale + 0.40f, buffed.DamageScale, 3);
        Assert.True(buffed.Defense > plain.Defense);
    }

    [Fact]
    public void Content_ids_are_unique_and_perks_point_at_real_abilities()
    {
        Assert.Equal(GameContent.Abilities.Count, GameContent.Abilities.Select(a => a.Id).Distinct().Count());
        Assert.Equal(GameContent.Perks.Count, GameContent.Perks.Select(p => p.Id).Distinct().Count());
        foreach (var perk in GameContent.Perks)
            foreach (var mod in perk.PerRank.Where(m => m.Kind == ModKind.AbilityDamagePct))
                Assert.Equal(perk.Class, GameContent.Ability(mod.AbilityId)!.Class);
    }

    [Fact]
    public void A_level_50_character_cannot_buy_every_perk_so_choices_matter_a_little()
    {
        foreach (var cls in GameContent.Classes)
        {
            int ranks = GameContent.PerksFor(cls.Id).Sum(p => p.MaxRank);
            Assert.True(ranks > ProgressionRules.PerkPointsEarned(50));
        }
    }
}
