using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Brawler
{
    /// <summary>A short key list at the left edge during the first seconds of the first match.</summary>
    sealed class ControlHints
    {
        const float Seconds = 18f, RowHeight = 46f, Width = 372f;

        // Text, first action, second action (or null)
        static readonly string[,] Rows =
        {
            { "Move", "Move", null }, { "Jump", "Jump", null }, { "Punch", "Jab", "Cross" }, { "Kick", "FrontKick", "Roundhouse" }, { "Block", "Block", null },
            { "Dodge", "Dodge", null }, { "Grab (hold)", "GrabLeft", "GrabRight" }, { "Lift, then throw", "Lift", null }
        };

        static readonly string[,] TouchRows =
        {
            { "Hold Punch", "Haymaker" }, { "Hold Kick", "Roundhouse" }, { "Grab, tap, tap", "Lift, throw" }, { "Swipe free spot", "Dodge" }, { "Hold free spot", "Block" }
        };

        static bool seen; // once per session

        readonly UiMotion motion;
        readonly TMP_Text[] keys = new TMP_Text[Rows.GetLength(0)];
        float left = Seconds;

        public static bool AreDue => !seen;

        public ControlHints(RectTransform canvas)
        {
            bool touch = TouchInput.IsActive;
            int count = touch ? TouchRows.GetLength(0) : Rows.GetLength(0);
            float capWidth = touch ? 206f : 150f;
            RectTransform root = UiKit.Box("Hints", canvas, UiKit.Fade(UiKit.PlumDark, 0.86f), 30f).rectTransform;
            var size = new Vector2(Width + capWidth - 150f, count * RowHeight + 28f);
            if (touch) UiKit.Place(root, UiKit.TopLeft, new Vector2(20f, -150f), size); // over the stick
            else UiKit.Place(root, UiKit.Left, new Vector2(24f, 60f), size);
            for (int i = 0; i < count; i++)
            {
                float y = -14f - i * RowHeight;
                Image cap = UiKit.Box("Key", root, UiKit.PlumLight, 12f);
                UiKit.Place(cap, UiKit.TopLeft, new Vector2(14f, y - 3f), new Vector2(capWidth, RowHeight - 6f));
                keys[i] = UiKit.Fill(UiKit.Label(cap.transform, "", 24f, UiKit.Yellow), 8f, 0f, 8f);
                TMP_Text label = UiKit.Label(root, touch ? TouchRows[i, 1] : Rows[i, 0], 26f, UiKit.Cream, TextAlignmentOptions.Left);
                UiKit.Place(label, UiKit.TopLeft, new Vector2(capWidth + 30f, y), new Vector2(Width - 194f, RowHeight));
            }
            root.SetAsFirstSibling(); // banners pass in front
            motion = UiMotion.On(root);
            motion.SlideFrom(new Vector2(-Width - 60f, 0f), 0.6f);
            Refresh();
        }

        public void Refresh()
        {
            if (TouchInput.IsActive)
            {
                for (int i = 0; i < TouchRows.GetLength(0) && keys[i] != null; i++)
                    keys[i].text = TouchRows[i, 0];
                return;
            }
            for (int i = 0; i < keys.Length && keys[i] != null; i++)
            {
                string first = KeybindManager.DisplayName(Rows[i, 1]), second = Rows[i, 2] != null ? KeybindManager.DisplayName(Rows[i, 2]) : first;
                keys[i].text = first == second ? first : first + " / " + second;
            }
        }

        /// <summary>Counts only while the player can fight. False when the list is gone for good.</summary>
        public bool Tick(float dt, bool fighting)
        {
            if (left > 0f)
            {
                if (!fighting) return true;
                seen = true;
                left -= dt;
                if (left <= 0f) motion.FadeTo(0f, 0.6f);
                return true;
            }
            if (!motion.IsHidden) return true;
            Object.Destroy(motion.gameObject);
            return false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() => seen = false;
    }
}
