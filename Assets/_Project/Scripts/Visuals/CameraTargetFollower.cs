using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// A calm point for the camera to track: follows a ragdoll body with damping and ignores its rotation,
    /// so wobble and bounces do not shake the view.
    /// </summary>
    [DefaultExecutionOrder(-50)] // before CinemachineBrain's LateUpdate
    public class CameraTargetFollower : MonoBehaviour
    {
        [Tooltip("Usually the Hips bone.")]
        public Transform Source;
        [Tooltip("Added to the source position, in world space.")]
        public Vector3 Offset = new Vector3(0f, 0.25f, 0f);
        [Tooltip("Seconds to catch up sideways. Higher = lazier camera.")]
        [Range(0f, 1f)] public float HorizontalSmoothTime = 0.18f;
        [Tooltip("Seconds to catch up vertically. Kept higher because hips bob up and down.")]
        [Range(0f, 1f)] public float VerticalSmoothTime = 0.45f;
        [Tooltip("Jumps straight to the source when it is further away than this (metres), for example after a respawn.")]
        [Min(0f)] public float SnapDistance = 6f;

        Vector3 velocity;

        void OnEnable() => Snap();

        public void Snap()
        {
            velocity = Vector3.zero;
            if (Source != null) transform.position = Source.position + Offset;
        }

        // LateUpdate reads the interpolated rigidbody pose, so there is no physics-step stutter.
        void LateUpdate()
        {
            if (Source == null) return;
            Vector3 target = Source.position + Offset, p = transform.position;
            if ((target - p).sqrMagnitude > SnapDistance * SnapDistance) { Snap(); return; }
            p.x = Mathf.SmoothDamp(p.x, target.x, ref velocity.x, HorizontalSmoothTime);
            p.y = Mathf.SmoothDamp(p.y, target.y, ref velocity.y, VerticalSmoothTime);
            p.z = Mathf.SmoothDamp(p.z, target.z, ref velocity.z, HorizontalSmoothTime);
            transform.position = p;
        }
    }
}
