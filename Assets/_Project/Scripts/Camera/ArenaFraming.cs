using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// Decides where the arena camera stands. Plain math without a scene: feed it the fighters, call Step once per
    /// frame, read Eye, Rotation and FieldOfView. The fit is exact: for a given view direction there is one closest
    /// camera position from which every fighter (plus a margin) is inside the picture.
    /// </summary>
    public sealed class ArenaFraming
    {
        public const int MaxSubjects = 16;

        struct Subject
        {
            public bool Used, InPlay, IsPlayer;
            public Vector3 Position;
            /// <summary>0 = ignored, 1 = must be in the picture.</summary>
            public float Interest;
            public float GoneFor;
        }

        // Tuning
        public float BaseFieldOfView = 42f;
        public float MinDistance = 6.2f, MaxDistance = 16f;
        public float NearPitch = 21f, FarPitch = 31f;
        /// <summary>Room around a fighter's hips (m).</summary>
        public float PlayerMargin = 1.7f, OtherMargin = 1.05f;
        /// <summary>0 = middle of the group, 1 = player in the centre.</summary>
        public float PlayerBias = 0.35f;
        public float MoveSeconds = 0.26f, ZoomOutSeconds = 0.32f, ZoomInSeconds = 0.9f;
        /// <summary>Somebody who leaves is followed this long, then forgotten during the fade.</summary>
        public float FollowOutSeconds = 0.55f, FadeSeconds = 0.6f;

        readonly Subject[] subjects = new Subject[MaxSubjects];
        Vector3 boundsMin = new Vector3(-8f, -1f, -7f), boundsMax = new Vector3(8f, 6f, 7f);
        float floor;

        Vector3 focus, focusVelocity;
        float distance = 10f, distanceVelocity, pitch = 26f, playerHold;
        bool placed;

        // Knockout punch-in
        Vector3 punchPoint;
        float punchTime = 10f, punchStrength, punchLevel;
        Vector3 punchShift;

        // Winner close-up
        Vector3 closePoint, closePointGoal, closeVelocity;
        float closeYaw, closeWeight;
        bool closeWanted;

        float trauma, shakeClock;

        public Vector3 Eye { get; private set; } = new Vector3(0f, 6f, -10f);
        public Quaternion Rotation { get; private set; } = Quaternion.Euler(28f, 0f, 0f);
        public float FieldOfView { get; private set; } = 42f;
        public float Distance => distance;
        public float Trauma => trauma;
        /// <summary>Camera shake, to be added in camera space. Zero without trauma.</summary>
        public Vector3 ShakeOffset { get; private set; }
        public Vector3 ShakeAngles { get; private set; }

        /// <summary>Fighters are only followed inside this box. The eye never sinks below the floor.</summary>
        public void SetArena(Vector3 min, Vector3 max, float floorHeight)
        {
            boundsMin = min;
            boundsMax = max;
            floor = floorHeight;
        }

        public void SetSubject(int slot, Vector3 position, bool inPlay, bool isPlayer)
        {
            if (!IsFinite(position)) return;
            ref Subject s = ref subjects[slot];
            if (inPlay || !s.Used) s.Position = position; // the match hides eliminated fighters far away
            s.Used = true;
            s.InPlay = inPlay;
            s.IsPlayer = isPlayer;
        }

        /// <summary>The fighter no longer exists. Its last place fades out of the picture.</summary>
        public void DropSubject(int slot)
        {
            subjects[slot].InPlay = false;
            subjects[slot].GoneFor = FollowOutSeconds;
        }

        /// <summary>The slot is free for somebody else.</summary>
        public void ClearSubject(int slot) => subjects[slot] = default;

        /// <summary>Jumps to the right place at once. zoom above 1 starts farther away and then drifts in.</summary>
        public void Snap(float aspect, float zoom = 1f)
        {
            for (int i = 0; i < MaxSubjects; i++) subjects[i].Interest = subjects[i].Used && subjects[i].InPlay ? 1f : 0f;
            closeWanted = false;
            closeWeight = 0f;
            punchLevel = 0f;
            punchShift = Vector3.zero;
            playerHold = 1f;
            for (int i = 0; i < 4; i++) // the look-down angle depends on the distance
            {
                Measure(aspect, BaseFieldOfView, out Vector3 goal, out float far);
                focus = goal;
                distance = far;
                pitch = PitchFor(distance);
            }
            distance = Mathf.Min(distance * zoom, MaxDistance);
            focusVelocity = Vector3.zero;
            distanceVelocity = 0f;
            placed = true;
            Compose(aspect);
        }

        /// <summary>Adds shake energy, 0..1.</summary>
        public void Shake(float amount) => trauma = Mathf.Clamp01(trauma + Mathf.Max(0f, amount));

        /// <summary>A short push toward a knockout.</summary>
        public void Punch(Vector3 point, float strength)
        {
            if (!IsFinite(point)) return;
            punchPoint = Limit(point, 0f);
            punchStrength = Mathf.Clamp01(strength);
            punchTime = 0f;
        }

        /// <summary>Glides to the winner's face. Call every frame while it lasts; facing turns the camera a little to the front.</summary>
        public void CloseUp(Vector3 point, Vector3 facing)
        {
            if (!IsFinite(point)) return;
            if (!closeWanted && closeWeight <= 0f)
            {
                closePoint = point;
                closeVelocity = Vector3.zero;
                facing.y = 0f;
                // Looking at the face means looking against its direction, but never walk around to the far side of the arena.
                closeYaw = facing.sqrMagnitude > 0.01f ? Mathf.Clamp(Mathf.Atan2(-facing.x, -facing.z) * Mathf.Rad2Deg, -50f, 50f) : 0f;
            }
            closePointGoal = Limit(point, 0.5f);
            closeWanted = true;
        }

        public void EndCloseUp() => closeWanted = false;

        /// <summary>dt = seconds the camera may move (0 = paused), shakeDt = real seconds for the shake (0 = paused).</summary>
        public void Step(float dt, float shakeDt, float aspect, float shakeScale)
        {
            StepShake(Mathf.Min(shakeDt, 0.1f), shakeScale);
            if (dt <= 0f) return;
            dt = Mathf.Min(dt, 0.1f);
            if (!placed) Snap(aspect);

            FadeInterests(dt);
            StepPunch(dt);
            closeWeight = Mathf.MoveTowards(closeWeight, closeWanted ? 1f : 0f, dt / (closeWanted ? 1.1f : 0.6f));
            if (closeWeight > 0f) closePoint = Vector3.SmoothDamp(closePoint, closePointGoal, ref closeVelocity, 0.2f, float.PositiveInfinity, dt);

            if (Measure(aspect, BaseFieldOfView, out Vector3 goal, out float far))
            {
                focus = Vector3.SmoothDamp(focus, goal, ref focusVelocity, MoveSeconds, float.PositiveInfinity, dt);
                distance = Mathf.SmoothDamp(distance, far, ref distanceVelocity, far > distance ? ZoomOutSeconds : ZoomInSeconds, float.PositiveInfinity, dt);
            }
            pitch = Mathf.Lerp(pitch, PitchFor(distance), 1f - Mathf.Exp(-3f * dt));
            Compose(aspect);
        }

        // ------------------------------------------------------------------ parts

        float PitchFor(float d) => Mathf.Lerp(NearPitch, FarPitch, Mathf.InverseLerp(MinDistance, MaxDistance, d));

        void FadeInterests(float dt)
        {
            bool playerInPlay = false;
            for (int i = 0; i < MaxSubjects; i++)
            {
                ref Subject s = ref subjects[i];
                if (!s.Used) continue;
                bool stays = s.InPlay && (s.IsPlayer || OutsideBy(s.Position) < 0.4f);
                s.GoneFor = stays ? 0f : s.GoneFor + dt;
                bool wanted = stays || (s.GoneFor < FollowOutSeconds && s.Interest > 0f);
                s.Interest = Mathf.MoveTowards(s.Interest, wanted ? 1f : 0f, dt / FadeSeconds);
                playerInPlay |= s.IsPlayer && s.InPlay;
            }
            // Ramps up, so a respawn on the other side is a fast pan and not a cut.
            playerHold = Mathf.MoveTowards(playerHold, playerInPlay ? 1f : 0f, dt / (playerInPlay ? 0.7f : 0.3f));
        }

        /// <summary>Best focus point and distance for the current look-down angle. False when there is nobody to look at.</summary>
        bool Measure(float aspect, float fov, out Vector3 goal, out float far)
        {
            goal = focus;
            far = distance;
            Vector3 anchor = Vector3.zero;
            float total = 0f;
            for (int i = 0; i < MaxSubjects; i++)
            {
                if (subjects[i].Interest <= 0f) continue;
                float weight = Mathf.SmoothStep(0f, 1f, subjects[i].Interest) * (subjects[i].IsPlayer ? 3f : 1f);
                anchor += Limit(subjects[i].Position, 0f) * weight;
                total += weight;
            }
            if (total <= 0.0001f) return false;
            anchor /= total;

            Axes(pitch, out Vector3 up, out Vector3 forward);
            Slopes(aspect, fov, out float slopeX, out float slopeY);
            float anchorZ = Vector3.Dot(anchor, forward);

            // Every fighter gives four half-planes. The camera is as near as all of them allow.
            float right = float.NegativeInfinity, left = float.NegativeInfinity, top = float.NegativeInfinity, bottom = float.NegativeInfinity;
            for (int i = 0; i < MaxSubjects; i++)
            {
                if (subjects[i].Interest <= 0f) continue;
                Place(i, anchor, up, forward, out float x, out float y, out float z, out float margin);
                right = Mathf.Max(right, x + margin - slopeX * z);
                left = Mathf.Max(left, -x + margin - slopeX * z);
                top = Mathf.Max(top, y + margin * 0.85f - slopeY * z);
                bottom = Mathf.Max(bottom, -y + margin * 0.7f - slopeY * z);
            }
            float eyeZ = Mathf.Min(-(right + left) / (2f * slopeX), -(top + bottom) / (2f * slopeY));
            far = Mathf.Clamp(anchorZ - eyeZ, MinDistance, MaxDistance);
            eyeZ = anchorZ - far;

            float eyeX = (right - left) * 0.5f, eyeY = (top - bottom) * 0.5f;
            int player = PlayerSlot();
            if (player >= 0)
            {
                // Lean toward the player as far as the others stay visible.
                Place(player, anchor, up, forward, out float px, out float py, out _, out _);
                eyeX = Lean(eyeX, px, right + slopeX * eyeZ, -(left + slopeX * eyeZ));
                eyeY = Lean(eyeY, py, top + slopeY * eyeZ, -(bottom + slopeY * eyeZ));
            }
            goal = new Vector3(eyeX, 0f, 0f) + up * eyeY + forward * anchorZ;
            return true;
        }

        float Lean(float middle, float player, float low, float high)
        {
            float wish = Mathf.Lerp(middle, player, PlayerBias);
            return low <= high ? Mathf.Clamp(wish, low, high) : wish;
        }

        void Place(int slot, Vector3 anchor, Vector3 up, Vector3 forward, out float x, out float y, out float z, out float margin)
        {
            float interest = Mathf.SmoothStep(0f, 1f, subjects[slot].Interest);
            Vector3 p = Vector3.Lerp(anchor, Limit(subjects[slot].Position, 0f), interest);
            x = p.x;
            y = Vector3.Dot(p, up);
            z = Vector3.Dot(p, forward);
            margin = (subjects[slot].IsPlayer ? PlayerMargin : OtherMargin) * interest;
        }

        /// <summary>Quick in, slow out, and smooth when knockouts follow each other.</summary>
        void StepPunch(float dt)
        {
            punchTime += dt;
            bool on = punchTime < 0.16f;
            float ease = 1f - Mathf.Exp(-(on ? 14f : 3.2f) * dt);
            Vector3 toward = new Vector3(punchPoint.x - focus.x, 0f, punchPoint.z - focus.z) * 0.35f;
            punchLevel = Mathf.Lerp(punchLevel, on ? punchStrength : 0f, ease);
            punchShift = Vector3.Lerp(punchShift, on ? Vector3.ClampMagnitude(toward, 1.1f) * punchStrength : Vector3.zero, ease);
        }

        void Compose(float aspect)
        {
            float fov = BaseFieldOfView * (1f - 0.17f * punchLevel);

            Axes(pitch, out Vector3 up, out Vector3 forward);
            Vector3 aim = focus + punchShift;
            aim = KeepPlayer(aim, up, forward, aspect, fov);
            Vector3 eye = aim - forward * distance;
            Quaternion rotation = Quaternion.Euler(pitch, 0f, 0f);

            float close = Mathf.SmoothStep(0f, 1f, closeWeight);
            if (close > 0f)
            {
                Quaternion closeRotation = Quaternion.Euler(12f, closeYaw, 0f);
                Vector3 closeEye = closePoint + new Vector3(0f, 0.3f, 0f) - closeRotation * Vector3.forward * 3.7f;
                eye = Vector3.Lerp(eye, closeEye, close);
                rotation = Quaternion.Slerp(rotation, closeRotation, close);
                fov = Mathf.Lerp(fov, 36f, close);
            }
            eye.y = Mathf.Max(eye.y, floor + 1.1f);
            Eye = eye;
            Rotation = rotation;
            FieldOfView = fov;
        }

        /// <summary>Whatever the smoothing does, the player stays inside the picture.</summary>
        Vector3 KeepPlayer(Vector3 aim, Vector3 up, Vector3 forward, float aspect, float fov)
        {
            int player = PlayerSlot(true);
            if (player < 0 || playerHold <= 0f) return aim;
            const float edge = 0.75f; // half a fighter and a little air
            Slopes(aspect, fov, out float slopeX, out float slopeY);
            Vector3 p = Limit(subjects[player].Position, 1.5f);
            float depth = Mathf.Max(2f, Vector3.Dot(p - aim, forward) + distance);
            float roomX = Mathf.Max(0f, slopeX * depth - edge), roomY = Mathf.Max(0f, slopeY * depth - edge);
            float dx = p.x - aim.x, dy = Vector3.Dot(p - aim, up);
            Vector3 push = new Vector3(dx - Mathf.Clamp(dx, -roomX, roomX), 0f, 0f) + up * (dy - Mathf.Clamp(dy, -roomY, roomY));
            return aim + push * Mathf.SmoothStep(0f, 1f, playerHold);
        }

        void StepShake(float dt, float scale)
        {
            if (dt <= 0f) return;
            trauma = Mathf.Max(0f, trauma - dt * 1.5f);
            shakeClock += dt;
            float power = trauma * trauma * scale;
            if (power <= 0f)
            {
                ShakeOffset = ShakeAngles = Vector3.zero;
                return;
            }
            ShakeOffset = new Vector3(Wobble(31f, 0.3f), Wobble(37f, 1.7f), 0f) * (0.16f * power);
            ShakeAngles = new Vector3(Wobble(29f, 2.9f) * 1.5f, Wobble(26f, 4.1f) * 1.5f, Wobble(23f, 5.3f) * 2.6f) * power;
        }

        /// <summary>Smooth noise, -1..1.</summary>
        float Wobble(float speed, float phase) =>
            0.6f * Mathf.Sin(shakeClock * speed + phase) + 0.4f * Mathf.Sin(shakeClock * speed * 1.73f + phase * 2.3f);

        /// <summary>evenOut: also while the player is out, so the camera lets go gently.</summary>
        int PlayerSlot(bool evenOut = false)
        {
            for (int i = 0; i < MaxSubjects; i++)
                if (subjects[i].Used && subjects[i].IsPlayer && (evenOut || subjects[i].InPlay)) return i;
            return -1;
        }

        static void Axes(float pitch, out Vector3 up, out Vector3 forward)
        {
            float s = Mathf.Sin(pitch * Mathf.Deg2Rad), c = Mathf.Cos(pitch * Mathf.Deg2Rad);
            up = new Vector3(0f, c, s);
            forward = new Vector3(0f, -s, c);
        }

        static void Slopes(float aspect, float fov, out float x, out float y)
        {
            y = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
            x = y * Mathf.Max(aspect, 0.3f);
        }

        Vector3 Limit(Vector3 p, float slack) => new Vector3(
            Mathf.Clamp(p.x, boundsMin.x - slack, boundsMax.x + slack),
            Mathf.Clamp(p.y, boundsMin.y - slack, boundsMax.y + slack),
            Mathf.Clamp(p.z, boundsMin.z - slack, boundsMax.z + slack));

        float OutsideBy(Vector3 p) => (p - Limit(p, 0f)).magnitude;

        static bool IsFinite(Vector3 v)
        {
            float sum = v.x + v.y + v.z;
            return !float.IsNaN(sum) && !float.IsInfinity(sum);
        }
    }
}
