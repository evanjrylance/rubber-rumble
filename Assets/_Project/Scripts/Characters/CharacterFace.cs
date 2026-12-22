using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Brawler
{
    /// <summary>Everything a face can say. The names are part of the model file format.</summary>
    public enum FaceExpression
    {
        Normal,
        /// <summary>Closed lids. CharacterFace shows it by itself while Normal.</summary>
        Blink,
        /// <summary>Striking, lifting, clinching.</summary>
        Effort,
        /// <summary>The wince right after a hit.</summary>
        Hurt,
        Staggered, KO,
        /// <summary>Carried, grabbed, falling off.</summary>
        Panic,
        Victory, Sad
    }

    public static class FaceExpressions
    {
        public static readonly string[] Names = Enum.GetNames(typeof(FaceExpression));
        public static readonly int Count = Names.Length;
    }

    /// <summary>One character's face: swaps ready-made meshes, blinks, and slides the pupils towards a point.</summary>
    public sealed class CharacterFace
    {
        const float BlinkSeconds = 0.11f;

        readonly CharacterModel model;
        readonly Transform head, pupilTransform;
        readonly MeshFilter face, pupils;
        readonly MeshRenderer pupilRenderer;
        FaceExpression shown = (FaceExpression)(-1);
        Vector2 gaze;
        float blinkTimer;

        public FaceExpression Expression { get; private set; }

        public CharacterFace(CharacterModel model, Transform head)
        {
            this.model = model;
            this.head = head;
            face = Create("CharacterFace", head, out _);
            pupils = Create("CharacterPupils", head, out pupilRenderer);
            pupilTransform = pupils.transform;
            blinkTimer = UnityEngine.Random.Range(0.5f, 4f);
            Show(FaceExpression.Normal);
        }

        static MeshFilter Create(string name, Transform head, out MeshRenderer renderer)
        {
            var go = new GameObject(name) { layer = head.gameObject.layer };
            go.transform.SetParent(head, false);
            var filter = go.AddComponent<MeshFilter>();
            renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = CharacterModel.Gloss;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return filter;
        }

        public void Destroy()
        {
            CharacterLook.Dispose(face != null ? face.gameObject : null);
            CharacterLook.Dispose(pupils != null ? pupils.gameObject : null);
        }

        public void Set(FaceExpression expression)
        {
            if (Expression == expression) return;
            Expression = expression;
            Show(expression);
        }

        void Show(FaceExpression expression)
        {
            if (shown == expression) return;
            shown = expression;
            face.sharedMesh = model.Face(expression);
            Mesh mesh = model.Pupils(expression);
            pupils.sharedMesh = mesh;
            pupilRenderer.enabled = mesh != null;
        }

        /// <param name="target">World point to look at. Null = straight ahead.</param>
        public void Tick(float dt, Vector3? target)
        {
            if (dt <= 0f) return;
            if (Expression == FaceExpression.Normal)
            {
                blinkTimer -= dt;
                if (blinkTimer < -BlinkSeconds) blinkTimer = UnityEngine.Random.value < 0.15f ? 0.12f : UnityEngine.Random.Range(1.8f, 5f);
                Show(blinkTimer < 0f ? FaceExpression.Blink : FaceExpression.Normal);
            }

            float range = GazeRange(Expression);
            Vector2 wanted = Vector2.zero;
            if (target.HasValue && range > 0f)
            {
                Vector3 to = head.InverseTransformPoint(target.Value) - new Vector3(0f, 0.21f, 0.15f);
                // Somebody behind still pulls the eyes to that side.
                Vector2 side = new Vector2(to.x, to.y) / Mathf.Max(to.magnitude, 0.01f);
                wanted = new Vector2(Mathf.Clamp(side.x * 1.6f, -1f, 1f) * 0.016f, Mathf.Clamp(side.y * 1.6f, -1f, 1f) * 0.013f) * range;
            }
            gaze = Vector2.Lerp(gaze, wanted, 1f - Mathf.Exp(-14f * dt));
            // The face curves away to the sides.
            pupilTransform.localPosition = new Vector3(gaze.x, gaze.y, -Mathf.Abs(gaze.x) * 0.1f);
        }

        /// <summary>How far the pupils may wander without leaving the visible part of the eye.</summary>
        static float GazeRange(FaceExpression expression)
        {
            switch (expression)
            {
                case FaceExpression.Normal: return 1f;
                case FaceExpression.Panic: return 1.5f;
                case FaceExpression.Effort: return 0.45f;
                case FaceExpression.Sad: return 0.3f;
                default: return 0f;
            }
        }
    }
}
