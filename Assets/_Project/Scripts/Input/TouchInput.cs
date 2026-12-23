using UnityEngine;

namespace Brawler
{
    /// <summary>The buttons of the touch pad.</summary>
    public enum TouchButton { Punch, Kick, Grab, Headbutt, Jump }

    /// <summary>
    /// What the thumbs do right now. The touch pad writes it, the player's input reads it next to keyboard and gamepad.
    /// Knows nothing about the interface, so tests can press buttons here too.
    /// </summary>
    public static class TouchInput
    {
        const float DeadZone = 0.14f, SprintAt = 0.97f, SprintUntil = 0.82f;
        const float DodgeSeconds = 0.18f; // the swipe steers this long, as long as the fighter remembers the press

        static readonly bool[] held = new bool[5], pressed = new bool[5];
        static Vector2 stick, dodge;
        static float dodgeUntil;
        static bool dodgePressed, tauntPressed, used;

        /// <summary>Tests and screenshots: behave like a phone.</summary>
        public static bool Forced { get; set; }

        /// <summary>The game is played on a touch screen: show the pad, and lay the interface out for thumbs.</summary>
        public static bool IsActive => Forced || used || Application.isMobilePlatform;

        /// <summary>-1..1 on both axes, camera relative like the gamepad stick.</summary>
        public static Vector2 Stick => Time.unscaledTime < dodgeUntil ? dodge : stick;
        /// <summary>The stick is pushed all the way.</summary>
        public static bool Sprint { get; private set; }
        /// <summary>A thumb rests on the free part of the button side.</summary>
        public static bool Block { get; set; }

        /// <summary>A finger touched the screen of a device that did not say it has one.</summary>
        internal static void NoticeTouch() => used = true;

        /// <summary>Deflection of the stick, 1 = at the rim.</summary>
        public static void SetStick(Vector2 raw)
        {
            float length = raw.magnitude;
            Sprint = length >= (Sprint ? SprintUntil : SprintAt);
            stick = length <= DeadZone ? Vector2.zero : raw / length * Mathf.InverseLerp(DeadZone, 0.9f, length);
        }

        public static void Press(TouchButton button) => held[(int)button] = pressed[(int)button] = true;
        public static void Release(TouchButton button) => held[(int)button] = false;
        public static bool IsHeld(TouchButton button) => held[(int)button];

        /// <summary>True once per press.</summary>
        public static bool Take(TouchButton button) => Take(ref pressed[(int)button]);

        /// <summary>Sidestep in this direction. Zero ducks.</summary>
        public static void Dodge(Vector2 direction)
        {
            dodge = Vector2.ClampMagnitude(direction, 1f);
            dodgeUntil = Time.unscaledTime + DodgeSeconds;
            dodgePressed = true;
        }

        public static bool TakeDodge() => Take(ref dodgePressed);

        public static void Taunt() => tauntPressed = true;
        public static bool TakeTaunt() => Take(ref tauntPressed);

        static bool Take(ref bool flag)
        {
            bool was = flag;
            flag = false;
            return was;
        }

        /// <summary>Every finger is off the screen.</summary>
        public static void Reset()
        {
            for (int i = 0; i < held.Length; i++) held[i] = pressed[i] = false;
            stick = dodge = Vector2.zero;
            dodgeUntil = 0f;
            Sprint = Block = dodgePressed = tauntPressed = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear()
        {
            Reset();
            Forced = used = false;
        }
    }
}
