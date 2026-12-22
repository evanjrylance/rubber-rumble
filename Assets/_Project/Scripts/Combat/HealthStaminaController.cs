using System;
using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// Defence and survival of one fighter: health, stamina, block, dodge and knockouts.
    /// It alone decides when a fallen fighter gets up. FighterCombat calls Tick and ApplyPose.
    /// </summary>
    [DisallowMultipleComponent]
    public class HealthStaminaController : MonoBehaviour
    {
        const float MaxProtectedImpulse = 340f; // just below the controller's knockdown threshold
        const float MaxKnockSpeed = 13f;        // m/s one hit may add to the whole body
        const float MaxDodgeImpulse = 50f;      // just below its stagger threshold

        [Tooltip("Empty = built-in defaults.")]
        [SerializeField] HealthStaminaSettingsSO settings;

        FighterCombat combat;
        ActiveRagdollController controller;
        RagdollRig rig;

        float health, stamina, damageTaken;
        float sinceDamage, sinceSpend;
        bool exhausted;

        bool blocking;
        float guardWeight, guardBroken;

        float dodgeTime = -1f, dodgeCooldown; // time < 0 = not dodging
        Vector3 dodgeDirection;               // zero = duck

        bool knockedOut;
        float koElapsed, koLeft, koMemory, mashCooldown;
        float downTime, protection, untouchable;
        float lastDamage, lastSpeed;

        /// <summary>Argument = new value.</summary>
        public event Action<float> HealthChanged, StaminaChanged;

        public HealthStaminaSettingsSO Settings { get => settings; set => settings = value; }
        public float Health => health;
        public float Stamina => stamina;
        /// <summary>Everything taken since the last respawn. Knockouts do not clear it.</summary>
        public float DamageTaken => damageTaken;
        /// <summary>Knockback multiplier, 1 when fresh.</summary>
        public float KnockbackScale =>
            settings == null ? 1f : Mathf.Min(settings.KnockbackMaxScale, 1f + settings.KnockbackGrowth * damageTaken / 100f);
        /// <summary>Seconds until wake-up. Stays just above 0 while the body still has to settle.</summary>
        public float KOTimeLeft => knockedOut ? Mathf.Max(koLeft, 0.01f) : 0f;
        public float ProtectionLeft => protection;
        /// <summary>Knocked out. Plain falls do not count.</summary>
        public bool IsKO => knockedOut;
        public bool IsBlocking => blocking;
        /// <summary>For the whole sidestep. Only its first part (Dodge Window) avoids damage.</summary>
        public bool IsDodging => dodgeTime >= 0f;
        public bool CanSprint => !exhausted && !blocking && !IsDodging;
        public float MoveScale => IsDodging ? 0f : blocking ? settings.BlockMoveScale : 1f;
        /// <summary>1 when fresh, falls to Tired Factor on an empty bar.</summary>
        public float StaminaFactor =>
            settings == null ? 1f : Mathf.Lerp(settings.TiredFactor, 1f, stamina / (settings.MaxStamina * settings.TiredBelow));

        bool IsDown => knockedOut || controller.State == RagdollState.KO;

        public void Init(FighterCombat c)
        {
            combat = c;
            controller = c.Controller;
            rig = c.Rig;
            if (settings == null) settings = HealthStaminaSettingsSO.CreateDefault();
            controller.AutoGetUp = false;
            ResetFull();
        }

        /// <summary>Back to a fresh fighter, for example at the start of a round. A lying fighter gets up normally.</summary>
        public void ResetFull()
        {
            if (combat == null) return;
            bool wasOut = knockedOut;
            knockedOut = exhausted = blocking = false;
            guardWeight = guardBroken = 0f;
            dodgeTime = -1f;
            dodgeCooldown = 0f;
            koElapsed = koLeft = koMemory = mashCooldown = downTime = protection = untouchable = 0f;
            lastDamage = lastSpeed = damageTaken = 0f;
            sinceDamage = sinceSpend = 1000f;
            SetHealth(settings.MaxHealth);
            SetStamina(settings.MaxStamina);
            if (wasOut) CombatEvents.WakeUp(combat);
        }

        // ------------------------------------------------------------------ one physics step

        public void Tick(float dt)
        {
            sinceDamage += dt;
            sinceSpend += dt;
            guardBroken = Mathf.Max(0f, guardBroken - dt);
            dodgeCooldown = Mathf.Max(0f, dodgeCooldown - dt);
            protection = Mathf.Max(0f, protection - dt);
            untouchable = Mathf.Max(0f, untouchable - dt);
            koMemory *= Mathf.Exp(-dt / settings.KOMemorySeconds);

            TickDown(dt);
            TickBlock();
            TickDodge(dt);
            TickStamina(dt);

            if (settings.HealthRegen > 0f && !IsDown && sinceDamage > settings.HealthRegenDelay)
                SetHealth(health + settings.HealthRegen * dt);
        }

        /// <summary>Getting up in someone's hands would wring both rigs. Waits, but never longer than a few seconds.</summary>
        bool HeldAloft(float overdue) => combat.Grabs.IsCarried && overdue < 4f;

        /// <summary>Knockout countdown and every get-up. A failed get-up lands here again as a plain fall.</summary>
        void TickDown(float dt)
        {
            if (knockedOut)
            {
                koElapsed += dt;
                koLeft -= dt;
                mashCooldown -= dt;
                if (controller.State != RagdollState.KO)
                {
                    WakeUp(); // someone else started the get-up, for example a debug key
                    return;
                }
                if (koLeft > 0f || !Settled(-koLeft) || HeldAloft(-koLeft)) return;
                WakeUp();
                controller.TriggerGetUp();
                return;
            }

            if (controller.State != RagdollState.KO)
            {
                downTime = 0f;
                return;
            }
            downTime += dt;
            if (downTime < settings.FallSeconds || !Settled(downTime - settings.FallSeconds) || HeldAloft(downTime)) return;
            downTime = 0f;
            controller.TriggerGetUp();
        }

        /// <summary>Lying still on the floor. After a long wait anything goes, so nobody stays down forever.</summary>
        bool Settled(float waited)
        {
            bool still = rig.CenterOfMassVelocity.magnitude < settings.SettleSpeed;
            return (controller.IsGrounded && (still || waited > settings.MaxSettleWait))
                || waited > 4f * settings.MaxSettleWait;
        }

        void TickBlock()
        {
            RagdollState state = controller.State;
            // A blocked hit may stagger: the guard stays up, but it cannot be raised while stumbling.
            bool steady = state == RagdollState.Standing || state == RagdollState.Moving
                || (blocking && state == RagdollState.Staggered);
            blocking = combat.Command.Block && steady && !knockedOut && guardBroken <= 0f && stamina > 0f
                && !IsDodging && !combat.Strikes.IsAttacking && !combat.Grabs.IsWrestling;
        }

        void TickStamina(float dt)
        {
            FighterCommand move = controller.Command;
            bool moving = controller.State == RagdollState.Moving;
            if (move.Sprint && !CanSprint)
            {
                // The controller keeps its last command, so a held sprint has to be taken away here.
                move.Sprint = move.Jump = false;
                controller.SetCommand(move);
            }
            else if (move.Sprint && moving && move.Move.sqrMagnitude > 0.01f)
            {
                Drain(settings.SprintDrain * dt);
                return;
            }

            float ramp = Mathf.Clamp01((sinceSpend - settings.RegenDelay) / settings.RegenRamp);
            if (ramp <= 0f || stamina >= settings.MaxStamina) return;
            bool busy = moving || combat.Strikes.IsAttacking || combat.Grabs.IsGrabbing;
            float rate = blocking ? settings.RegenBlocking : busy ? settings.RegenMoving : settings.RegenIdle;
            SetStamina(stamina + rate * ramp * dt);
        }

        // ------------------------------------------------------------------ dodge

        void TickDodge(float dt)
        {
            if (IsDodging)
            {
                dodgeTime += dt;
                bool interrupted = controller.State == RagdollState.Staggered || !combat.CanAct;
                if (!interrupted && dodgeTime < settings.DodgeSeconds) return;
                dodgeTime = -1f;
                if (!interrupted && dodgeDirection != Vector3.zero)
                    SetBodySpeed(settings.DodgeSpeed * settings.DodgeExitSpeed, false);
                return;
            }

            RagdollState state = controller.State;
            if (dodgeCooldown > 0f || knockedOut || !controller.IsGrounded
                || (state != RagdollState.Standing && state != RagdollState.Moving)
                || combat.Strikes.IsAttacking || combat.Grabs.IsWrestling
                || !combat.TakeDodge() || !TrySpend(settings.DodgeCost)) return;

            blocking = false;
            dodgeTime = 0f;
            dodgeCooldown = settings.DodgeCooldown;
            Vector3 direction = combat.Command.Move;
            direction.y = 0f;
            dodgeDirection = direction.sqrMagnitude > 0.04f ? direction.normalized : Vector3.zero;
            if (dodgeDirection != Vector3.zero) SetBodySpeed(settings.DodgeSpeed, true);
        }

        /// <summary>Gives every body part the same change of speed, so the fighter moves as one piece.</summary>
        void SetBodySpeed(float speed, bool keepFaster)
        {
            Vector3 velocity = rig.CenterOfMassVelocity;
            velocity.y = 0f;
            float along = Vector3.Dot(velocity, dodgeDirection);
            if (keepFaster) speed = Mathf.Max(speed, along);
            else speed = Mathf.Min(speed, Mathf.Max(0f, along)); // never pushes out of a wall
            Vector3 change = Vector3.ClampMagnitude(dodgeDirection * speed - velocity, 10f);
            Rigidbody[] bodies = rig.Bodies;
            for (int i = 0; i < bodies.Length; i++) bodies[i].AddForce(change, ForceMode.VelocityChange);
        }

        // ------------------------------------------------------------------ poses

        public void ApplyPose(float dt)
        {
            guardWeight = Mathf.MoveTowards(guardWeight, blocking ? 1f : 0f, dt / settings.GuardRaiseSeconds);
            if (guardWeight > 0f)
            {
                Rigidbody chest = rig.Body(BoneId.Chest);
                float strength = Mathf.Lerp(1f, settings.GuardStrength, guardWeight);
                for (int side = -1; side <= 1; side += 2)
                {
                    bool left = side < 0;
                    if (combat.Grabs.IsHandBusy(left)) continue;
                    Vector3 mitten = chest.position + chest.rotation * new Vector3(0.12f * side, 0.40f, 0.29f);
                    GhostLimbs.ReachHand(rig, left, mitten, guardWeight);
                    controller.Drives.Boost(GhostLimbs.UpperArm(left), strength);
                    controller.Drives.Boost(GhostLimbs.Hand(left), strength);
                }
            }
            if (IsDodging) PoseDodge();
        }

        void PoseDodge()
        {
            // Quickly in, softly out.
            float t = dodgeTime / settings.DodgeSeconds;
            float weight = Mathf.Clamp01(t / 0.2f) * Mathf.Clamp01((1f - t) / 0.3f);
            bool duck = dodgeDirection == Vector3.zero;

            // Ducking folds the body forward. A sidestep leans into the direction of travel.
            Vector3 lean = new Vector3(38f, 0f, 0f);
            if (!duck)
            {
                Vector3 local = Quaternion.Inverse(Quaternion.LookRotation(controller.Facing)) * dodgeDirection;
                lean = new Vector3(18f * local.z, 0f, -18f * local.x);
                controller.Drives.ScaleBody(1f, 0f); // the legs must not brake the sidestep
            }
            Bend(BoneId.Spine, lean, weight);
            Bend(BoneId.Chest, lean * 0.8f, weight);
            if (!duck) return;
            Bend(BoneId.Head, new Vector3(25f, 0f, 0f), weight);
            for (int side = 0; side < 2; side++)
            {
                Bend(GhostLimbs.Thigh(side == 0), new Vector3(-60f, 0f, 0f), weight);
                Bend(GhostLimbs.Foot(side == 0), new Vector3(90f, 0f, 0f), weight);
            }
        }

        void Bend(BoneId bone, Vector3 euler, float weight)
        {
            Transform ghost = rig.Ghost(bone);
            ghost.localRotation = Quaternion.Slerp(ghost.localRotation, Quaternion.Euler(euler), weight);
            controller.Drives.Boost(bone, Mathf.Lerp(1f, settings.DodgeStrength, weight));
        }

        // ------------------------------------------------------------------ stamina

        /// <summary>Pays for a move. False = too tired, nothing spent.</summary>
        public bool TrySpend(float cost)
        {
            if (stamina < cost) return false;
            Drain(cost);
            return true;
        }

        /// <summary>Takes stamina without asking, down to 0.</summary>
        public void Drain(float amount)
        {
            if (!(amount > 0f)) return; // also refuses NaN
            sinceSpend = 0f;
            SetStamina(stamina - amount);
        }

        void SetStamina(float value)
        {
            value = Mathf.Clamp(value, 0f, settings.MaxStamina);
            if (value <= 0f) exhausted = true;
            else if (value >= settings.MaxStamina * settings.SprintAgainAt) exhausted = false;
            if (value == stamina) return;
            stamina = value;
            StaminaChanged?.Invoke(value);
        }

        void SetHealth(float value)
        {
            value = Mathf.Clamp(value, 0f, settings.MaxHealth);
            if (value == health) return;
            health = value;
            HealthChanged?.Invoke(value);
        }

        // ------------------------------------------------------------------ getting hit

        /// <summary>No damage and hardly any knockback for this long, for example after a respawn.</summary>
        public void Protect(float seconds) => untouchable = Mathf.Max(untouchable, seconds);

        /// <summary>Applies one hit and writes the final Damage, Impulse, Blocked and CausedKO back.</summary>
        public void ReceiveHit(ref HitInfo hit)
        {
            hit.Blocked = hit.CausedKO = false;
            if (combat == null) return;
            hit.Damage = Positive(hit.Damage);
            hit.Impulse = Positive(hit.Impulse);

            if (IsDown)
            {
                hit.Damage = 0f;
                hit.Impulse = Mathf.Min(hit.Impulse * settings.DownedNudge, settings.DownedMaxNudge);
                Push(hit);
                return;
            }

            // The body has a top speed: more push than this adds no flight, it only tears at the joints.
            hit.Impulse = Mathf.Min(hit.Impulse * KnockbackScale, rig.TotalMass * MaxKnockSpeed);
            if (untouchable > 0f)
            {
                hit.Damage = 0f;
                hit.Impulse = Mathf.Min(hit.Impulse, MaxDodgeImpulse);
            }
            bool isProtected = protection > 0f;
            if (isProtected)
            {
                hit.Damage *= 1f - settings.ProtectionDamageReduction;
                hit.Impulse = Mathf.Min(hit.Impulse * (1f - settings.ProtectionImpulseReduction), MaxProtectedImpulse);
            }

            if (IsDodging && dodgeTime < settings.DodgeWindow)
            {
                hit.Damage *= 1f - settings.DodgeReduction;
                hit.Impulse = Mathf.Min(hit.Impulse * (1f - settings.DodgeReduction), MaxDodgeImpulse);
            }
            else if (blocking && FromFront(hit))
            {
                hit.Blocked = true;
                Drain(hit.Damage * settings.BlockCostPerDamage);
                hit.Damage *= 1f - settings.BlockReduction;
                hit.Impulse *= 1f - settings.BlockReduction;
                if (stamina <= 0f)
                {
                    blocking = false;
                    guardBroken = settings.GuardBreakSeconds;
                    hit.Impulse = Mathf.Max(hit.Impulse, settings.GuardBreakImpulse);
                }
            }

            if (hit.Damage > 0f)
            {
                sinceDamage = 0f;
                lastDamage = hit.Damage;
                lastSpeed = Positive(hit.Speed);
                damageTaken += hit.Damage;
                SetHealth(health - hit.Damage);
            }
            hit.CausedKO = hit.Damage > 0f && (health <= 0f || (!isProtected && hit.Damage >= settings.InstantKODamage));

            Push(hit); // before the knockout, so the body topples the way it was hit
            if (hit.CausedKO) KnockOut(hit.Impulse);
        }

        /// <summary>Damage that is not a strike (hazards). The knockback goes through the same rules.</summary>
        public void ApplyDamage(float amount, BoneId bone, Vector3 impulse)
        {
            if (combat == null) return;
            float size = Positive(impulse.magnitude);
            var hit = new HitInfo
            {
                Target = combat, Bone = bone, Point = rig.Body(bone).worldCenterOfMass,
                Damage = amount, Impulse = size, Direction = size > 0f ? impulse / size : Vector3.zero
            };
            ReceiveHit(ref hit);
            if (hit.CausedKO && hit.Damage >= settings.InstantKODamage) CombatEvents.HeavyKO(hit);
        }

        void Push(in HitInfo hit)
        {
            if (hit.Impulse > 0f) controller.ApplyShove(hit.Direction * hit.Impulse, hit.Bone);
        }

        bool FromFront(in HitInfo hit)
        {
            Vector3 toAttacker = -hit.Direction;
            toAttacker.y = 0f;
            // A hit from straight above or below says nothing about the side, so use the contact point.
            if (!(toAttacker.sqrMagnitude > 0.04f))
            {
                toAttacker = hit.Point - rig.Body(BoneId.Chest).position;
                toAttacker.y = 0f;
            }
            return Vector3.Angle(controller.Facing, toAttacker) <= settings.BlockArc * 0.5f;
        }

        // NaN and infinity become 0, so a broken hit cannot break the fighter.
        static float Positive(float x) => x > 0f && x < float.MaxValue ? x : 0f;

        // ------------------------------------------------------------------ knockout

        void KnockOut(float impulse)
        {
            float force = Mathf.InverseLerp(settings.KOForceRange.x, settings.KOForceRange.y, impulse);
            koLeft = Mathf.Min(settings.KOMaxSeconds,
                settings.KOSeconds + settings.KOSecondsPerRecentKO * koMemory + settings.KOForceSeconds * force);
            koMemory += 1f;
            koElapsed = mashCooldown = downTime = protection = 0f;
            knockedOut = true;
            blocking = false;
            guardWeight = 0f;
            dodgeTime = -1f;
            if (combat.Strikes != null) combat.Strikes.Cancel();
            if (combat.Grabs != null) combat.Grabs.ReleaseAll();
            controller.TriggerKnockdown();
            CombatEvents.KO(combat, koLeft);
        }

        void WakeUp()
        {
            knockedOut = false;
            koLeft = downTime = 0f;
            float restored = settings.WakeHealth - settings.WakeHealthLoss * Mathf.Max(0f, koMemory - 1f);
            SetHealth(Mathf.Max(health, Mathf.Max(settings.WakeHealthMin, restored)));
            protection = settings.ProtectionSeconds;
            CombatEvents.WakeUp(combat);
        }

        /// <summary>One button press while knocked out: wakes up a little sooner.</summary>
        public void Mash()
        {
            if (!knockedOut || koLeft <= 0f || mashCooldown > 0f) return;
            mashCooldown = 1f / settings.MashMaxRate;
            float shortest = Mathf.Max(0f, settings.MashFloor - koElapsed);
            koLeft = Mathf.Min(koLeft, Mathf.Max(shortest, koLeft - settings.MashSeconds));
        }

        public void Fill(ref FighterState s)
        {
            s.Health = health;
            s.DamageTaken = damageTaken;
            s.Stamina = stamina;
            if (settings != null)
            {
                s.MaxHealth = settings.MaxHealth;
                s.MaxStamina = settings.MaxStamina;
            }
            s.KOTimeLeft = KOTimeLeft;
            s.ProtectionLeft = protection;
            s.Blocking = blocking;
            s.Dodging = IsDodging;
            s.LastDamageTaken = lastDamage;
            s.LastHitSpeed = lastSpeed;
        }
    }
}
