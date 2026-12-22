# Ragdoll Brawler (working title)

A goofy 3D active-ragdoll arena brawler in Unity 6.7 LTS (URP, C#, PhysX). Playable prototype: you against up to four AI fighters, 10 characters, 3 arenas, 12 items.

1. Open this folder in Unity Hub with a **6000.7 LTS** editor. The first open takes several minutes and builds the scenes by itself. If something is missing, choose **Brawler > Setup Project**.
2. Open `Assets/_Project/Scenes/MainMenu.unity` and press Play.
3. **Esc** pauses and lists your current keys. Controls can be changed in the menu (Desktop, Laptop or your own).

Tips: fighters at 0 health lie stunned for a moment, so grab them and throw them out. Mash any attack or jump to break out of a grab or to wake up sooner.

- `Docs/Combat_Guide.md` and `Docs/Tuning_Guide.md`: which number to change for which feel
- `Docs/Pipeline_Setup.md`: installing Unity and Blender, making and exporting models
- `Docs/CONTRACT_GAME.md`: how the parts of the game fit together
- `Assets/_Project/Resources/Audio/CREDITS.md`: the recorded sounds and music, all CC0 from freesound.org
- `Tools/run_tests.sh`: all PlayMode tests from the Terminal
- Test scenes: `Phase0_RagdollSandbox` (physics) and `Phase1_CombatSandbox` (combat)
