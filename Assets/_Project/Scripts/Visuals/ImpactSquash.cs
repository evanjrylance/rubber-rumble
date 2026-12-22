using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// Squash-and-stretch pop on the body part that was hit. Scales only the render-only "Skin_" transforms that sit
    /// under the physics bones, never a bone itself, so colliders and joints do not notice.
    /// </summary>
    [DisallowMultipleComponent]
    public class ImpactSquash : MonoBehaviour
    {
        public const string SkinPrefix = "Skin_";
        const float FullDamage = 35f; // damage that gives the longest and strongest pop

        [Tooltip("Shortest and longest pop (seconds).")]
        [SerializeField] Vector2 duration = new Vector2(0.08f, 0.2f);
        [Tooltip("How flat the weakest and the strongest hit press the body part. 0.5 = half as thick.")]
        [SerializeField] Vector2 strength = new Vector2(0.18f, 0.6f);

        struct Pop
        {
            public Transform Skin;
            public Vector3 RestPosition, RestScale, Center, Shape;
            public float Time, Length;
        }

        readonly Pop[] pops = new Pop[Bones.Count];
        RagdollRig rig;
        int running;

        /// <summary>The transform the visible mesh hangs on. Created when missing.</summary>
        public static Transform SkinBone(RagdollRig rig, BoneId bone)
        {
            Transform physics = rig.Bone(bone);
            Transform skin = physics.Find(SkinPrefix + Bones.Name(bone));
            if (skin != null) return skin;
            skin = new GameObject(SkinPrefix + Bones.Name(bone)).transform;
            skin.SetParent(physics, false);
            return skin;
        }

        void Awake()
        {
            rig = GetComponent<RagdollRig>();
        }

        void OnEnable() => CombatEvents.OnStrikeHit += OnStrikeHit;

        void OnDisable()
        {
            CombatEvents.OnStrikeHit -= OnStrikeHit;
            for (int i = 0; i < pops.Length; i++) Finish(ref pops[i]);
            running = 0;
        }

        void OnStrikeHit(HitInfo hit)
        {
            if (hit.Target != null && hit.Target.Rig == rig) Play(hit.Bone, hit.Direction, hit.Damage);
        }

        /// <param name="direction">World direction of the hit. The part gets thinner along it and wider across it.</param>
        public void Play(BoneId bone, Vector3 direction, float damage)
        {
            if (rig == null || direction.sqrMagnitude < 0.0001f) return;
            ref Pop pop = ref pops[(int)bone];
            Finish(ref pop); // back to rest, so a second hit does not start from a squashed shape
            if (pop.Skin == null)
            {
                pop.Skin = rig.Bone(bone).Find(SkinPrefix + Bones.Name(bone));
                if (pop.Skin == null) return;
                pop.RestPosition = pop.Skin.localPosition;
                pop.RestScale = pop.Skin.localScale;
            }

            float power = Mathf.Clamp01(damage / FullDamage);
            Transform skin = pop.Skin;
            Vector3 local = Quaternion.Inverse(skin.rotation) * direction.normalized;
            float amount = Mathf.Lerp(strength.x, strength.y, power);
            // -1 along the hit, +0.5 across it, which keeps the volume about the same.
            pop.Shape = new Vector3(Bulge(local.x), Bulge(local.y), Bulge(local.z)) * amount;
            pop.Center = Quaternion.Inverse(skin.localRotation) * (rig.Body(bone).centerOfMass - pop.RestPosition);
            pop.Length = Mathf.Lerp(duration.x, duration.y, power);
            pop.Time = 0f;
            running++;
            Apply(ref pop, 1f);
        }

        static float Bulge(float axis) => 0.5f - 1.5f * axis * axis;

        void LateUpdate()
        {
            if (running == 0 || Time.timeScale == 0f) return;
            float dt = Time.unscaledDeltaTime; // the pop plays through the hitstop
            for (int i = 0; i < pops.Length; i++)
            {
                ref Pop pop = ref pops[i];
                if (pop.Length <= 0f) continue;
                pop.Time += dt;
                float t = pop.Time / pop.Length;
                if (t >= 1f)
                {
                    Finish(ref pop);
                    continue;
                }
                // Squash, stretch the other way, settle.
                Apply(ref pop, Mathf.Cos(t * Mathf.PI * 2.5f) * (1f - t) * (1f - t));
            }
        }

        static void Apply(ref Pop pop, float amount)
        {
            if (pop.Skin == null) return;
            Vector3 scale = Vector3.one + pop.Shape * amount;
            pop.Skin.localScale = Vector3.Scale(pop.RestScale, scale);
            // Scale around the middle of the body part, not around its joint.
            Vector3 shift = pop.Center - Vector3.Scale(pop.Center, scale);
            pop.Skin.localPosition = pop.RestPosition + pop.Skin.localRotation * shift;
        }

        void Finish(ref Pop pop)
        {
            if (pop.Length <= 0f) return;
            pop.Length = 0f;
            running--;
            Apply(ref pop, 0f);
        }
    }
}
