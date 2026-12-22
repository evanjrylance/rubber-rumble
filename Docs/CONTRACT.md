# Part 1 interface contract (all agents)

Unity 6000.3 LTS, URP 17.3, C# 9, namespace `Brawler` (editor: `Brawler.EditorTools`, tests: `Brawler.Tests`).
Unity 6 API only: `linearVelocity`, `linearDamping`, `angularDamping`, `PhysicsMaterial`, `FindFirstObjectByType`.
TextMeshPro ships inside `com.unity.ugui` 2.0; do not add `com.unity.textmeshpro`.
Scope is Part 1 only: no strikes, grabs, AI, hazards or match UI. Leave events/SO hooks.
Already written and frozen: `Scripts/Core/*`, asmdefs, `Packages/manifest.json`. Metres, kg, seconds, Newtons.
Fighter faces +Z, up +Y, soles at local y=0. Every bone's rest rotation is identity (bone local axes = fighter axes).
`_L` bones are at NEGATIVE X in Unity (the fighter's own left when facing +Z).

## Scripts/Physics (runtime). These files must not use InputSystem, URP, Cinemachine or TMP.
`MuscleProfileSO : ScriptableObject`
  - `MuscleProfileKind Kind`
  - `[Serializable] struct BoneMuscle { BoneId Bone; float PositionSpring; float PositionDamper; float MaximumForce; }` (N·m/rad, N·m·s/rad, N·m)
  - `BoneMuscle Get(BoneId)`; `float UprightTorqueMultiplier; float ForwardLeanDegrees; float HoverMultiplier; float MoveForceMultiplier; float RampSeconds` (GettingUp uses 0.65, range 0.5-1.0; others are short blend-in times)
  - `static MuscleProfileSO CreateDefault(MuscleProfileKind)`: the tuned numbers live here, assets are generated from it
`MuscleProfileLibrarySO : ScriptableObject`: `MuscleProfileSO Get(MuscleProfileKind)`, `static CreateDefault()`, `void Set(MuscleProfileSO)`
`FighterRigDefinition` (static data): per bone `BoneSpec { Vector3 LocalPosition; float Mass; ColliderShape Shape (Capsule/Box/Sphere); Vector3 Center; Vector3 Size (box size; or x=radius,y=height); int CapsuleAxis; Vector3 LimitMin; Vector3 LimitMax }`
  - Limits are degrees of the CHILD's natural rotation relative to rest, about the bone's own X/Y/Z axes in Unity's sense (positive X rotation moves a hanging limb BACKWARD, i.e. knee flexion is +X, hip/elbow/shoulder flexion forward is -X). Y and Z must be symmetric.
  - also `HelperBallRadius`, `HelperBallCenter` (hips-local), `StandingHipsHeight`
`RagdollRig : MonoBehaviour` (serialized refs): `Rigidbody Body(BoneId)`, `ConfigurableJoint Joint(BoneId)` (null for Hips), `Transform Bone(BoneId)`, `Transform Ghost(BoneId)`, `Transform GhostRoot`, `SphereCollider HelperBall`, `Rigidbody[] Bodies`, `Quaternion RestLocalRotation(BoneId)`, `float TotalMass`, `Vector3 CenterOfMass`, `void IgnoreSelfCollisions()`
`RagdollRigFactory` (static): `GameObject Build(Vector3 position, Quaternion rotation, MuscleProfileLibrarySO library, bool addVisuals)`. Used by tests, the editor window and the sandbox builder. Creates hierarchy `Fighter / PhysicsRig / Hips...` and `Fighter / GhostRig / Hips...`
`JointDriveSync`, `UprightStabilizer`, `KnockdownRecovery`, `GhostPoseDriver`: components with `void Init(ActiveRagdollController c)` and `void Tick(float dt)`. None of them has its own FixedUpdate.
`ActiveRagdollController : MonoBehaviour`: the ONLY FixedUpdate. Order: read command, ground check, state machine, recovery, ghost pose, joint drives, stabiliser/locomotion, safety clamp.
  - `void Initialize()` (idempotent, called from Awake if the rig is assigned, and by the factory), `void Tick(float dt)` (called by FixedUpdate)
  - `RagdollRig Rig; MuscleProfileLibrarySO Library; MuscleProfileSO ActiveProfile; RagdollState State; bool IsGrounded; Vector3 GroundNormal; Vector3 Facing`
  - `void SetCommand(FighterCommand)`, `void ApplyShove(Vector3 impulse, BoneId bone = Chest)`, `void TriggerKnockdown()`, `bool TriggerGetUp()`, `void OverrideProfile(MuscleProfileKind?)` (debug cycle)
  - `bool AutoGetUp` (default true), `float KnockdownSeconds` (default 1.5)
  - telemetry: `float UprightAngle` (chest-up vs world-up, degrees), `float PeakJointSpeed` (rad/s, relative), `float StableTime` (seconds upright under 35 degrees and grounded), `float CurrentMuscleWeight` 0..1
  - events: `event Action<RagdollState, RagdollState> StateChanged; event Action<Vector3, BoneId> Shoved; event Action KnockedDown; event Action Recovered`

## Scripts/Debug
`Phase0Scenario` (plain class, no Unity test APIs, no InputSystem): `Phase0Scenario(ActiveRagdollController c, float duration = 60f)`, `void Tick(float dt)` once per physics step, `bool Finished`, `Phase0Report Report` {bool Passed; List<string> Failures; float PeakLinearSpeed, PeakAngularSpeed, PeakJointSeparation, WorstUprightRecovery; float WalkDistance, RunDistance; int Steps}. Timeline: stand, walk, run, turn, shove, knockdown, get up, repeat to 60 s. The PlayMode test, the in-game tester and our headless check all run THIS class.
`SandboxTester : MonoBehaviour` (K/R/F/P keys and on-screen buttons), `StabilityHUD : MonoBehaviour` (TMP)

## Scripts/Input
`FighterInputReader : MonoBehaviour`: reads `Assets/_Project/Input/BrawlerControls.inputactions`, camera-relative move, calls `SetCommand`.

## Scripts/Visuals. These files must not use InputSystem or Cinemachine.
`FighterVisuals : MonoBehaviour`: `static FighterVisuals Attach(RagdollRig rig, Color color)`, `void SetEyes(EyeState)`; `enum EyeState { Open, Squint, KO }`; subscribes to controller `StateChanged`. The factory calls `Attach` when `addVisuals` is true.
`FighterPalette`: the six named colours.
