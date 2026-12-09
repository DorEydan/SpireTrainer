# Spire Trainer

A trainer mod for **Slay the Spire 2** that works in multiplayer, even when the other players don't have the mod.

Press **F1** in a run to open the trainer menu: energy, cards, health, block, gold, relics, potions, better card rewards and more. Every option can also get its own hotkey.

## How it stays multiplayer-safe

Slay the Spire 2 multiplayer is deterministic lockstep: every computer simulates the whole game, and the host compares checksums. A trainer that changes gold, health or the deck on one computer causes a mismatch, and the host disconnects that player.

So this mod never changes game state locally in multiplayer. Each cheat is sent as one of the game's own **networked console commands**:

```csharp
RunManager.Instance.ActionQueueSynchronizer.RequestEnqueue(
    new ConsoleCmdGameAction(me, "gold 100", CombatManager.Instance.IsInProgress));
```

Every player's unmodified game runs the same command, so the checksums still match. The manifest sets `affects_gameplay: false`, so the lobby doesn't require the other players to install the mod.

A few things needed their own tricks:

- **Card rewards.** The game syncs a reward pick as an index into cards every player generated identically. The mod leaves the real reward alone, shows its own cards on the local screen only, and on a pick sends "skip" plus a networked "add card" command.
- **Upgrades and potion slots.** There is no console command for these, so the mod briefly adds a relic that grants them (Pomander, Potion Belt) and removes it again.
- **Single-player extras.** Reward tweaks that can't be synced are Harmony patches that run only in single player.

Some features can't be made multiplayer-safe (lowering potion slots, stunning enemies), so they use the closest safe action or are left out. Score options are left out on purpose, because scores go to public leaderboards.

## Install

1. Build it (below), or copy `SpireTrainer.dll` and `SpireTrainer.json` into `<game folder>\mods\SpireTrainer\`.
2. Start the game and press **F1** in a run.

Settings are saved to `mod_configs\SpireTrainer.cfg` and hotkeys to `mod_configs\SpireTrainer.keys.cfg`.

## Build

Needs the .NET 9 SDK and the game installed. Close the game first, because the build copies the DLL into its mods folder.

```
dotnet build -c Release -p:GameDir="C:\path\to\Slay the Spire 2"
```

`-p:SkipInstall=true` builds without installing. The game's DLLs (`sts2.dll`, `GodotSharp.dll`, `0Harmony.dll`) are referenced from the game folder and are not included in this repo.

## Code

| File | What it does |
|---|---|
| `src/ModEntry.cs` | Mod entry point, hooks the game's frame loop |
| `src/Net.cs` | Sends synced console commands, with cooldowns |
| `src/Cheats.cs` | Energy, health, block, gold, extra draw per turn |
| `src/Extras.cs` | Stars, strength and dexterity, weakening enemies, free shop, gold multiplier, room jumps, game speed |
| `src/Relics.cs` | Relic picker, temporary relics for upgrades and potion slots, free map travel |
| `src/CardTools.cs` | Custom card reward screen, removing cards from the deck |
| `src/MpRewardSwap.cs`, `src/RewardPatches.cs` | Reward changes for multiplayer and single player |
| `src/TrainerUi.cs` | The F1 menu, built from standard Godot controls |
| `src/Hotkeys.cs`, `src/Settings.cs` | Rebindable hotkeys and saved settings |

## Status

Built and played in multiplayer with a friend who didn't have the mod. Hotkeys and some newer options haven't been tested in the game yet. After a game update, Harmony patch targets may need checking: they fail quietly and log a warning in `godot.log`.

This is a fan-made mod, not affiliated with Mega Crit. Slay the Spire 2 is their game.
