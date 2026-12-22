using UnityEngine;

namespace Brawler
{
    /// <summary>All numbers for health, stamina, block, dodge and knockouts. Field defaults are the tuned values.</summary>
    [CreateAssetMenu(menuName = "Brawler/Health And Stamina Settings", fileName = "HealthStaminaSettings")]
    public class HealthStaminaSettingsSO : ScriptableObject
    {
        [Header("Health")]
        [Min(1f)] public float MaxHealth = 100f;
        [Tooltip("Health per second gained after a long time without damage. 0 = off.")]
        [Min(0f)] public float HealthRegen = 0f;
        [Tooltip("Extra knockback per 100 damage taken since the last respawn. The more battered, the farther they fly.")]
        [Min(0f)] public float KnockbackGrowth = 0.7f;
        [Min(1f)] public float KnockbackMaxScale = 2.6f;
        [Tooltip("Seconds without damage before health regenerates.")]
        [Min(0f)] public float HealthRegenDelay = 12f;

        [Header("Stamina")]
        [Min(1f)] public float MaxStamina = 100f;
        [Tooltip("Stamina per second while sprinting.")]
        [Min(0f)] public float SprintDrain = 14f;
        [Tooltip("Stamina per second while standing still or lying down.")]
        [Min(0f)] public float RegenIdle = 24f;
        [Min(0f)] public float RegenMoving = 13f;
        [Min(0f)] public float RegenBlocking = 6f;
        [Tooltip("Seconds without spending before stamina returns.")]
        [Min(0f)] public float RegenDelay = 0.7f;
        [Tooltip("Seconds until regeneration reaches full speed.")]
        [Min(0.01f)] public float RegenRamp = 0.5f;
        [Tooltip("Below this part of the bar, strikes get slower.")]
        [Range(0.01f, 1f)] public float TiredBelow = 0.35f;
        [Tooltip("Strike speed with an empty bar.")]
        [Range(0.1f, 1f)] public float TiredFactor = 0.6f;
        [Tooltip("After running empty: no sprinting until this part of the bar is back.")]
        [Range(0f, 1f)] public float SprintAgainAt = 0.2f;

        [Header("Block")]
        [Tooltip("Part of damage and knockback that a block removes.")]
        [Range(0f, 1f)] public float BlockReduction = 0.65f;
        [Tooltip("Full width of the protected area in front (degrees).")]
        [Range(0f, 360f)] public float BlockArc = 120f;
        [Tooltip("Stamina lost per point of incoming damage, before the reduction.")]
        [Min(0f)] public float BlockCostPerDamage = 1.2f;
        [Range(0f, 1f)] public float BlockMoveScale = 0.5f;
        [Tooltip("Seconds until the mittens are up. The block protects as soon as the button is down.")]
        [Min(0.01f)] public float GuardRaiseSeconds = 0.12f;
        [Tooltip("Arm strength while guarding.")]
        [Min(1f)] public float GuardStrength = 5f;
        [Tooltip("Smallest knockback (N·s) when the guard breaks. 60 staggers, 350 knocks down.")]
        [Range(60f, 340f)] public float GuardBreakImpulse = 150f;
        [Tooltip("Seconds without a guard after it broke.")]
        [Min(0f)] public float GuardBreakSeconds = 1.2f;

        [Header("Dodge")]
        [Tooltip("Speed of the sidestep (m/s).")]
        [Min(0f)] public float DodgeSpeed = 4f;
        [Min(0.05f)] public float DodgeSeconds = 0.25f;
        [Tooltip("Part of the dodge speed kept when it ends. The legs brake the rest.")]
        [Range(0f, 1f)] public float DodgeExitSpeed = 0.3f;
        [Tooltip("Seconds from the start in which strikes barely hurt.")]
        [Min(0f)] public float DodgeWindow = 0.18f;
        [Tooltip("Part of damage and knockback removed inside the window.")]
        [Range(0f, 1f)] public float DodgeReduction = 0.85f;
        [Min(0f)] public float DodgeCost = 12f;
        [Tooltip("Seconds from one dodge to the next.")]
        [Min(0f)] public float DodgeCooldown = 0.7f;
        [Tooltip("Strength of back and arms during the dodge pose.")]
        [Min(1f)] public float DodgeStrength = 4f;

        [Header("Knockout")]
        [Tooltip("One hit of this much damage (after reductions) knocks out at any health.")]
        [Min(0f)] public float InstantKODamage = 40f;
        [Min(0f)] public float KOSeconds = 2f;
        [Tooltip("Extra seconds per recent knockout.")]
        [Min(0f)] public float KOSecondsPerRecentKO = 1.2f;
        [Tooltip("Seconds until a past knockout counts only about a third.")]
        [Min(1f)] public float KOMemorySeconds = 30f;
        [Tooltip("Extra seconds for the hardest hits.")]
        [Min(0f)] public float KOForceSeconds = 1f;
        [Tooltip("Knockback (N·s) from which hits add time, and at which they add all of it.")]
        public Vector2 KOForceRange = new Vector2(150f, 500f);
        [Min(0f)] public float KOMaxSeconds = 6f;
        [Tooltip("Seconds removed by one button press while knocked out.")]
        [Min(0f)] public float MashSeconds = 0.12f;
        [Tooltip("Faster presses than this do not count (per second).")]
        [Min(1f)] public float MashMaxRate = 10f;
        [Tooltip("Mashing never makes a knockout shorter than this.")]
        [Min(0f)] public float MashFloor = 0.8f;
        [Tooltip("Part of the knockback a fighter on the floor still feels.")]
        [Range(0f, 1f)] public float DownedNudge = 0.2f;
        [Tooltip("Largest nudge on the floor (N·s).")]
        [Min(0f)] public float DownedMaxNudge = 40f;

        [Header("Getting back up")]
        [Tooltip("Seconds on the floor after a fall without a knockout.")]
        [Min(0f)] public float FallSeconds = 0.8f;
        [Tooltip("The body counts as settled below this speed (m/s).")]
        [Min(0f)] public float SettleSpeed = 1.2f;
        [Tooltip("Longest extra wait for the body to settle on the floor (s).")]
        [Min(0f)] public float MaxSettleWait = 1.5f;
        [Tooltip("Health after the first knockout.")]
        [Min(1f)] public float WakeHealth = 60f;
        [Tooltip("Less health per earlier recent knockout.")]
        [Min(0f)] public float WakeHealthLoss = 15f;
        [Min(1f)] public float WakeHealthMin = 35f;
        [Tooltip("Seconds of protection after waking up.")]
        [Min(0f)] public float ProtectionSeconds = 3.5f;
        [Range(0f, 1f)] public float ProtectionDamageReduction = 0.6f;
        [Range(0f, 1f)] public float ProtectionImpulseReduction = 0.5f;

        public static HealthStaminaSettingsSO CreateDefault()
        {
            var settings = CreateInstance<HealthStaminaSettingsSO>();
            settings.name = "HealthStaminaSettings (default)";
            return settings;
        }
    }
}
