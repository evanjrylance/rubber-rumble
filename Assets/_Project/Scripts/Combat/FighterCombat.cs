using System.Collections.Generic;
using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// Hub of the combat layer. Receives commands, runs health, grabs and strikes in a fixed order inside the
    /// ragdoll's own physics step, and lets them find each other. It has no FixedUpdate of its own.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ActiveRagdollController))]
    public class FighterCombat : MonoBehaviour
    {
        const float PressBuffer = 0.15f; // a press this long before it becomes possible still counts

        static readonly List<FighterCombat> Everyone = new List<FighterCombat>();

        [Tooltip("The moves this fighter knows. Empty = built-in defaults.")]
        [SerializeField] StrikeLibrarySO strikeLibrary;

        CombatCommand command;
        float jab, cross, overhand, frontKick, roundhouse, headbutt, dodge, taunt;
        bool initialized;

        /// <summary>All enabled fighters in the scene.</summary>
        public static IReadOnlyList<FighterCombat> All => Everyone;

        public ActiveRagdollController Controller { get; private set; }
        public RagdollRig Rig => Controller.Rig;
        public HealthStaminaController Health { get; private set; }
        public StrikeController Strikes { get; private set; }
        public GrabController Grabs { get; private set; }
        public TauntController Taunts { get; private set; }
        public StrikeLibrarySO StrikeLibrary { get => strikeLibrary; set => strikeLibrary = value; }
        public CombatCommand Command => command;
        /// <summary>Standing on its own feet and able to act.</summary>
        public bool CanAct => Controller.State != RagdollState.KO && Controller.State != RagdollState.GettingUp && !Health.IsKO;

        void Awake() => Initialize();

        void OnEnable()
        {
            if (!Everyone.Contains(this)) Everyone.Add(this);
            if (initialized) Subscribe();
        }

        void OnDisable()
        {
            Everyone.Remove(this);
            if (!initialized) return;
            Controller.StepStarted -= Step;
            Controller.GhostPosed -= Pose;
            Grabs.ReleaseAll();
        }

        /// <summary>Adds the combat layer to a finished fighter.</summary>
        public static FighterCombat Attach(GameObject fighter, StrikeLibrarySO library = null)
        {
            if (!fighter.TryGetComponent(out FighterCombat combat)) combat = fighter.AddComponent<FighterCombat>();
            if (library != null) combat.strikeLibrary = library;
            combat.Initialize();
            return combat;
        }

        /// <summary>Safe to call more than once.</summary>
        public void Initialize()
        {
            if (initialized) return;
            Controller = GetComponent<ActiveRagdollController>();
            Controller.Initialize();
            if (Controller.Rig == null) return;
            if (strikeLibrary == null) strikeLibrary = StrikeLibrarySO.CreateDefault();

            Health = Helper<HealthStaminaController>();
            Grabs = Helper<GrabController>();
            Strikes = Helper<StrikeController>();
            Taunts = Helper<TauntController>();
            Health.Init(this);
            Grabs.Init(this);
            Strikes.Init(this);
            Taunts.Init(this);
            initialized = true;
            if (isActiveAndEnabled)
            {
                if (!Everyone.Contains(this)) Everyone.Add(this);
                Subscribe();
            }
        }

        void Subscribe()
        {
            Controller.StepStarted -= Step;
            Controller.GhostPosed -= Pose;
            Controller.StepStarted += Step;
            Controller.GhostPosed += Pose;
        }

        T Helper<T>() where T : Component => TryGetComponent(out T found) ? found : gameObject.AddComponent<T>();

        // ------------------------------------------------------------------ commands

        /// <summary>Send once per physics step. Held buttons stay active until the next call.</summary>
        public void SetCommand(CombatCommand next)
        {
            command = next;
            if (next.Jab) jab = PressBuffer;
            if (next.Cross) cross = PressBuffer;
            if (next.Overhand) overhand = PressBuffer;
            if (next.FrontKick) frontKick = PressBuffer;
            if (next.Roundhouse) roundhouse = PressBuffer;
            if (next.Headbutt) headbutt = PressBuffer;
            if (next.Dodge) dodge = PressBuffer;
            if (next.Taunt) taunt = PressBuffer;
            if (!initialized) return;

            if (next.AnyStrike || next.Jump) Health.Mash();
            Controller.SetCommand(new FighterCommand
            {
                Move = next.Move * (Health.MoveScale * Strikes.MoveScale * Grabs.MoveScale * Taunts.MoveScale),
                Sprint = next.Sprint && Health.CanSprint && !Grabs.IsWrestling,
                Jump = next.Jump && CanAct && !Grabs.IsLifting && !Grabs.IsCarried
            });
        }

        // Each returns true once per press and uses the press up.
        public bool TakeJab() => Take(ref jab);
        public bool TakeCross() => Take(ref cross);
        public bool TakeOverhand() => Take(ref overhand);
        public bool TakeFrontKick() => Take(ref frontKick);
        public bool TakeRoundhouse() => Take(ref roundhouse);
        public bool TakeHeadbutt() => Take(ref headbutt);
        public bool TakeDodge() => Take(ref dodge);
        public bool TakeTaunt() => Take(ref taunt);

        static bool Take(ref float timer)
        {
            bool pressed = timer > 0f;
            timer = 0f;
            return pressed;
        }

        // ------------------------------------------------------------------ one physics step

        void Step(float dt)
        {
            Health.Tick(dt);
            Grabs.Tick(dt);
            Strikes.Tick(dt);
            Taunts.Tick(dt);
            jab -= dt;
            cross -= dt;
            overhand -= dt;
            frontKick -= dt;
            roundhouse -= dt;
            headbutt -= dt;
            dodge -= dt;
            taunt -= dt;
        }

        // Later poses win: a strike overrides the guard and a reaching arm.
        void Pose(float dt)
        {
            if (!CanAct) return;
            Health.ApplyPose(dt);
            Grabs.ApplyPose(dt);
            Strikes.ApplyPose(dt);
            Taunts.ApplyPose(dt);
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>Nearest other fighter within range and within the cone around Facing. Null if there is none.</summary>
        public FighterCombat FindTarget(float range, float halfAngle, bool includeKnockedOut = false)
        {
            FighterCombat best = null;
            float bestScore = float.MaxValue;
            Vector3 from = Rig.Body(BoneId.Chest).position;
            for (int i = 0; i < Everyone.Count; i++)
            {
                FighterCombat other = Everyone[i];
                if (other == this || !other.initialized || (!includeKnockedOut && other.Health.IsKO)) continue;
                Vector3 to = other.Rig.Body(BoneId.Chest).position - from;
                to.y = 0f;
                float distance = to.magnitude;
                float angle = Vector3.Angle(Controller.Facing, to);
                if (distance > range || (angle > halfAngle && distance > 0.3f)) continue;
                float score = distance * (1f + angle / 90f);
                if (score >= bestScore) continue;
                bestScore = score;
                best = other;
            }
            return best;
        }

        /// <summary>Finds the fighter and bone a body belongs to. False for props and scenery.</summary>
        public static bool TryIdentify(Rigidbody body, out FighterCombat owner, out BoneId bone)
        {
            owner = null;
            bone = BoneId.Hips;
            if (body == null || !Bones.TryParse(body.name, out bone)) return false;
            for (int i = 0; i < Everyone.Count; i++)
                if (Everyone[i].initialized && Everyone[i].Rig.Body(bone) == body)
                {
                    owner = Everyone[i];
                    return true;
                }
            return false;
        }

        public FighterState GetState()
        {
            var state = new FighterState { Body = Controller.State, Attacking = Strikes.IsAttacking };
            Health.Fill(ref state);
            Grabs.Fill(ref state);
            return state;
        }
    }
}
