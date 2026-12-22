# Tuning guide

The fighter is a physics puppet. An invisible "ghost" skeleton plays the animation, and every joint of the real body has a muscle that pulls it toward the ghost's pose. You tune how strong those muscles are.

## Where the numbers live

1. In Unity choose **Brawler > Create Muscle Profiles** (safe to repeat, it never overwrites your edits).
2. Open `Assets/_Project/ScriptableObjects/MuscleProfiles` and click a profile.
3. Change **one** number at a time, by about 20 %, then press Play. Edits to these assets are kept even when made in Play mode.

To get the original numbers back, delete that profile asset and run the menu item again.

| Profile | Used when | Feel |
|---|---|---|
| Standing | idle | balanced, slight wobble |
| Moving | walking, running | stiff legs, leans forward 8° |
| AttackReady | strikes (Part 2) | strong snappy arms |
| Staggered | after a shove | soft legs and spine, weak balance |
| KnockdownKO | knocked out | almost no muscle |
| GettingUp | standing back up | strongest, fades in over 0.65 s |

## What each number does

| Number | Meaning | Higher | Lower |
|---|---|---|---|
| Position Spring | pull toward the pose | stiff, snappy | soft, floppy |
| Position Damper | how fast wobble dies out | calm, sluggish | bouncy, then jittery |
| Maximum Force | the most a muscle can push | hard to overpower | hits bend the limb easily |
| Upright Torque Multiplier | keeps the body vertical | hard to tip over | drunk, 0 = falls |
| Forward Lean Degrees | tilt while moving | eager run | upright stroll |
| Hover Multiplier | holds the hips at standing height | springy, tall | squats, 0 = collapses |
| Move Force Multiplier | walking push | quick starts | slippery, heavy |
| Ramp Seconds | time to blend into this profile | gradual | instant |

Rule of thumb: if you make a spring 4 times stronger, double its damper. That keeps the same amount of wobble.

## If it does X, change Y

| Problem | Try |
|---|---|
| Limbs buzz or vibrate | Lower that bone's Spring 25 %. If it still buzzes, raise its Damper 25 % |
| Too robotic | Lower Spring on arms and head, or Damper on Spine and Chest, by 20 % |
| Too floppy when standing | Raise Spine and Chest Spring 25 % and Damper 10 % |
| Folds at the waist | Raise Spine Spring, then Spine Maximum Force |
| Falls over too easily | Raise Upright Torque Multiplier in Standing and Moving |
| Never falls over | Lower Upright Torque Multiplier in Staggered (default 0.12), or raise Shove Tip on the controller |
| Legs lag behind when running | Raise Thigh and Shin Spring in Moving |
| Knocked-out body looks stiff | Lower KnockdownKO Dampers |
| Knocked-out limbs spin wildly | Raise KnockdownKO Dampers a little |
| Get-up launches the fighter | Raise GettingUp Ramp Seconds, then lower its Hover Multiplier |
| Get-up fails halfway | Raise GettingUp Upright and Hover Multipliers |

## Animation feel (`GhostPoseDriver` on the fighter)

- **Goofiness**: arm swing and body roll. 0 = serious, 1.5 = very silly.
- **Walk Speed / Run Speed**: the speeds (m/s) where the walk and the full run pose are reached. Match them to the fighter's real walk and sprint speeds. The full run pose also needs Sprint held.
- **Max Cadence**: raise it if feet slide at high speed.
- **Blend Rate**: lower for smoother changes of pose, higher for snappier ones.
- **Use Animator**: turn on when you have real animation clips. Put an Animator on the GhostRoot, set Update Mode to Fixed and turn Apply Root Motion off.

## Body size, weight and joint limits

These are in `FighterRigDefinition.cs`. They need a rig rebuild to take effect. Total weight is 50 kg: hips 15, spine 8, chest 8, head 3.5, upper arm 1.8, forearm 1.2, thigh 3, shin 1.75.

- Keep any bone at most about 6 times heavier than the bone it connects to. Bigger gaps make joints stretch and shake.
- If you change a bone's weight, change its Spring by the same percentage.
- Heavier hips make the fighter harder to tip over.
