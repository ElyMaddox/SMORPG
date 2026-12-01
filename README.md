# SMORPG

A small online co-op action RPG for 2 to 6 friends: 2D pixel art, 3/4 top-down
camera, one player hosts and everyone else joins. Built with **Godot 4 (.NET) and C#**.

This is the prototype: two or more players make characters, connect by IP,
walk around an arena, and level up by hitting training dummies together. The
host decides every hit, every XP gain and every point spent; clients just send
what they want to do.

![Placeholder sprites](game/assets/preview.png)

## What you need

| Tool | Version | Where to get it |
| --- | --- | --- |
| Godot Engine, **.NET edition** | 4.7.2 | <https://godotengine.org/download> (pick the ".NET" download, not the standard one) |
| .NET SDK | 8.0 or newer | <https://dotnet.microsoft.com/download> |

The Godot version matters: the first line of `game/SMORPG.csproj` says
`Godot.NET.Sdk/4.7.2`. If you install a different 4.x version, change that
number to match your editor, or Godot will refuse to build.

Optional: Python 3 with Pillow, only to regenerate the placeholder art.

## First-time setup

1. Install the .NET SDK, then Godot .NET (it is a zip: unzip it anywhere and run it).
2. Clone this repository.
3. Open Godot, click **Import**, and choose `game/project.godot`.
4. Click **Build** (the hammer icon, top right), then press **F5** to run.

The first open takes a minute while Godot imports the sprites.

## Playing

| Action | Keys |
| --- | --- |
| Move | WASD or arrow keys |
| Attack (auto-targets the nearest enemy in reach) | Space or left click (hold to keep swinging) |
| Skills | 1 to 4 (hold to fire as soon as the cooldown ends) |
| Character screen (stats, perks, skills) | C |
| Leave the game (or close the character screen) | Esc |
| Developer shortcut: +1 level | F9 (only when running from the Godot editor) |

## Characters

The first screen lets you create a character: pick a name and a class, and
optionally place 5 starting attribute points. Characters are saved on your own
PC (Windows: `%APPDATA%\Godot\app_userdata\SMORPG\characters\`) and you bring
yours into any game you host or join. Progress saves automatically.

| Class | Role | Main attribute | Basic attack reach |
| --- | --- | --- | --- |
| Guardian | Tank: sword and shield, area hits, stuns | STR | short (melee, hits instantly) |
| Ranger | Ranged damage: bow, big single hits, crits | DEX | long (shoots arrows) |
| Mystic | Healer: heals and buffs the party, fire magic | INT (WIS for heals) | medium (shoots fireballs) |

- **Level cap 50.** XP comes from defeating enemies; everyone nearby gets the full XP, so nobody steals kills.
- **Attributes (D&D style):** STR, DEX, CON, INT, WIS, CHA. +2 points every level. Your main attribute adds 1 attack per point, CON adds health and defense, DEX adds crit chance, WIS adds healing, CHA shortens cooldowns. "Auto-assign" spends points for you.
- **Perks:** 1 perk point every 2 levels (25 by level 50). Each class has 4 class perks plus 4 shared ones, including a level 30 capstone.
- **Skills:** 6 per class, unlocked at levels 1, 4, 8, 13, 20 and 30. New skills drop into empty hotbar slots automatically; swap them on the Skills tab.
- **Nothing is permanent:** you can take back any point, or reset everything, for free at any time.

### Host a game

1. Type your name and press **Host game**.
2. Tell your friends your IP address and the port (default **24565**, UDP).
   - Same house (LAN): your local IP, e.g. `192.168.1.20` (Windows: run `ipconfig`; macOS: System Settings > Network).
   - Over the internet, easiest: everyone installs [Tailscale](https://tailscale.com/) and
     joins your Tailscale address (`100.x.y.z`). No router setup needed.
   - Over the internet without Tailscale: forward UDP port 24565 on your router to your PC, and give friends your public IP.
3. If Windows asks whether to allow the game through the firewall, click **Allow**.

### Join a game

1. Type your name, the host's IP address, and the same port.
2. Press **Join game**. You appear next to the other players.

### Test with two windows on one PC

In the Godot editor: **Debug > Customize Run Instances...**, tick
**Enable Multiple Instances**, set it to 2, and give the instances these
launch arguments:

- Instance 1: `--host`
- Instance 2: `--join=127.0.0.1`

Press F5 and both windows start already connected. From a terminal the same works with
`godot --path game -- --host` and `godot --path game -- --join=127.0.0.1`.
Quick starts use a throwaway level 1 character that is never saved; add
`--class=ranger` or `--class=mystic` to pick its class (Guardian otherwise).
Press F9 in either window to jump a level.

## How the code is organised

Game rules never depend on rendering or input. That split keeps networking
honest, makes the rules testable, and makes the later mobile port manageable.

```
src/Smorpg.Core/          Plain C#, no Godot types. Unit tested.
  Rules/                  Stats, combat formulas, world constants
  Progression/            Classes, attributes, XP and levels, perks, skills (Content.cs holds all the numbers), saves
  Sim/                    WorldSim: the host's authoritative world (players, enemies, hits, respawns)
  Net/                    Snapshot and event types + compact binary encoding
tests/Smorpg.Core.Tests/  xUnit tests for Core
game/                     The Godot project (open game/project.godot)
  scripts/Main.cs         Character select/create and host/join menu
  scripts/CharacterStore.cs  Saves characters as JSON in Godot's user folder
  scripts/GameSession.cs  Network glue: RPCs between clients and the host
  scripts/Net/            NetTransport: the one class that creates the ENet peer
  scripts/Presentation/   Sprites, animation, health bars, damage numbers, camera, HUD, character screen
  scripts/Controls/       Key bindings mapped to intents (move, attack, skills)
  assets/sprites/         64 x 64 placeholder sprites (CC0)
tools/                    generate_placeholder_art.py
```

**Who decides what**

- The host runs `WorldSim` and decides damage, health, deaths and respawns.
- Each player moves their own character instantly and sends the position to the
  host 20 times a second. The host clamps impossible jumps and keeps everyone in the arena.
- Clients send intents ("I want to attack"), never results ("I dealt 40 damage").
- The host sends a world snapshot 20 times a second and a reliable message for every hit and skill.
- Arrows and fireballs fly on the host, which decides when they land. Clients get a reliable
  "projectile fired" message and fly a copy for show, removed when the host's hit arrives.
  Projectiles home in on their target (no aiming, no misses); if the target is already down they fizzle.
- Each player sends their saved character when they join. The host repairs anything invalid, then owns it:
  XP, level ups and spending points all happen on the host, which sends the updated character sheet to everyone.
  Clients compute the stats they show from that sheet with the same Core rules, and the owner saves it to disk.

To swap ENet for Steam or Epic relays later, change `game/scripts/Net/NetTransport.cs`.

## Art style guide

| Rule | Choice |
| --- | --- |
| Character frames | 64 x 64 px (body about 40 to 52 px tall); bosses up to 128 x 128 |
| Tiles | 32 x 32 px |
| Game resolution | 640 x 360 canvas, scaled by whole numbers (3x to 1080p), nearest filtering; text is drawn at the real screen resolution so it stays sharp |
| Outline and light | Dark 1 px outline, light from the top left |

Each class has its own sprite sheets (`guardian_N.png`, `ranger_N.png`,
`mystic_N.png`), one per player accent colour (tabard, scarf or robe trim).
Layout: 4 columns (idle, walk A, walk B, attack) by 3 rows (down, up, side
facing right; left is mirrored). The Guardian carries a sword and shield, the
Ranger a bow and quiver, and the Mystic a staff with a burning orb.
`arrow.png` and `fireball.png` are 16 x 16 projectiles drawn pointing right.

The current sprites are generated by `python3 tools/generate_placeholder_art.py`.
They are original and CC0. When adding art from a pack, only use packs whose
license allows redistribution (CC0 is ideal) and note the source in
`game/assets/sprites/LICENSE.md`.

## Running the tests

```
dotnet test
```

from the repository root runs the Core rules tests. No Godot install needed.

## License

Code: MIT (see `LICENSE`). Placeholder art: CC0 (see `game/assets/sprites/LICENSE.md`).
