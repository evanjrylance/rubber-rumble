using UnityEngine;

namespace Brawler
{
    /// <summary>What an arena is made of, as plain numbers. ArenaDefinitionSO.CreateDefault holds the tuned values.</summary>
    [CreateAssetMenu(menuName = "Brawler/Arena Definition", fileName = "Arena")]
    public class ArenaDefinitionSO : ScriptableObject
    {
        public ArenaId ArenaId;
        public string DisplayName;
        [Tooltip("Name of the scene in the build settings.")]
        public string SceneName;
        [Tooltip("Points on the floor, at least five.")]
        public Vector3[] SpawnPoints = new Vector3[0];
        [Tooltip("Points on the floor where items appear, at least six.")]
        public Vector3[] ItemSpawnPoints = new Vector3[0];
        [Tooltip("Leaving this box eliminates a fighter.")]
        public Bounds BlastZoneBounds;
        [Tooltip("The camera keeps its view inside this box.")]
        public Bounds CameraBounds;
        public ItemId[] ItemSpawnTable = new ItemId[0];
        [Tooltip("Seconds of a round until the hazards get worse.")]
        public float EscalationSeconds = 45f;

        public static string SceneOf(ArenaId arena) => "Arena_" + arena;

        public static ArenaDefinitionSO CreateDefault(ArenaId arena)
        {
            var d = CreateInstance<ArenaDefinitionSO>();
            d.name = d.SceneName = SceneOf(arena);
            d.ArenaId = arena;
            switch (arena)
            {
                case ArenaId.Rooftop:
                    d.DisplayName = "Rooftop Rumble";
                    d.SpawnPoints = new[] { V(-3.9f, 0f, -3f), V(3.6f, 0f, -1.9f), V(4f, 0f, 2.8f), V(-3.7f, 0f, 1.3f), V(0f, 0f, 0.2f), V(0f, 0f, -3f) };
                    d.ItemSpawnPoints = new[] { V(-4.5f, 0f, -1.2f), V(-1.9f, 0f, 3.2f), V(1.8f, 0f, 3.4f), V(4.4f, 0f, 1f), V(2.3f, 0f, -3.3f), V(-1.9f, 0f, -3.6f), V(0f, 0f, -1.3f), V(-1.2f, 0f, 1.2f) };
                    d.BlastZoneBounds = Box(-8.5f, -2.7f, -7.5f, 8.5f, 9f, 7.5f);
                    d.CameraBounds = Box(-8f, -1f, -7f, 8f, 6f, 7f);
                    d.ItemSpawnTable = new[] { ItemId.TrashCan, ItemId.SteelPipe, ItemId.LawnChair, ItemId.BrickStack };
                    break;
                case ArenaId.OctagonRing:
                    d.DisplayName = "Octagon of Doom";
                    d.SpawnPoints = new Vector3[6];
                    for (int i = 0; i < 5; i++)
                    {
                        float angle = (i * 72f + 36f) * Mathf.Deg2Rad;
                        d.SpawnPoints[i] = V(Mathf.Sin(angle) * 2.7f, 0f, Mathf.Cos(angle) * 2.7f);
                    }
                    d.ItemSpawnPoints = new[] { V(0f, 0f, 1.5f), V(1.4f, 0f, -0.8f), V(-1.4f, 0f, -0.8f), V(3.4f, 0f, 0f), V(-3.4f, 0f, 0f), V(0f, 0f, -3.3f), V(0f, 0f, 3.4f) };
                    d.BlastZoneBounds = Box(-8f, -2.5f, -8f, 8f, 9f, 8f);
                    d.CameraBounds = Box(-7.5f, -1f, -7.5f, 7.5f, 6f, 7.5f);
                    d.ItemSpawnTable = new[] { ItemId.FoldingChair, ItemId.RingBell, ItemId.SpitBucket, ItemId.ChampionshipBelt };
                    break;
                default:
                    d.DisplayName = "Skyline Crane";
                    d.SpawnPoints = new[] { V(-1.6f, 0f, -1.8f), V(1.2f, 0f, -2f), V(-0.4f, 0f, 1f), V(-5f, 0.6f, 1.4f), V(4.9f, 0.9f, 1.4f), V(-5f, 0.6f, -1.3f) };
                    d.ItemSpawnPoints = new[] { V(-5.3f, 0.6f, 0.2f), V(-4.7f, 0.6f, 2.9f), V(5.2f, 0.9f, 2.9f), V(5f, 0.9f, 0.2f), V(0f, 0f, -0.4f), V(-1.9f, 0f, 0.8f), V(0.3f, 0f, -2.3f) };
                    d.BlastZoneBounds = Box(-9.5f, -3f, -7f, 9.5f, 9.5f, 7f);
                    d.CameraBounds = Box(-9f, -1f, -6.5f, 9f, 6.5f, 6.5f);
                    d.ItemSpawnTable = new[] { ItemId.Sledgehammer, ItemId.TrafficCone, ItemId.WoodPlank, ItemId.Toolbox };
                    break;
            }
            return d;
        }

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        static Bounds Box(float x0, float y0, float z0, float x1, float y1, float z1) =>
            new Bounds(new Vector3(x0 + x1, y0 + y1, z0 + z1) * 0.5f, new Vector3(x1 - x0, y1 - y0, z1 - z0));
    }
}
