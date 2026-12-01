using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Smorpg.Core.Progression;

namespace Smorpg.Game;

/// <summary>
/// Characters are saved as JSON files on this PC, one per character, in
/// Godot's user folder (on Windows: %APPDATA%\Godot\app_userdata\SMORPG\characters).
/// </summary>
public static class CharacterStore
{
    private static string Folder => ProjectSettings.GlobalizePath("user://characters");

    public static List<Character> LoadAll()
    {
        var list = new List<Character>();
        if (!Directory.Exists(Folder)) return list;
        foreach (var file in Directory.GetFiles(Folder, "*.json").OrderByDescending(File.GetLastWriteTimeUtc))
        {
            try
            {
                var c = CharacterSave.FromJson(File.ReadAllText(file));
                if (c is not null) list.Add(c);
                else GD.PushWarning($"Skipping unreadable character file {file}");
            }
            catch (IOException ex)
            {
                GD.PushWarning($"Could not read {file}: {ex.Message}");
            }
        }
        return list;
    }

    public static bool Exists(string name) => File.Exists(PathFor(name));

    public static void Save(Character c)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            // Write to a temp file first so a crash mid-save never corrupts the character.
            string path = PathFor(c.Name);
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, CharacterSave.ToJson(c));
            File.Move(tmp, path, overwrite: true);
        }
        catch (IOException ex)
        {
            GD.PushError($"Could not save character {c.Name}: {ex.Message}");
        }
    }

    public static void Delete(string name)
    {
        try { File.Delete(PathFor(name)); }
        catch (IOException ex) { GD.PushWarning($"Could not delete {name}: {ex.Message}"); }
    }

    private static string PathFor(string name) => Path.Combine(Folder, CharacterSave.FileNameFor(name));
}
