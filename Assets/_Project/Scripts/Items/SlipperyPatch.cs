using UnityEngine;

namespace Brawler
{
    /// <summary>A puddle that dries up after a few seconds. Walking feet lose their grip, running ones slip.</summary>
    [DisallowMultipleComponent]
    public class SlipperyPatch : MonoBehaviour, IHazardZone
    {
        public const float Seconds = 6f, Radius = 0.85f;
        const float Grip = 0.3f, SlipSpeed = 1.5f, SlipImpulse = 95f;

        readonly FighterCombat[] slipped = new FighterCombat[8]; // everybody slips once per puddle
        int slippedCount;
        float age;
        Transform look;

        /// <summary>Makes a puddle on the floor below a point. Null when there is no floor.</summary>
        public static SlipperyPatch Spill(Vector3 from, bool visible)
        {
            int ground = LayerMask.GetMask(ToyShapes.GroundLayer);
            if (!Physics.Raycast(from + Vector3.up * 0.2f, Vector3.down, out RaycastHit floor, 3f, ground, QueryTriggerInteraction.Ignore)) return null;
            var patch = new GameObject("Puddle").AddComponent<SlipperyPatch>();
            patch.transform.SetPositionAndRotation(floor.point, Quaternion.FromToRotation(Vector3.up, floor.normal));
            if (floor.rigidbody != null) patch.transform.SetParent(floor.rigidbody.transform, true); // a floor that sways
            GameObject model = visible ? ModelLibrary.Spawn("Items/Puddle", patch.transform, new Vector3(0f, 0.01f, 0f)) : null;
            patch.look = model != null ? model.transform : null;
            GameEvents.ArenaCue("splash", floor.point, 0.6f);
            return patch;
        }

        void OnEnable() => HazardRegistry.Add(this);
        void OnDisable() => HazardRegistry.Remove(this);

        public bool IsDangerous(Vector3 point, float lookAhead) => age < Seconds && Covers(point, 0.15f);

        bool Covers(Vector3 point, float margin)
        {
            Vector3 to = point - transform.position;
            float height = to.y;
            to.y = 0f;
            return height > -0.5f && height < 1.2f && to.sqrMagnitude < (Radius + margin) * (Radius + margin);
        }

        void FixedUpdate()
        {
            age += Time.fixedDeltaTime;
            if (age >= Seconds)
            {
                Destroy(gameObject);
                return;
            }
            for (int i = 0; i < FighterCombat.All.Count; i++) Touch(FighterCombat.All[i]);
        }

        void Touch(FighterCombat fighter)
        {
            if (!fighter.CanAct || !fighter.Controller.IsGrounded || !Covers(fighter.Rig.Body(BoneId.Hips).position, 0f)) return;
            fighter.Controller.Drives.ScaleBody(1f, Grip);
            Vector3 velocity = fighter.Rig.CenterOfMassVelocity;
            velocity.y = 0f;
            if (velocity.sqrMagnitude < SlipSpeed * SlipSpeed || slippedCount == slipped.Length) return;
            for (int i = 0; i < slippedCount; i++)
                if (ReferenceEquals(slipped[i], fighter)) return;
            slipped[slippedCount++] = fighter;
            fighter.Controller.ApplyShove(velocity.normalized * SlipImpulse, BoneId.Hips);
            GameEvents.ArenaCue("slip", fighter.Rig.Body(BoneId.Hips).position, 0.5f);
        }

        void Update()
        {
            if (look == null) return;
            float size = Mathf.Clamp01(age / 0.2f) * Mathf.Clamp01((Seconds - age) / 0.8f);
            look.localScale = new Vector3(size, 1f, size);
        }
    }
}
