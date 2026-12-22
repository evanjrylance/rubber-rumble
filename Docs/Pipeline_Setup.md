# Pipeline setup: Blender to Unity on a Mac

Everything needed to open the project, make a model in Blender and get it into the game. The commands are for the Terminal app and assume you are in the project folder:

```bash
cd ~/path/to/RagdollBrawler
```

## 1. Install Unity and open the project

1. Install [Unity Hub](https://unity.com/download) and sign in. The free Personal licence is enough.
2. In Hub, open **Installs > Install Editor** and pick a **Unity 6.7 LTS (6000.7)** version.
3. Open **Projects > Add > Add project from disk** and choose the `RagdollBrawler` folder.
4. Open it. The first import takes several minutes because Unity downloads the packages in `Packages/manifest.json`.
5. The project builds its render settings, muscle profiles, strikes and test scenes by itself. If it does not, use the menu **Brawler > Setup Project**.
6. Open `Assets/_Project/Scenes/Phase0_RagdollSandbox.unity` (ragdoll) or `Phase1_CombatSandbox.unity` (combat) and press Play. **Brawler > Build Combat Sandbox** rebuilds the second one.

## 2. Install Blender

Download [Blender](https://www.blender.org/download/) and drag it into Applications. The scripts were tested with Blender 5.3. They call Blender by its full path, so make a shortcut for the current Terminal window:

```bash
BLENDER=/Applications/Blender.app/Contents/MacOS/Blender
```

## 3. Make the starter file

```bash
$BLENDER --background --python Tools/Blender/create_template_scene.py -- --out ArtSource/Fighter_Template.blend --preview ArtSource/preview.png
```

This builds a rigged fighter, the six fighter materials, four arena pieces and a dumbbell. Keep `.blend` files in `ArtSource/`, outside `Assets/`. Unity would otherwise try to import them directly and skip these rules.

To make your own fighter, open the file, rename the collection and the armature to something like `Fighter_Bruiser`, save under a new name and edit the mesh.

## 4. Art style

Soft matte vinyl toys: big simple shapes, saturated fighters, muted arena.

| Fighter colour | Hex |
|---|---|
| Coral Red | `#F25C54` |
| Cobalt Blue | `#3A86FF` |
| Marigold Yellow | `#FFBE0B` |
| Mint Teal | `#2EC4B6` |
| Plum Purple | `#8338EC` |
| Tangerine | `#FB5607` |

Arena materials stay warm grey, charcoal and brown, for example `#8C8279`, `#33303A`, `#8A5A36`. Save bright yellow for hazards.

| Surface | Roughness | Notes |
|---|---|---|
| Fighter rubber | 0.45 to 0.65 | faint micro grain in the normal map, metallic 0 |
| Brushed metal | 0.25 to 0.42 | metallic 1, streaks in roughness |
| Hazard stripe | 0.40 yellow, 0.70 black | yellow parts emit light |
| Scuffed wood | 0.55 to 0.75 | |
| Painted concrete | 0.68 to 0.85 | |

Use the **Principled BSDF** shader for everything. Any nodes can feed it, because baking flattens them.

### Fighter proportions

- 1.40 m tall, hip joint at 0.50 m. Short legs, chunky torso, broad shoulders, big head.
- Thick arms with a small gap to the body, so the joints have room to swing.
- Round feet with flat soles. No pointed toes: they catch on edges.
- Body mesh around 15,000 faces or less.
- Eyes are a separate mesh object with two shape keys, `EyesSquint` and `EyesKO`. The normal open eye is the Basis shape. Keep the eyes separate from the body so baking does not leave shadows under them.

### Props and arena pieces

- Bevel every hard edge (2 to 3 segments), so edges catch light.
- Exaggerate the silhouette. If it does not read at thumbnail size, simplify it.

## 5. Scene and rig rules

| Rule | Value |
|---|---|
| Units | Metric, Unit Scale 1.0. One Blender unit is one metre |
| Up | +Z in Blender, becomes +Y in Unity |
| Forward | -Y in Blender (Numpad 1 shows the face), becomes +Z in Unity |
| Left side | `_L` bones are at +X in Blender, which becomes -X in Unity |
| Transforms | Select all in Object Mode, then `Ctrl+A` > Rotation & Scale |
| Origin | On the floor, centred under the model |

### The 12 bones

Exactly these, with these names and parents. Positions are for the standard fighter. They come from `Assets/_Project/Scripts/Physics/FighterRigDefinition.cs`. The physics body uses that file, so a fighter with other proportions will not line up with its colliders until the numbers there are changed too. The rig table in `create_template_scene.py` must then be changed as well.

| Bone | Parent | Joint position in Blender (x, y, z) |
|---|---|---|
| `Hips` | none | 0, 0, 0.50 |
| `Spine` | `Hips` | 0, 0, 0.60 |
| `Chest` | `Spine` | 0, 0, 0.74 |
| `Head` | `Chest` | 0, 0, 1.02 |
| `UpperArm_L` | `Chest` | 0.33, 0, 0.94 |
| `LowerArm_L` | `UpperArm_L` | 0.35, 0, 0.73 |
| `UpperArm_R` | `Chest` | -0.33, 0, 0.94 |
| `LowerArm_R` | `UpperArm_R` | -0.35, 0, 0.73 |
| `Thigh_L` | `Hips` | 0.12, 0, 0.46 |
| `Shin_L` | `Thigh_L` | 0.12, 0, 0.25 |
| `Thigh_R` | `Hips` | -0.12, 0, 0.46 |
| `Shin_R` | `Thigh_R` | -0.12, 0, 0.25 |

The lower arm includes the hand and the shin includes the foot. Bones may point in any direction that is handy for posing. The exporter straightens them so each has zero rotation in Unity, and converts the animation to match.

## 6. Names

Put each asset in its own top-level collection. The collection name becomes the file name.

| Type | Pattern | Example |
|---|---|---|
| Character | `Fighter_Name` | `Fighter_Bruiser` |
| Arena piece | `Arena_Name` | `Arena_FloorTile` |
| Prop | `Prop_Name` | `Prop_Dumbbell` |
| Arena piece or prop that moves | ends in `_Anim` | `Arena_Fan_Anim` |
| Not for export | starts with `_` | `_Reference` |

Animated pieces must sit at the world origin. They export as one clip that covers the scene's frame range. A fighter's actions each become a clip named after the action. Clips starting with `Idle`, `Walk` or `Run` are set to loop.

## 7. Export

Save the `.blend` first, then check it without writing anything:

```bash
$BLENDER --background ArtSource/Fighter_Template.blend --python Tools/Blender/export_to_unity.py -- \
  --category characters --out Assets/_Project/Art --dry-run
```

Real exports, with textures:

```bash
$BLENDER --background ArtSource/Fighter_Template.blend --python Tools/Blender/export_to_unity.py -- --category characters --out Assets/_Project/Art --bake
$BLENDER --background ArtSource/Fighter_Template.blend --python Tools/Blender/export_to_unity.py -- --category arena --out Assets/_Project/Art --bake
$BLENDER --background ArtSource/Fighter_Template.blend --python Tools/Blender/export_to_unity.py -- --category props --out Assets/_Project/Art --bake
```

Files land in `Assets/_Project/Art/Characters/Fighter_Template/`, and so on. Click the Unity window and it imports them.

| Option | Meaning |
|---|---|
| `--category` | `characters`, `arena` or `props` |
| `--blend path` | a `.blend` file or a folder of them, instead of the open file |
| `--format obj` | OBJ for static arena pieces and props. Characters are always FBX |
| `--bake` | bake textures with Cycles |
| `--resolution 1024` | texture size, default 2048 |
| `--samples 32` | ambient occlusion quality, default 64 |
| `--keep-uvs` | bake into your own UV map. It must not overlap |
| `--strict` | warnings also fail the export |
| `--dry-run` | checks only |

The script never saves your `.blend`. It ends with a summary and returns a non-zero exit code if anything failed. Assets without errors are still exported.

**Stops an asset:** wrong units, bad name, missing, extra or wrongly parented bones, vertices without bone weights, left and right swapped, fighter not standing on its origin, or shape keys combined with other modifiers.

**Warns only:** unapplied rotation or scale (fixed on the exported copy), missing eye shapes, missing UV map, arena piece or prop not resting on its origin.

### FBX settings, if you export by hand

Binary FBX, Scale 1.0, Apply Scalings **FBX All**, Forward **-Z Forward**, Up **Y Up**, Smoothing **Face**, Add Leaf Bones off, Bake Animation on for characters.

Blender's file dialog names the axes of the exported file, not the direction the model faces. `-Z Forward, Y Up` is the setting that turns Blender -Y into Unity +Z.

**Apply Transform** is on for static pieces and off for fighters. Blender labels it experimental and says it does not work with armatures. Our test export showed why: the mesh was converted, but the armature kept a -90 degree rotation and its bones kept Blender's axes. For fighters the script does the same job itself by rebuilding the rig in Unity's axes, so every node still arrives with zero rotation and scale 1. A fighter exported by hand will not have this, so always use the script for fighters.

## 8. Textures

| File | Contents |
|---|---|
| `<Asset>_Albedo.png` | base colour, sRGB |
| `<Asset>_Normal.png` | tangent normals, OpenGL style (Y+), which is what Unity expects |
| `<Asset>_MaskMap.png` | R metallic, G ambient occlusion, B unused (0), A smoothness (1 minus roughness), linear |
| `<Asset>_Emission.png` | only written when a material glows, sRGB |

URP Lit has no mask map slot. It reads metallic from R and smoothness from A of its Metallic Map, and occlusion from G of its Occlusion Map. The import script puts the same file in both slots.

Baking merges all of an asset's materials into one, so each asset draws with one material.

## 9. What Unity does on import

`Assets/_Project/Editor/AssetPipelinePostprocessor.cs` applies these rules inside `Assets/_Project/Art/`:

| | Characters | Arena and Props |
|---|---|---|
| Scale factor | 1, file units used | same |
| Read/Write | off | off |
| Blendshapes | on | off |
| Rig | Generic | none (`_Anim` pieces: Generic) |
| Animation | on | off (`_Anim` pieces: on) |
| Mesh compression | off | Medium |
| Lightmap UVs | off | on |
| Colliders | none | none, add box, capsule or convex colliders by hand |

- **Materials:** each becomes a URP Lit `.mat` next to the model. You can edit it, and later imports keep your changes. The script only fills texture slots that are empty.
- **Textures:** the name ending decides the settings. Desktop uses crunch compression except for normal maps, which it would damage. Android and iOS use ASTC.
- **Checks:** a fighter with missing bones shows an error in the Console.

To change a rule, edit the script and raise `Version` at the top. Unity then reimports the art.

## 10. Run the tests from Terminal

Close the project in Unity first, then:

```bash
Tools/run_tests.sh
```

The plain Unity command behind it:

```bash
UNITY=/Applications/Unity/Hub/Editor/6000.7.1f1/Unity.app/Contents/MacOS/Unity   # use your installed version
mkdir -p Logs/Tests
"$UNITY" -batchmode -projectPath "$PWD" -runTests -testPlatform PlayMode \
  -testResults "$PWD/Logs/Tests/results.xml" -logFile "$PWD/Logs/Tests/tests.log"
```

Do not add `-quit`. It does not work together with `-runTests`.

## 11. Optional tools

None of these are needed. The scripts above cover the whole pipeline.

| Tool | Cost | Use |
|---|---|---|
| Better FBX Importer & Exporter (Blender) | paid | another FBX exporter, handy for bringing in other people's rigs |
| SimpleBake (Blender) | paid | baking from a panel, including high poly to low poly |
| TexTools (Blender) | free | UV layout tools and quick bakes |
| Unity MCP | needs a trial or subscription to Unity's AI tools | lets Claude Code look at the open editor |

If you bake with an add-on, use the file names from section 8 and put the files next to the FBX.

To connect Unity MCP: install Unity's AI Assistant package (`com.unity.ai.assistant`), open **Edit > Project Settings > AI > Unity MCP**, start the bridge, choose Claude Code under Integrations and press **Configure**, then accept the connection in Unity. Unity's own guide is [here](https://unity.com/blog/unity-ai-mcp-how-to-get-started).

## 12. Problems

| What you see | Fix |
|---|---|
| Pink materials | URP is not active. Run **Brawler > Setup Project** |
| Fighter faces backward | It must face -Y in Blender. The `_L` bones must be at +X |
| Model is 100 times too big or small | Unit Scale must be 1.0. Export with the script |
| Black or smeared patches after `--keep-uvs` | Your UV map overlaps. Leave the option out |
| Nothing to export | Rename the top-level collection, see section 6 |
| Import settings did not change | The file must be under `Art/Characters`, `Art/Arena` or `Art/Props` |
