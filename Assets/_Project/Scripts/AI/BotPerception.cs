using System.Collections.Generic;
using UnityEngine;

namespace Brawler
{
    /// <summary>What a bot knows about one other fighter.</summary>
    public struct BotSighting
    {
        public FighterCombat Fighter;
        public Vector3 Position;
        /// <summary>Horizontal.</summary>
        public float Distance;
        /// <summary>Positive = it stands higher.</summary>
        public float Height;
        /// <summary>Lying on the floor or getting up.</summary>
        public bool Downed;
        public bool KO;
        /// <summary>In somebody else's hands.</summary>
        public bool Taken;
        public ArenaEdge Edge;
    }

    /// <summary>The nearest way out of the arena, seen from one point.</summary>
    public struct ArenaEdge
    {
        /// <summary>Metres to the drop, or a large number when there is none near.</summary>
        public float Distance;
        /// <summary>Horizontal unit vector that leads out.</summary>
        public Vector3 Direction;
    }

    /// <summary>The eyes of the bots: opponents, items, floor, edges and hazards.</summary>
    public class BotPerception
    {
        public const float FarAway = 99f;
        const float EdgeRange = 4.2f, EdgeCacheSeconds = 0.25f;
        const float ThrowHeight = 0.65f; // above the hips: a thrown body clears lower obstacles

        class CachedEdge
        {
            public FighterCombat Fighter;
            public float Time;
            public ArenaEdge Edge;
        }

        static readonly List<CachedEdge> Cache = new List<CachedEdge>(); // shared, so five bots do not probe the same spot
        static readonly Vector3[] Around = BuildDirections(12);

        readonly FighterCombat self;

        public readonly BotSighting[] Others = new BotSighting[16];
        public int Count { get; private set; }
        public Vector3 Position { get; private set; }
        public ArenaEdge Edge { get; private set; }
        public GrabbableItem NearestItem { get; private set; }
        public float ItemDistance { get; private set; }

        public BotPerception(FighterCombat self) => this.self = self;

        public static Vector3 PositionOf(FighterCombat fighter) => fighter.Rig.Body(BoneId.Hips).position;

        public static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v;
        }

        /// <summary>Called when the bot thinks, about four times per second.</summary>
        public void Refresh()
        {
            Position = PositionOf(self);
            Edge = EdgeOf(self);
            Count = 0;
            for (int i = 0; i < FighterCombat.All.Count && Count < Others.Length; i++)
            {
                FighterCombat other = FighterCombat.All[i];
                if (other == self || other == null || other.Controller == null || other.Health == null) continue;
                Vector3 position = PositionOf(other);
                Vector3 to = position - Position;
                RagdollState state = other.Controller.State;
                Others[Count++] = new BotSighting
                {
                    Fighter = other,
                    Position = position,
                    Distance = Flat(to).magnitude,
                    Height = to.y + (state == RagdollState.KO ? 0.3f : 0f),
                    KO = other.Health.IsKO,
                    Downed = state == RagdollState.KO || state == RagdollState.GettingUp,
                    Taken = other.Grabs.IsCarried || HolderOf(other, self) != null,
                    Edge = EdgeOf(other)
                };
            }

            NearestItem = null;
            ItemDistance = FarAway;
            IReadOnlyList<GrabbableItem> items = GrabbableItem.All;
            for (int i = 0; i < items.Count; i++)
            {
                GrabbableItem item = items[i];
                if (item == null || !item.IsAvailable) continue;
                Vector3 to = item.GrabPoint - Position;
                if (Mathf.Abs(to.y) > 0.9f) continue; // on another level
                float distance = Flat(to).magnitude;
                if (distance >= ItemDistance || HazardRegistry.IsDangerous(item.GrabPoint, 0.8f)) continue;
                ItemDistance = distance;
                NearestItem = item;
            }
        }

        /// <summary>Index of a fighter in Others, or -1.</summary>
        public int IndexOf(FighterCombat fighter)
        {
            for (int i = 0; i < Count; i++)
                if (Others[i].Fighter == fighter) return i;
            return -1;
        }

        /// <summary>Who holds this fighter. Null = nobody but perhaps the ignored one.</summary>
        public static FighterCombat HolderOf(FighterCombat fighter, FighterCombat ignore = null)
        {
            for (int i = 0; i < FighterCombat.All.Count; i++)
            {
                FighterCombat other = FighterCombat.All[i];
                if (other != fighter && other != ignore && other.Grabs.HeldFighter == fighter) return other;
            }
            return null;
        }

        // ------------------------------------------------------------------ floor

        static int groundMask;
        static int GroundMask => groundMask != 0 ? groundMask : groundMask = LayerMask.GetMask(ToyShapes.GroundLayer);

        /// <summary>Floor close under a point at hips height.</summary>
        public static bool IsFloor(Vector3 point, float maxDrop = 0.95f) =>
            ArenaRuntime.Current == null || ArenaRuntime.Current.HasFloor(point, maxDrop);

        /// <summary>Whoever stands here is out.</summary>
        public static bool IsVoid(Vector3 point)
        {
            ArenaRuntime arena = ArenaRuntime.Current;
            if (arena == null || arena.Definition == null) return false;
            Bounds zone = arena.Definition.BlastZoneBounds;
            if (!zone.Contains(new Vector3(point.x, zone.center.y, point.z))) return true;
            return !arena.HasFloor(point, Mathf.Max(1f, point.y - zone.min.y));
        }

        public static bool IsWallBetween(Vector3 from, Vector3 direction, float distance) =>
            Physics.Raycast(from, direction, distance, GroundMask, QueryTriggerInteraction.Ignore);

        // ------------------------------------------------------------------ edges

        /// <summary>Nearest way out for a fighter. Cached for a moment.</summary>
        public static ArenaEdge EdgeOf(FighterCombat fighter)
        {
            CachedEdge entry = null;
            for (int i = Cache.Count - 1; i >= 0; i--)
            {
                if (Cache[i].Fighter == null) Cache.RemoveAt(i); // destroyed
                else if (Cache[i].Fighter == fighter) entry = Cache[i];
            }
            if (entry == null)
            {
                entry = new CachedEdge { Fighter = fighter, Time = float.NegativeInfinity };
                Cache.Add(entry);
            }
            if (Time.fixedTime - entry.Time >= EdgeCacheSeconds)
            {
                entry.Time = Time.fixedTime;
                Vector3 from = PositionOf(fighter);
                if (fighter.Controller.State == RagdollState.KO) from.y += 0.3f; // as if it stood
                entry.Edge = FindEdge(from);
            }
            return entry.Edge;
        }

        /// <summary>Distance to the drop in one direction, or FarAway. The point is at hips height.</summary>
        public static float DistanceToVoid(Vector3 from, Vector3 direction, float range = EdgeRange)
        {
            for (float d = 0.5f; d <= range; d += 0.6f)
            {
                if (!IsVoid(from + direction * d)) continue;
                if (IsWallBetween(from + Vector3.up * ThrowHeight, direction, d)) return FarAway;
                float near = d - 0.6f, far = d;
                for (int i = 0; i < 2; i++)
                {
                    float middle = (near + far) * 0.5f;
                    if (IsVoid(from + direction * middle)) far = middle;
                    else near = middle;
                }
                return Mathf.Max(0f, far);
            }
            return FarAway;
        }

        static ArenaEdge FindEdge(Vector3 from)
        {
            var best = new ArenaEdge { Distance = FarAway };
            Vector3 sum = Vector3.zero;
            for (int i = 0; i < Around.Length; i++)
            {
                float distance = DistanceToVoid(from, Around[i], Mathf.Min(EdgeRange, best.Distance + 0.6f));
                if (distance >= FarAway) continue;
                sum += Around[i] / (0.2f + distance * distance);
                if (distance >= best.Distance) continue;
                best.Distance = distance;
                best.Direction = Around[i];
            }
            // Smoother than the twelve probe directions, unless there are drops on opposite sides.
            if (best.Distance < FarAway && sum.sqrMagnitude > 0.01f && Vector3.Dot(sum.normalized, best.Direction) > 0.8f)
                best.Direction = sum.normalized;
            return best;
        }

        static Vector3[] BuildDirections(int count)
        {
            var directions = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                float angle = i * 2f * Mathf.PI / count;
                directions[i] = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
            }
            return directions;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() => Cache.Clear();
    }
}
