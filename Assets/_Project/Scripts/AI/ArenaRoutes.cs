using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// Ways between decks that a straight walk cannot reach. Only the crane arena has them: ramps and planks first,
    /// a running jump over the gap when they are gone.
    /// </summary>
    public static class ArenaRoutes
    {
        const float Inset = 0.45f; // entry and exit points lie this far on the solid deck
        const float DeckMargin = 0.3f;

        static readonly Board[][] Bridges = { ArenaPlan.CraneRamps, ArenaPlan.CranePlanks };

        /// <summary>
        /// The next point to walk to. False = walk straight. Points are at floor height. Jump = nothing left to walk on.
        /// </summary>
        public static bool TryNext(Vector3 from, Vector3 to, out Vector3 next, out bool jump)
        {
            next = to;
            jump = false;
            ArenaRuntime arena = ArenaRuntime.Current;
            if (arena == null || arena.Definition == null || arena.Definition.ArenaId != ArenaId.SkylineCrane) return false;

            int here = DeckOf(from), there = DeckOf(to);
            if (here < 0)
            {
                // On a bridge: go on to whichever end is nearer to the goal.
                return OnBridge(from, to, out next);
            }
            if (there < 0 || there == here) return false;

            // Straight to the other deck, or by way of the third one.
            float direct = Best(here, there, from, out Vector3 near, out Vector3 far);
            int middle = 3 - here - there;
            float detour = Best(here, middle, from, out Vector3 nearDetour, out Vector3 farDetour);
            if (detour < 90f && Best(middle, there, farDetour, out _, out _) is float rest && rest < 90f && detour + rest < direct)
            {
                near = nearDetour;
                far = farDetour;
                direct = detour;
            }
            if (direct < 90f)
            {
                Vector3 gap = from - near;
                gap.y = 0f;
                next = gap.sqrMagnitude < 0.05f || IsLinedUp(from, near, far) ? far : near;
                return true;
            }

            // No bridge left: run and jump toward the closest point of the other deck.
            Slab deck = ArenaPlan.CraneDecks[there];
            next = Clamp(from, deck, Inset);
            jump = true;
            return true;
        }

        /// <summary>Index of the deck under a point, or -1 on a bridge or in the air.</summary>
        static int DeckOf(Vector3 point)
        {
            for (int i = 0; i < ArenaPlan.CraneDecks.Length; i++)
            {
                Slab deck = ArenaPlan.CraneDecks[i];
                if (Mathf.Abs(point.x - deck.Center.x) <= deck.Size.x * 0.5f && Mathf.Abs(point.z - deck.Center.z) <= deck.Size.z * 0.5f) return i;
            }
            return -1;
        }

        static Vector3 Clamp(Vector3 point, in Slab deck, float inset)
        {
            float x = deck.Size.x * 0.5f - inset, z = deck.Size.z * 0.5f - inset;
            return new Vector3(Mathf.Clamp(point.x, deck.Center.x - x, deck.Center.x + x), deck.Center.y + deck.Size.y * 0.5f,
                Mathf.Clamp(point.z, deck.Center.z - z, deck.Center.z + z));
        }

        /// <summary>Shortest way over a bridge that still stands. 99 = none.</summary>
        static float Best(int here, int there, Vector3 from, out Vector3 near, out Vector3 far)
        {
            float best = 99f;
            near = far = from;
            // The long plank walk at the back joins the two scaffolds.
            if (here != 0 && there != 0)
            {
                Board[] planks = ArenaPlan.CranePlanks;
                Vector3 west = planks[2].A, east = planks[planks.Length - 1].B;
                for (int i = 2; i < planks.Length; i++)
                    if (!Stands(planks[i])) return best;
                near = here == 1 ? west + Vector3.left * Inset : east + Vector3.right * Inset;
                far = here == 1 ? east + Vector3.right * Inset : west + Vector3.left * Inset;
                return Flat(near - from) + Flat(far - near);
            }
            for (int k = 0; k < Bridges.Length; k++)
                for (int i = 0; i < Mathf.Min(2, Bridges[k].Length); i++)
                {
                    Board board = Bridges[k][i];
                    Vector3 along = (board.B - board.A).normalized * Inset;
                    along.y = 0f;
                    Vector3 a = board.A - along, b = board.B + along;
                    int first = DeckOf(a), second = DeckOf(b);
                    if (!((first == here && second == there) || (first == there && second == here)) || !Stands(board)) continue;
                    Vector3 entry = first == here ? a : b, exit = first == here ? b : a;
                    float length = Flat(entry - from) + Flat(exit - entry);
                    if (length >= best) continue;
                    best = length;
                    near = entry;
                    far = exit;
                }
            return best;
        }

        static bool OnBridge(Vector3 from, Vector3 to, out Vector3 next)
        {
            next = to;
            for (int k = 0; k < Bridges.Length; k++)
                for (int i = 0; i < Bridges[k].Length; i++)
                {
                    Board board = Bridges[k][i];
                    Vector3 axis = board.B - board.A;
                    axis.y = 0f;
                    float length = axis.magnitude;
                    axis /= length;
                    Vector3 local = from - board.A;
                    float along = Vector3.Dot(local, axis);
                    float side = Mathf.Abs(Vector3.Dot(local, Vector3.Cross(Vector3.up, axis)));
                    if (along < -DeckMargin || along > length + DeckMargin || side > board.Width) continue;
                    bool toB = Vector3.Dot(to - from, axis) > 0f;
                    next = toB ? board.B + axis * Inset : board.A - axis * Inset;
                    return true;
                }
            return false;
        }

        /// <summary>On a ramp or plank, where an edge is always close.</summary>
        public static bool IsOnBridge(Vector3 point)
        {
            ArenaRuntime arena = ArenaRuntime.Current;
            return arena != null && arena.Definition != null && arena.Definition.ArenaId == ArenaId.SkylineCrane
                && DeckOf(point) < 0 && OnBridge(point, point, out _);
        }

        static bool IsLinedUp(Vector3 from, Vector3 near, Vector3 far)
        {
            Vector3 axis = far - near, local = from - near;
            axis.y = local.y = 0f;
            float along = Vector3.Dot(local, axis.normalized);
            return along > -0.1f && (local - axis.normalized * along).magnitude < 0.2f;
        }

        static bool Stands(in Board board) => ArenaRuntime.Current.HasFloor((board.A + board.B) * 0.5f + Vector3.up * 0.2f, 0.6f);

        static float Flat(Vector3 v)
        {
            v.y = 0f;
            return v.magnitude;
        }
    }
}
