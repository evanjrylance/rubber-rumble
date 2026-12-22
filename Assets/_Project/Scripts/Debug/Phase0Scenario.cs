using System.Collections.Generic;
using UnityEngine;

namespace Brawler
{
    /// <summary>Outcome of one sign-off run. "Peak" and "Worst" values cover the whole run.</summary>
    public class Phase0Report
    {
        /// <summary>True only when the run is complete, covered every phase at least once and nothing failed.</summary>
        public bool Passed;
        public readonly List<string> Failures = new List<string>();
        public float PeakLinearSpeed, PeakAngularSpeed, PeakJointSeparation;
        /// <summary>Longest time from the start of a get-up to under 35 degrees with the hips lifted (s).</summary>
        public float WorstUprightRecovery;
        /// <summary>Metres covered toward the command, summed over all cycles.</summary>
        public float WalkDistance, RunDistance;
        public int Steps;

        public float WorstStandingAngle, WorstMovingAngle;
        /// <summary>Highest average joint speed over one second of standing still (rad/s). High = jitter.</summary>
        public float WorstStandingJitter;
        public float WorstShoveRecovery;
        public int Cycles;

        public override string ToString() =>
            $"{(Passed ? "PASSED" : "FAILED")} steps={Steps} cycles={Cycles} walk={WalkDistance:F1}m run={RunDistance:F1}m " +
            $"getUp={WorstUprightRecovery:F2}s shoveRecovery={WorstShoveRecovery:F2}s standAngle={WorstStandingAngle:F1} moveAngle={WorstMovingAngle:F1} " +
            $"jitter={WorstStandingJitter:F2}rad/s peakSpeed={PeakLinearSpeed:F1}m/s peakSpin={PeakAngularSpeed:F1}rad/s separation={PeakJointSeparation * 100f:F1}cm" +
            (Failures.Count == 0 ? "" : "\n - " + string.Join("\n - ", Failures));
    }

    /// <summary>
    /// The Phase 0 sign-off: stand, walk, run, turn, shove, knockdown, get up, repeated until the time is up.
    /// Expects flat floor within about 12 m of the start. Call Tick once after every physics step.
    /// </summary>
    public class Phase0Scenario
    {
        public enum Phase { Stand, Walk, Run, Turn, Settle, Shove, Down, Rise, Hold, Done }

        // Limits. Loosening one of these is a design decision, not a fix.
        public const float MaxLinearSpeed = 15f;       // m/s
        public const float MaxTorsoSpin = 20f;         // rad/s, hips to head
        public const float MaxLimbSpin = 30f;          // rad/s, a stubby leg at full sprint already needs about 25
        public const float MaxJointSeparation = 0.06f; // m
        public const float MaxStandingAngle = 35f;     // degrees
        public const float MaxMovingAngle = 45f;       // degrees
        public const float MaxStandingJitter = 2f;     // rad/s, mean of the fastest joint
        public const float MaxStandingDrift = 0.25f;   // m during one second of standing
        public const float MinWalkSpeed = 1f;          // m/s toward the command, average including the start
        public const float MinRunSpeed = 2f;
        public const float GetUpDeadline = 1.5f;       // s
        const float SpinClampSeconds = 0.15f;          // a part held at its spin clamp this long is out of control
        const float LimpChestHeight = 0.45f;           // m, the chest joint stands at 0.74

        const float StandSeconds = 2f, WalkSeconds = 2.5f, RunSeconds = 1.5f, TurnSeconds = 2.5f, SettleSeconds = 1f;
        const float ShoveSeconds = 2f, ShoveTimeout = 7f, DownSeconds = 1.5f, HoldSeconds = 1f;
        static readonly float[] ShoveImpulses = { 120f, 160f, 200f }; // N·s on a 50 kg fighter

        readonly ActiveRagdollController fighter;
        readonly float duration, floorY;
        readonly Vector3 forward, right;
        readonly bool autoGetUpBefore;
        readonly HashSet<string> reported = new HashSet<string>();
        readonly Vector3[] lastPositions = new Vector3[Bones.Count];
        readonly float[] clampTime = new float[Bones.Count];

        float time, phaseTime, shoveUpTime, uprightAt, jitterSum, jitterTime;
        Vector3 phaseStart, command;

        public Phase0Report Report { get; } = new Phase0Report();
        public bool Finished => Current == Phase.Done;
        public Phase Current { get; private set; } = Phase.Stand;
        public float TimeLeft => Mathf.Max(0f, duration - time);

        public Phase0Scenario(ActiveRagdollController c, float duration = 60f)
        {
            fighter = c;
            this.duration = duration;
            autoGetUpBefore = c.AutoGetUp;
            forward = c.Facing;
            right = Vector3.Cross(Vector3.up, forward);
            Vector3 hips = Hips;
            floorY = hips.y - FighterRigDefinition.StandingHipsHeight;
            for (int i = 0; i < lastPositions.Length; i++) lastPositions[i] = c.Rig.Bodies[i].position;
            Enter(Phase.Stand);
        }

        Vector3 Hips => fighter.Rig.Body(BoneId.Hips).position;
        /// <summary>Alternates each cycle so the fighter returns to where it started.</summary>
        Vector3 CycleDirection => Report.Cycles % 2 == 0 ? forward : -forward;
        bool IsDown => fighter.State == RagdollState.KnockedDown || fighter.State == RagdollState.GettingUp;
        bool IsUp => !IsDown && IsLifted;
        bool IsLifted => fighter.UprightAngle < MaxStandingAngle && Hips.y - floorY > FighterRigDefinition.StandingHipsHeight * 0.8f;

        public void Tick(float dt)
        {
            if (Finished) return;
            time += dt;
            phaseTime += dt;
            Report.Steps++;

            // Nothing after an invalid number can be measured, so stop right here.
            if (!CheckBodies(dt)) { Finish(); return; }
            RunPhase(dt);
            if (!Finished && time >= duration) Finish();
        }

        // ------------------------------------------------------------------ timeline

        void RunPhase(float dt)
        {
            switch (Current)
            {
                case Phase.Stand:
                    CheckStanding();
                    CheckStillness(dt, StandSeconds - 1f);
                    if (phaseTime >= StandSeconds) Enter(Phase.Walk);
                    break;

                case Phase.Walk:
                    CheckMoving();
                    if (phaseTime < WalkSeconds) break;
                    Report.WalkDistance += CheckCovered("Walk", MinWalkSpeed);
                    Enter(Phase.Run);
                    break;

                case Phase.Run:
                    CheckMoving();
                    if (phaseTime < RunSeconds) break;
                    Report.RunDistance += CheckCovered("Run", MinRunSpeed);
                    Enter(Phase.Turn);
                    break;

                case Phase.Turn:
                    // One full circle, then the body must point where it walks.
                    CheckMoving();
                    Command(Quaternion.AngleAxis(360f * phaseTime / TurnSeconds, Vector3.up) * -CycleDirection, false);
                    if (phaseTime < TurnSeconds) break;
                    Vector3 facing = fighter.Rig.Body(BoneId.Hips).rotation * Vector3.forward;
                    facing.y = 0f;
                    float off = Vector3.Angle(facing, command);
                    if (off > 60f) Fail("turn", $"body points {off:F0} deg away from the walking direction");
                    Enter(Phase.Settle);
                    break;

                case Phase.Settle:
                    CheckStanding();
                    if (phaseTime >= SettleSeconds) Enter(Phase.Shove);
                    break;

                case Phase.Shove:
                    // Falling over is allowed, staying down is not.
                    shoveUpTime = IsUp ? shoveUpTime + dt : 0f;
                    if (IsUp && shoveUpTime <= dt) uprightAt = phaseTime;
                    bool timedOut = phaseTime >= ShoveTimeout;
                    if (phaseTime < ShoveSeconds || (shoveUpTime < 1f && !timedOut)) break;
                    if (timedOut) Fail("shove", $"still not standing {ShoveTimeout:F0} s after a {ShoveImpulse:F0} N·s shove ({fighter.State}, {fighter.UprightAngle:F0} deg)");
                    else Report.WorstShoveRecovery = Mathf.Max(Report.WorstShoveRecovery, uprightAt);
                    Enter(Phase.Down);
                    break;

                case Phase.Down:
                    TickDown();
                    break;

                case Phase.Rise:
                    if (IsLifted) Enter(Phase.Hold);
                    else if (phaseTime > GetUpDeadline)
                    {
                        Fail("getup", $"not upright {GetUpDeadline:F1} s after the get-up started ({fighter.UprightAngle:F0} deg, hips {Hips.y - floorY:F2} m, {fighter.State})");
                        // Later phases need a standing fighter, so give it time and keep measuring how late it is.
                        if (phaseTime > ShoveTimeout) Enter(Phase.Hold);
                    }
                    break;

                case Phase.Hold:
                    CheckStanding();
                    if (phaseTime < HoldSeconds) break;
                    if (IsDown) Fail("recovered", $"still in state {fighter.State} {HoldSeconds:F0} s after getting upright");
                    Report.Cycles++;
                    Enter(Phase.Stand);
                    break;
            }
        }

        void Enter(Phase next)
        {
            Phase previous = Current;
            float previousTime = phaseTime;
            Current = next;
            phaseTime = 0f;
            phaseStart = Hips;
            Vector3 direction = CycleDirection;
            switch (next)
            {
                case Phase.Walk: Command(direction, false); break;
                case Phase.Run: Command(-direction, true); break;
                case Phase.Turn: Command(-direction, false); break;
                case Phase.Shove:
                    shoveUpTime = uprightAt = 0f;
                    fighter.AutoGetUp = true;
                    fighter.ApplyShove(ShoveDirection * ShoveImpulse);
                    break;
                case Phase.Down:
                    // Odd cycles also prove the automatic get-up.
                    fighter.AutoGetUp = Report.Cycles % 2 == 1;
                    fighter.TriggerKnockdown();
                    if (fighter.State != RagdollState.KnockedDown) Fail("knockdown", $"TriggerKnockdown left the state at {fighter.State}");
                    break;
                case Phase.Hold:
                    if (previous == Phase.Rise) Report.WorstUprightRecovery = Mathf.Max(Report.WorstUprightRecovery, previousTime);
                    break;
                case Phase.Stand:
                    jitterSum = jitterTime = 0f;
                    Command(Vector3.zero, false);
                    break;
                default: Command(Vector3.zero, false); break;
            }
        }

        void TickDown()
        {
            bool auto = fighter.AutoGetUp;
            float limpBy = Mathf.Min(DownSeconds, fighter.KnockdownSeconds);
            if (phaseTime >= limpBy - 0.1f && phaseTime < limpBy)
            {
                float chest = fighter.Rig.Body(BoneId.Chest).position.y - floorY;
                if (chest > LimpChestHeight) Fail("limp", $"chest still {chest:F2} m high {phaseTime:F1} s after the knockdown");
            }
            if (fighter.State != RagdollState.KnockedDown)
            {
                if (!auto) Fail("staydown", $"left the knockdown by itself with AutoGetUp off ({fighter.State})");
                Enter(Phase.Rise);
            }
            else if (!auto && phaseTime >= DownSeconds)
            {
                if (!fighter.TriggerGetUp()) Fail("trigger", "TriggerGetUp returned false while knocked down");
                Enter(Phase.Rise);
            }
            else if (phaseTime > fighter.KnockdownSeconds + 3f)
            {
                Fail("autogetup", $"no automatic get-up {phaseTime:F1} s after the knockdown");
                fighter.TriggerGetUp();
                Enter(Phase.Rise);
            }
        }

        /// <summary>Ends the run early and hands the fighter back. An aborted run never passes.</summary>
        public void Abort()
        {
            if (Finished) return;
            Fail("abort", "the run was stopped early");
            Finish();
        }

        void Finish()
        {
            Current = Phase.Done;
            Command(Vector3.zero, false);
            fighter.AutoGetUp = autoGetUpBefore;
            if (Report.Cycles == 0) Fail("coverage", $"the run ended after {time:F1} s without completing one full cycle");
            Report.Passed = Report.Failures.Count == 0;
        }

        float ShoveImpulse => ShoveImpulses[Report.Cycles % ShoveImpulses.Length];

        Vector3 ShoveDirection
        {
            get
            {
                switch (Report.Cycles % 4)
                {
                    case 0: return right;
                    case 1: return -forward;
                    case 2: return -right;
                    default: return forward;
                }
            }
        }

        void Command(Vector3 move, bool sprint)
        {
            command = move;
            fighter.SetCommand(new FighterCommand { Move = move, Sprint = sprint });
        }

        // ------------------------------------------------------------------ checks

        /// <summary>Every step, every body. Returns false when a number is invalid.</summary>
        bool CheckBodies(float dt)
        {
            Rigidbody[] bodies = fighter.Rig.Bodies;
            for (int i = 0; i < bodies.Length; i++)
            {
                Rigidbody body = bodies[i];
                var bone = (BoneId)i;
                Vector3 p = body.position, v = body.linearVelocity, w = body.angularVelocity;
                Quaternion q = body.rotation;
                if (!IsFinite(p.x + p.y + p.z + v.x + v.y + v.z + w.x + w.y + w.z + q.x + q.y + q.z + q.w))
                {
                    Fail("nan", $"{Bones.Name(bone)} has an invalid position or speed");
                    return false;
                }

                float speed = v.magnitude, spin = w.magnitude;
                Report.PeakLinearSpeed = Mathf.Max(Report.PeakLinearSpeed, speed);
                Report.PeakAngularSpeed = Mathf.Max(Report.PeakAngularSpeed, spin);
                if (speed > MaxLinearSpeed) Fail("speed", $"{Bones.Name(bone)} flies at {speed:F1} m/s");
                if (spin > (bone <= BoneId.Head ? MaxTorsoSpin : MaxLimbSpin)) Fail("spin", $"{Bones.Name(bone)} spins at {spin:F1} rad/s");

                clampTime[i] = spin > body.maxAngularVelocity * 0.98f ? clampTime[i] + dt : 0f;
                if (clampTime[i] > SpinClampSeconds) Fail("spinclamp" + i, $"{Bones.Name(bone)} is stuck at its spin limit of {body.maxAngularVelocity:F0} rad/s");

                // Catches the controller's emergency reset, which would otherwise hide an explosion.
                float moved = (p - lastPositions[i]).magnitude;
                if (moved > MaxLinearSpeed * dt + 0.1f) Fail("teleport", $"{Bones.Name(bone)} jumped {moved:F2} m in one step");
                lastPositions[i] = p;

                float height = body.worldCenterOfMass.y - floorY;
                if (height < 0f) Fail("floor" + i, $"{Bones.Name(bone)} sank {-height:F2} m below the floor");
                if (height > 4f) Fail("launch", $"{Bones.Name(bone)} was thrown {height:F1} m up");

                ConfigurableJoint joint = fighter.Rig.Joint(bone);
                if (joint == null || joint.connectedBody == null) continue;
                Rigidbody parent = joint.connectedBody;
                float gap = (p + q * joint.anchor - (parent.position + parent.rotation * joint.connectedAnchor)).magnitude;
                Report.PeakJointSeparation = Mathf.Max(Report.PeakJointSeparation, gap);
                if (gap > MaxJointSeparation) Fail("gap" + i, $"{Bones.Name(bone)} is pulled {gap * 100f:F1} cm out of its joint");
            }
            return true;
        }

        void CheckStanding()
        {
            float angle = fighter.UprightAngle;
            Report.WorstStandingAngle = Mathf.Max(Report.WorstStandingAngle, angle);
            if (angle >= MaxStandingAngle) Fail("stand", $"leans {angle:F0} deg while standing");
            if (Current != Phase.Hold && IsDown) Fail("standdown", $"is {fighter.State} while it should stand");
            float hips = Hips.y - floorY;
            if (hips < FighterRigDefinition.StandingHipsHeight * 0.7f) Fail("squat", $"hips sagged to {hips:F2} m while standing");
        }

        void CheckMoving()
        {
            float angle = fighter.UprightAngle;
            Report.WorstMovingAngle = Mathf.Max(Report.WorstMovingAngle, angle);
            if (angle >= MaxMovingAngle) Fail("movelean", $"leans {angle:F0} deg while moving");
            if (IsDown) Fail("movedown", $"fell over while moving ({fighter.State})");
        }

        /// <summary>Jitter and drift over the part of the phase after "from".</summary>
        void CheckStillness(float dt, float from)
        {
            if (phaseTime < from) return;
            if (jitterTime <= 0f) phaseStart = Hips;
            jitterSum += fighter.PeakJointSpeed * dt;
            jitterTime += dt;
            if (phaseTime < StandSeconds) return;

            float jitter = jitterSum / jitterTime;
            Report.WorstStandingJitter = Mathf.Max(Report.WorstStandingJitter, jitter);
            if (jitter > MaxStandingJitter) Fail("jitter", $"joints jitter at {jitter:F1} rad/s while standing still");
            Vector3 drift = Hips - phaseStart;
            drift.y = 0f;
            if (drift.magnitude > MaxStandingDrift) Fail("drift", $"slid {drift.magnitude:F2} m while standing still");
        }

        float CheckCovered(string label, float minSpeed)
        {
            float distance = Vector3.Dot(Hips - phaseStart, command);
            float speed = distance / phaseTime;
            if (speed < minSpeed) Fail(label, $"{label} covered {distance:F2} m in {phaseTime:F1} s, needs at least {minSpeed * phaseTime:F1} m");
            return distance;
        }

        /// <summary>Each kind of failure is reported once per phase type, with the moment it first happened.</summary>
        void Fail(string key, string message)
        {
            if (reported.Add(key + Current)) Report.Failures.Add($"{time:F2} s, {Current}: {message}");
        }

        static bool IsFinite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);
    }
}
