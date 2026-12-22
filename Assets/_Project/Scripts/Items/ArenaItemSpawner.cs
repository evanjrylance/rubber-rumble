using UnityEngine;

namespace Brawler
{
    /// <summary>Drops items from the arena's table onto its item points and replaces them when they are gone.</summary>
    [DisallowMultipleComponent]
    public class ArenaItemSpawner : MonoBehaviour
    {
        const int MaxItems = 5, FirstItems = 3;
        const float MinDelay = 8f, MaxDelay = 14f;
        const float EscalatedDelay = 0.45f; // share of the delay that is left when the hazards are at their worst
        const float DropHeight = 1.6f;
        const float FreeRadius = 0.7f;      // nothing else may lie this close to the point

        ArenaRuntime arena;
        bool look;
        readonly GrabbableItem[] alive = new GrabbableItem[MaxItems];
        float next;
        int waiting; // first items still to come

        /// <summary>Adds the spawner to an arena. An arena without points or table gets none.</summary>
        public static ArenaItemSpawner Attach(ArenaRuntime arena) => Attach(arena, true);

        public static ArenaItemSpawner Attach(ArenaRuntime arena, bool look)
        {
            if (!arena.TryGetComponent(out ArenaItemSpawner spawner)) spawner = arena.gameObject.AddComponent<ArenaItemSpawner>();
            if (spawner.arena == null) arena.ArenaReset += spawner.Restart;
            spawner.arena = arena;
            spawner.look = look;
            spawner.Restart();
            return spawner;
        }

        void OnDestroy()
        {
            if (arena != null) arena.ArenaReset -= Restart;
            Clear();
        }

        /// <summary>Removes every item of the last round and starts over.</summary>
        public void Restart()
        {
            Clear();
            waiting = FirstItems;
            next = 1f;
        }

        void Clear()
        {
            for (int i = 0; i < alive.Length; i++)
            {
                if (alive[i] != null) Destroy(alive[i].gameObject);
                alive[i] = null;
            }
        }

        void Update()
        {
            if (arena == null || arena.Definition == null || arena.Definition.ItemSpawnTable.Length == 0 || arena.ItemSpawnPoints.Length == 0) return;
            next -= Time.deltaTime;
            if (next > 0f) return;

            int slot = 0;
            Bounds world = arena.Definition.BlastZoneBounds;
            for (int i = alive.Length - 1; i >= 0; i--)
            {
                if (alive[i] != null && !world.Contains(alive[i].GrabPoint)) Destroy(alive[i].gameObject); // fell off the arena
                if (alive[i] == null) slot = i;
            }
            bool room = alive[slot] == null;
            if (room && Drop(slot))
            {
                waiting = Mathf.Max(0, waiting - 1);
                next = waiting > 0 ? 0.4f : Random.Range(MinDelay, MaxDelay) * Mathf.Lerp(1f, EscalatedDelay, arena.Escalation);
            }
            else next = 1f;
        }

        /// <summary>Tries the points in order from a random one. False when all are taken, broken away or dangerous.</summary>
        bool Drop(int slot)
        {
            Vector3[] points = arena.ItemSpawnPoints;
            int start = Random.Range(0, points.Length);
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 point = points[(start + i) % points.Length];
                if (!arena.HasFloor(point) || HazardRegistry.IsDangerous(point, 1f) || !IsFree(point)) continue;
                ItemId[] table = arena.Definition.ItemSpawnTable;
                ItemId item = table[Random.Range(0, table.Length)];
                Quaternion turn = Quaternion.Euler(Random.Range(-12f, 12f), Random.Range(0f, 360f), Random.Range(-12f, 12f));
                alive[slot] = ItemFactory.Spawn(item, point + Vector3.up * DropHeight, turn, look);
                return true;
            }
            return false;
        }

        static bool IsFree(Vector3 point)
        {
            for (int i = 0; i < GrabbableItem.All.Count; i++)
                if ((GrabbableItem.All[i].GrabPoint - point).sqrMagnitude < FreeRadius * FreeRadius) return false;
            for (int i = 0; i < FighterCombat.All.Count; i++)
                if ((FighterCombat.All[i].Rig.Body(BoneId.Hips).position - point).sqrMagnitude < FreeRadius * FreeRadius) return false;
            return true;
        }
    }
}
