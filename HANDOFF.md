# SpireTrainer — handoff (moved from Legion-Dor, 2026-12-07)

Trainer mod for **Slay the Spire 2** (game v0.113.1). An F1 menu turns cheats on and off. Main goal: it works in **multiplayer even when the friend doesn't have the mod**.

## Status
- Built and installed. The user played with it in multiplayer: "running well for now".
- Hotkeys (latest feature) are built and installed, but **not tested in the game**. The same goes for the WeMod-style extras (3rd column), relics, upgrade, potion slots and map travel.
- If anything breaks, ask for `%APPDATA%\SlayTheSpire2\logs\godot.log` (mod lines start with `[SpireTrainer]`), or use the `game-logs` skill.

## Core design (don't break this)
STS2 multiplayer is deterministic lockstep: each PC simulates everything, and the host compares checksums.
**Piles/deck, gold, HP etc. are in the checksum**, and a mismatch makes the host disconnect the client.
So **never edit state locally in MP**. Every cheat is sent as the game's own networked dev-console action:
`RunManager.Instance.ActionQueueSynchronizer.RequestEnqueue(new ConsoleCmdGameAction(me, "cmd args", CombatManager.Instance.IsInProgress))`
(`Net.Send` in `src/Net.cs`). Every peer's vanilla code runs it, so the friend needs nothing.
The manifest has `affects_gameplay: false`, so the lobby doesn't demand that both players have the mod.
In combat these actions run only in the play phase (`ActionSynchronizerCombatState.PlayPhase`); outside combat, any time.

Console commands used: `energy N`, `draw N`, `heal N`, `block N`, `gold N`, `stars N`,
`power <POWER_ID> <amount> <creatureIndex>` (index into `combat.Creatures`), `card <ID> Deck`,
`remove_card <ID> Deck` (removes the first card with that id), `relic <ID>` / `relic remove <ID>`, `potion <ID>`,
`kill all`, `room <Treasure|Shop|RestSite>`, `travel` (a toggle: debug map travel for all peers).
All of them set `UsedDebugCommand` on the run. That only skips the metrics upload.

## Tricks worth knowing
- **Card rewards in MP** (`src/MpRewardSwap.cs`): the real `CardReward` syncs the pick as an *index* into cards
  every peer generated identically. So the mod leaves the real reward alone, shows trainer-rolled cards on the
  local `NCardRewardSelectionScreen` only, and on a pick it returns the real reward's **Skip** index and sends `card ID Deck`.
  Side effect: the reward stays claimable.
- **Singleplayer rewards** (`src/RewardPatches.cs`): Harmony patches on `CardFactory.CreateForReward` (count, rare/power pick,
  upgrade). These are enabled only when `RunManager.Instance.IsSingleplayerOrFakeMultiplayer`.
- **Temporary relics** (`src/Relics.cs`): there is no command to upgrade a deck card or add a potion slot, so the mod adds a relic
  and then removes it. **Pomander** (pick 1 deck card to upgrade, synced choice) and **Potion Belt** (+2 slots, which stay after
  removal). The removal is sent once the relic is owned and no `NCardGridSelectionScreen` has been open for 1.5 s.
- **Not possible MP-safe:** decreasing potion slots, editing max energy (the mod uses extra energy per turn instead), "enemies can't
  move" (there's no stun command, so the mod uses Weak + Vulnerable instead), and upgraded cards via `card` (base only).
  Score options were skipped on purpose (scores go to public leaderboards).

## Files
| File | What |
|---|---|
| `SpireTrainer.csproj` | refs `sts2.dll`, `GodotSharp.dll`, `0Harmony.dll` from the game dir; `InstallMod` target copies to `<GameDir>\mods\SpireTrainer` |
| `SpireTrainer.json` | mod manifest |
| `src/ModEntry.cs` | `[ModInitializer]`, hooks `SceneTree.ProcessFrame` |
| `src/Net.cs` | send synced console commands, cooldowns |
| `src/Cheats.cs` | infinite energy/HP/block/gold, extra energy/draw per turn |
| `src/Extras.cs` | WeMod-style: stars, strength/dex, weaken enemies, potion after combat, free shop (refund), gold multiplier, room jumps, game speed |
| `src/Relics.cs` | relic picker, extra relics per pickup, temp-relic upgrade/potion slots, free map travel |
| `src/CardTools.cs` | custom card reward screen, remove cards from deck |
| `src/MpRewardSwap.cs` / `src/RewardPatches.cs` | reward tweaks (MP / SP) |
| `src/TrainerUi.cs` | 3-column F1 overlay built from stock Godot controls, scrolls to fit 1528×816, toast messages |
| `src/Hotkeys.cs` | rebindable hotkeys for every option (key + exact Ctrl/Alt/Shift), saved to `mod_configs\SpireTrainer.keys.cfg` |
| `src/Settings.cs` | options saved to `mod_configs\SpireTrainer.cfg` |

## Build on a new PC
1. Check the game path. The csproj default is `D:\Program Files\Steam\steamapps\common\Slay the Spire 2`. If it differs:
   `dotnet build -c Release -p:GameDir="<path>"`.
2. The .NET 9 SDK is needed (the game runtime is .NET 9).
3. Close the game before building, or the DLL copy fails (`-p:SkipInstall=true` builds without installing).
4. To look up game API, use the `game-api-lookup` / `sts2-modding` skills (dor-toolkit). Decompiled source isn't included;
   the skill's `decompile.ps1 -Game sts2` regenerates it.

## Possible next steps
- Test the hotkeys, the WeMod extras, relics, upgrade, potion slots and map travel in the game.
- After a game update, re-check every `AccessTools.Method(..., "Name")` target (they fail silently and log a warning).
