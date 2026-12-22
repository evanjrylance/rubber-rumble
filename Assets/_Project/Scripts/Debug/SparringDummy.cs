using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// Debug opponent. Passive stands still; ReturnFire turns toward the opponent and answers hits with a fixed
    /// punch and block pattern. This is a test tool, not an AI: it plans nothing and never attacks first.
    /// </summary>
    [DefaultExecutionOrder(-50)] // sends the command before the fighter's own physics step
    [DisallowMultipleComponent]
    public class SparringDummy : MonoBehaviour
    {
        public enum DummyMode { Passive, ReturnFire }

        const float TurnAngle = 12f; // degrees off target before it takes a turning step
        const float FollowDistance = 0.9f;

        public FighterCombat fighter;
        public FighterCombat opponent;
        [SerializeField] DummyMode mode = DummyMode.Passive;
        [Tooltip("Walk after the opponent. Only used in ReturnFire mode.")]
        [SerializeField] bool follow;
        [Tooltip("Pause before it answers a hit (s).")]
        [SerializeField, Range(0f, 2f)] float reactionSeconds = 0.45f;
        [Tooltip("Every n-th answer is a block instead of a punch. 0 = never block.")]
        [SerializeField, Range(0, 10)] int blockEvery = 3;
        [SerializeField, Range(0.2f, 3f)] float blockSeconds = 1.2f;

        int hitsTaken;
        bool punchPending;
        float punchIn, blockLeft;

        public DummyMode Mode
        {
            get => mode;
            set
            {
                mode = value;
                Forget();
            }
        }

        public bool Follow { get => follow; set => follow = value; }

        void OnEnable() => CombatEvents.OnStrikeHit += OnHit;

        void OnDisable()
        {
            CombatEvents.OnStrikeHit -= OnHit;
            Forget();
            if (fighter != null) fighter.SetCommand(default);
        }

        /// <summary>Drops the planned answer, for example after a reset.</summary>
        public void Forget()
        {
            punchPending = false;
            blockLeft = 0f;
        }

        void OnHit(HitInfo hit)
        {
            if (mode == DummyMode.Passive || hit.Target != fighter) return;
            hitsTaken++;
            if (blockEvery > 0 && hitsTaken % blockEvery == 0) blockLeft = blockSeconds;
            else if (!punchPending)
            {
                punchPending = true;
                punchIn = reactionSeconds;
            }
        }

        void FixedUpdate()
        {
            if (fighter == null) return;
            var command = new CombatCommand();
            if (mode == DummyMode.ReturnFire && opponent != null)
            {
                float dt = Time.fixedDeltaTime;
                Vector3 to = opponent.Rig.Body(BoneId.Hips).position - fighter.Rig.Body(BoneId.Hips).position;
                to.y = 0f;
                float distance = to.magnitude;
                if (distance > 0.01f)
                {
                    Vector3 direction = to / distance;
                    // Fighters only turn while walking, so turning on the spot is a very small step.
                    if (follow && distance > FollowDistance) command.Move = direction * 0.8f;
                    else if (Vector3.Angle(fighter.Controller.Facing, direction) > TurnAngle) command.Move = direction * 0.25f;
                }

                blockLeft -= dt;
                command.Block = blockLeft > 0f;
                if (punchPending && fighter.CanAct && !command.Block)
                {
                    punchIn -= dt;
                    if (punchIn <= 0f)
                    {
                        command.Jab = true;
                        punchPending = false;
                    }
                }
            }
            fighter.SetCommand(command);
        }
    }
}
