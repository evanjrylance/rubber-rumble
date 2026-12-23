# Flopstompers

**A goofy 3D ragdoll arena brawler made in Unity.** You fight up to four AI opponents, and every punch, throw and fall is driven by real physics. Knock everyone out of the arena and be the last one standing.

![A fight in the Octagon of Doom](Screenshots/3_octagon_ring.png)

> Playable prototype for Mac, with an iPhone and browser version in progress.

## What's in the game

- **Active ragdoll fighters:** characters balance, stumble, get knocked down and get back up using physics joints
- **Full move set:** punches, kicks, headbutts, dropkicks, blocking, dodging, grabbing, lifting and throwing
- **10 characters**, including El Luchador, Granny Knuckles, Chef Slam and Robo Ruckus
- **3 arenas with hazards:** Rooftop Rumble, Octagon of Doom and Skyline Crane
- **12 items** to swing and throw
- **AI fighters** with different personalities and difficulty levels
- **Controls** for keyboard and mouse, laptop, gamepad and touch, with keys you can change

## Screenshots

| | |
|---|---|
| ![Rooftop Rumble](Screenshots/2_rooftop.png) | ![Skyline Crane](Screenshots/4_skyline_crane.png) |
| ![Pause menu](Screenshots/5_pause_menu.png) | ![Results screen](Screenshots/6_results.png) |

## Built with

Unity 6.7 LTS (URP), C#, PhysX, Blender with Python scripts for the models, and Claude as an AI coding assistant.

## Run it

1. Open this folder in Unity Hub with a **6000.7 LTS** editor. The first open takes several minutes and builds the scenes by itself. If something is missing, choose **Brawler > Setup Project**.
2. Open `Assets/_Project/Scenes/MainMenu.unity` and press Play.
3. **Esc** pauses and lists your current keys.

Tips: fighters at 0 health lie stunned for a moment, so grab them and throw them out. Mash any attack or jump to break out of a grab or to wake up sooner.

## Find your way around

| Folder | What's there |
|---|---|
| `Assets/_Project/Scripts/Physics` | The active ragdoll system |
| `Assets/_Project/Scripts/Combat` | Strikes, grabs, health and knockouts |
| `Assets/_Project/Scripts/AI` | The computer-controlled fighters |
| `Assets/_Project/Scripts/Arenas`, `Items` | Arena hazards and items |
| `Assets/_Project/Tests/PlayMode` | Automated tests, started with `Tools/run_tests.sh` |
| `Tools/Blender` | Scripts that create the 3D models |

More detail: [combat guide](Docs/Combat_Guide.md), [tuning guide](Docs/Tuning_Guide.md), [Unity and Blender setup](Docs/Pipeline_Setup.md) and [how the code fits together](Docs/CONTRACT_GAME.md).

## Credits

The recorded sounds and music are CC0 from freesound.org, listed in [CREDITS.md](Assets/_Project/Resources/Audio/CREDITS.md).
