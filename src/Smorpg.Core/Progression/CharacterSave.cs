using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Smorpg.Core.Progression;

/// <summary>
/// Saves characters as small, readable JSON files on the player's own machine.
/// Loading never throws: a broken file gives null, and odd values are repaired
/// by <see cref="Character.FromData"/>.
/// </summary>
public static class CharacterSave
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string ToJson(Character c) => JsonSerializer.Serialize(c.ToData(), Options);

    public static Character? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var data = JsonSerializer.Deserialize<CharacterData>(json, Options);
            return data is null ? null : Character.FromData(data);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>A file name made only of safe characters, for user://characters/.</summary>
    public static string FileNameFor(string characterName)
    {
        var chars = characterName.ToLowerInvariant().ToCharArray();
        for (int i = 0; i < chars.Length; i++)
            if (!char.IsAsciiLetterOrDigit(chars[i])) chars[i] = '_';
        var stem = new string(chars).Trim('_');
        return (stem.Length == 0 ? "hero" : stem) + ".json";
    }
}
