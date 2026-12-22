using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// Playful movement for one interface element: springy scale and tilt, slide, shake and fade, in unscaled time.
    /// Sleeps when everything is at rest and allocates nothing while it runs.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UiMotion : MonoBehaviour
    {
        const float Stiffness = 420f, Damping = 24f, LongestStep = 1f / 30f;

        RectTransform rect;
        CanvasGroup group;
        Vector2 home, offset, offsetSpeed;
        float scale = 1f, scaleGoal = 1f, scaleSpeed;
        float tilt, tiltGoal, tiltSpeed;
        float alpha = 1f, alphaGoal = 1f, fadeSpeed = 8f;
        float shake, delay;

        /// <summary>The motion of this element, added on first use. Its current position becomes its home.</summary>
        public static UiMotion On(Component element)
        {
            if (element.TryGetComponent(out UiMotion motion)) return motion;
            motion = element.gameObject.AddComponent<UiMotion>();
            motion.rect = (RectTransform)element.transform;
            motion.home = motion.rect.anchoredPosition;
            motion.enabled = false;
            return motion;
        }

        /// <summary>Where the element rests.</summary>
        public Vector2 Home
        {
            get => home;
            set
            {
                if (home == value) return;
                home = value;
                Write();
            }
        }

        public float Alpha => alpha;
        /// <summary>Faded out and staying that way.</summary>
        public bool IsHidden => alpha <= 0f && alphaGoal <= 0f;

        /// <summary>Grows from nothing with an overshoot, after a delay.</summary>
        public UiMotion Pop(float wait = 0f)
        {
            scale = 0.001f;
            scaleSpeed = 0f;
            scaleGoal = 1f;
            delay = wait;
            return Wake();
        }

        /// <summary>Starts at an offset and springs home, after a delay.</summary>
        public UiMotion SlideFrom(Vector2 from, float wait = 0f)
        {
            offset = from;
            offsetSpeed = Vector2.zero;
            delay = wait;
            return Wake();
        }

        /// <summary>A kick to the size. 1 = strong.</summary>
        public void Punch(float strength)
        {
            scaleSpeed += strength * 9f;
            Wake();
        }

        /// <summary>A kick to the angle, in degrees per second.</summary>
        public void Wobble(float speed)
        {
            tiltSpeed += speed;
            Wake();
        }

        /// <summary>Rattles for a moment. Strength in units.</summary>
        public void Shake(float strength)
        {
            shake = Mathf.Max(shake, strength);
            Wake();
        }

        public void ScaleTo(float goal)
        {
            if (scaleGoal == goal) return;
            scaleGoal = goal;
            Wake();
        }

        /// <summary>The angle at rest.</summary>
        public UiMotion TiltTo(float degrees, bool instant = false)
        {
            tiltGoal = degrees;
            if (instant) tilt = degrees;
            return Wake();
        }

        public UiMotion FadeTo(float goal, float seconds = 0.15f)
        {
            if (group == null && !TryGetComponent(out group)) group = gameObject.AddComponent<CanvasGroup>();
            alphaGoal = goal;
            fadeSpeed = 1f / Mathf.Max(seconds, 0.001f);
            return Wake();
        }

        public UiMotion SetAlpha(float value)
        {
            FadeTo(value);
            alpha = value;
            return Wake();
        }

        /// <summary>Jumps to the end of every movement.</summary>
        public void Finish()
        {
            scale = scaleGoal;
            tilt = tiltGoal;
            alpha = alphaGoal;
            offset = offsetSpeed = Vector2.zero;
            scaleSpeed = tiltSpeed = shake = delay = 0f;
            Write();
            enabled = false;
        }

        UiMotion Wake()
        {
            enabled = true;
            Write();
            return this;
        }

        // A screen that closes halfway through must not reopen halfway through.
        void OnDisable()
        {
            if (rect != null && !gameObject.activeInHierarchy) Finish();
        }

        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, LongestStep);
            if (delay > 0f)
            {
                delay -= dt;
                return;
            }
            // Two half steps keep the stiff springs calm at low frame rates.
            for (int i = 0; i < 2; i++)
            {
                float h = dt * 0.5f;
                scaleSpeed += ((scaleGoal - scale) * Stiffness - scaleSpeed * Damping) * h;
                scale += scaleSpeed * h;
                tiltSpeed += ((tiltGoal - tilt) * Stiffness - tiltSpeed * Damping * 0.6f) * h;
                tilt += tiltSpeed * h;
                offsetSpeed += (offset * -Stiffness * 0.6f - offsetSpeed * Damping) * h;
                offset += offsetSpeed * h;
            }
            alpha = Mathf.MoveTowards(alpha, alphaGoal, fadeSpeed * dt);
            shake = Mathf.MoveTowards(shake, 0f, Mathf.Max(shake * 6f, 4f) * dt);

            bool resting = alpha == alphaGoal && shake == 0f
                && Mathf.Abs(scale - scaleGoal) < 0.001f && Mathf.Abs(scaleSpeed) < 0.01f
                && Mathf.Abs(tilt - tiltGoal) < 0.02f && Mathf.Abs(tiltSpeed) < 0.2f
                && offset.sqrMagnitude < 0.04f && offsetSpeed.sqrMagnitude < 1f;
            if (resting) Finish();
            else Write();
        }

        void Write()
        {
            Vector2 jitter = Vector2.zero;
            if (shake > 0f)
            {
                float t = Time.unscaledTime;
                jitter = new Vector2(Mathf.Sin(t * 91f), Mathf.Sin(t * 73f + 1f)) * shake;
            }
            rect.anchoredPosition = home + offset + jitter;
            float size = Mathf.Max(scale, 0.001f);
            rect.localScale = new Vector3(size, size, 1f);
            rect.localRotation = Quaternion.Euler(0f, 0f, tilt);
            if (group != null) group.alpha = alpha;
        }
    }
}
