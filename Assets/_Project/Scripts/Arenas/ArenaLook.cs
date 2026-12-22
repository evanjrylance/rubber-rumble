using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Brawler
{
    /// <summary>
    /// Light, sky, fog, reflections and colour grading of an arena. The only arena file that needs URP.
    /// The main colours come from ArenaPlan.Moods. The camera must have post-processing switched on.
    /// </summary>
    [DisallowMultipleComponent]
    public class ArenaLook : MonoBehaviour
    {
        ArenaDressing dressing;
        VolumeProfile profile;
        Material sky;
        Mesh shaft;
        ReflectionProbe probe;

        public static ArenaLook Apply(ArenaRuntime arena)
        {
            var look = new GameObject("Look").AddComponent<ArenaLook>();
            look.transform.SetParent(arena.transform, false);
            look.dressing = arena.GetComponent<ArenaDressing>();
            look.Build(arena.Definition.ArenaId);
            return look;
        }

        void Build(ArenaId arena)
        {
            Mood mood = ArenaPlan.Moods[(int)arena];
            Light sun = Directional("Sun", mood.Sun, mood.SunStrength, mood.SunPitch, mood.SunYaw);
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.85f;
            sun.shadowBias = 0.04f;
            sun.shadowNormalBias = 0.5f;
            RenderSettings.sun = sun;

            BuildSky(mood, -sun.transform.forward, arena);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = ToyMaterials.Rgb(mood.AmbientTop);
            RenderSettings.ambientEquatorColor = ToyMaterials.Rgb(mood.AmbientSide);
            RenderSettings.ambientGroundColor = ToyMaterials.Rgb(mood.AmbientBottom);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = ToyMaterials.Rgb(mood.Fog);
            RenderSettings.fogStartDistance = mood.FogStart;
            RenderSettings.fogEndDistance = mood.FogEnd;

            // At most three small lights each: a cool rim from behind and one or two colour accents.
            switch (arena)
            {
                case ArenaId.Rooftop:
                    Directional("Rim", 0x7FA0FF, 0.55f, 28f, 160f);
                    Point("Neon Glow", 0xFF6FA8, 14f, 13f, new Vector3(6.5f, 4.5f, 7.5f));
                    Point("Skylight Glow", 0xFFB65C, 2f, 5f, new Vector3(-2.2f, 0.7f, -1.5f));
                    Grade(0.12f, 12f, 14f, new Color(1f, 0.97f, 0.94f), 0.24f, 0.55f, 1.05f, 6f);
                    break;
                case ArenaId.OctagonRing:
                    Directional("Rim", 0x86A6FF, 0.5f, 30f, 165f);
                    Spot("Pink Spot", 0xFF5FA2, 170f, new Vector3(-7.5f, 7.5f, 4f), new Vector3(-0.8f, 0f, 0f), true);
                    Spot("Teal Spot", 0x47D7E8, 170f, new Vector3(7.5f, 7.5f, 4f), new Vector3(0.8f, 0f, 0f), true);
                    Shaft(new Vector3(-3.2f, 8.6f, 5.8f), Vector3.zero, new Color(1f, 0.92f, 0.75f, 0.13f));
                    Shaft(new Vector3(3.2f, 8.6f, 5.8f), Vector3.zero, new Color(1f, 0.92f, 0.75f, 0.13f));
                    Grade(0.18f, 14f, 16f, new Color(1f, 0.98f, 0.98f), 0.34f, 0.65f, 1f, 0f);
                    break;
                default:
                    Directional("Rim", 0xFFD9A6, 0.35f, 25f, 150f);
                    Point("Work Lamp", 0xFFC46B, 7f, 7f, new Vector3(5.4f, 3f, 3f));
                    Grade(0.08f, 10f, 12f, new Color(1f, 0.99f, 0.96f), 0.18f, 0.4f, 1.1f, 4f);
                    break;
            }
            BuildReflection();
            RenderSettings.skybox = sky != null ? sky : RenderSettings.skybox;
        }

        void OnDestroy()
        {
            if (profile != null)
            {
                foreach (VolumeComponent part in profile.components) Destroy(part);
                Destroy(profile);
            }
            if (sky != null)
            {
                if (RenderSettings.skybox == sky) RenderSettings.skybox = null;
                Destroy(sky);
            }
            if (shaft != null) Destroy(shaft);
        }

        // ------------------------------------------------------------------ sky

        void BuildSky(in Mood mood, Vector3 toSun, ArenaId arena)
        {
            var shader = Resources.Load<Shader>("Models/Arenas/ArenaSky");
            if (shader == null) return;
            sky = new Material(shader) { name = "Arena Sky" };
            sky.SetColor("_Top", ToyMaterials.Rgb(mood.SkyTop));
            sky.SetColor("_Horizon", ToyMaterials.Rgb(mood.SkyHorizon));
            sky.SetColor("_Bottom", ToyMaterials.Rgb(mood.SkyBottom));
            bool dark = arena == ArenaId.OctagonRing;
            sky.SetColor("_SunColor", dark ? Color.black : ToyMaterials.Rgb(mood.Sun));
            // The painted sun hangs low at the back, where the camera sees it. The real light stays higher for good shadows.
            Vector3 painted = arena == ArenaId.Rooftop ? new Vector3(-0.45f, 0.09f, 1f) : toSun;
            sky.SetVector("_SunDirection", painted.normalized);
            sky.SetFloat("_Clouds", dark ? 0f : 1f);
            sky.SetFloat("_Stars", arena == ArenaId.Rooftop ? 0.7f : 0f);
        }

        /// <summary>One small picture of the sky and the surroundings, taken once, for shiny things.</summary>
        void BuildReflection()
        {
            probe = new GameObject("Reflection").AddComponent<ReflectionProbe>();
            probe.transform.SetParent(transform, false);
            probe.transform.localPosition = Vector3.up * 2.5f;
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            probe.resolution = 128;
            probe.size = Vector3.one * 60f;
            probe.nearClipPlane = 0.3f;
            probe.farClipPlane = 150f;
            probe.shadowDistance = 0f;
            probe.intensity = 0.8f;
        }

        void Start()
        {
            // Everything stands by now, fighters do not matter in reflections.
            if (probe != null) probe.RenderProbe();
        }

        // ------------------------------------------------------------------ lights

        Light Directional(string name, int color, float strength, float pitch, float yaw)
        {
            Light light = NewLight(name, LightType.Directional, color, strength);
            light.transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
            return light;
        }

        void Point(string name, int color, float strength, float range, Vector3 position)
        {
            Light light = NewLight(name, LightType.Point, color, strength);
            light.range = range;
            light.transform.localPosition = position;
        }

        void Spot(string name, int color, float strength, Vector3 position, Vector3 target, bool visible)
        {
            Light light = NewLight(name, LightType.Spot, color, strength);
            light.range = 18f;
            light.spotAngle = 46f;
            light.innerSpotAngle = 26f;
            light.transform.localPosition = position;
            light.transform.rotation = Quaternion.LookRotation(target - position);
            if (!visible) return;
            Color tint = ToyMaterials.Rgb(color);
            tint.a = 0.16f;
            Shaft(position, target, tint);
        }

        Light NewLight(string name, LightType type, int color, float strength)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(transform, false);
            light.type = type;
            light.color = ToyMaterials.Rgb(color);
            light.intensity = strength;
            light.shadows = LightShadows.None;
            light.GetUniversalAdditionalLightData();
            return light;
        }

        void Shaft(Vector3 from, Vector3 to, Color color)
        {
            if (shaft == null) shaft = ArenaFade.Cone(0.25f, 3.1f, 10f);
            Material glow = ArenaFade.Create("Light Shaft", color, true, true);
            Transform cone = ArenaFade.Show("Light Shaft", transform, shaft, dressing != null ? dressing.Own(glow) : glow);
            cone.localPosition = from;
            cone.localRotation = Quaternion.LookRotation(to - from);
            cone.localScale = new Vector3(1f, 1f, (to - from).magnitude / 10f);
        }

        // ------------------------------------------------------------------ colour grading

        void Grade(float exposure, float contrast, float saturation, Color filter, float vignette, float bloom, float threshold, float temperature)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Arena Grade";

            // Neutral keeps toy colours saturated where ACES would bleach them.
            profile.Add<Tonemapping>().mode.Override(TonemappingMode.Neutral);

            var glow = profile.Add<Bloom>();
            glow.threshold.Override(threshold);
            glow.intensity.Override(bloom);
            glow.scatter.Override(0.62f);

            var color = profile.Add<ColorAdjustments>();
            color.postExposure.Override(exposure);
            color.contrast.Override(contrast);
            color.saturation.Override(saturation);
            color.colorFilter.Override(filter);

            var balance = profile.Add<WhiteBalance>();
            balance.temperature.Override(temperature);

            // Slightly cool shadows, slightly warm highlights.
            var tones = profile.Add<ShadowsMidtonesHighlights>();
            tones.shadows.Override(new Vector4(0.94f, 0.96f, 1.08f, 0f));
            tones.highlights.Override(new Vector4(1.04f, 1f, 0.95f, 0f));

            var frame = profile.Add<Vignette>();
            frame.color.Override(new Color(0.08f, 0.04f, 0.14f));
            frame.intensity.Override(vignette);
            frame.smoothness.Override(0.55f);

            var volume = gameObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 1f;
            volume.sharedProfile = profile;
        }
    }
}
