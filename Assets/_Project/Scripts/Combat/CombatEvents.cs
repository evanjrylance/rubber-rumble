using System;
using UnityEngine;

namespace Brawler
{
    /// <summary>Everything known about one landed strike.</summary>
    public struct HitInfo
    {
        public FighterCombat Attacker, Target;
        /// <summary>Null for damage that is not a strike (Part 4 hazards).</summary>
        public StrikeDataSO Strike;
        public BoneId Bone;
        public Vector3 Point;
        /// <summary>Unit vector, the way the target is pushed.</summary>
        public Vector3 Direction;
        /// <summary>Closing speed of limb and target at contact, m/s.</summary>
        public float Speed;
        /// <summary>After speed, limb and weak-point multipliers. HealthStaminaController reduces it for blocks and protection.</summary>
        public float Damage;
        /// <summary>Knockback, N·s. Reduced by blocks as well.</summary>
        public float Impulse;
        public bool Blocked, CausedKO;
    }

    /// <summary>One throw or suplex.</summary>
    public struct ThrowInfo
    {
        public FighterCombat Thrower, Target;
        public Vector3 Impulse;
        public bool Suplex;
    }

    /// <summary>Global combat hooks for VFX, audio, camera and scoring (Parts 4 to 6).</summary>
    public static class CombatEvents
    {
        public static event Action<HitInfo> OnStrikeHit;
        /// <summary>A knockout from one hit of 40 damage or more.</summary>
        public static event Action<HitInfo> OnHeavyKO;
        public static event Action<FighterCombat, float> OnKO; // fighter, seconds
        public static event Action<FighterCombat> OnWakeUp;
        public static event Action<FighterCombat, Rigidbody> OnGrab;    // grabber, grabbed body
        public static event Action<FighterCombat> OnGrabReleased;
        public static event Action<ThrowInfo> OnThrow;

        internal static void StrikeHit(in HitInfo hit) => OnStrikeHit?.Invoke(hit);
        internal static void HeavyKO(in HitInfo hit) => OnHeavyKO?.Invoke(hit);
        internal static void KO(FighterCombat fighter, float seconds) => OnKO?.Invoke(fighter, seconds);
        internal static void WakeUp(FighterCombat fighter) => OnWakeUp?.Invoke(fighter);
        internal static void Grab(FighterCombat fighter, Rigidbody body) => OnGrab?.Invoke(fighter, body);
        internal static void GrabReleased(FighterCombat fighter) => OnGrabReleased?.Invoke(fighter);
        internal static void Throw(in ThrowInfo info) => OnThrow?.Invoke(info);

        /// <summary>Statics survive when Enter Play Mode skips the domain reload, so clear them by hand.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear()
        {
            OnStrikeHit = null;
            OnHeavyKO = null;
            OnKO = null;
            OnWakeUp = null;
            OnGrab = null;
            OnGrabReleased = null;
            OnThrow = null;
        }
    }
}
