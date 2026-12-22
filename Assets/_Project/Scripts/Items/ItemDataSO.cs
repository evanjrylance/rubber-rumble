using System;
using UnityEngine;

namespace Brawler
{
    public enum ItemSwingStyle { Sideways, Overhead, Bash }

    /// <summary>How hands hold it. Shaft: both on one stick. Sides: one hand left, one right. Hang: dangles from the hand.</summary>
    public enum ItemGrip { Shaft, Sides, Hang }

    public enum ItemQuirk { None, Lid, Scatter, Ring, Splash, Whip, Squash, Hat, Snap, Burst }

    /// <summary>One solid part. Capsule: Size.x = radius, Size.y = total height along Y. Box: full size.</summary>
    [Serializable]
    public struct ItemSolid
    {
        public bool Capsule;
        public Vector3 Center, Size;
    }

    /// <summary>A loose bit that flies off when the item breaks.</summary>
    [Serializable]
    public struct ItemPiece
    {
        [Tooltip("Model under Resources/Models/Items.")]
        public string Model;
        public Vector3 Position, Size;
        public float Mass;
    }

    /// <summary>
    /// Every number of one item. CreateDefault holds the tuned values. Item space: origin in the middle, sizes in metres.
    /// </summary>
    [CreateAssetMenu(menuName = "Brawler/Item", fileName = "Item")]
    public class ItemDataSO : ScriptableObject
    {
        public ItemId Item;
        public string DisplayName;
        [Min(0.1f)] public float Mass = 3f;
        public ItemSolid[] Solids = new ItemSolid[0];

        [Header("Holding")]
        public ItemGrip Grip;
        [Tooltip("Shaft and Hang: the first hand takes the first one. Sides: right hand, left hand.")]
        public Pose[] Handles = new Pose[2];
        [Tooltip("Item direction that points away from the hands and leads an overhead swing.")]
        public Vector3 Tip = Vector3.up;
        [Tooltip("Item direction that hits first.")]
        public Vector3 Face = Vector3.forward;
        [Tooltip("Walking speed while carrying it.")]
        [Range(0.3f, 1f)] public float MoveScale = 0.9f;

        [Header("Swinging")]
        [Tooltip("What a jab press does. The overhand press is always a big overhead swing.")]
        public ItemSwingStyle Style;
        [Tooltip("Seconds before a quick swing starts moving forward.")]
        [Min(0.03f)] public float WindUp = 0.12f;
        [Tooltip("Speed of the far end in a quick swing (m/s).")]
        [Min(1f)] public float SwingSpeed = 11f;
        [Min(0f)] public float Recovery = 0.18f;
        [Tooltip("1 = even speed. Higher = starts slowly and snaps at the end, like a whip.")]
        [Range(1f, 3f)] public float Snap = 1.3f;
        [Tooltip("Fighter's middle to the target's middle, covered without stepping in (m).")]
        [Min(0.3f)] public float Reach = 0.9f;

        [Header("Hitting")]
        [Tooltip("Damage of a quick swing on a normal body part.")]
        [Min(0f)] public float BaseDamage = 10f;
        [Tooltip("Damage multiplier of the big overhead swing.")]
        [Min(1f)] public float HeavyScale = 1.6f;
        [Min(1f)] public float MaxDamage = 38f;
        [Min(0f)] public float KnockbackMultiplier = 1f;
        [Tooltip("Hits it survives.")]
        [Min(1)] public int DurabilityHits = 6;
        [Tooltip("How flat it squashes for a moment when it hits.")]
        [Range(0f, 0.6f)] public float Squash = 0.15f;
        [Min(0f)] public float SoftenSeconds = 0.3f;

        [Header("Throwing")]
        [Min(1f)] public float ThrowSpeed = 9f;
        [Tooltip("Tumbling in the air (rad/s).")]
        public float ThrowSpin = 9f;
        [Min(0f)] public float ThrowDamageScale = 1f;
        [Tooltip("Durability used up by a thrown hit.")]
        [Min(1)] public int ThrowWear = 1;

        [Header("Quirk")]
        public ItemQuirk Quirk;
        public ItemPiece[] Pieces = new ItemPiece[0];

        /// <summary>Extra effect when it breaks, after the pieces were made: item and position.</summary>
        public event Action<GrabbableItem, Vector3> Broke;

        internal void RaiseBroke(GrabbableItem item, Vector3 point) => Broke?.Invoke(item, point);

        static readonly ItemDataSO[] Defaults = new ItemDataSO[Enum.GetValues(typeof(ItemId)).Length];

        /// <summary>The shared tuned data of one item.</summary>
        public static ItemDataSO Get(ItemId item)
        {
            int index = (int)item;
            if (Defaults[index] == null) Defaults[index] = CreateDefault(item);
            return Defaults[index];
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() => Array.Clear(Defaults, 0, Defaults.Length);

        /// <summary>The tuned numbers.</summary>
        public static ItemDataSO CreateDefault(ItemId item)
        {
            var d = CreateInstance<ItemDataSO>();
            d.name = item.ToString();
            d.Item = item;
            switch (item)
            {
                case ItemId.TrashCan:
                    d.Basics("Trash Can", 4.5f, 6, ItemQuirk.Lid, 0.8f);
                    d.Solids = new[] { Box(0f, 0f, 0f, 0.34f, 0.44f, 0.34f) };
                    d.Hold(ItemGrip.Sides, V(0.19f, 0.04f, 0f), V(-0.19f, 0.04f, 0f));
                    d.Swing(ItemSwingStyle.Bash, 0.15f, 5f, 0.22f, 1f, 0.72f);
                    d.Hit(10f, 1.7f, 1.35f, 0.25f, 0.35f);
                    d.Throw(7.5f, 6f, 1f, 1);
                    d.Pieces = new[] { Piece("TrashLid", 0f, 0.2f, 0f, 0.38f, 0.07f, 0.38f, 0.6f), Piece("SteelChunk", 0.1f, 0f, 0f, 0.16f, 0.12f, 0.1f, 0.5f), Piece("SteelChunk", -0.1f, -0.1f, 0f, 0.16f, 0.12f, 0.1f, 0.5f) };
                    break;
                case ItemId.SteelPipe:
                    d.Basics("Steel Pipe", 2.4f, 10, ItemQuirk.None, 0.95f);
                    d.Solids = new[] { Capsule(0f, 0f, 0f, 0.038f, 0.86f), Box(0f, 0.37f, 0.05f, 0.1f, 0.12f, 0.16f) };
                    d.Hold(ItemGrip.Shaft, V(0f, -0.34f, 0f), V(0f, -0.14f, 0f));
                    d.Swing(ItemSwingStyle.Sideways, 0.09f, 14f, 0.15f, 1.2f, 1.05f);
                    d.Hit(10f, 1.6f, 0.9f, 0f, 0.3f);
                    d.Throw(11f, 14f, 1f, 1);
                    d.Pieces = new[] { Piece("SteelChunk", 0f, 0.3f, 0f, 0.16f, 0.12f, 0.1f, 0.5f), Piece("SteelChunk", 0f, -0.2f, 0f, 0.16f, 0.12f, 0.1f, 0.5f) };
                    break;
                case ItemId.LawnChair:
                    d.Basics("Lawn Chair", 1.8f, 2, ItemQuirk.None, 0.95f);
                    d.Solids = new[] { Box(0f, 0.14f, -0.15f, 0.4f, 0.34f, 0.05f), Box(0f, -0.05f, 0f, 0.4f, 0.05f, 0.34f), Box(0f, -0.17f, 0f, 0.38f, 0.2f, 0.3f) };
                    d.Hold(ItemGrip.Sides, V(0.18f, -0.2f, 0.02f), V(-0.18f, -0.2f, 0.02f));
                    d.Swing(ItemSwingStyle.Overhead, 0.13f, 9f, 0.18f, 1.3f, 0.8f);
                    d.Hit(9f, 1.6f, 0.9f, 0.3f, 0.3f);
                    d.Throw(10f, 10f, 1f, 1);
                    d.Pieces = new[] { Piece("ChairSeat", 0f, -0.05f, 0f, 0.36f, 0.05f, 0.3f, 0.4f), Piece("ChairSeat", 0f, 0.15f, -0.15f, 0.36f, 0.05f, 0.3f, 0.4f), Piece("ChairLeg", 0.16f, -0.15f, 0f, 0.05f, 0.3f, 0.05f, 0.25f), Piece("ChairLeg", -0.16f, -0.15f, 0f, 0.05f, 0.3f, 0.05f, 0.25f) };
                    break;
                case ItemId.BrickStack:
                    d.Basics("Brick Stack", 8f, 3, ItemQuirk.Scatter, 0.65f);
                    d.Solids = new[] { Box(0f, 0f, 0f, 0.32f, 0.26f, 0.24f) };
                    d.Hold(ItemGrip.Sides, V(0.18f, -0.03f, 0f), V(-0.18f, -0.03f, 0f));
                    d.Swing(ItemSwingStyle.Bash, 0.2f, 4.5f, 0.3f, 1f, 0.66f);
                    d.Hit(13f, 1.7f, 1.3f, 0.05f, 0.35f);
                    d.Throw(8f, 4f, 1.35f, 3);
                    d.Pieces = new[]
                    {
                        Piece("Brick", -0.08f, -0.08f, 0f, 0.15f, 0.08f, 0.22f, 0.8f), Piece("Brick", 0.08f, -0.08f, 0f, 0.15f, 0.08f, 0.22f, 0.8f),
                        Piece("Brick", -0.08f, 0f, 0f, 0.15f, 0.08f, 0.22f, 0.8f), Piece("Brick", 0.08f, 0f, 0f, 0.15f, 0.08f, 0.22f, 0.8f), Piece("Brick", 0f, 0.09f, 0f, 0.15f, 0.08f, 0.22f, 0.8f)
                    };
                    break;
                case ItemId.FoldingChair:
                    d.Basics("Folding Chair", 3.5f, 6, ItemQuirk.None, 0.9f);
                    d.Solids = new[] { Box(0f, 0f, 0f, 0.4f, 0.66f, 0.09f) };
                    d.Hold(ItemGrip.Sides, V(0.17f, -0.25f, 0f), V(-0.17f, -0.25f, 0f));
                    d.Swing(ItemSwingStyle.Overhead, 0.15f, 10f, 0.22f, 1.4f, 0.88f);
                    d.Hit(13f, 1.8f, 1.2f, 0.15f, 0.4f);
                    d.Throw(9.5f, 9f, 1f, 1);
                    d.Pieces = new[] { Piece("ChairSeat", 0f, 0.05f, 0f, 0.36f, 0.05f, 0.3f, 0.6f), Piece("SteelChunk", 0f, 0.25f, 0f, 0.16f, 0.12f, 0.1f, 0.5f), Piece("SteelChunk", 0f, -0.2f, 0f, 0.16f, 0.12f, 0.1f, 0.5f) };
                    break;
                case ItemId.RingBell:
                    d.Basics("Ring Bell", 6f, 8, ItemQuirk.Ring, 0.75f);
                    d.Solids = new[] { Box(0f, -0.12f, 0f, 0.32f, 0.07f, 0.28f), Box(0f, 0.03f, 0f, 0.28f, 0.22f, 0.24f) };
                    d.Hold(ItemGrip.Sides, V(0.17f, -0.12f, 0f), V(-0.17f, -0.12f, 0f));
                    d.Swing(ItemSwingStyle.Bash, 0.18f, 5f, 0.26f, 1f, 0.68f);
                    d.Hit(11f, 1.7f, 1.6f, 0.2f, 0.6f);
                    d.Throw(8f, 5f, 1.1f, 1);
                    d.Pieces = new[] { Piece("BellDome", 0f, 0.05f, 0f, 0.26f, 0.18f, 0.26f, 0.8f), Piece("WoodChunk", 0f, -0.1f, 0f, 0.2f, 0.07f, 0.1f, 0.5f) };
                    break;
                case ItemId.SpitBucket:
                    d.Basics("Spit Bucket", 2.6f, 5, ItemQuirk.Splash, 0.85f);
                    d.Solids = new[] { Box(0f, -0.03f, 0f, 0.27f, 0.28f, 0.27f) };
                    d.Hold(ItemGrip.Hang, V(0.04f, 0.2f, 0f), V(-0.09f, 0.2f, 0f));
                    d.Tip = Vector3.down;
                    d.Swing(ItemSwingStyle.Sideways, 0.13f, 9f, 0.2f, 1.2f, 0.75f);
                    d.Hit(8f, 1.6f, 1f, 0.2f, 0.3f);
                    d.Throw(9f, 7f, 0.9f, 1);
                    d.Pieces = new[] { Piece("BucketChunk", 0.08f, 0f, 0f, 0.14f, 0.2f, 0.06f, 0.4f), Piece("BucketChunk", -0.08f, 0f, 0f, 0.14f, 0.2f, 0.06f, 0.4f), Piece("BucketChunk", 0f, 0f, 0.08f, 0.14f, 0.2f, 0.06f, 0.4f) };
                    break;
                case ItemId.ChampionshipBelt:
                    d.Basics("Championship Belt", 1.3f, 12, ItemQuirk.Whip, 1f);
                    d.Solids = new[] { Box(0f, 0f, 0f, 0.13f, 1f, 0.05f), Box(0f, 0.12f, 0.01f, 0.26f, 0.24f, 0.06f) };
                    d.Hold(ItemGrip.Shaft, V(0f, -0.42f, 0f), V(0f, -0.24f, 0f));
                    d.Swing(ItemSwingStyle.Sideways, 0.1f, 17f, 0.12f, 2.1f, 1.2f);
                    d.Hit(7f, 1.6f, 0.65f, 0.2f, 0.2f);
                    d.Throw(11f, 16f, 0.9f, 1);
                    d.Pieces = new[] { Piece("BeltPlate", 0f, 0.12f, 0f, 0.24f, 0.24f, 0.05f, 0.5f), Piece("LeatherChunk", 0f, -0.25f, 0f, 0.12f, 0.24f, 0.05f, 0.3f) };
                    break;
                case ItemId.Sledgehammer:
                    d.Basics("Rubber Sledgehammer", 5.5f, 9, ItemQuirk.Squash, 0.7f);
                    d.Solids = new[] { Capsule(0f, -0.08f, 0f, 0.035f, 0.76f), Box(0f, 0.3f, 0f, 0.22f, 0.22f, 0.4f) };
                    d.Hold(ItemGrip.Shaft, V(0f, -0.38f, 0f), V(0f, -0.17f, 0f));
                    d.Swing(ItemSwingStyle.Sideways, 0.26f, 10f, 0.34f, 1.6f, 1f);
                    d.Hit(14f, 1.6f, 2.3f, 0.55f, 0.45f);
                    d.Throw(7.5f, 8f, 1f, 1);
                    d.Pieces = new[] { Piece("SledgeHead", 0f, 0.3f, 0f, 0.22f, 0.22f, 0.4f, 0.8f), Piece("WoodChunk", 0f, -0.1f, 0f, 0.2f, 0.07f, 0.1f, 0.5f) };
                    break;
                case ItemId.TrafficCone:
                    d.Basics("Traffic Cone", 1.2f, 10, ItemQuirk.Hat, 1f);
                    d.Solids = new[] { Box(0f, -0.21f, 0f, 0.34f, 0.05f, 0.34f), Box(0f, -0.09f, 0f, 0.2f, 0.2f, 0.2f), Capsule(0f, 0.08f, 0f, 0.055f, 0.32f) };
                    d.Hold(ItemGrip.Shaft, V(0f, 0.18f, 0f), V(0f, 0.04f, 0f));
                    d.Tip = Vector3.down;
                    d.Swing(ItemSwingStyle.Sideways, 0.07f, 12f, 0.1f, 1.1f, 0.8f);
                    d.Hit(5f, 1.6f, 0.7f, 0.35f, 0.2f);
                    d.Throw(12f, 3f, 0.8f, 1);
                    d.Pieces = new[] { Piece("ConeChunk", 0f, 0.1f, 0f, 0.12f, 0.16f, 0.12f, 0.3f), Piece("ConeChunk", 0f, -0.1f, 0f, 0.12f, 0.16f, 0.12f, 0.3f) };
                    break;
                case ItemId.WoodPlank:
                    d.Basics("Wood Plank", 2.6f, 3, ItemQuirk.Snap, 0.92f);
                    d.Solids = new[] { Box(0f, 0f, 0f, 0.17f, 0.96f, 0.055f) };
                    d.Hold(ItemGrip.Shaft, V(0f, -0.38f, 0f), V(0f, -0.17f, 0f));
                    d.Swing(ItemSwingStyle.Sideways, 0.14f, 12f, 0.2f, 1.3f, 1.1f);
                    d.Hit(12f, 1.65f, 1.15f, 0.05f, 0.35f);
                    d.Throw(9.5f, 10f, 1f, 1);
                    d.Pieces = new[] { Piece("PlankHalf", 0f, 0.24f, 0f, 0.17f, 0.46f, 0.055f, 0.7f), Piece("PlankHalf", 0f, -0.24f, 0f, 0.17f, 0.46f, 0.055f, 0.7f) };
                    break;
                case ItemId.Toolbox:
                    d.Basics("Toolbox", 6.5f, 4, ItemQuirk.Burst, 0.75f);
                    d.Solids = new[] { Box(0f, -0.05f, 0f, 0.44f, 0.22f, 0.22f), Box(0f, 0.11f, 0f, 0.24f, 0.07f, 0.06f) };
                    d.Hold(ItemGrip.Hang, V(0.07f, 0.13f, 0f), V(-0.07f, 0.13f, 0f));
                    d.Tip = Vector3.down;
                    d.Swing(ItemSwingStyle.Overhead, 0.2f, 8.5f, 0.28f, 1.4f, 0.72f);
                    d.Hit(14f, 1.6f, 1.4f, 0.05f, 0.4f);
                    d.Throw(8f, 6f, 1.2f, 2);
                    d.Pieces = new[]
                    {
                        Piece("Wrench", 0.1f, 0f, 0f, 0.1f, 0.3f, 0.05f, 0.4f), Piece("Hammer", -0.1f, 0f, 0f, 0.16f, 0.3f, 0.06f, 0.4f),
                        Piece("Screwdriver", 0f, 0.05f, 0.05f, 0.06f, 0.28f, 0.06f, 0.3f), Piece("ToolboxLid", 0f, 0.1f, 0f, 0.42f, 0.08f, 0.2f, 0.6f)
                    };
                    break;
            }
            return d;
        }

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        static ItemSolid Box(float x, float y, float z, float w, float h, float l) =>
            new ItemSolid { Center = V(x, y, z), Size = V(w, h, l) };

        static ItemSolid Capsule(float x, float y, float z, float radius, float height) =>
            new ItemSolid { Capsule = true, Center = V(x, y, z), Size = V(radius, height, 0f) };

        static ItemPiece Piece(string model, float x, float y, float z, float w, float h, float l, float mass) =>
            new ItemPiece { Model = model, Position = V(x, y, z), Size = V(w, h, l), Mass = mass };

        void Basics(string title, float mass, int hits, ItemQuirk quirk, float move)
        {
            DisplayName = title;
            Mass = mass;
            DurabilityHits = hits;
            Quirk = quirk;
            MoveScale = move;
        }

        void Hold(ItemGrip grip, Vector3 first, Vector3 second)
        {
            Grip = grip;
            Handles = new[] { new Pose(first, Quaternion.identity), new Pose(second, Quaternion.identity) };
        }

        void Swing(ItemSwingStyle style, float windUp, float speed, float recovery, float snap, float reach)
        {
            Style = style;
            WindUp = windUp;
            SwingSpeed = speed;
            Recovery = recovery;
            Snap = snap;
            Reach = reach;
        }

        void Hit(float damage, float heavy, float knockback, float squash, float soften)
        {
            BaseDamage = damage;
            HeavyScale = heavy;
            KnockbackMultiplier = knockback;
            Squash = squash;
            SoftenSeconds = soften;
        }

        void Throw(float speed, float spin, float damage, int wear)
        {
            ThrowSpeed = speed;
            ThrowSpin = spin;
            ThrowDamageScale = damage;
            ThrowWear = wear;
        }
    }
}
