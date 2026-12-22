using UnityEngine;

namespace Brawler
{
    /// <summary>Builds items from code: colliders and body from ItemDataSO, the look from Resources/Models/Items.</summary>
    public static class ItemFactory
    {
        static PhysicsMaterial surface;

        /// <param name="look">False = physics only, for headless tests.</param>
        public static GrabbableItem Spawn(ItemId item, Vector3 position, Quaternion rotation, bool look = true)
        {
            ItemDataSO data = ItemDataSO.Get(item);
            var go = new GameObject(item.ToString());
            go.transform.SetPositionAndRotation(position, rotation);
            int layer = LayerMask.NameToLayer(ToyShapes.PropLayer);
            if (layer >= 0) go.layer = layer;

            if (surface == null) surface = new PhysicsMaterial("Item") { staticFriction = 0.6f, dynamicFriction = 0.5f, bounciness = 0.15f };
            foreach (ItemSolid solid in data.Solids) AddCollider(go, solid).sharedMaterial = surface;

            var body = go.AddComponent<Rigidbody>();
            body.mass = data.Mass;
            body.angularDamping = 0.4f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative; // thin things fall flat on the floor
            body.maxLinearVelocity = 22f;
            body.maxAngularVelocity = 30f;
            body.maxDepenetrationVelocity = 3f;

            GameObject model = look ? ModelLibrary.Spawn("Items/" + item, go.transform) : null;
            GameObject extra = null;
            if (model != null && item == ItemId.TrashCan) extra = ModelLibrary.Spawn("Items/TrashLid", model.transform, data.Pieces[0].Position);
            else if (model != null && item == ItemId.SpitBucket) extra = ModelLibrary.Spawn("Items/BucketWater", model.transform);

            var grabbable = go.AddComponent<GrabbableItem>();
            grabbable.Setup(data, body, model != null ? model.transform : null, extra != null ? extra.transform : null);
            return grabbable;
        }

        static Collider AddCollider(GameObject go, in ItemSolid solid)
        {
            if (!solid.Capsule)
            {
                var box = go.AddComponent<BoxCollider>();
                box.center = solid.Center;
                box.size = solid.Size;
                return box;
            }
            var capsule = go.AddComponent<CapsuleCollider>();
            capsule.center = solid.Center;
            capsule.radius = solid.Size.x;
            capsule.height = solid.Size.y;
            capsule.direction = 1;
            return capsule;
        }
    }
}
