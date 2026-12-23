using UnityEngine;

namespace Brawler
{
    /// <summary>Lets the iPhone tick: softly for a button, hard for hits that the player lands or takes. Silent elsewhere.</summary>
    static class TouchHaptics
    {
#if UNITY_IOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern void BrawlerHaptic(bool heavy, float strength);
#else
        static void BrawlerHaptic(bool heavy, float strength) { }
#endif

        public static void Button()
        {
            if (GameSettings.Vibration) BrawlerHaptic(false, 0.6f);
        }

        /// <summary>Damage of a hit, about 4 for a jab and 25 for a knockout blow.</summary>
        public static void Hit(float damage)
        {
            if (GameSettings.Vibration) BrawlerHaptic(true, Mathf.Clamp(0.35f + damage / 35f, 0.35f, 1f));
        }
    }
}
