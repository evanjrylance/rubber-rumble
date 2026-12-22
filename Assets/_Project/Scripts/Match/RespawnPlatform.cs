using UnityEngine;

namespace Brawler
{
    /// <summary>Lowers a respawned fighter into the arena, then opens like a trapdoor.</summary>
    [DefaultExecutionOrder(-60)]
    [DisallowMultipleComponent]
    public class RespawnPlatform : MonoBehaviour
    {
        const float DropHeight = 3.6f, StopHeight = 1.7f; // above the floor, so nobody below gets squashed
        const float LowerSeconds = 1.1f, WaitSeconds = 0.25f, Thickness = 0.16f;

        Rigidbody body;
        Vector3 floor;
        float time;

        /// <summary>Where the fighter's feet belong when the ride starts.</summary>
        public static Vector3 TopOf(Vector3 floor) => floor + Vector3.up * DropHeight;

        public static RespawnPlatform Create(bool look)
        {
            GameObject go = ToyShapes.Box("Respawn Platform", null, Vector3.zero, new Vector3(1.5f, Thickness, 1.5f), look ? "yellow" : null);
            var platform = go.AddComponent<RespawnPlatform>();
            platform.body = go.AddComponent<Rigidbody>();
            platform.body.isKinematic = true;
            go.SetActive(false);
            return platform;
        }

        /// <summary>Starts the ride above a point on the floor.</summary>
        public void Ride(Vector3 point)
        {
            floor = point;
            time = 0f;
            transform.position = Center(0f);
            gameObject.SetActive(true);
        }

        public void Hide() => gameObject.SetActive(false);

        Vector3 Center(float t) => floor + Vector3.up * (Mathf.Lerp(DropHeight, StopHeight, Mathf.SmoothStep(0f, 1f, t)) - Thickness * 0.5f - 0.01f);

        void FixedUpdate()
        {
            time += Time.fixedDeltaTime;
            if (time > LowerSeconds + WaitSeconds) Hide();
            else body.MovePosition(Center(time / LowerSeconds));
        }
    }
}
