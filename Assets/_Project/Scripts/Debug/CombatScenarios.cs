using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Brawler
{
    public enum CombatTest
    {
        Punches, Kicks, ClinchKnee, Headbutt, GrabAndRelease, LiftAndThrow, Suplex, BlockAndDodge, KnockoutLoop, LongBrawl
    }

    /// <summary>Outcome of one combat scenario.</summary>
    public class CombatReport
    {
        /// <summary>True only when the scenario ran to its end and nothing failed.</summary>
        public bool Passed;
        public readonly List<string> Failures = new List<string>();
        /// <summary>Measured numbers, one line per topic.</summary>
        public readonly List<string> Numbers = new List<string>();
        public int Steps, Hits, Knockouts, Grabs, Throws;
        public float PeakTorsoSpeed, PeakLimbSpeed, PeakJointSeparation, LongestDown;
        public string PeakSeparationAt = "";

        public override string ToString() =>
            $"{(Passed ? "PASSED" : "FAILED")} steps={Steps} hits={Hits} kos={Knockouts} grabs={Grabs} throws={Throws} " +
            $"torso={PeakTorsoSpeed:F1}m/s limb={PeakLimbSpeed:F1}m/s separation={PeakJointSeparation * 100f:F1}cm ({PeakSeparationAt}) longestDown={LongestDown:F1}s" +
            (Numbers.Count == 0 ? "" : "\n   " + string.Join("\n   ", Numbers)) +
            (Failures.Count == 0 ? "" : "\n - " + string.Join("\n - ", Failures));
    }

    /// <summary>
    /// Scripted fights that check the combat rules. A scenario builds its own two fighters and drives them only
    /// through SetCommand. Expects flat floor within about 40 m of the origin. Call Tick once after every physics
    /// step and Dispose at the end. The PlayMode tests and the headless check both run this class.
    /// </summary>
    public class CombatScenario : IDisposable
    {
        // Limits. Loosening one of these is a design decision, not a fix.
        public const float MaxJointSeparation = 0.06f; // m, own-rig joints only
        public const float MaxTorsoSpeed = 15f;        // m/s, hips to head, same as Phase 0
        public const float MaxLimbSpeed = 19.5f;       // m/s, the rig clamps at 20
        public const float MaxHeight = 4f;             // m, centre of any body part
        public const float MaxFloorDip = 0.05f;        // m, centre of a body part below the floor surface
        public const float MaxDownSeconds = 10f;       // knocked out, fallen or getting up without a break
        public const float MaxKOSeconds = 6f;
        public const float GetUpDeadline = 1.5f;       // s
        public const float UprightAngle = 35f;         // degrees
        public const float MinThrowDistance = 2f;      // m in the commanded direction
        public const float MaxThrowError = 30f;        // degrees
        public const float MinBlockCut = 0.60f, MaxBlockCut = 0.75f;
        const float LimpChestHeight = 0.45f;           // m, the chest joint stands at 0.74
        const float SettleSeconds = 0.5f;
        const int Attempts = 10, NeededHits = 8;

        /// <summary>One side of the fight with its bookkeeping.</summary>
        class Side
        {
            public string Name;
            public FighterCombat Fighter;
            public CombatCommand Command; // presses are cleared after every step, held buttons stay
            public readonly Vector3[] LastPositions = new Vector3[Bones.Count];
            public readonly float[] BelowFloor = new float[Bones.Count]; // s
            public float DownTime;
            public int Landed;
            // Long brawl
            public float NextDecision;
            public int Plan;
            public Vector3 Wander;
        }

        readonly Side a = new Side { Name = "A" }, b = new Side { Name = "B" };
        readonly Vector3 origin;
        readonly CombatTest test;
        readonly System.Random random;
        readonly MuscleProfileLibrarySO muscles;
        readonly StrikeLibrarySO strikes;
        readonly Stack<IEnumerator> script = new Stack<IEnumerator>();
        readonly HashSet<string> reported = new HashSet<string>();
        readonly List<HitInfo> hits = new List<HitInfo>(); // since the last ClearLog
        readonly List<float> knockouts = new List<float>();
        int grabs, releases, throws;
        ThrowInfo lastThrow;
        float time, stepTime;
        string stage = "";
        StrikeKind watched;
        bool began; // A started the watched strike
        bool disposed;

        public CombatReport Report { get; } = new CombatReport();
        public bool Finished { get; private set; }
        public FighterCombat FighterA => a.Fighter;
        public FighterCombat FighterB => b.Fighter;

        /// <param name="muscles">Null = built-in defaults, the same for the strikes.</param>
        public CombatScenario(CombatTest test, Vector3 origin = default, int seed = 1, MuscleProfileLibrarySO muscles = null, StrikeLibrarySO strikes = null)
        {
            this.test = test;
            this.origin = origin;
            random = new System.Random(seed);
            this.muscles = muscles != null ? muscles : MuscleProfileLibrarySO.CreateDefault();
            this.strikes = strikes != null ? strikes : StrikeLibrarySO.CreateDefault();
            CombatEvents.OnStrikeHit += OnHit;
            CombatEvents.OnKO += OnKO;
            CombatEvents.OnGrab += OnGrab;
            CombatEvents.OnGrabReleased += OnGrabReleased;
            CombatEvents.OnThrow += OnThrow;
            Spawn(2f);
            script.Push(Script(test));
        }

        /// <summary>Removes the fighters and stops listening. Safe to call twice.</summary>
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            CombatEvents.OnStrikeHit -= OnHit;
            CombatEvents.OnKO -= OnKO;
            CombatEvents.OnGrab -= OnGrab;
            CombatEvents.OnGrabReleased -= OnGrabReleased;
            CombatEvents.OnThrow -= OnThrow;
            Remove(a);
            Remove(b);
        }

        IEnumerator Script(CombatTest which)
        {
            switch (which)
            {
                case CombatTest.Punches: return Punches();
                case CombatTest.Kicks: return Kicks();
                case CombatTest.ClinchKnee: return ClinchKnee();
                case CombatTest.Headbutt: return Headbutt();
                case CombatTest.GrabAndRelease: return GrabAndRelease();
                case CombatTest.LiftAndThrow: return LiftAndThrow();
                case CombatTest.Suplex: return Suplex();
                case CombatTest.BlockAndDodge: return BlockAndDodge();
                case CombatTest.KnockoutLoop: return KnockoutLoop();
                default: return LongBrawl();
            }
        }

        // ------------------------------------------------------------------ one step

        /// <summary>Scripts are iterators: "yield return null" waits one physics step, yielding another iterator runs it first.</summary>
        public void Tick(float dt)
        {
            if (Finished) return;
            time += dt;
            stepTime = dt;
            Report.Steps++;

            // Nothing after an invalid number can be measured, so stop right here.
            if (!Check(a, dt) || !Check(b, dt)) { Finish(); return; }

            began |= IsStriking(watched);
            while (script.Count > 0)
            {
                if (!script.Peek().MoveNext()) script.Pop();
                else if (script.Peek().Current is IEnumerator inner) script.Push(inner);
                else break;
            }
            if (script.Count == 0) { Finish(); return; }
            Send(a);
            Send(b);
        }

        static void Send(Side side)
        {
            if (side.Fighter == null) return;
            side.Fighter.SetCommand(side.Command);
            CombatCommand c = side.Command;
            c.Jump = c.Jab = c.Cross = c.Overhand = c.FrontKick = c.Roundhouse = c.Headbutt = c.Dodge = false;
            side.Command = c;
        }

        void Finish()
        {
            Finished = true;
            Report.Passed = Report.Failures.Count == 0;
        }

        // ------------------------------------------------------------------ checks, every step

        bool Check(Side side, float dt)
        {
            FighterCombat fighter = side.Fighter;
            if (fighter == null) return true;
            RagdollRig rig = fighter.Rig;
            for (int i = 0; i < Bones.Count; i++)
            {
                Rigidbody body = rig.Bodies[i];
                var bone = (BoneId)i;
                Vector3 p = body.position, v = body.linearVelocity, w = body.angularVelocity;
                Quaternion q = body.rotation;
                if (!IsFinite(p.x + p.y + p.z + v.x + v.y + v.z + w.x + w.y + w.z + q.x + q.y + q.z + q.w))
                {
                    Fail("nan", $"{side.Name} {Bones.Name(bone)} has an invalid position or speed");
                    return false;
                }

                float speed = v.magnitude;
                bool torso = bone <= BoneId.Head;
                if (torso) Report.PeakTorsoSpeed = Mathf.Max(Report.PeakTorsoSpeed, speed);
                else Report.PeakLimbSpeed = Mathf.Max(Report.PeakLimbSpeed, speed);
                if (speed > (torso ? MaxTorsoSpeed : MaxLimbSpeed)) Fail("speed" + bone, $"{side.Name} {Bones.Name(bone)} flies at {speed:F1} m/s");

                // Catches the controller's emergency reset, which would otherwise hide an explosion.
                float moved = (p - side.LastPositions[i]).magnitude;
                if (moved > 20f * dt + 0.1f) Fail("teleport", $"{side.Name} {Bones.Name(bone)} jumped {moved:F2} m in one step");
                side.LastPositions[i] = p;

                float height = body.worldCenterOfMass.y - origin.y;
                // A fast limb may dip in for a step or two before the solver pushes it out again.
                side.BelowFloor[i] = height < 0f ? side.BelowFloor[i] + dt : 0f;
                if (height < -MaxFloorDip || side.BelowFloor[i] > 0.1f) Fail("floor", $"{side.Name} {Bones.Name(bone)} sank {-height:F2} m below the floor");
                if (height > MaxHeight) Fail("launch", $"{side.Name} {Bones.Name(bone)} was thrown {height:F1} m up");

                ConfigurableJoint joint = rig.Joint(bone);
                if (joint == null)
                {
                    if (i > 0) Fail("joint" + i, $"{side.Name} lost the joint of {Bones.Name(bone)}");
                    continue;
                }
                Rigidbody parent = joint.connectedBody;
                float gap = (p + q * joint.anchor - (parent.position + parent.rotation * joint.connectedAnchor)).magnitude;
                if (gap > Report.PeakJointSeparation)
                {
                    Report.PeakJointSeparation = gap;
                    Report.PeakSeparationAt = $"{side.Name} {Bones.Name(bone)} at {time:F2} s";
                }
                if (gap > MaxJointSeparation) Fail("gap" + bone, $"{side.Name} {Bones.Name(bone)} is pulled {gap * 100f:F1} cm out of its joint");
            }

            FighterState s = fighter.GetState();
            CheckRange(side, "health", s.Health, s.MaxHealth);
            CheckRange(side, "stamina", s.Stamina, s.MaxStamina);
            CheckRange(side, "grip", s.Grip, s.MaxGrip);

            side.DownTime = IsDown(side) ? side.DownTime + dt : 0f;
            Report.LongestDown = Mathf.Max(Report.LongestDown, side.DownTime);
            if (side.DownTime > MaxDownSeconds) Fail("stuck", $"{side.Name} has been down for {MaxDownSeconds:F0} s ({s.Body}, wake-up in {s.KOTimeLeft:F1} s)");
            return true;
        }

        void CheckRange(Side side, string what, float value, float max)
        {
            // The comparison is written so that NaN fails as well.
            if (!(value >= 0f && value <= max + 0.001f) || !(max > 0f)) Fail(what, $"{side.Name} {what} is {value} of {max}");
        }

        /// <summary>Each kind of failure is reported once per stage, with the moment it first happened.</summary>
        void Fail(string key, string message)
        {
            if (reported.Add(key + stage)) Report.Failures.Add($"{time:F2} s, {(stage.Length > 0 ? stage : test.ToString())}: {message}");
        }

        void Note(string line) => Report.Numbers.Add(line);

        static bool IsFinite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);

        // ------------------------------------------------------------------ events

        bool Ours(FighterCombat fighter) => fighter != null && (fighter == a.Fighter || fighter == b.Fighter);

        void OnHit(HitInfo hit)
        {
            if (!Ours(hit.Attacker) || hit.Strike == null) return;
            hits.Add(hit);
            Report.Hits++;
            if (hit.Attacker == hit.Target) Fail("self", "a fighter hit itself");
            (hit.Attacker == a.Fighter ? a : b).Landed++;
        }

        void OnKO(FighterCombat fighter, float seconds)
        {
            if (!Ours(fighter)) return;
            knockouts.Add(seconds);
            Report.Knockouts++;
            if (!(seconds > 0f && seconds <= MaxKOSeconds + 0.001f)) Fail("kotime", $"a knockout was announced with {seconds:F2} s, the limit is {MaxKOSeconds:F0} s");
        }

        void OnGrab(FighterCombat fighter, Rigidbody body)
        {
            if (!Ours(fighter)) return;
            grabs++;
            Report.Grabs++;
            if (body == null) Fail("grabnull", "OnGrab was sent without a body");
        }

        void OnGrabReleased(FighterCombat fighter)
        {
            if (Ours(fighter)) releases++;
        }

        void OnThrow(ThrowInfo info)
        {
            if (!Ours(info.Thrower)) return;
            throws++;
            Report.Throws++;
            lastThrow = info;
        }

        void ClearLog()
        {
            hits.Clear();
            knockouts.Clear();
            grabs = releases = throws = 0;
            lastThrow = default;
        }

        int CountHits(StrikeKind kind)
        {
            int count = 0;
            foreach (HitInfo hit in hits)
                if (hit.Attacker == a.Fighter && hit.Strike.Kind == kind) count++;
            return count;
        }

        // ------------------------------------------------------------------ fighters

        /// <summary>Two fresh fighters. A stands at the origin, B in front of it (+Z), both facing each other unless a yaw is given.</summary>
        void Spawn(float distance, float yawA = 0f, float yawB = 180f)
        {
            Remove(a);
            Remove(b);
            Create(a, origin, yawA);
            Create(b, origin + Vector3.forward * distance, yawB);
            ClearLog();
        }

        void Create(Side side, Vector3 position, float yaw)
        {
            GameObject root = RagdollRigFactory.Build(position, Quaternion.Euler(0f, yaw, 0f), muscles, false);
            root.name = "Fighter " + side.Name;
            side.Fighter = FighterCombat.Attach(root, strikes);
            side.Command = default;
            side.DownTime = 0f;
            Array.Clear(side.BelowFloor, 0, Bones.Count);
            for (int i = 0; i < Bones.Count; i++) side.LastPositions[i] = side.Fighter.Rig.Bodies[i].position;
        }

        static void Remove(Side side)
        {
            if (side.Fighter == null) { side.Fighter = null; return; }
            // Switching it off takes it out of the physics now, Destroy only does that at the end of the frame.
            side.Fighter.gameObject.SetActive(false);
            Object.Destroy(side.Fighter.gameObject);
            side.Fighter = null;
        }

        static Vector3 Center(Side side) => side.Fighter.Rig.CenterOfMass;

        static bool IsDown(Side side) =>
            side.Fighter.Controller.State == RagdollState.KO || side.Fighter.Controller.State == RagdollState.GettingUp;

        static bool IsUpright(Side side) => side.Fighter.Controller.UprightAngle < UprightAngle
            && side.Fighter.Rig.Body(BoneId.Hips).position.y > FighterRigDefinition.StandingHipsHeight * 0.8f;

        /// <summary>Flat direction from one fighter to the other.</summary>
        static Vector3 Toward(Side from, Side to)
        {
            Vector3 d = to.Fighter.Rig.Body(BoneId.Hips).position - from.Fighter.Rig.Body(BoneId.Hips).position;
            d.y = 0f;
            return d.sqrMagnitude > 0.0001f ? d.normalized : Vector3.forward;
        }

        static float Gap(Side from, Side to)
        {
            Vector3 d = to.Fighter.Rig.Body(BoneId.Hips).position - from.Fighter.Rig.Body(BoneId.Hips).position;
            d.y = 0f;
            return d.magnitude;
        }

        /// <summary>Everything except the two rigs' own 22 joints. Must be 0 when nobody holds anybody.</summary>
        int ExtraJoints() => ExtraJoints(a) + ExtraJoints(b);

        static int ExtraJoints(Side side) =>
            side.Fighter == null ? 0 : side.Fighter.GetComponentsInChildren<Joint>(true).Length - (Bones.Count - 1);

        IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds; t += stepTime) yield return null;
        }

        IEnumerator WaitUntil(Func<bool> condition, float timeout)
        {
            for (float t = 0f; t < timeout && !condition(); t += stepTime) yield return null;
        }

        /// <summary>Evenly spread, but not in order: 0..1 for attempt 0..count-1.</summary>
        static float Spread(int attempt, int count, int stride) => count < 2 ? 0f : attempt * stride % count / (float)(count - 1);

        // ------------------------------------------------------------------ strikes

        IEnumerator Punches()
        {
            yield return Strikes(StrikeKind.Jab, 0.65f, 1.0f, 25f, PressJab);
            yield return Strikes(StrikeKind.Cross, 0.65f, 1.0f, 25f, PressJabTwice);
            yield return Strikes(StrikeKind.Overhand, 0.65f, 0.95f, 25f, PressOverhand);
        }

        IEnumerator Kicks()
        {
            yield return Strikes(StrikeKind.FrontKick, 0.7f, 1.0f, 20f, PressKick);
            yield return Strikes(StrikeKind.Roundhouse, 1.1f, 1.6f, 20f, WalkAndKick);
            yield return Strikes(StrikeKind.Dropkick, 1.9f, 2.5f, 10f, RunJumpAndKick);
        }

        IEnumerator Headbutt() => Strikes(StrikeKind.Headbutt, 0.5f, 0.75f, 20f, PressHeadbutt);

        IEnumerator PressJab()
        {
            a.Command.Jab = true;
            yield return null;
        }

        IEnumerator PressOverhand()
        {
            a.Command.Overhand = true;
            yield return null;
        }

        IEnumerator PressKick()
        {
            a.Command.FrontKick = true;
            yield return null;
        }

        IEnumerator PressHeadbutt()
        {
            a.Command.Headbutt = true;
            yield return null;
        }

        /// <summary>Jab, then keeps tapping until the cross comes out.</summary>
        IEnumerator PressJabTwice()
        {
            a.Command.Jab = true;
            yield return Wait(0.1f);
            for (float t = 0f; t < 0.7f && !IsStriking(StrikeKind.Cross); t += 0.1f)
            {
                a.Command.Jab = true;
                yield return Wait(0.1f);
            }
        }

        IEnumerator WalkAndKick()
        {
            a.Command.Move = Toward(a, b);
            yield return Wait(0.2f);
            yield return WaitUntil(() => Gap(a, b) < 0.95f, 1.5f);
            a.Command.Move = Toward(a, b);
            a.Command.Roundhouse = true;
            yield return Wait(0.2f);
            a.Command.Move = Vector3.zero;
        }

        IEnumerator RunJumpAndKick()
        {
            a.Command.Move = Toward(a, b);
            a.Command.Sprint = true;
            yield return Wait(0.15f);
            yield return WaitUntil(() => Gap(a, b) < 1.6f, 1.5f);
            a.Command.Jump = true;
            yield return null;
            yield return null;
            a.Command.FrontKick = true;
            yield return Wait(0.3f);
            a.Command.Move = Vector3.zero;
            a.Command.Sprint = false;
        }

        bool IsStriking(StrikeKind kind) =>
            a.Fighter != null && a.Fighter.Strikes.IsAttacking && a.Fighter.Strikes.Current != null && a.Fighter.Strikes.Current.Kind == kind;

        /// <summary>Ten fresh attempts from different distances and angles against a target that stands still.</summary>
        IEnumerator Strikes(StrikeKind kind, float near, float far, float angle, Func<IEnumerator> perform)
        {
            int landed = 0, started = 0;
            float minDamage = float.MaxValue, maxDamage = 0f, minSpeed = float.MaxValue, maxSpeed = 0f;
            string missed = "";
            for (int i = 0; i < Attempts; i++)
            {
                float distance = Mathf.Lerp(near, far, Spread(i, Attempts, 7));
                float yaw = Mathf.Lerp(-angle, angle, Spread(i, Attempts, 3));
                stage = $"{kind} {distance:F2} m {yaw:F0} deg";
                Spawn(distance, yaw);
                yield return Wait(SettleSeconds);
                float healthBefore = b.Fighter.GetState().Health;

                watched = kind;
                began = false;
                yield return perform();
                yield return Wait(1.5f);

                if (began) started++;
                int count = CountHits(kind);
                if (count > 1) Fail("double", $"one {kind} hit {count} times");
                if (count == 0) missed += $" {distance:F2}m/{yaw:F0}deg{(began ? "" : "(never started)")}";
                else landed++;

                float total = 0f;
                foreach (HitInfo hit in hits)
                {
                    total += hit.Damage;
                    if (hit.Target != b.Fighter) Fail("target", $"{hit.Strike.Kind} hit the wrong fighter");
                    if (hit.Strike.Kind != kind) continue;
                    if (!(hit.Damage > 0f)) Fail("nodamage", $"{kind} landed with {hit.Damage} damage at {hit.Speed:F1} m/s");
                    if (Mathf.Abs(hit.Direction.magnitude - 1f) > 0.01f) Fail("direction", $"{kind} push direction has length {hit.Direction.magnitude:F2}");
                    minDamage = Mathf.Min(minDamage, hit.Damage);
                    maxDamage = Mathf.Max(maxDamage, hit.Damage);
                    minSpeed = Mathf.Min(minSpeed, hit.Speed);
                    maxSpeed = Mathf.Max(maxSpeed, hit.Speed);
                }
                float lost = healthBefore - b.Fighter.GetState().Health;
                if (knockouts.Count == 0 && Mathf.Abs(lost - total) > 0.5f) Fail("health", $"hits reported {total:F1} damage but {lost:F1} health was lost");
                if (IsDown(a) && kind != StrikeKind.Dropkick) Fail("fell", $"the attacker fell over ({a.Fighter.Controller.State})");
            }
            stage = kind.ToString();
            Note($"{kind}: started {started}/{Attempts}, landed {landed}/{Attempts}"
                + (landed > 0 ? $", damage {minDamage:F1}-{maxDamage:F1}, speed {minSpeed:F1}-{maxSpeed:F1} m/s" : "")
                + (missed.Length > 0 ? ", missed" + missed : ""));
            if (landed < NeededHits) Fail("landed", $"landed {landed} of {Attempts}, needs {NeededHits}. Missed:{missed}");
        }

        // ------------------------------------------------------------------ clinch and grabs

        /// <summary>Holds both grab buttons until both hands are on the opponent.</summary>
        IEnumerator Clinch(float timeout = 2f)
        {
            a.Command.GrabLeft = a.Command.GrabRight = true;
            yield return WaitUntil(() => a.Fighter.Grabs.IsClinching, timeout);
        }

        void LetGo()
        {
            a.Command.GrabLeft = a.Command.GrabRight = a.Command.Lift = false;
        }

        IEnumerator ClinchKnee()
        {
            int clinched = 0, landed = 0;
            float minDamage = float.MaxValue, maxDamage = 0f;
            for (int i = 0; i < Attempts; i++)
            {
                float distance = Mathf.Lerp(0.55f, 0.75f, Spread(i, Attempts, 7));
                stage = $"ClinchKnee {i + 1}";
                Spawn(distance, Mathf.Lerp(-15f, 15f, Spread(i, Attempts, 3)));
                yield return Wait(SettleSeconds);
                yield return Clinch();
                if (!a.Fighter.Grabs.IsClinching)
                {
                    Fail("clinch", $"no clinch within 2 s from {distance:F2} m");
                    continue;
                }
                clinched++;
                yield return Wait(0.2f);
                a.Command.Jab = i % 2 == 0;
                a.Command.FrontKick = i % 2 == 1; // both buttons must give the knee
                yield return Wait(1f);
                int count = CountHits(StrikeKind.ClinchKnee);
                if (count > 1) Fail("double", $"one knee hit {count} times");
                if (hits.Count > count) Fail("kind", $"{hits[0].Strike.Kind} came out instead of a knee");
                if (count == 0) continue;
                landed++;
                float damage = hits.Find(h => h.Strike.Kind == StrikeKind.ClinchKnee).Damage;
                if (!(damage > 0f)) Fail("nodamage", "the knee did no damage");
                minDamage = Mathf.Min(minDamage, damage);
                maxDamage = Mathf.Max(maxDamage, damage);
            }
            stage = "ClinchKnee";
            Note($"ClinchKnee: clinched {clinched}/{Attempts}, landed {landed}/{Attempts}" + (landed > 0 ? $", damage {minDamage:F1}-{maxDamage:F1}" : ""));
            if (landed < NeededHits) Fail("landed", $"landed {landed} of {Attempts}, needs {NeededHits}");
        }

        IEnumerator GrabAndRelease()
        {
            int held = 0;
            float worstAfter = 0f, slowest = 0f;
            for (int i = 0; i < 9; i++)
            {
                bool left = i % 3 != 1, right = i % 3 != 0; // left, right, both
                stage = $"Grab {i + 1} ({(left && right ? "both" : left ? "left" : "right")})";
                Spawn(Mathf.Lerp(0.55f, 0.8f, Spread(i, 9, 5)), Mathf.Lerp(-15f, 15f, Spread(i, 9, 2)));
                yield return Wait(SettleSeconds);
                if (ExtraJoints() != 0) Fail("before", $"{ExtraJoints()} extra joints before the first grab");

                a.Command.GrabLeft = left;
                a.Command.GrabRight = right;
                float start = time;
                yield return WaitUntil(() => a.Fighter.Grabs.IsGrabbing && (!left || !right || a.Fighter.Grabs.IsClinching), 2f);
                if (!a.Fighter.Grabs.IsGrabbing) { Fail("grab", "nothing grabbed within 2 s"); continue; }
                held++;
                slowest = Mathf.Max(slowest, time - start);
                if (left && right && !a.Fighter.Grabs.IsClinching) Fail("clinch", "both hands never held on together");
                if (grabs == 0) Fail("event", "OnGrab was not sent");
                if (ExtraJoints() == 0) Fail("nojoint", "holding without a joint");
                if (a.Fighter.Grabs.HeldFighter != b.Fighter) Fail("held", "HeldFighter is not the opponent");

                // Drag the opponent a little, then let go while moving.
                a.Command.Move = Vector3.back * 0.6f;
                yield return Wait(0.8f);
                a.Command.Move = Vector3.zero;
                LetGo();
                yield return Wait(0.1f);
                if (a.Fighter.Grabs.IsGrabbing) Fail("release", "still grabbing 0.1 s after letting go");
                if (ExtraJoints() != 0) Fail("leftover", $"{ExtraJoints()} joints left after letting go");
                if (releases == 0) Fail("releaseevent", "OnGrabReleased was not sent");
                if (releases > grabs) Fail("events", $"{releases} releases for {grabs} grabs");

                for (float t = 0f; t < 1f; t += stepTime)
                {
                    foreach (Rigidbody body in b.Fighter.Rig.Bodies) worstAfter = Mathf.Max(worstAfter, body.linearVelocity.magnitude);
                    yield return null;
                }
                if (worstAfter > 6f) Fail("explode", $"a part moves at {worstAfter:F1} m/s after the release");
                if (IsDown(a) || IsDown(b)) Fail("down", "a plain grab and release knocked somebody down");
            }
            Note($"Grab: held {held}/9, slowest reach {slowest:F2} s, fastest part after release {worstAfter:F1} m/s");
            yield return HeldFighterVanishes(true);
            yield return HeldFighterVanishes(false);
        }

        /// <summary>The other fighter is destroyed or switched off in the middle of a hold.</summary>
        IEnumerator HeldFighterVanishes(bool destroy)
        {
            stage = destroy ? "Held fighter destroyed" : "Held fighter disabled";
            Spawn(0.65f);
            yield return Wait(SettleSeconds);
            yield return Clinch();
            if (!a.Fighter.Grabs.IsGrabbing) { Fail("grab", "nothing grabbed within 2 s"); yield break; }
            GameObject gone = b.Fighter.gameObject;
            b.Fighter = null;
            if (destroy) Object.Destroy(gone);
            else gone.SetActive(false);
            yield return Wait(0.2f);
            if (a.Fighter.Grabs.HeldFighter != null) Fail("held", "still reports a held fighter");
            if (a.Fighter.Grabs.IsGrabbing) Fail("holding", "still holds on to nothing");
            LetGo();
            yield return Wait(0.5f);
            if (ExtraJoints(a) != 0) Fail("leftover", $"{ExtraJoints(a)} joints left");
            if (IsDown(a)) Fail("down", "the grabber fell over");
            if (!destroy) Object.Destroy(gone);
        }

        // ------------------------------------------------------------------ throws

        IEnumerator LiftAndThrow()
        {
            var directions = new[] { Vector3.forward, Vector3.right, Vector3.left, Vector3.forward };
            string distances = "", heights = "";
            for (int i = 0; i < directions.Length; i++)
            {
                Vector3 direction = directions[i];
                stage = $"Throw {i + 1} toward {direction}";
                Spawn(0.65f);
                yield return Wait(SettleSeconds);
                yield return Clinch();
                if (!a.Fighter.Grabs.IsClinching) { Fail("clinch", "no clinch within 2 s"); continue; }
                a.Command.Lift = true;

                float height = -1f, liftTime = 0f;
                for (; liftTime < 2f; liftTime += stepTime)
                {
                    height = Mathf.Max(height, Center(b).y - Center(a).y);
                    if (a.Fighter.Grabs.IsLifting && IsOverhead()) break;
                    yield return null;
                }
                heights += $" {height:F2}m/{liftTime:F2}s";
                if (!IsOverhead())
                {
                    Fail("overhead", $"not overhead after 2 s: target centre {Center(b).y:F2} m, thrower's neck {a.Fighter.Rig.Body(BoneId.Head).position.y:F2} m, lifting {a.Fighter.Grabs.IsLifting}");
                    continue;
                }

                // Turn toward the commanded direction, then let go.
                a.Command.Move = direction;
                yield return WaitUntil(() => Vector3.Angle(a.Fighter.Controller.Facing, direction) < 8f, 1.5f);
                yield return Wait(0.15f);
                if (!a.Fighter.Grabs.IsLifting) { Fail("dropped", "dropped the target while turning"); continue; }
                yield return Fly(direction, false);
                distances += $" {flown:F1}m/{flownError:F0}deg";
            }
            Note($"Throw: lift{heights}, flew{distances}");
        }

        bool IsOverhead() => Center(b).y > a.Fighter.Rig.Body(BoneId.Head).position.y;

        float flown, flownError;

        /// <summary>Lets go and measures how far the target gets before it lies still.</summary>
        IEnumerator Fly(Vector3 direction, bool suplex)
        {
            Vector3 from = Center(b);
            LetGo();
            yield return Wait(0.1f);
            a.Command.Move = Vector3.zero;
            yield return Wait(1.9f);
            Vector3 path = Center(b) - from;
            path.y = 0f;
            flown = Vector3.Dot(path, direction);
            flownError = Vector3.Angle(path, direction);
            if (throws != 1) Fail("event", $"OnThrow was sent {throws} times");
            else if (lastThrow.Target != b.Fighter || lastThrow.Suplex != suplex) Fail("info", $"OnThrow reports suplex {lastThrow.Suplex}");
            if (flown < MinThrowDistance) Fail("distance", $"flew {flown:F2} m, needs {MinThrowDistance:F0} m");
            if (flownError > MaxThrowError) Fail("direction", $"flew {flownError:F0} deg off the commanded direction");
            if (ExtraJoints() != 0) Fail("leftover", $"{ExtraJoints()} joints left after the throw");
        }

        IEnumerator Suplex()
        {
            string distances = "";
            for (int i = 0; i < 4; i++)
            {
                stage = $"Suplex {i + 1}";
                Spawn(Mathf.Lerp(0.55f, 0.7f, i / 3f));
                yield return Wait(SettleSeconds);
                yield return Clinch();
                if (!a.Fighter.Grabs.IsClinching) { Fail("clinch", "no clinch within 2 s"); continue; }
                Vector3 back = -a.Fighter.Controller.Facing;
                float before = Vector3.Dot(Center(b) - Center(a), back);
                a.Command.Lift = true;
                yield return WaitUntil(() => a.Fighter.Grabs.IsLifting && IsOverhead(), 2f);
                a.Command.Move = back;
                yield return null;
                yield return Fly(back, true);
                float after = Vector3.Dot(Center(b) - Center(a), back);
                distances += $" {flown:F1}m/{flownError:F0}deg";
                if (before > 0f || after < 0f) Fail("over", $"the target did not end up behind the thrower ({before:F2} m, then {after:F2} m)");
                yield return WaitUntil(() => IsUpright(a) && !IsDown(a), 6f);
                if (IsDown(a) || !IsUpright(a)) Fail("thrower", "the thrower was not back on its feet 8 s later");
            }
            Note($"Suplex: flew{distances}");
        }

        // ------------------------------------------------------------------ defence

        /// <summary>A hit of exact strength, for rules that need a known input.</summary>
        HitInfo Hit(Side attacker, Side target, float damage, float impulse)
        {
            var hit = new HitInfo
            {
                Attacker = attacker.Fighter, Target = target.Fighter, Bone = BoneId.Chest,
                Point = target.Fighter.Rig.Body(BoneId.Chest).worldCenterOfMass - Toward(attacker, target) * 0.16f,
                Direction = Toward(attacker, target), Speed = 8f, Damage = damage, Impulse = impulse
            };
            target.Fighter.Health.ReceiveHit(ref hit);
            return hit;
        }

        IEnumerator BlockAndDodge()
        {
            // The rule itself, with an exact hit.
            stage = "Block rule";
            Spawn(0.8f);
            yield return Wait(SettleSeconds);
            HitInfo open = Hit(a, b, 20f, 20f);
            if (open.Blocked) Fail("blocked", "blocked without the button");
            Spawn(0.8f);
            b.Command.Block = true;
            yield return Wait(SettleSeconds);
            float before = b.Fighter.GetState().Health;
            HitInfo guarded = Hit(a, b, 20f, 20f);
            float cut = 1f - guarded.Damage / open.Damage;
            if (!guarded.Blocked) Fail("notblocked", "a frontal hit was not blocked");
            if (cut < MinBlockCut || cut > MaxBlockCut) Fail("cut", $"the block removed {cut * 100f:F0} % of the damage, wanted {MinBlockCut * 100f:F0}-{MaxBlockCut * 100f:F0} %");
            if (Mathf.Abs(before - b.Fighter.GetState().Health - guarded.Damage) > 0.1f) Fail("health", "the health lost does not match the reported damage");

            // The same with real punches.
            float openSum = 0f, guardedSum = 0f;
            int openHits = 0, guardedHits = 0, blocked = 0;
            for (int i = 0; i < 10; i++)
            {
                bool block = i % 2 == 1;
                stage = block ? "Block punches" : "Open punches";
                Spawn(0.7f + 0.05f * (i / 2));
                b.Command.Block = block;
                yield return Wait(SettleSeconds);
                if (block && !b.Fighter.Health.IsBlocking) Fail("raise", "the guard is not up 0.5 s after pressing block");
                a.Command.Overhand = true;
                yield return Wait(1f);
                foreach (HitInfo hit in hits)
                {
                    if (block) { guardedSum += hit.Damage; guardedHits++; if (hit.Blocked) blocked++; }
                    else { openSum += hit.Damage; openHits++; }
                }
            }
            stage = "Block punches";
            if (openHits < 4 || guardedHits < 4) Fail("landed", $"only {openHits} open and {guardedHits} blocked hooks landed out of 5 each");
            if (blocked < guardedHits) Fail("unblocked", $"{guardedHits - blocked} of {guardedHits} frontal hooks went through the guard");
            if (openHits > 0 && guardedHits > 0)
            {
                float realCut = 1f - guardedSum / guardedHits / (openSum / openHits);
                Note($"Block: rule removes {cut * 100f:F0} %, real hooks {openSum / openHits:F1} -> {guardedSum / guardedHits:F1} damage ({realCut * 100f:F0} % less)");
                if (realCut < MinBlockCut) Fail("realcut", $"blocking real hooks removed only {realCut * 100f:F0} %");
            }

            // Sidesteps cover ground and stay on their feet.
            string steps = "";
            foreach (Vector3 direction in new[] { Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
            {
                stage = "Dodge " + direction;
                Spawn(3f);
                yield return Wait(SettleSeconds);
                Vector3 start = Center(b);
                b.Command.Move = direction;
                b.Command.Dodge = true;
                bool dodged = false;
                for (float t = 0f; t < 0.25f; t += stepTime)
                {
                    yield return null;
                    dodged |= b.Fighter.Health.IsDodging;
                    b.Command.Move = Vector3.zero;
                }
                yield return Wait(0.35f);
                float covered = Vector3.Dot(Center(b) - start, direction);
                steps += $" {covered:F2}m";
                if (!dodged) Fail("start", "IsDodging never became true");
                if (covered < 0.4f) Fail("distance", $"moved only {covered:F2} m");
                if (IsDown(b) || b.Fighter.Controller.UprightAngle > 45f) Fail("fell", $"leans {b.Fighter.Controller.UprightAngle:F0} deg after the dodge ({b.Fighter.Controller.State})");
            }

            // A dodge started right after the punch must avoid it, or at least most of the damage.
            int avoided = 0;
            float leaked = 0f;
            for (int i = 0; i < 6; i++)
            {
                stage = $"Dodge a jab {i + 1}";
                Spawn(0.8f);
                yield return Wait(SettleSeconds);
                a.Command.Jab = true;
                yield return null;
                yield return null;
                b.Command.Move = i % 3 == 0 ? Vector3.left : i % 3 == 1 ? Vector3.right : Vector3.forward;
                b.Command.Dodge = true;
                yield return null;
                b.Command.Move = Vector3.zero;
                yield return Wait(0.8f);
                float damage = 0f;
                foreach (HitInfo hit in hits) damage += hit.Damage;
                leaked += damage;
                if (damage < 2f) avoided++;
            }
            stage = "Dodge a jab";
            Note($"Dodge: covered{steps}, avoided {avoided}/6 jabs, {leaked:F1} damage got through");
            if (avoided < 4) Fail("avoided", $"avoided {avoided} of 6 jabs, needs 4");
        }

        // ------------------------------------------------------------------ knockouts

        IEnumerator KnockoutLoop()
        {
            stage = "";
            Spawn(3f);
            yield return Wait(1f);
            string durations = "", getUps = "";
            float previous = 0f, first = 0f;
            for (int i = 0; i < 5; i++)
            {
                stage = $"Knockout {i + 1}";
                ClearLog();
                HitInfo hit = default;
                // Protection after a wake-up may need more than one hit.
                for (int n = 0; n < 5 && !b.Fighter.Health.IsKO; n++)
                {
                    hit = Hit(a, b, 1000f, 120f);
                    yield return null;
                }
                if (!b.Fighter.Health.IsKO || !hit.CausedKO) { Fail("ko", $"1000 damage did not knock out ({b.Fighter.GetState().Health:F0} HP left)"); yield break; }
                if (knockouts.Count != 1) { Fail("event", $"OnKO was sent {knockouts.Count} times"); yield break; }
                float announced = knockouts[0], start = time;
                if (i == 0) first = announced;
                if (announced < previous - 0.01f) Fail("escalate", $"shorter than the knockout before ({announced:F2} s after {previous:F2} s)");
                if (i == 4 && announced < first + 0.5f) Fail("escalate", $"no real escalation: {first:F2} s, five knockouts later {announced:F2} s");
                previous = announced;

                yield return Wait(1f);
                float chest = b.Fighter.Rig.Body(BoneId.Chest).position.y - origin.y;
                if (chest > LimpChestHeight) Fail("limp", $"chest still {chest:F2} m high 1 s after the knockout");
                if (b.Fighter.Controller.CurrentMuscleWeight > 0.01f) Fail("limp", $"muscles at {b.Fighter.Controller.CurrentMuscleWeight:F2} while knocked out");

                float before = b.Fighter.GetState().Health;
                HitInfo down = Hit(a, b, 30f, 100f);
                if (down.Damage != 0f || b.Fighter.GetState().Health != before) Fail("downed", $"lost {before - b.Fighter.GetState().Health:F1} health while knocked out (reported {down.Damage:F1})");
                if (down.CausedKO || knockouts.Count != 1) Fail("rekO", "a fighter on the floor was knocked out again");

                yield return WaitUntil(() => b.Fighter.Controller.State != RagdollState.KO, MaxDownSeconds);
                float actual = time - start;
                durations += $" {announced:F2}/{actual:F2}s";
                if (b.Fighter.Controller.State == RagdollState.KO) { Fail("wake", $"still down after {actual:F1} s"); yield break; }
                // The body may need a moment to settle, but not longer than the documented 1.5 s.
                if (actual > announced + 1.5f) Fail("late", $"got up {actual - announced:F1} s after the announced {announced:F1} s");
                if (b.Fighter.GetState().Health <= 0f) Fail("empty", "woke up with no health");

                float rise = 0f;
                for (; rise < 5f && !IsUpright(b); rise += stepTime) yield return null;
                getUps += $" {rise:F2}s";
                if (rise > GetUpDeadline) Fail("getup", $"upright only {rise:F2} s after the get-up started");
                yield return Wait(1f);
                if (IsDown(b) || !IsUpright(b)) Fail("stand", $"not standing 1 s after getting up ({b.Fighter.Controller.State}, {b.Fighter.Controller.UprightAngle:F0} deg)");
            }
            Note($"Knockouts announced/actual:{durations}, upright after:{getUps}");
        }

        // ------------------------------------------------------------------ long brawl

        /// <summary>Sixty seconds of random button mashing from both sides. The per-step checks do most of the work.</summary>
        IEnumerator LongBrawl()
        {
            Spawn(1.5f);
            a.Landed = b.Landed = 0;
            a.NextDecision = b.NextDecision = 0f;
            int totalKOs = Report.Knockouts;
            for (float t = 0f; t < 60f; t += stepTime)
            {
                Improvise(a, b);
                Improvise(b, a);
                yield return null;
            }
            LetGo();
            a.Command = b.Command = default;
            yield return Wait(0.2f);
            if (ExtraJoints() != 0) Fail("leftover", $"{ExtraJoints()} joints left after everybody let go");
            Note($"Brawl: A landed {a.Landed}, B landed {b.Landed}, knockouts {Report.Knockouts - totalKOs}, grabs {Report.Grabs}, throws {Report.Throws}");
            // A quiet fight would pass every check without testing anything.
            if (a.Landed < 5 || b.Landed < 5) Fail("quiet", $"too few hits to mean anything: A {a.Landed}, B {b.Landed}");
            if (Report.Grabs < 3) Fail("nograbs", $"only {Report.Grabs} grabs");
        }

        void Improvise(Side me, Side other)
        {
            Vector3 toward = Toward(me, other);
            float gap = Gap(me, other);
            CombatCommand c = me.Command;
            if (time >= me.NextDecision)
            {
                me.NextDecision = time + 0.15f + 0.45f * Roll();
                me.Plan = random.Next(0, 16);
                float angle = Roll() * 360f;
                me.Wander = Quaternion.AngleAxis(angle, Vector3.up) * Vector3.forward;
                c.Block = c.GrabLeft = c.GrabRight = c.Lift = c.Sprint = false;
                switch (me.Plan)
                {
                    case 0: case 1: c.Jab = true; break;
                    case 2: c.Overhand = true; break;
                    case 3: c.FrontKick = true; break;
                    case 4: c.Roundhouse = true; break;
                    case 5: c.Headbutt = true; break;
                    case 6: c.Block = true; break;
                    case 7: c.Dodge = true; break;
                    case 8: c.GrabLeft = true; break;
                    case 9: c.GrabRight = true; break;
                    case 10: c.GrabLeft = c.GrabRight = true; me.NextDecision += 0.8f; break;
                    case 11: c.GrabLeft = c.GrabRight = c.Lift = true; me.NextDecision += 1.5f; break;
                    case 12: c.Jump = c.FrontKick = true; break;
                    case 13: c.Sprint = true; break;
                    case 14: c.Jab = c.GrabLeft = true; break;
                }
            }
            if (me.Fighter.Grabs.IsClinching && Roll() < 0.02f) c.FrontKick = true;

            // Mostly closes in, sometimes circles or backs off, and returns when the fight drifts too far apart.
            if (gap > 1.1f || me.Plan == 13) c.Move = toward;
            else if (me.Plan == 7 || me.Plan == 15 || me.Plan == 11) c.Move = me.Wander;
            else c.Move = Vector3.Angle(me.Fighter.Controller.Facing, toward) > 15f ? toward * 0.4f : Vector3.zero;
            me.Command = c;
        }

        float Roll() => (float)random.NextDouble();
    }
}
