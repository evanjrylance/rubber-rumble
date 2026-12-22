# Part 2 combat contract (all agents)

Read `Docs/CONTRACT.md` first; its conventions still hold. Target is now Unity 6000.7 (URP 17.7, Input System 6.7, Cinemachine 6.7, uGUI 2.7). `RagdollState.KnockedDown` is now `RagdollState.KO`.
Scope: Part 2 only. No AI bots, arena hazards, match rules or menus.
Frozen, written by the lead: `Scripts/Core/*`, `Scripts/Physics/*`, `Combat/CombatCommand.cs`, `CombatEvents.cs` (HitInfo, ThrowInfo, events), `FighterState.cs`, `FighterCombat.cs` (hub, command buffering, targeting), `GhostLimbs.cs` (two-bone IK for hands and feet). If you truly need a change there, make the smallest one, keep behaviour otherwise identical, and say so in your report.

## One physics step (nobody adds a FixedUpdate)
`ActiveRagdollController.Tick` -> ground, telemetry -> `StepStarted`: Health.Tick, Grabs.Tick, Strikes.Tick -> state machine, recovery, base ghost pose -> `GhostPosed`: Health.ApplyPose, Grabs.ApplyPose, Strikes.ApplyPose (only while `CanAct`) -> muscles -> balance -> safety clamp.
- Poses: write `Rig.Ghost(bone).localRotation` (use `GhostLimbs.ReachHand/ReachFoot`).
- Muscle strength: `Controller.Drives.Boost(bone, k)` and `Controller.Drives.ScaleBody(upright, move)` last one step; call them every step from ApplyPose. Muscles alone are soft (PhysX delivers about 1/4 of the spring): fast limbs also need a direct force on the limb body with the equal and opposite force on Chest/Hips, so nobody flies.
- `Controller.OverrideProfile(MuscleProfileKind.AttackReady)` during a strike, null afterwards.
- `Controller.ApplyShove(impulse, bone)` = stagger (>= 60 N·s) or knockdown (>= 350 N·s) reaction. `Controller.TriggerKnockdown()` / `TriggerGetUp()`; `Controller.AutoGetUp` is false on fighters with the combat layer: HealthStaminaController alone decides when to get up (after plain falls too).
- Fighters are 1.40 m, 50 kg, face +Z via `Controller.Facing`; masses and sizes in `FighterRigDefinition`.
- Everything must work in slow motion and at 60 Hz, never allocate per step, never produce NaN, and survive the opponent being destroyed or disabled mid-move.

## Public API used across agents (keep these names; stubs are in the repo now)
`StrikeKind { Jab, Cross, Hook, FrontKick, Roundhouse, ClinchKnee, Headbutt, Dropkick }`
`StrikeDataSO`, `StrikeLibrarySO.Get(kind)`, `StrikeLibrarySO.CreateDefault()`
`StrikeController`: `Init, Tick, ApplyPose, IsAttacking, MoveScale, Current, TryStrike(kind), Cancel()`
`GrabController`: `Init, Tick, ApplyPose, Fill, IsGrabbing, IsClinching (both hands on a fighter), IsLifting, MoveScale, HeldFighter, IsHandBusy(left), ReleaseAll()`
`HealthStaminaController`: `Init, Tick, ApplyPose, Fill, IsKO, IsBlocking, IsDodging, CanSprint, MoveScale, StaminaFactor (about 0.6..1, scales strike speed), Mash(), TrySpend(cost) (false = too tired, nothing spent), Drain(amount), ReceiveHit(ref HitInfo)` (applies block, protection and downed immunity, subtracts HP, applies knockback/stagger through ApplyShove, decides KO, sets Blocked/CausedKO/Damage)
Order on a landed strike: HitboxDetector builds HitInfo -> `target.Health.ReceiveHit(ref hit)` -> `CombatEvents.StrikeHit(hit)` -> if CausedKO and Damage >= 40 `CombatEvents.HeavyKO(hit)`.

## Controls (`Input/PlayerInputDriver.cs`)
Move, sprint, jump as before. Punch: jab, then cross if pressed again within the combo window. HeavyPunch: hook. Kick: front kick; roundhouse while moving; dropkick while airborne or within the jump buffer. Headbutt. Any punch or kick while clinching: clinch knee. Block held, Dodge pressed + direction, GrabLeft / GrabRight held, Lift held.

## Checking your work without Unity
`/tmp/harness` runs the real scripts on real PhysX headless (it predicted Part 1's Unity numbers exactly). Copy it first (`cp -r /tmp/harness /tmp/hN`, fix the paths in run.sh and csproj) and never edit the original. Its shim is a hand-written UnityEngine; extend your copy when you need a missing API. Regression: `run.sh` and `run.sh --terrain` must still pass.
