using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// Keeps two fighters in view: this transform follows the smoothed point between them (aim here), and Anchor
    /// is placed at the distance that fits both (put the camera there). Works with any camera system.
    /// </summary>
    [DefaultExecutionOrder(-50)] // before CinemachineBrain's LateUpdate
    [DisallowMultipleComponent]
    public class PairCameraFramer : MonoBehaviour
    {
        [Tooltip("Usually the Hips bones.")]
        public Transform First, Second;
        [Tooltip("Moved to the suggested camera position. Optional.")]
        public Transform Anchor;
        [Tooltip("Its field of view and aspect decide the distance, so narrow windows also show both fighters. Empty = main camera.")]
        public Camera View;
        [Tooltip("From the fighters toward the camera, in world space.")]
        public Vector3 ViewDirection = new Vector3(0f, 0.42f, -1f);
        [Tooltip("Added to the midpoint, in world space.")]
        public Vector3 Offset = new Vector3(0f, 0.25f, 0f);
        [Tooltip("Room left and right of the fighters (m).")]
        [Min(0f)] public float Margin = 1.3f;
        [Min(1f)] public float MinDistance = 5.5f, MaxDistance = 15f;
        [Range(0f, 1f)] public float PositionSmoothTime = 0.25f, DistanceSmoothTime = 0.45f;
        [Tooltip("Jumps straight there when the midpoint moves further than this at once, for example after a reset.")]
        [Min(0f)] public float SnapDistance = 4f;

        Vector3 velocity;
        float distanceSpeed;

        /// <summary>Smoothed camera distance that shows both fighters (m).</summary>
        public float Distance { get; private set; } = 6f;

        void OnEnable() => Snap();

        public void Snap()
        {
            velocity = Vector3.zero;
            distanceSpeed = 0f;
            if (!TryMeasure(out Vector3 middle, out float distance)) return;
            transform.position = middle;
            Distance = distance;
            PlaceAnchor();
        }

        // LateUpdate reads the interpolated rigidbody poses, so there is no physics-step stutter.
        void LateUpdate()
        {
            if (!TryMeasure(out Vector3 middle, out float distance)) return;
            if ((middle - transform.position).sqrMagnitude > SnapDistance * SnapDistance) { Snap(); return; }
            transform.position = Vector3.SmoothDamp(transform.position, middle, ref velocity, PositionSmoothTime);
            Distance = Mathf.SmoothDamp(Distance, distance, ref distanceSpeed, DistanceSmoothTime);
            PlaceAnchor();
        }

        /// <summary>One missing fighter is fine: the camera then follows the other one.</summary>
        bool TryMeasure(out Vector3 middle, out float distance)
        {
            middle = default;
            distance = 0f;
            Transform a = First != null ? First : Second, b = Second != null ? Second : First;
            if (a == null) return false;
            if (View == null) View = Camera.main;

            middle = (a.position + b.position) * 0.5f + Offset;
            float fov = 38f, aspect = 16f / 9f;
            if (View != null)
            {
                fov = View.fieldOfView;
                aspect = Mathf.Max(View.aspect, 0.1f);
            }
            Vector3 apart = b.position - a.position;
            Vector3 forward = -ViewDirection.normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            float slope = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
            float across = (Mathf.Abs(Vector3.Dot(apart, right)) * 0.5f + Margin) / (slope * aspect);
            float upward = (Mathf.Abs(Vector3.Dot(apart, Vector3.Cross(forward, right))) * 0.5f + Margin) / slope;
            // The nearer fighter needs extra room by half their separation in depth.
            float depth = Mathf.Abs(Vector3.Dot(apart, forward)) * 0.5f;
            distance = Mathf.Clamp(Mathf.Max(across, upward) + depth, MinDistance, MaxDistance);
            return true;
        }

        void PlaceAnchor()
        {
            if (Anchor != null) Anchor.position = transform.position + ViewDirection.normalized * Distance;
        }
    }
}
