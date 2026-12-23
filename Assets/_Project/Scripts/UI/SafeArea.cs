using UnityEngine;

namespace Brawler
{
    /// <summary>Keeps an element out from under the notch, the round corners and the home bar of a phone.</summary>
    [DisallowMultipleComponent]
    sealed class SafeArea : MonoBehaviour
    {
        RectTransform rect;
        Rect shown = new Rect(-1f, 0f, 0f, 0f);

        /// <summary>For screenshots of a phone on a computer. Zero = ask the device.</summary>
        public static Rect Pretend { get; set; }

        /// <summary>The usable part of the screen, 0..1.</summary>
        public static Rect Normalized
        {
            get
            {
                if (Pretend.width > 0f) return Pretend;
#if UNITY_WEBGL && !UNITY_EDITOR
                if (Time.unscaledTime >= webNext)
                {
                    webNext = Time.unscaledTime + WebInterval;
                    float left = BrawlerSafeInset(0), top = BrawlerSafeInset(1), right = BrawlerSafeInset(2), bottom = BrawlerSafeInset(3);
                    web = Rect.MinMaxRect(left, bottom, 1f - right, 1f - top);
                }
                return web;
#else
                Rect safe = Screen.safeArea;
                if (Screen.width <= 0 || Screen.height <= 0 || safe.width <= 0f) return new Rect(0f, 0f, 1f, 1f);
                return new Rect(safe.x / Screen.width, safe.y / Screen.height, safe.width / Screen.width, safe.height / Screen.height);
#endif
            }
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        const float WebInterval = 0.5f;

        static Rect web = new Rect(0f, 0f, 1f, 1f);
        static float webNext;

        /// <summary>Part of the page that is unusable at one side: left, top, right, bottom. See Plugins/WebGL.</summary>
        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern float BrawlerSafeInset(int side);
#endif

        /// <summary>Fills the parent, minus the unusable edges.</summary>
        public static RectTransform Create(string name, Transform parent)
        {
            RectTransform area = UiKit.Fill(UiKit.Empty(name, parent));
            On(area);
            return area;
        }

        public static void On(RectTransform area)
        {
            var safe = area.gameObject.AddComponent<SafeArea>();
            safe.rect = area;
            safe.Apply();
        }

        void Update() => Apply();

        void Apply()
        {
            Rect now = Normalized;
            if (rect == null || now == shown) return;
            shown = now;
            rect.anchorMin = now.min;
            rect.anchorMax = now.max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() => Pretend = default;
    }
}
