using UnityEngine;

namespace Brawler
{
    /// <summary>One loose bit of a broken item. Lies around for a few seconds, then shrinks away.</summary>
    [DisallowMultipleComponent]
    public class ItemDebris : MonoBehaviour
    {
        const float Lifetime = 4f, ShrinkSeconds = 0.35f;

        Transform look;
        float age;

        /// <summary>Throws the pieces of a broken item outward.</summary>
        internal static void Scatter(ItemDataSO data, Rigidbody from, bool visible)
        {
            for (int i = 0; i < data.Pieces.Length; i++) Spawn(data.Pieces[i], from, visible);
        }

        internal static void Spawn(in ItemPiece piece, Rigidbody from, bool visible)
        {
            var go = new GameObject(piece.Model);
            Vector3 position = from.position + from.rotation * piece.Position;
            go.transform.SetPositionAndRotation(position, from.rotation);
            int layer = LayerMask.NameToLayer(ToyShapes.PropLayer);
            if (layer >= 0) go.layer = layer;
            go.AddComponent<BoxCollider>().size = piece.Size;
            var body = go.AddComponent<Rigidbody>();
            body.mass = piece.Mass;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.maxDepenetrationVelocity = 2f; // born inside each other and maybe inside a fighter

            Vector3 outward = position - from.worldCenterOfMass;
            Vector3 random = new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f));
            body.linearVelocity = Vector3.ClampMagnitude(from.linearVelocity * 0.35f, 3f) + outward.normalized * 1.6f + random + Vector3.up * Random.Range(1.5f, 2.8f);
            body.angularVelocity = new Vector3(Random.Range(-6f, 6f), Random.Range(-6f, 6f), Random.Range(-6f, 6f));

            var debris = go.AddComponent<ItemDebris>();
            GameObject model = visible ? ModelLibrary.Spawn("Items/" + piece.Model, go.transform) : null;
            debris.look = model != null ? model.transform : null;
        }

        void Update()
        {
            age += Time.deltaTime;
            if (age >= Lifetime + ShrinkSeconds) Destroy(gameObject);
            else if (age > Lifetime && look != null) look.localScale = Vector3.one * (1f - (age - Lifetime) / ShrinkSeconds);
        }
    }
}
