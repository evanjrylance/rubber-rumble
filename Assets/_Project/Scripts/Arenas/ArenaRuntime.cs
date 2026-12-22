using System;
using System.Collections.Generic;
using UnityEngine;

namespace Brawler
{
    /// <summary>What the arena remembers about one fighter: its speed during the last steps, so impacts can be judged after the fact.</summary>
    public sealed class FighterTrack
    {
        const int Memory = 4;

        readonly Vector3[] velocities = new Vector3[Memory];
        int newest;

        public FighterCombat Fighter { get; internal set; }
        public Vector3 Hips { get; private set; }
        public Vector3 Chest { get; private set; }
        /// <summary>Of the centre of mass.</summary>
        public Vector3 Velocity { get; private set; }

        internal void Sample()
        {
            RagdollRig rig = Fighter.Rig;
            Vector3 hips = rig.Body(BoneId.Hips).position;
            bool teleported = (hips - Hips).sqrMagnitude > 1f;
            Hips = hips;
            Chest = rig.Body(BoneId.Chest).worldCenterOfMass;
            Velocity = rig.CenterOfMassVelocity;
            newest = (newest + 1) % Memory;
            velocities[newest] = Velocity;
            if (!teleported) return;
            for (int i = 0; i < Memory; i++) velocities[i] = Velocity;
        }

        /// <summary>Highest speed in this direction during the last few steps.</summary>
        public float RecentSpeed(Vector3 direction)
        {
            float best = 0f;
            for (int i = 0; i < Memory; i++) best = Mathf.Max(best, Vector3.Dot(velocities[i], direction));
            return best;
        }

        /// <summary>True in the moment something stops the fighter that was moving this way at least this fast.</summary>
        public bool WasStopped(Vector3 direction, float minSpeed, out float speed)
        {
            speed = RecentSpeed(direction);
            return speed >= minSpeed && Vector3.Dot(Velocity, direction) < 0.55f * speed;
        }
    }

    /// <summary>The arena that is being played: its data, its clock, and what everybody may ask about its floor.</summary>
    [DefaultExecutionOrder(-50)] // samples the fighters before any hazard looks at them
    [DisallowMultipleComponent]
    public class ArenaRuntime : MonoBehaviour
    {
        /// <summary>More fighters than this are not tracked by hazards.</summary>
        public const int MaxFighters = 16;

        /// <summary>Null while no arena is loaded.</summary>
        public static ArenaRuntime Current { get; private set; }

        readonly List<FighterTrack> tracks = new List<FighterTrack>(MaxFighters);
        readonly List<Vector3> safeSpots = new List<Vector3>(128);
        int groundMask;

        public ArenaDefinitionSO Definition { get; internal set; }
        /// <summary>Points on the floor where items may appear.</summary>
        public Vector3[] ItemSpawnPoints { get; internal set; } = new Vector3[0];
        /// <summary>0 at round start, 1 when hazards are at their worst. The arena's hazards read this.</summary>
        public float Escalation { get; private set; }
        /// <summary>Set by the match for sudden death: hazards run at full strength.</summary>
        public bool SuddenDeath { get; set; }
        /// <summary>Off = no new hazards and no escalation, for example during a countdown.</summary>
        public bool ClockRunning { get; set; } = true;
        /// <summary>How hard the hazards hit and how often they come, 0..1. The last quarter is kept for sudden death.</summary>
        public float Intensity => SuddenDeath ? 1f : 0.75f * Escalation;
        /// <summary>Current wind in m/s, zero without a gust. For streaks, flags and paper.</summary>
        public Vector3 Wind { get; internal set; }

        /// <summary>Fighters as the hazards see them. A slot keeps its index while its fighter lives.</summary>
        internal IReadOnlyList<FighterTrack> Tracks => tracks;

        /// <summary>Raised by ResetArena, so hazards, barriers and item spawners go back to their start state.</summary>
        public event Action ArenaReset;

        int GroundMask => groundMask != 0 ? groundMask : groundMask = LayerMask.GetMask(ToyShapes.GroundLayer);

        void Awake() => Current = this;

        void OnDestroy()
        {
            if (Current == this) Current = null;
        }

        void FixedUpdate()
        {
            if (ClockRunning && Definition != null)
                Escalation = Mathf.Min(1f, Escalation + Time.fixedDeltaTime / Mathf.Max(1f, Definition.EscalationSeconds));

            for (int i = 0; i < FighterCombat.All.Count; i++) Track(FighterCombat.All[i]);
            for (int i = 0; i < tracks.Count; i++)
            {
                if (tracks[i].Fighter == null || !tracks[i].Fighter.isActiveAndEnabled) tracks[i].Fighter = null;
                else tracks[i].Sample();
            }
        }

        void Track(FighterCombat fighter)
        {
            int free = -1;
            for (int i = 0; i < tracks.Count; i++)
            {
                if (ReferenceEquals(tracks[i].Fighter, fighter)) return;
                if (tracks[i].Fighter is null) free = i;
            }
            if (free >= 0) tracks[free].Fighter = fighter;
            else if (tracks.Count < MaxFighters) tracks.Add(new FighterTrack { Fighter = fighter });
        }

        /// <summary>Everything as at the start of a round: broken parts are whole again, the clock is at zero.</summary>
        public void ResetArena()
        {
            Escalation = 0f;
            SuddenDeath = false;
            Wind = Vector3.zero;
            ArenaReset?.Invoke();
        }

        /// <summary>Solid floor under this point within a normal fall height. Bots use it to stay off edges.</summary>
        public bool HasFloor(Vector3 point, float maxDrop = 1.2f) =>
            Physics.Raycast(point + Vector3.up * 0.3f, Vector3.down, maxDrop + 0.3f, GroundMask, QueryTriggerInteraction.Ignore);

        // ------------------------------------------------------------------ safe places

        /// <summary>The nearest place with floor all around it and no hazard in the next moments. The point itself if it is fine.</summary>
        public Vector3 SafestPointNear(Vector3 point)
        {
            const float lookAhead = 1.5f;
            if (IsRoomy(point, false) && !HazardRegistry.IsDangerous(point, lookAhead)) return point;

            Vector3 best = Definition != null ? Definition.BlastZoneBounds.center : Vector3.zero;
            best.y = 0f;
            float bestScore = float.MaxValue;
            for (int i = 0; i < safeSpots.Count; i++)
            {
                Vector3 to = safeSpots[i] - point;
                to.y *= 2f; // rather on the same level
                float score = to.sqrMagnitude;
                if (score >= bestScore || HazardRegistry.IsDangerous(safeSpots[i], lookAhead) || !HasFloor(safeSpots[i])) continue;
                bestScore = score;
                best = safeSpots[i];
            }
            return best;
        }

        /// <summary>Remembers all roomy places of the undamaged arena. ArenaBuilder calls it once when everything stands.</summary>
        internal void FindSafeSpots()
        {
            const float step = 0.8f, highest = 0.95f; // only decks, not the tops of units
            safeSpots.Clear();
            Bounds zone = Definition.BlastZoneBounds;
            for (float x = zone.min.x; x <= zone.max.x; x += step)
                for (float z = zone.min.z; z <= zone.max.z; z += step)
                {
                    if (!Physics.Raycast(new Vector3(x, 4f, z), Vector3.down, out RaycastHit hit, 5f, GroundMask, QueryTriggerInteraction.Ignore)
                        || hit.point.y > highest || hit.normal.y < 0.98f || !IsRoomy(hit.point, true)) continue;
                    safeSpots.Add(hit.point);
                }
        }

        /// <summary>Floor on all sides, and optionally no wall nearby.</summary>
        bool IsRoomy(Vector3 point, bool clear)
        {
            const float margin = 0.55f;
            return HasFloor(point) && HasFloor(point + Vector3.right * margin, 0.4f) && HasFloor(point + Vector3.left * margin, 0.4f)
                && HasFloor(point + Vector3.forward * margin, 0.4f) && HasFloor(point + Vector3.back * margin, 0.4f)
                && (!clear || !Physics.CheckSphere(point + Vector3.up * 0.6f, 0.4f, GroundMask, QueryTriggerInteraction.Ignore));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() => Current = null;
    }
}
