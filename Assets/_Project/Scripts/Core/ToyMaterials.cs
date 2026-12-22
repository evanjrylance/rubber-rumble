using System.Collections.Generic;
using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// The one palette of the game: named materials with a soft vinyl-toy look. Models refer to them by name.
    /// Add new names to Table; never create one-off materials elsewhere.
    /// </summary>
    public static class ToyMaterials
    {
        public readonly struct Spec
        {
            public readonly Color Color;
            public readonly float Smoothness, Metallic, Glow;

            public Spec(int hex, float smoothness = 0.35f, float metallic = 0f, float glow = 0f)
            {
                Color = Rgb(hex);
                Smoothness = smoothness;
                Metallic = metallic;
                Glow = glow;
            }
        }

        static readonly Dictionary<string, Spec> Table = new Dictionary<string, Spec>
        {
            ["roof"] = new Spec(0x58557A, 0.2f), ["roof_line"] = new Spec(0x6B6890, 0.2f), ["roof_paint"] = new Spec(0xB7A6B4, 0.2f), ["parapet"] = new Spec(0x8C7C9E, 0.25f),
            ["hvac"] = new Spec(0x93A2B4, 0.4f), ["glass_clear"] = new Spec(0xD08A4C, 0.55f, 0f, 0.6f), ["glass_crack"] = new Spec(0xFFF2DC, 0.6f, 0f, 0.6f), ["window_lit"] = new Spec(0xFFAE52, 0.4f, 0f, 0.95f),
            ["building_near"] = new Spec(0x4A4368, 0.2f), ["building_mid"] = new Spec(0x5D5482, 0.15f), ["building_far"] = new Spec(0x786A9A, 0.1f), ["neon_pink"] = new Spec(0xFF5FA2, 0.4f, 0f, 3f),
            ["ring_canvas"] = new Spec(0x5577A8, 0.15f), ["ring_apron"] = new Spec(0x33406E, 0.25f), ["stand"] = new Spec(0x2C2648, 0.2f), ["stand_edge"] = new Spec(0x4B3F75, 0.25f),
            ["crowd_a"] = new Spec(0x54437A, 0.25f), ["crowd_b"] = new Spec(0x2F5C74, 0.25f), ["crowd_c"] = new Spec(0x7A4056, 0.25f), ["crowd_d"] = new Spec(0x8C6A5E, 0.25f), ["crowd_e"] = new Spec(0xB39A93, 0.25f), ["crowd_f"] = new Spec(0xB2832F, 0.25f), ["crowd_g"] = new Spec(0xA23C44, 0.25f),
            ["deck"] = new Spec(0x7B8494, 0.3f), ["cloud"] = new Spec(0xFFF7EE, 0.05f, 0f, 0.25f), ["city_ground"] = new Spec(0x8FA0A6, 0.1f), ["city_green"] = new Spec(0x7FAE86, 0.1f),
            ["white"] = new Spec(0xFFFBF2), ["cream"] = new Spec(0xFFE3B8), ["black"] = new Spec(0x24202B),
            ["red"] = new Spec(0xE84A4A), ["orange"] = new Spec(0xFB7A28), ["yellow"] = new Spec(0xFFC928),
            ["green"] = new Spec(0x4CC26A), ["teal"] = new Spec(0x2EC4B6), ["blue"] = new Spec(0x3A86FF),
            ["purple"] = new Spec(0x8A4FE8), ["pink"] = new Spec(0xFF7BAC), ["brown"] = new Spec(0x8B5A3C),
            ["skin"] = new Spec(0xF2B48C), ["leather"] = new Spec(0x6B4226, 0.45f), ["wood"] = new Spec(0xC98F55, 0.25f),
            ["wood_dark"] = new Spec(0x8A5C38, 0.25f), ["concrete"] = new Spec(0xA79F97, 0.15f), ["concrete_dark"] = new Spec(0x6F6A70, 0.15f),
            ["brick"] = new Spec(0xC4634A, 0.15f), ["asphalt"] = new Spec(0x4A4652, 0.15f), ["rubber_dark"] = new Spec(0x35303B, 0.3f),
            ["steel"] = new Spec(0xA9AFB8, 0.65f, 0.8f), ["steel_dark"] = new Spec(0x5E6470, 0.55f, 0.7f),
            ["gold"] = new Spec(0xF5B93A, 0.75f, 0.9f), ["brass"] = new Spec(0xD69A3E, 0.7f, 0.9f), ["rust"] = new Spec(0xB5603A, 0.25f, 0.2f),
            ["girder"] = new Spec(0xE8622C, 0.4f, 0.1f), ["canvas"] = new Spec(0xF1E4CF, 0.15f), ["glow_warm"] = new Spec(0xFFD27A, 0.4f, 0f, 3f),
            ["glow_red"] = new Spec(0xFF4538, 0.4f, 0f, 3f), ["glow_blue"] = new Spec(0x5AC8FF, 0.4f, 0f, 3f), ["glow_white"] = new Spec(0xFFF6E0, 0.4f, 0f, 3f)
        };

        static readonly Dictionary<string, Material> Made = new Dictionary<string, Material>();

        public static bool Has(string name) => Table.ContainsKey(name);

        /// <summary>Shared material. Unknown names give a loud pink one and a warning.</summary>
        public static Material Get(string name)
        {
            if (Made.TryGetValue(name, out Material found) && found != null) return found;
            if (!Table.TryGetValue(name, out Spec spec))
            {
                Debug.LogWarning("ToyMaterials has no '" + name + "'.");
                spec = new Spec(0xFF00FF);
            }
            Material material = Create(name, spec);
            Made[name] = material;
            return material;
        }

        /// <summary>A material of its own, for a colour that is not in the palette or that changes at runtime.</summary>
        public static Material Create(string name, Color color, float smoothness = 0.35f, float metallic = 0f, float glow = 0f)
        {
            // A saved template keeps the shader variants in player builds. Shader.Find covers a project without setup.
            Material template = Resources.Load<Material>(glow > 0f ? "Toy/ToyGlow" : "Toy/ToyBase");
            var material = template != null ? new Material(template) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.name = name;
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", metallic);
            if (glow > 0f)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", color * glow);
            }
            return material;
        }

        static Material Create(string name, in Spec spec) => Create(name, spec.Color, spec.Smoothness, spec.Metallic, spec.Glow);

        public static Color ColorOf(string name) => Table.TryGetValue(name, out Spec spec) ? spec.Color : Color.magenta;

        public static Color Rgb(int hex) => new Color(((hex >> 16) & 255) / 255f, ((hex >> 8) & 255) / 255f, (hex & 255) / 255f);
    }
}
