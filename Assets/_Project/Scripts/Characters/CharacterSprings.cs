using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// Swinging capes, plumes and headband tails: every bone's tip is a damped spring around its rest place.
    /// Looks only, no physics objects.
    /// </summary>
    public sealed class CharacterSprings
    {
        const float MaxStep = 1f / 40f;
        const float TeleportDistance = 0.8f;

        struct Bone
        {
            public Transform Transform, Parent;
            /// <summary>The body part the whole chain hangs on.</summary>
            public Transform Anchor;
            public Vector3 Tip;
            public float Length, Stiffness, Damping, MaxAngle;
            public Vector3 Gravity;
            public bool StaysBehind;
            public Vector3 Position, Velocity; // of the tip, in the world
        }

        readonly Bone[] bones;

        public CharacterSprings(CharacterModel.SpringBone[] specs, Transform[] transforms)
        {
            bones = new Bone[specs.Length];
            for (int i = 0; i < specs.Length; i++)
            {
                CharacterModel.SpringBone spec = specs[i];
                Transform parent = transforms[i].parent;
                bones[i] = new Bone
                {
                    Transform = transforms[i], Parent = parent,
                    Anchor = spec.Parent >= Bones.Count ? bones[spec.Parent - Bones.Count].Anchor : parent,
                    Tip = spec.Tip, Length = spec.Tip.magnitude,
                    Stiffness = spec.Stiffness, Damping = spec.Damping, MaxAngle = spec.MaxAngle * Mathf.Deg2Rad,
                    Gravity = Physics.gravity * spec.Gravity, StaysBehind = spec.StaysBehind,
                    Position = transforms[i].TransformPoint(spec.Tip)
                };
            }
        }

        public void Tick(float dt)
        {
            if (dt <= 0f || bones.Length == 0 || bones[0].Transform == null) return;
            // Two steps at most: below 20 FPS the cloth just gets a little slower.
            int steps = dt > MaxStep ? 2 : 1;
            float step = Mathf.Min(dt / steps, MaxStep);
            for (int s = 0; s < steps; s++)
                for (int i = 0; i < bones.Length; i++) Step(ref bones[i], step); // parents come first
        }

        static void Step(ref Bone b, float dt)
        {
            Vector3 origin = b.Transform.position;
            Quaternion parent = b.Parent.rotation;
            Vector3 rest = parent * b.Tip;
            Vector3 target = origin + rest;
            if ((target - b.Position).sqrMagnitude > TeleportDistance * TeleportDistance)
            {
                b.Position = target;
                b.Velocity = Vector3.zero;
            }

            Vector3 before = b.Position;
            b.Velocity += ((target - b.Position) * b.Stiffness - b.Velocity * b.Damping + b.Gravity) * dt;
            Vector3 direction = b.Position + b.Velocity * dt - origin;
            direction = Vector3.RotateTowards(rest, direction, b.MaxAngle, 0f).normalized;
            if (b.StaysBehind)
            {
                Vector3 local = Quaternion.Inverse(b.Anchor.rotation) * direction;
                if (local.z > 0f)
                {
                    local.z = 0f;
                    direction = local.sqrMagnitude > 0.001f ? b.Anchor.rotation * local.normalized : rest / b.Length;
                }
            }
            b.Position = origin + direction * b.Length;
            b.Velocity = Vector3.ClampMagnitude((b.Position - before) / dt, 12f);
            b.Transform.rotation = Quaternion.FromToRotation(rest, direction) * parent;
        }
    }
}
