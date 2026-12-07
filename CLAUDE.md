# SpireTrainer

Slay the Spire 2 trainer mod (Godot/C#, Harmony). Read `HANDOFF.md` first: design, status, and what each file does.

Rules:
- Multiplayer-safe only: change game state through `Net.Send(...)` (networked console commands), never directly.
  Local-only Harmony changes to game state are allowed only behind `RunManager.Instance.IsSingleplayerOrFakeMultiplayer`.
- Look up game API with the `game-api-lookup` skill instead of guessing; use the `sts2-modding` skill for build/test.
- Build: `dotnet build -c Release` (installs to the game's mods folder; close the game first).
- The user writes in Hebrew; answer in Hebrew. Menu text stays in English (the default Godot font has no Hebrew glyphs).
