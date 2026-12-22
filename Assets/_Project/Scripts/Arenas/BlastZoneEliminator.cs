using System.Collections.Generic;
using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// Watches the edge of the world. Raises GameEvents.FighterEliminated once when a fighter's hips leave the blast
    /// zone (or a limb is far outside, or it is stuck below the arena) and remembers who hit, threw or shoved whom, so that a ring-out has a winner. Loose items out there vanish.
    /// </summary>
    [DisallowMultipleComponent]
    public class BlastZoneEliminator : MonoBehaviour
    {
        /// <summary>A push counts for this long (s).</summary>
        public const float CreditSeconds = 5f;
        /// <summary>A hazard that catches a credited victim keeps the credit alive at least this long (s).</summary>
        const float HazardCreditSeconds = 3f;

        const float LimbSlack = 3f;     // a limb this far outside means the body is lost (m)
        const float SunkDepth = 2.5f, SunkSeconds = 3f; // below every floor for this long

        class Entry
        {
            public FighterCombat Victim, Attacker;
            public float Until, Sunk;
            public bool Out;
        }

        /// <summary>Null while no arena is loaded.</summary>
        public static BlastZoneEliminator Current { get; private set; }

        readonly List<Entry> entries = new List<Entry>(ArenaRuntime.MaxFighters);
        ArenaRuntime arena;

        public static BlastZoneEliminator Attach(ArenaRuntime arena)
        {
            var eliminator = arena.gameObject.AddComponent<BlastZoneEliminator>();
            eliminator.arena = arena;
            arena.ArenaReset += eliminator.ForgetAttackers;
            return eliminator;
        }

        void OnEnable()
        {
            Current = this;
            CombatEvents.OnStrikeHit += Struck;
            CombatEvents.OnThrow += Thrown;
            GameEvents.OnItemHit += ItemStruck;
        }

        void OnDisable()
        {
            if (Current == this) Current = null;
            CombatEvents.OnStrikeHit -= Struck;
            CombatEvents.OnThrow -= Thrown;
            GameEvents.OnItemHit -= ItemStruck;
        }

        // A shove is a throw without a lift, so it arrives through OnThrow as well.
        void Struck(HitInfo hit) => Credit(hit.Target, hit.Attacker);
        void Thrown(ThrowInfo info) => Credit(info.Target, info.Thrower);
        void ItemStruck(ItemHit hit) => Credit(hit.Target, hit.Attacker);

        void Credit(FighterCombat victim, FighterCombat attacker)
        {
            if (victim == null || attacker == null || victim == attacker) return;
            Entry entry = EntryOf(victim, true);
            entry.Attacker = attacker;
            entry.Until = Time.fixedTime + CreditSeconds;
        }

        /// <summary>Hazards report whom they caught. Whoever pushed the victim there keeps the credit a little longer.</summary>
        internal static void HazardHit(FighterCombat victim)
        {
            Entry entry = Current != null ? Current.EntryOf(victim, false) : null;
            if (entry != null && Time.fixedTime <= entry.Until) entry.Until = Mathf.Max(entry.Until, Time.fixedTime + HazardCreditSeconds);
        }

        /// <summary>Who hit, threw or shoved this fighter within the last seconds. Null = own fault.</summary>
        public FighterCombat LastAttackerOf(FighterCombat fighter)
        {
            Entry entry = EntryOf(fighter, false);
            return entry != null && Time.fixedTime <= entry.Until && entry.Attacker != null ? entry.Attacker : null;
        }

        /// <summary>Out of the arena and not revived yet.</summary>
        public bool IsOut(FighterCombat fighter)
        {
            Entry entry = EntryOf(fighter, false);
            return entry != null && entry.Out;
        }

        /// <summary>The match calls this after it put the fighter back into the arena.</summary>
        public void Revive(FighterCombat fighter)
        {
            Entry entry = EntryOf(fighter, false);
            if (entry == null) return;
            entry.Out = false;
            entry.Attacker = null;
        }

        void ForgetAttackers()
        {
            for (int i = 0; i < entries.Count; i++) entries[i].Attacker = null;
        }

        Entry EntryOf(FighterCombat fighter, bool create)
        {
            Entry free = null;
            for (int i = 0; i < entries.Count; i++)
            {
                if (ReferenceEquals(entries[i].Victim, fighter)) return entries[i];
                if (entries[i].Victim == null) free = entries[i]; // destroyed
            }
            if (!create) return null;
            if (free == null) entries.Add(free = new Entry());
            free.Victim = fighter;
            free.Attacker = null;
            free.Out = false;
            return free;
        }

        void FixedUpdate()
        {
            Bounds zone = arena.Definition.BlastZoneBounds;
            float lowestFloor = float.PositiveInfinity;
            Vector3[] spawns = arena.Definition.SpawnPoints;
            for (int i = 0; i < spawns.Length; i++) lowestFloor = Mathf.Min(lowestFloor, spawns[i].y);
            if (spawns.Length == 0) lowestFloor = float.NegativeInfinity;
            for (int i = FighterCombat.All.Count - 1; i >= 0; i--)
            {
                FighterCombat fighter = FighterCombat.All[i];
                Vector3 hips = fighter.Rig.Body(BoneId.Hips).position;
                Entry entry = EntryOf(fighter, true);
                if (entry.Out) continue;
                entry.Sunk = hips.y < lowestFloor - SunkDepth ? entry.Sunk + Time.fixedDeltaTime : 0f;
                if (zone.Contains(hips) && entry.Sunk < SunkSeconds && !LostLimb(fighter.Rig, zone)) continue;
                entry.Sunk = 0f;
                entry.Out = true;
                GameEvents.FighterEliminated(fighter, LastAttackerOf(fighter), hips);
                // The listener may have removed fighters from the list.
                i = Mathf.Min(i, FighterCombat.All.Count);
            }

            for (int i = GrabbableItem.All.Count - 1; i >= 0; i--)
            {
                GrabbableItem item = GrabbableItem.All[i];
                if (item.Holder == null && item.Body != null && !zone.Contains(item.Body.position)) Destroy(item.gameObject);
            }
        }

        static bool LostLimb(RagdollRig rig, Bounds zone)
        {
            zone.Expand(2f * LimbSlack);
            Rigidbody[] bodies = rig.Bodies;
            for (int i = 0; i < bodies.Length; i++)
                if (!zone.Contains(bodies[i].position)) return true; // also true for NaN
            return false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() => Current = null;
    }
}
