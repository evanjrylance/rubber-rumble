using UnityEngine;

namespace Brawler
{
    /// <summary>One kind of particle. Each has a single shared ParticleSystem, so an effect never creates objects.</summary>
    public enum Look { Puff, Star, Burst, Ring, GroundRing, Glow, Streak, Drop, Shard, Chip, Confetti, BeamBody, BeamGlow, Halo }

    /// <summary>
    /// Builds and feeds the particle systems. Emission is off everywhere: effects hand over every particle themselves
    /// through Emit, which needs no garbage. The sum of all maxParticles is the hard cap on live particles.
    /// </summary>
    public sealed class ParticleKit
    {
        static readonly int LookCount = System.Enum.GetValues(typeof(Look)).Length;
        static readonly Material[] SharedMaterials = new Material[LookCount];
        static readonly Texture2D[] Textures = new Texture2D[System.Enum.GetValues(typeof(ParticlePainter.Shape)).Length];
        static Material trailMaterial;

        readonly ParticleSystem[] systems = new ParticleSystem[LookCount];
        ParticleSystem.EmitParams one;

        /// <summary>1 = all particles, less on lower quality.</summary>
        public float Density { get; set; } = 1f;
        public int Capacity { get; private set; }
        public ParticleSystem this[Look look] => systems[(int)look];

        public ParticleKit(Transform parent)
        {
            Build(parent, Look.Puff, 150, 0f);
            Build(parent, Look.Star, 90, 0.9f);
            Build(parent, Look.Burst, 14, 0f);
            Build(parent, Look.Ring, 22, 0f);
            Build(parent, Look.GroundRing, 14, 0f);
            Build(parent, Look.Glow, 48, 0f);
            Build(parent, Look.Streak, 110, 0f);
            Build(parent, Look.Drop, 90, 1.3f);
            Build(parent, Look.Shard, 70, 1.4f);
            Build(parent, Look.Chip, 90, 1.5f);
            Build(parent, Look.Confetti, 240, 0.28f);
            Build(parent, Look.BeamBody, 8, 0f);
            Build(parent, Look.BeamGlow, 12, 0f);
            Build(parent, Look.Halo, VFXPoolManager.MaxFighters * VFXPoolManager.HaloStars, 0f);
        }

        public int CountAlive()
        {
            int sum = 0;
            for (int i = 0; i < systems.Length; i++) sum += systems[i].particleCount;
            return sum;
        }

        /// <summary>How many particles to emit at the current quality, at least one.</summary>
        public int Scaled(int count) => Mathf.Max(1, Mathf.RoundToInt(count * Density));

        public void Emit(Look look, Vector3 position, Vector3 velocity, float size, Color color, float life, float rotation = 0f)
        {
            one.position = position;
            one.velocity = velocity;
            one.startSize = size;
            one.startColor = color;
            one.startLifetime = life;
            one.rotation = rotation;
            systems[(int)look].Emit(one, 1);
        }

        /// <summary>A paper that tumbles in space.</summary>
        public void EmitConfetti(Vector3 position, Vector3 velocity, float size, Color color, float life)
        {
            var p = new ParticleSystem.EmitParams
            {
                position = position, velocity = velocity, startSize = size, startColor = color, startLifetime = life,
                rotation3D = new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), Random.Range(0f, 360f))
            };
            systems[(int)Look.Confetti].Emit(p, 1);
        }

        /// <summary>An upright beam. Position = its foot.</summary>
        public void EmitBeam(Look look, Vector3 foot, float width, float height, Color color, float life)
        {
            var p = new ParticleSystem.EmitParams
            {
                position = foot + Vector3.up * (height * 0.5f), velocity = Vector3.zero, startSize3D = new Vector3(width, height, 1f), startColor = color, startLifetime = life
            };
            systems[(int)look].Emit(p, 1);
        }

        // ------------------------------------------------------------------ setup

        void Build(Transform parent, Look look, int max, float gravity)
        {
            var go = new GameObject(look.ToString());
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); // it starts by itself, and running systems refuse some settings
            systems[(int)look] = ps;
            Capacity += max;

            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = max;
            main.gravityModifier = gravity;
            main.startSpeed = 0f;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = false;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = MaterialOf(look);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            renderer.minParticleSize = 0f;
            renderer.maxParticleSize = 3f;

            switch (look)
            {
                case Look.Puff:
                    Grow(ps, 0.55f, 1f, 1f);
                    FadeOut(ps, 0.45f);
                    Slow(ps, 4.5f);
                    Spin(ps, 60f);
                    break;
                case Look.Star:
                    Grow(ps, 0.8f, 1f, 0f);
                    Slow(ps, 1.6f);
                    Spin(ps, 260f);
                    break;
                case Look.Burst:
                    Grow(ps, 0.7f, 1f, 0.85f);
                    FadeOut(ps, 0.7f);
                    renderer.sortingFudge = 2f;
                    break;
                case Look.Ring:
                case Look.GroundRing:
                    Expand(ps);
                    FadeOut(ps, 0.35f);
                    if (look == Look.GroundRing) renderer.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
                    break;
                case Look.Glow:
                    Grow(ps, 1f, 0.8f, 0f);
                    break;
                case Look.Streak:
                    Grow(ps, 1f, 0.8f, 0f);
                    Slow(ps, 1.5f);
                    Stretch(renderer, 1.6f, 0.055f);
                    break;
                case Look.Drop:
                    Grow(ps, 1f, 0.9f, 0.3f);
                    Stretch(renderer, 1f, 0.03f);
                    break;
                case Look.Shard:
                    Grow(ps, 1f, 1f, 0.2f);
                    Spin(ps, 420f);
                    break;
                case Look.Chip:
                    Grow(ps, 1f, 1f, 0f);
                    Slow(ps, 0.6f);
                    Spin(ps, 420f);
                    break;
                case Look.Confetti:
                    Grow(ps, 1f, 1f, 0f);
                    Slow(ps, 2.6f);
                    main.startRotation3D = true;
                    Tumble(ps);
                    renderer.alignment = ParticleSystemRenderSpace.World;
                    break;
                case Look.BeamBody:
                case Look.BeamGlow:
                    main.startSize3D = true;
                    BeamShape(ps);
                    FadeOut(ps, 0.5f);
                    renderer.renderMode = ParticleSystemRenderMode.VerticalBillboard;
                    renderer.maxParticleSize = 20f;
                    renderer.sortingFudge = look == Look.BeamBody ? 6f : 4f;
                    break;
                case Look.Halo:
                    renderer.sortingFudge = -2f;
                    break;
            }
            ps.Play();
        }

        static AnimationCurve Curve(float start, float middle, float end) =>
            new AnimationCurve(new Keyframe(0f, start), new Keyframe(0.25f, middle), new Keyframe(0.7f, Mathf.Lerp(middle, end, 0.25f)), new Keyframe(1f, end));

        static void Grow(ParticleSystem ps, float start, float middle, float end)
        {
            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, Curve(start, middle, end));
        }

        static void Expand(ParticleSystem ps)
        {
            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.3f, 0f, 3f), new Keyframe(0.4f, 0.84f), new Keyframe(1f, 1f, 0f, 0f)));
        }

        /// <summary>Snaps open, then closes to a line. Height stays.</summary>
        static void BeamShape(ParticleSystem ps)
        {
            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.separateAxes = true;
            size.x = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.25f), new Keyframe(0.1f, 1.15f), new Keyframe(0.25f, 0.95f), new Keyframe(1f, 0.05f)));
            size.y = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Constant(0f, 1f, 1f));
            size.z = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Constant(0f, 1f, 1f));
        }

        static void FadeOut(ParticleSystem ps, float from)
        {
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, from), new GradientAlphaKey(0f, 1f) });
            ParticleSystem.ColorOverLifetimeModule color = ps.colorOverLifetime;
            color.enabled = true;
            color.color = gradient;
        }

        static void Slow(ParticleSystem ps, float drag)
        {
            ParticleSystem.LimitVelocityOverLifetimeModule limit = ps.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.limit = 1000f;
            limit.dampen = 0f;
            limit.drag = drag;
            limit.multiplyDragByParticleSize = false;
            limit.multiplyDragByParticleVelocity = false;
        }

        static void Spin(ParticleSystem ps, float degrees)
        {
            ParticleSystem.RotationOverLifetimeModule spin = ps.rotationOverLifetime;
            spin.enabled = true;
            spin.z = new ParticleSystem.MinMaxCurve(-degrees * Mathf.Deg2Rad, degrees * Mathf.Deg2Rad);
        }

        static void Tumble(ParticleSystem ps)
        {
            const float fast = 7f;
            ParticleSystem.RotationOverLifetimeModule spin = ps.rotationOverLifetime;
            spin.enabled = true;
            spin.separateAxes = true;
            spin.x = spin.y = spin.z = new ParticleSystem.MinMaxCurve(-fast, fast);
            ParticleSystem.NoiseModule noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.5f;
            noise.frequency = 0.7f;
            noise.quality = ParticleSystemNoiseQuality.Low;
        }

        static void Stretch(ParticleSystemRenderer renderer, float length, float bySpeed)
        {
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = length;
            renderer.velocityScale = bySpeed;
        }

        // ------------------------------------------------------------------ materials

        public static Material TrailMaterial => trailMaterial != null ? trailMaterial : trailMaterial = Create("Toy Trail", ParticlePainter.Shape.Trail, false, 1f);

        /// <summary>A flat ring for marks on the floor. Copy it before tinting.</summary>
        public static Material RingMaterial => MaterialOf(Look.GroundRing);

        static Material MaterialOf(Look look)
        {
            Material found = SharedMaterials[(int)look];
            if (found != null) return found;
            return SharedMaterials[(int)look] = Create("Toy " + look, ShapeOf(look), IsAdditive(look), look == Look.Glow || look == Look.BeamGlow ? 1.7f : 1.2f);
        }

        static bool IsAdditive(Look look) => look == Look.Glow || look == Look.Streak || look == Look.BeamGlow;

        static ParticlePainter.Shape ShapeOf(Look look)
        {
            switch (look)
            {
                case Look.Puff: return ParticlePainter.Shape.Puff;
                case Look.Star: case Look.Halo: return ParticlePainter.Shape.Star;
                case Look.Burst: return ParticlePainter.Shape.Burst;
                case Look.Ring: case Look.GroundRing: return ParticlePainter.Shape.Ring;
                case Look.Drop: return ParticlePainter.Shape.Drop;
                case Look.Shard: return ParticlePainter.Shape.Shard;
                case Look.Chip: return ParticlePainter.Shape.Chip;
                case Look.Confetti: return ParticlePainter.Shape.Confetti;
                case Look.BeamBody: case Look.BeamGlow: return ParticlePainter.Shape.Beam;
                default: return ParticlePainter.Shape.Glow;
            }
        }

        /// <summary>Null when no particle shader is in the build; nothing is drawn then.</summary>
        static Material Create(string name, ParticlePainter.Shape shape, bool additive, float brightness)
        {
            // A saved template keeps the shader variant in player builds, as in ToyMaterials.
            Material template = Resources.Load<Material>(additive ? "Toy/ToyParticle" : "Toy/ToyParticleAlpha");
            Material material;
            if (template != null) material = new Material(template);
            else
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (shader == null) shader = Shader.Find("Sprites/Default");
                if (shader == null) return null;
                material = new Material(shader);
                Configure(material, additive);
            }
            material.name = name;
            material.hideFlags = HideFlags.DontSave;
            Texture2D texture = TextureOf(shape);
            material.mainTexture = texture;
            if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", additive ? new Color(brightness, brightness, brightness, 1f) : Color.white);
            return material;
        }

        /// <summary>The settings the two template materials need: transparent, no depth, both sides.</summary>
        public static void Configure(Material material, bool additive)
        {
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", additive ? 2f : 0f);
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            material.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Cull", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }

        static Texture2D TextureOf(ParticlePainter.Shape shape)
        {
            Texture2D texture = Textures[(int)shape];
            if (texture != null) return texture;
            const int size = 128;
            texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = "Toy " + shape, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.DontSave
            };
            texture.SetPixelData(ParticlePainter.Paint(shape, size), 0);
            texture.Apply(true, true);
            return Textures[(int)shape] = texture;
        }
    }
}
