using System.Collections.Generic;
using UnityEngine;

namespace Brawler
{
    /// <summary>Loose bits of something that broke. They tumble, shrink and disappear. Fighters do not trip over them.</summary>
    [DisallowMultipleComponent]
    public class ArenaDebris : MonoBehaviour
    {
        const float Life = 3.5f, ShrinkSeconds = 0.5f;
        const int DebrisLayer = 2; // Ignore Raycast: nobody can grab it

        static readonly List<ArenaDebris> Pieces = new List<ArenaDebris>();

        float age;

        /// <summary>Throws pieces out of a box. Model null = invisible.</summary>
        public static void Scatter(Vector3 center, Quaternion rotation, Vector3 size, Vector3 pieceSize, string model, int count, Vector3 velocity)
        {
            int fighters = LayerMask.NameToLayer("FighterSelf");
            if (fighters >= 0) Physics.IgnoreLayerCollision(DebrisLayer, fighters, true);
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("Debris") { layer = DebrisLayer };
                Vector3 offset = Vector3.Scale(size, new Vector3((i + 0.5f) / count - 0.5f, Random.Range(-0.4f, 0.4f), Random.Range(-0.4f, 0.4f)));
                go.transform.SetPositionAndRotation(center + rotation * offset, rotation * Quaternion.Euler(0f, 0f, Random.Range(-25f, 25f)));
                go.AddComponent<BoxCollider>().size = pieceSize;
                var body = go.AddComponent<Rigidbody>();
                body.mass = 1f;
                body.linearVelocity = velocity * Random.Range(0.6f, 1.2f) + Random.insideUnitSphere * 1.2f;
                body.angularVelocity = Random.insideUnitSphere * 6f;
                go.AddComponent<ArenaDebris>();
                if (model != null) ModelLibrary.Spawn(model, go.transform);
            }
        }

        public static void RemoveAll()
        {
            for (int i = Pieces.Count - 1; i >= 0; i--) Destroy(Pieces[i].gameObject);
        }

        void OnEnable() => Pieces.Add(this);
        void OnDisable() => Pieces.Remove(this);

        void Update()
        {
            age += Time.deltaTime;
            if (age > Life + ShrinkSeconds || transform.position.y < -12f) Destroy(gameObject);
            else if (age > Life) transform.localScale = Vector3.one * Mathf.Max(0.05f, 1f - (age - Life) / ShrinkSeconds);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() => Pieces.Clear();
    }
}
