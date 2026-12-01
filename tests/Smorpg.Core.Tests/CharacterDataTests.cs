using System;
using Smorpg.Core.Net;
using Smorpg.Core.Progression;
using Xunit;

namespace Smorpg.Core.Tests;

public class CharacterDataTests
{
    private static Character Sample()
    {
        var c = Character.Create("Ely", CharacterClass.Guardian);
        c.SetLevel(14);
        c.AddXp(123);
        c.AutoSpendAttributes();
        c.TryRankPerk("guardian.iron_skin");
        c.TryRankPerk("guardian.iron_skin");
        c.TryRankPerk("any.might");
        c.TrySetSlot(3, "guardian.ground_slam");
        return c;
    }

    [Fact]
    public void Character_round_trips_through_data()
    {
        var c = Sample();
        var copy = Character.FromData(c.ToData());
        Assert.True(c.ToData().SameAs(copy.ToData()));
        Assert.Equal(c.ComputeStats(), copy.ComputeStats());
    }

    [Fact]
    public void Character_round_trips_through_json()
    {
        var c = Sample();
        string json = CharacterSave.ToJson(c);
        Assert.Contains("\"class\": \"Guardian\"", json);
        var loaded = CharacterSave.FromJson(json);
        Assert.NotNull(loaded);
        Assert.True(c.ToData().SameAs(loaded!.ToData()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"class\": \"Wizard\"}")]
    public void Broken_save_files_do_not_throw(string? json)
    {
        var c = CharacterSave.FromJson(json);
        // Either rejected, or repaired into something valid.
        if (c is not null) Assert.True(GameContent.IsValidClass(c.Class));
    }

    [Fact]
    public void Save_file_names_are_safe()
    {
        Assert.Equal("ely.json", CharacterSave.FileNameFor("Ely"));
        Assert.Equal("sir_bob.json", CharacterSave.FileNameFor("Sir Bob"));
        Assert.Equal("hero.json", CharacterSave.FileNameFor("../.."));
    }

    [Fact]
    public void Character_and_sheet_round_trip_through_codec()
    {
        var data = Sample().ToData();
        Assert.True(data.SameAs(Codec.DecodeCharacter(Codec.Encode(data))));

        var sheet = new CharacterSheet(77, data);
        var decoded = Codec.DecodeSheet(Codec.Encode(sheet));
        Assert.Equal(77, decoded.PeerId);
        Assert.True(data.SameAs(decoded.Data));
    }

    [Fact]
    public void Tampered_data_is_repaired_not_trusted()
    {
        var bad = new CharacterData(
            Name: "Cheater\u0007WithAVeryLongName",
            Class: (CharacterClass)99,
            Level: 500,
            Xp: -5,
            Allocated: new[] { 500, 0, 0, 0, 0, 0 },
            Perks: new[] { new PerkRank("any.toughness", 50), new PerkRank("nope", 1) },
            Loadout: new[] { "mystic.renewal", "guardian.earthshaker", "", "" });

        var c = Character.FromData(bad);

        Assert.Equal(CharacterClass.Guardian, c.Class);
        Assert.Equal(50, c.Level);
        Assert.Equal(0, c.Xp);
        Assert.Equal(16, c.Name.Length);
        Assert.Equal(AttributeSet.Zero, c.Allocated); // overspent, so refunded
        Assert.Equal(0, c.PerkPointsSpent); // invalid perks, so refunded
        Assert.DoesNotContain("mystic.renewal", c.Loadout);
        Assert.Contains("guardian.earthshaker", c.Loadout);
    }

    [Fact]
    public void Perks_that_need_a_higher_level_are_refunded()
    {
        var data = Character.Create("A", CharacterClass.Ranger).ToData() with
        {
            Level = 10,
            Perks = new[] { new PerkRank("ranger.deadeye", 1) },
        };
        Assert.Equal(0, Character.FromData(data).PerkPointsSpent);
    }

    [Fact]
    public void Missing_arrays_are_handled()
    {
        var data = new CharacterData("A", CharacterClass.Mystic, 3, 0, null!, null!, null!);
        var c = Character.FromData(data);
        Assert.Equal(3, c.Level);
        Assert.Equal("mystic.firebolt", c.Loadout[0]);
    }

    [Fact]
    public void Truncated_packets_throw_a_clean_error()
    {
        var bytes = Codec.Encode(Sample().ToData());
        Assert.ThrowsAny<Exception>(() => Codec.DecodeCharacter(bytes[..5]));
    }
}
