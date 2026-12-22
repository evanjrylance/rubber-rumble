using TMPro;
using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// Floating comic words. One ready-made text per word, so playing one only moves it and never rebuilds a mesh.
    /// Used sparingly: a rest between words, two at a time.
    /// </summary>
    public sealed class ComicWords
    {
        public enum Word { Bonk, Pow, Wham, Kapow, Splat, Boing, Clang, Crash }

        static readonly string[] Texts = { "BONK!", "POW!", "WHAM!", "KAPOW!", "SPLAT!", "BOING!", "CLANG!", "CRASH!" };
        static readonly int[] Colors = { 0xFFC928, 0xFFFBF2, 0xFB7A28, 0xE84A4A, 0x2EC4B6, 0x4CC26A, 0x5AC8FF, 0xFF7BAC };
        const float Life = 0.75f, Rest = 0.9f;

        sealed class Entry
        {
            public Transform Transform;
            public Renderer Renderer;
            public float Age = 10f, Size, Tilt;
            public Vector3 Position;
        }

        readonly Entry[] entries = new Entry[Texts.Length];
        float rest;

        public ComicWords(Transform parent)
        {
            TMP_FontAsset font = TMP_Settings.defaultFontAsset;
            if (font == null || font.material == null) return; // the TextMeshPro essentials are not imported: no words
            var ink = new Material(font.material) { name = "Comic Words", hideFlags = HideFlags.DontSave };
            ink.EnableKeyword("UNDERLAY_ON"); // like the HUD: a variant that the TextMeshPro essentials keep in player builds
            ink.SetColor("_UnderlayColor", ToyMaterials.Rgb(0x24202B));
            ink.SetFloat("_UnderlayOffsetX", 0f);
            ink.SetFloat("_UnderlayOffsetY", -0.45f);
            ink.SetFloat("_UnderlayDilate", 0.8f);
            ink.SetFloat("_UnderlaySoftness", 0.03f);
            ink.SetFloat("_FaceDilate", 0.15f);

            for (int i = 0; i < entries.Length; i++)
            {
                var go = new GameObject(Texts[i]);
                go.transform.SetParent(parent, false);
                var text = go.AddComponent<TextMeshPro>();
                text.font = font;
                text.fontSharedMaterial = ink;
                text.rectTransform.sizeDelta = new Vector2(4f, 1f);
                text.fontSize = 4.6f;
                text.fontStyle = FontStyles.Bold | FontStyles.Italic;
                text.alignment = TextAlignmentOptions.Center;
                text.textWrappingMode = TextWrappingModes.NoWrap;
                text.color = ToyMaterials.Rgb(Colors[i]);
                text.text = Texts[i];
                text.ForceMeshUpdate();
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.enabled = false;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.sortingOrder = 10; // over the particles
                entries[i] = new Entry { Transform = go.transform, Renderer = renderer };
            }
        }

        /// <summary>False when it was too soon after the last word. important skips the rest.</summary>
        public bool Show(Word word, Vector3 position, float size, bool important = false)
        {
            Entry e = entries[(int)word];
            if (e == null || (rest > 0f && !important)) return false;
            int alive = 0;
            for (int i = 0; i < entries.Length; i++)
                if (entries[i].Age < Life) alive++;
            if (alive >= 2 || e.Age < Life) return false;
            rest = Rest;
            e.Age = 0f;
            e.Size = size;
            e.Tilt = Random.Range(-14f, 14f);
            e.Position = position;
            return true;
        }

        public void Tick(float dt, Transform camera)
        {
            rest -= dt;
            if (camera == null) return;
            for (int i = 0; i < entries.Length; i++)
            {
                Entry e = entries[i];
                if (e == null || (e.Age >= Life && !e.Renderer.enabled)) continue;
                e.Age += dt;
                bool on = e.Age < Life;
                if (e.Renderer.enabled != on) e.Renderer.enabled = on;
                if (!on) continue;

                // Overshoots, settles, shrinks away.
                float t = e.Age, scale = t < 0.09f ? Mathf.Lerp(0.3f, 1.3f, t / 0.09f) : t < 0.17f ? Mathf.Lerp(1.3f, 1f, (t - 0.09f) / 0.08f)
                    : t > Life - 0.16f ? Mathf.Max(0.05f, (Life - t) / 0.16f) : 1f;
                e.Transform.SetPositionAndRotation(e.Position + Vector3.up * (0.55f * (1f - Mathf.Exp(-4f * t))),
                    camera.rotation * Quaternion.Euler(0f, 0f, e.Tilt + 5f * Mathf.Sin(t * 24f) * Mathf.Exp(-6f * t)));
                float size = e.Size * scale;
                e.Transform.localScale = new Vector3(size, size, size);
            }
        }
    }
}
