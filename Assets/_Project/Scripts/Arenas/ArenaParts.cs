using UnityEngine;

namespace Brawler
{
    /// <summary>Small helpers shared by the arena builder and the hazards.</summary>
    public static class ArenaParts
    {
        /// <summary>An invisible solid box with unscaled children. The look comes from models.</summary>
        public static GameObject Solid(string name, Transform parent, Vector3 center, Quaternion rotation, Vector3 size)
        {
            var go = new GameObject(name) { layer = Mathf.Max(0, LayerMask.NameToLayer(ToyShapes.GroundLayer)) };
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localRotation = rotation;
            go.AddComponent<BoxCollider>().size = size;
            return go;
        }

        public static GameObject Solid(in Slab slab, Transform parent) => Solid(slab.Name, parent, slab.Center, Quaternion.identity, slab.Size);
        public static GameObject Solid(in Board board, Transform parent) => Solid(board.Name, parent, board.Center, board.Rotation, board.Size);

        /// <summary>A hazard pushes a fighter: damage and knockback by the normal rules, and the last attacker keeps the credit.</summary>
        public static void Hit(FighterCombat fighter, float damage, BoneId bone, Vector3 impulse, string cue)
        {
            BlastZoneEliminator.HazardHit(fighter);
            Vector3 point = fighter.Rig.Body(bone).worldCenterOfMass;
            fighter.Health.ApplyDamage(damage, bone, impulse);
            if (cue != null) GameEvents.ArenaCue(cue, point, Mathf.Clamp01(impulse.magnitude / 350f));
        }

        /// <summary>The same acceleration for every body part, so the fighter moves as one piece.</summary>
        public static void Accelerate(RagdollRig rig, Vector3 acceleration)
        {
            Rigidbody[] bodies = rig.Bodies;
            for (int i = 0; i < bodies.Length; i++) bodies[i].AddForce(acceleration, ForceMode.Acceleration);
        }

        /// <summary>Distance from a point to the surface of a box, 0 inside.</summary>
        public static float DistanceToBox(Vector3 point, Vector3 center, Quaternion rotation, Vector3 size)
        {
            Vector3 p = Quaternion.Inverse(rotation) * (point - center);
            return new Vector3(Mathf.Max(0f, Mathf.Abs(p.x) - size.x * 0.5f), Mathf.Max(0f, Mathf.Abs(p.y) - size.y * 0.5f),
                Mathf.Max(0f, Mathf.Abs(p.z) - size.z * 0.5f)).magnitude;
        }
    }
}
