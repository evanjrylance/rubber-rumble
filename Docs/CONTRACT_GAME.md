# Game contract (Parts 3 to 6, all agents)

Goal: a finished playable prototype. One human against 4 bots, 10 goofy characters, 3 arenas with hazards, 12 items, menu to match to results to rematch. Priorities from the owner: good graphics, goofy physics, fun combat, a fitting art style. Everything original, no paid or downloaded assets.
Read `CONTRACT_PART2.md` for the fighter layer (it still holds). Changes since: strikes are `Jab, Cross, Overhand, FrontKick, Roundhouse, ClinchKnee, Headbutt, Dropkick`; `CombatCommand` has one press per move; clinch + jab/cross/kick = knee, clinch + overhand/headbutt = headbutt, kick while airborne = dropkick; `Health.DamageTaken` / `KnockbackScale` make battered fighters fly farther.

## How the game is put together
Unity is not in this container; it runs later on the owner's Mac. So **nothing may need hand-made scenes, prefabs or inspector wiring**. Arena scenes contain one object with `ArenaBootstrap`, the menu scene one with `MainMenuUI`; everything else is built from code at runtime. ScriptableObjects are created with `CreateDefault`-style code. Read `Match/ArenaBootstrap.cs` for the start order.
Shared code by the lead (extend only by adding, never change meaning): `Core/*` (`GameTypes.cs`: enums, `GameEvents`, `HazardRegistry`, `MatchSetup`; `ToyMaterials`; `ModelLibrary`; `ToyShapes`), `Match/FighterSpawner.cs`, `Match/ArenaBootstrap.cs`, `Physics/*`. The other new files are **stubs with the public API that other agents call**. The owner of a file completes it and may add members, but must keep the existing public names, signatures and meaning. If another agent's API is not finished yet, code against the stub.

## Ownership (touch only your files; report anything you need elsewhere)
| Agent | Files |
|---|---|
| Characters | `Characters/*`, `Visuals/Fighter*.cs`, `Visuals/ImpactSquash.cs`, `Resources/Models/Characters/*`, `Tools/Blender/characters.py` |
| Arenas | `Arenas/*`, `Resources/Models/Arenas/*`, `Tools/Blender/arenas.py` |
| Items | `Items/*`, `Combat/*` (item grabbing, swinging, throwing; you alone edit Combat), `Resources/Models/Items/*`, `Tools/Blender/items.py`, `Debug/ItemScenarios.cs` |
| Match | `AI/*`, `Match/MatchManager.cs` and other new `Match/*`, `Debug/MatchScenarios.cs` |
| Menus | `UI/*`, `Input/*` (except `IFighterInputSource.cs`), `Input/BrawlerControls.inputactions` |
| Effects | `Camera/*`, `VFX/*`, `Audio/*` |
Nobody edits tests, `Editor/`, `Docs/` or `ProjectSettings`. No git commands that write (the lead commits). Work directly in this repository.

## Rules
- Unity 6000.7, URP 17.7, C# 9 (no newer syntax), namespace `Brawler`. TextMeshPro and uGUI for UI. Input System only. No obsolete APIs (`FindAnyObjectByType`, `linearVelocity`...). Comment style and naming as in the existing code: short XML summaries, no noise.
- Metres, kg, seconds. A fighter is 1.40 m tall, 0.9 m wide, 50 kg, walks about 2.5 m/s and runs 4 m/s, jumps about 0.5 m, throws people 3 to 5 m. Capsule-ish; floors need simple convex colliders (boxes) without small steps or seams; layer `Ground` for floors and walls, `Props` for loose things, `FighterSelf` for fighters.
- Physics steps at 60 Hz. No allocations per frame or step (cache arrays, NonAlloc queries, no LINQ, no string building unless a value changed). Correct in slow motion and when `Time.timeScale` is 0. Survive fighters and items being destroyed. Statics need a `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)]` reset.
- Target 60 FPS on a laptop with 5 fighters: under about 250 draw calls, share materials through `ToyMaterials`, at most 1 shadow light plus 3 small lights per arena, `ContinuousDynamic` only on fast thrown items.
- `look = false` parameters must give a working arena/item without any mesh, material or model, for headless tests. Keep physics and logic files free of UI, Input System, URP and Cinemachine so the headless harness can compile them.

## Art direction: "vinyl toy fight club"
Chunky, rounded, soft-matte vinyl toys in saturated colours under warm key light with a cool rim; exaggerated proportions, thick shapes, bevels everywhere, no thin or realistic detail, no real logos, gentle humour in props. Arenas are calmer and slightly darker than fighters so that fighters pop. Palette names are in `ToyMaterials.cs`; add names there if you must (keep the one-line format, `toymesh.py` parses it).
Models: Python with `bpy` 5.3 works here (`python3 script.py`). Build them with bevels and smooth shading in `Tools/Blender/<yours>.py`, export with `toymesh.export([...], "Items/TrashCan")` (reads the notes in `toymesh.py`), load with `ModelLibrary.Spawn("Items/TrashCan", parent)`. Under about 3000 triangles for an item or accessory, 15000 for a big arena piece. Colliders always come from code. Render a preview (Cycles CPU, 24 to 40 samples, small) into /tmp and LOOK at it with the Read tool; improve until it looks like a polished toy.

## Arena cues (`GameEvents.ArenaCue` names)
`wind_warn, wind, glass_crack, glass_break, rail_break, rope_bounce, rope_break, bell, shockwave_warn, shockwave, beam_warn, beam_hit, plank_crack, plank_fall, splash, slip, pillar` (`pillar` = knockout blast at the arena edge, raised by the match).

## Checking without Unity
- **Types:** `dotnet /tmp/h4/bind/bin/Release/net8.0/bind.dll [filename part]` binds the whole project against the real Unity 6000.3 sources in 15 s. The 4 `BakedEmission` errors are known and fine. Everything else must be clean (errors in files that another agent is editing right now are theirs).
- **Behaviour:** `/tmp/h4` runs real project scripts on real PhysX headless. Copy it to `/tmp/h_<agent>` first (`cp -r`), then replace `/tmp/h4` by your path in `run.sh`, `*.csproj`, `native/build.sh`; never edit the original. `runner/runner.csproj` lists the compiled scripts, `shim/` is a hand-written UnityEngine: add what is missing to your copy (triggers, raycasts, primitives exist in part). Regression for anyone who touches physics or combat: `run.sh --combat all` stays 10/10.
- The machine has 4 cores shared by 6 agents: one heavy process at a time each, runs under about a minute.
- Finish with a report of at most 25 lines: what exists, what you verified and how, what is unverified, anything the lead must connect.
