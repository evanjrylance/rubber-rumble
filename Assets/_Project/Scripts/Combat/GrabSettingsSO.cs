using UnityEngine;

namespace Brawler
{
    /// <summary>All numbers for grabbing, lifting and throwing. Field defaults are the tuned values.</summary>
    [CreateAssetMenu(menuName = "Brawler/Grab Settings", fileName = "GrabSettings")]
    public class GrabSettingsSO : ScriptableObject
    {
        [Header("Reaching")]
        [Tooltip("Furthest point a hand goes for, measured from its shoulder (m).")]
        [Min(0f)] public float Reach = 1f;
        [Tooltip("Half width of the search cone in front (degrees).")]
        [Range(10f, 120f)] public float Cone = 65f;
        [Tooltip("The hand grabs when its surface is this close (m).")]
        [Range(0.005f, 0.1f)] public float ContactGap = 0.035f;
        [Tooltip("Strongest direct pull on a reaching hand (N).")]
        [Min(0f)] public float HandForce = 60f;
        [Tooltip("Fastest reaching hand (m/s).")]
        [Min(0.5f)] public float HandSpeed = 4.5f;
        [Tooltip("Step toward a target just out of arm's reach (m/s). 0 = off.")]
        [Min(0f)] public float LungeSpeed = 1.6f;
        [Tooltip("Layers with climbable or graspable things. Empty = the Ground and Props layers.")]
        public LayerMask Surfaces;

        [Header("Holding")]
        [Tooltip("The grip tears off above this force (N).")]
        [Min(1f)] public float BreakForce = 2500f;
        [Tooltip("Stiffness of the grip (N/m).")]
        [Min(1f)] public float GripSpring = 7000f;
        [Min(0f)] public float GripDamper = 200f;
        [Tooltip("Play in the grip (m).")]
        [Range(0.001f, 0.05f)] public float Slack = 0.01f;
        [Tooltip("How hard a stretched arm drags the other body along (rad/s).")]
        [Range(1f, 30f)] public float TowStiffness = 18f;
        [Tooltip("Strongest drag per hand (N).")]
        [Min(0f)] public float MaxTowForce = 900f;
        [Tooltip("How freely a held fighter can walk. 1 = as if nobody held it.")]
        [Range(0f, 1f)] public float HeldMoveScale = 0.45f;
        [Tooltip("Walking speed while holding someone.")]
        [Range(0f, 1f)] public float HoldMoveScale = 0.65f;
        [Tooltip("Walking speed while lifting.")]
        [Range(0f, 1f)] public float LiftMoveScale = 0.45f;
        [Tooltip("Turning speed while holding someone (degrees/s).")]
        [Min(0f)] public float HoldTurnSpeed = 200f;

        [Header("Grip Stamina")]
        [Min(1f)] public float MaxGrip = 100f;
        [Tooltip("Per second while holding.")]
        [Min(0f)] public float HoldDrain = 8f;
        [Tooltip("Extra per second while lifting.")]
        [Min(0f)] public float LiftDrain = 10f;
        [Tooltip("Extra per second against a victim that struggles as hard as it can.")]
        [Min(0f)] public float StruggleDrain = 16f;
        [Tooltip("Grip lost for every button the victim presses.")]
        [Min(0f)] public float MashGrip = 7f;
        [Tooltip("Body stamina per second while holding.")]
        [Min(0f)] public float StaminaDrain = 3f;
        [Tooltip("Grip per second gained with empty hands.")]
        [Min(0f)] public float GripRegen = 28f;
        [Tooltip("Pause after the grip gave out or was torn off (s).")]
        [Min(0f)] public float Lockout = 0.6f;

        [Header("Lifting")]
        [Tooltip("Seconds from the clinch to overhead.")]
        [Range(0.2f, 2f)] public float LiftSeconds = 0.4f;
        [Tooltip("Strongest support with both hands (N). A fighter weighs 490 N.")]
        [Min(0f)] public float MaxLiftForce = 1700f;
        [Tooltip("Strength of a one-hand lift compared to both hands.")]
        [Range(0.1f, 1f)] public float OneHandStrength = 0.6f;
        [Tooltip("How far a lifted fighter leans back over the head (degrees). Above 75 counts as falling over.")]
        [Range(0f, 90f)] public float CarryTilt = 72f;

        [Header("Throwing")]
        [Tooltip("Speed of a 50 kg fighter thrown from overhead (m/s): forward, up.")]
        public Vector2 ThrowSpeed = new Vector2(4f, 2f);
        [Tooltip("Suplex over the shoulder (m/s): backward, up.")]
        public Vector2 SuplexSpeed = new Vector2(3.4f, 2.2f);
        [Tooltip("Part of the thrower's own speed that is added.")]
        [Range(0f, 1.5f)] public float Momentum = 0.6f;
        [Tooltip("Heavier targets fly slower: no throw exceeds this impulse (N·s).")]
        [Min(0f)] public float MaxThrowImpulse = 330f;
        [Tooltip("Shove when letting go while walking (N·s).")]
        [Min(0f)] public float ShoveImpulse = 100f;
        [Tooltip("How hard the thrower topples backward after a suplex (N·s).")]
        [Min(0f)] public float SuplexTopple = 95f;

        public static GrabSettingsSO CreateDefault()
        {
            var settings = CreateInstance<GrabSettingsSO>();
            settings.name = "GrabSettings";
            return settings;
        }
    }
}
