using UnityEngine;

namespace Brawler
{
    public enum PreviewPose { Idle, Victory, Defeat }

    /// <summary>
    /// A character as pure looks, for menus and the results screen: no physics, posed and swayed by code.
    /// Runs on unscaled time. Stands on its own origin and looks along its forward axis.
    /// </summary>
    [DisallowMultipleComponent]
    public class CharacterPreview : MonoBehaviour
    {
        const float BlendSpeed = 7f;

        readonly Transform[] bones = new Transform[Bones.Count];
        readonly Vector3[] angles = new Vector3[Bones.Count], wanted = new Vector3[Bones.Count];
        Vector3 hipsOffset;
        CharacterFace face;
        CharacterSprings springs;
        float clock, phase, glance, poseTime;
        Vector2 gaze;

        public CharacterId Character { get; private set; }
        public PreviewPose Pose { get; private set; }

        /// <summary>Created under parent at its origin, on the parent's layer. Never null; without model files it is a plain body.</summary>
        public static GameObject CreateStatic(CharacterId id, Transform parent)
        {
            var go = new GameObject("Preview_" + id);
            if (parent != null)
            {
                go.layer = parent.gameObject.layer;
                go.transform.SetParent(parent, false);
            }
            go.AddComponent<CharacterPreview>().Build(id);
            return go;
        }

        public void SetPose(PreviewPose pose)
        {
            if (Pose != pose) poseTime = 0f;
            Pose = pose;
            if (face != null) face.Set(ExpressionOf(pose));
        }

        static FaceExpression ExpressionOf(PreviewPose pose) =>
            pose == PreviewPose.Victory ? FaceExpression.Victory : pose == PreviewPose.Defeat ? FaceExpression.Sad : FaceExpression.Normal;

        void Build(CharacterId id)
        {
            Character = id;
            phase = (int)id * 1.7f; // a row of characters must not sway in step
            for (int i = 0; i < Bones.Count; i++)
            {
                int parent = Bones.ParentIndex((BoneId)i);
                bones[i] = new GameObject(Bones.Name((BoneId)i)) { layer = gameObject.layer }.transform;
                bones[i].SetParent(parent < 0 ? transform : bones[parent], false);
                bones[i].localPosition = FighterRigDefinition.Get((BoneId)i).LocalPosition;
            }

            CharacterModel model = CharacterModel.Get(id);
            CharacterModel.CreateSkin(transform, "Body", FighterMeshBuilder.GetBodyMesh(false),
                new[] { CharacterModel.SkinOf(id), CharacterModel.AccentOf(id) }, bones);
            if (model != null)
            {
                Transform[] springBones = model.Dress(transform, bones, out _);
                springs = new CharacterSprings(model.Springs, springBones);
                face = new CharacterFace(model, bones[(int)BoneId.Head]);
            }
            Animate(0f);
        }

        void LateUpdate()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            Animate(dt);
            if (springs != null) springs.Tick(dt);
            if (face == null) return;
            glance -= dt;
            if (glance <= 0f)
            {
                glance = Random.Range(1.2f, 3.5f);
                gaze = Random.value < 0.6f ? Vector2.zero : new Vector2(Random.Range(-1.5f, 1.5f), Random.Range(-0.6f, 0.6f));
            }
            face.Tick(dt, bones[(int)BoneId.Head].TransformPoint(new Vector3(gaze.x, 0.21f + gaze.y, 2f)));
        }

        // ---------------------------------------------------------------- Poses

        /// <summary>Degrees from the rest pose. Arm angles are given for the right side; the left one mirrors.</summary>
        void Animate(float dt)
        {
            clock += dt;
            poseTime += dt;
            Vector3 offset;
            switch (Pose)
            {
                case PreviewPose.Victory: offset = Victory(); break;
                case PreviewPose.Defeat: offset = Defeat(); break;
                default: offset = Idle(); break;
            }
            float blend = dt <= 0f ? 1f : 1f - Mathf.Exp(-BlendSpeed * dt);
            hipsOffset = Vector3.Lerp(hipsOffset, offset, blend);
            bones[0].localPosition = FighterRigDefinition.Get(BoneId.Hips).LocalPosition + hipsOffset;
            for (int i = 0; i < Bones.Count; i++)
            {
                angles[i] = Vector3.Lerp(angles[i], wanted[i], blend);
                bones[i].localRotation = Quaternion.Euler(angles[i]);
            }
        }

        Vector3 Idle()
        {
            float t = clock + phase;
            float sway = Mathf.Sin(t * 1.3f), breath = Mathf.Sin(t * 2.6f);
            float side = sway * 0.018f, lean = LegLean(side);
            Set(BoneId.Hips, 0f, 0f, 0f);
            Set(BoneId.Spine, breath * 1f, sway * 2f, sway * 2.2f);
            Set(BoneId.Chest, -breath * 1.8f, sway * 3f, sway * 1.5f);
            Set(BoneId.Head, breath * 1.5f, Mathf.Sin(t * 0.7f) * 7f, -sway * 4.5f);
            Arms(new Vector3(-6f + sway * 4f, 0f, 13f + breath * 2f), new Vector3(-22f + breath * 4f, 0f, 0f), new Vector3(-6f - sway * 4f, 0f, 13f + breath * 2f));
            Legs(new Vector3(0f, 0f, 5f), Vector3.zero, lean);
            return new Vector3(side, 0f, 0f);
        }

        Vector3 Victory()
        {
            float t = poseTime * 7.5f;
            float hop = Mathf.Abs(Mathf.Sin(t)), crouch = 1f - Mathf.Min(1f, hop * 3f), side = Mathf.Sin(t);
            Set(BoneId.Hips, 0f, side * 7f, 0f);
            Set(BoneId.Spine, -4f + crouch * 8f, 0f, side * 4f);
            Set(BoneId.Chest, -7f + crouch * 6f, 0f, side * 5f);
            Set(BoneId.Head, -8f + crouch * 6f, 0f, -side * 9f);
            Arms(new Vector3(-12f, 0f, 142f + side * 12f), new Vector3(-24f - hop * 22f, 0f, 0f), new Vector3(-12f, 0f, 142f - side * 12f));
            Legs(new Vector3(-28f * crouch - 6f * hop, 0f, 11f), new Vector3(54f * crouch + 12f * hop, 0f, 0f), 0f);
            return new Vector3(0f, hop * 0.10f - crouch * 0.045f, 0f);
        }

        Vector3 Defeat()
        {
            float t = clock + phase;
            float sob = Mathf.Sin(t * 5f) * Mathf.Clamp01(Mathf.Sin(t * 0.9f) + 0.3f), shake = Mathf.Sin(t * 1.6f);
            Set(BoneId.Hips, 8f, 0f, 0f);
            Set(BoneId.Spine, 14f + sob * 1.5f, 0f, 0f);
            Set(BoneId.Chest, 13f + sob * 2f, 0f, 0f);
            Set(BoneId.Head, -13f, shake * 11f, 0f);
            Arms(new Vector3(-34f, 0f, 5f + sob), new Vector3(-6f, 0f, 0f), new Vector3(-34f, 0f, 5f - sob));
            Legs(new Vector3(-24f, 0f, 6f), new Vector3(32f, 0f, 0f), 0f);
            return new Vector3(0f, 0.014f, -0.03f);
        }

        /// <summary>Degrees the legs must tilt so the feet stay put while the hips move sideways.</summary>
        static float LegLean(float side) => Mathf.Atan2(side, FighterRigDefinition.LegLength) * Mathf.Rad2Deg;

        void Set(BoneId bone, float x, float y, float z) => wanted[(int)bone] = new Vector3(x, y, z);

        void Arms(Vector3 upperRight, Vector3 lower, Vector3 upperLeft)
        {
            wanted[(int)BoneId.UpperArm_R] = upperRight;
            wanted[(int)BoneId.UpperArm_L] = new Vector3(upperLeft.x, -upperLeft.y, -upperLeft.z);
            wanted[(int)BoneId.LowerArm_R] = wanted[(int)BoneId.LowerArm_L] = lower;
        }

        void Legs(Vector3 thigh, Vector3 shin, float lean)
        {
            wanted[(int)BoneId.Thigh_R] = new Vector3(thigh.x, thigh.y, thigh.z - lean);
            wanted[(int)BoneId.Thigh_L] = new Vector3(thigh.x, -thigh.y, -thigh.z - lean);
            wanted[(int)BoneId.Shin_R] = wanted[(int)BoneId.Shin_L] = shin;
        }
    }
}
