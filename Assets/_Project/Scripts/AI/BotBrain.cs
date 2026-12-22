using System;
using System.Collections.Generic;
using UnityEngine;

namespace Brawler
{
    public enum BotAction
    {
        Approach, SpaceAndCircle, JabCrossCombo, OverhandPowerStrike, FrontOrRoundhouseKick, GrabAndThrowOffEdge,
        PickupAndSwingItem, Block, Dodge, FleeEdgeOrHazard, WakeUpMash, Taunt
    }

    /// <summary>
    /// Decides what one bot does. Every 0.2 to 0.3 seconds all possible actions get a score from the situation, the
    /// personality and the difficulty, plus some chance, and the best one runs until the next decision. It only
    /// produces commands, so a bot can do nothing that a player cannot do.
    /// </summary>
    public partial class BotBrain
    {
        const float PunchRange = 1f, KickRange = 1.2f, GrabRange = 0.95f, ThrowRange = 2.3f;
        const float StuckSeconds = 1.5f, StuckDistance = 0.3f;

        static readonly List<BotBrain> Everyone = new List<BotBrain>();

        readonly BotInputDriver driver;
        readonly FighterCombat self;
        readonly BotPerception eyes;
        readonly System.Random random;

        float now, nextThink;
        CombatCommand command;
        float actionTime, attackCooldown;
        BotAction best;
        float bestScore;

        // Targets
        FighterCombat attacker, avoided;
        float grudge, avoidUntil;

        // Reflexes
        readonly FighterCombat[] watched = new FighterCombat[16];
        readonly bool[] wasAttacking = new bool[16];
        FighterCombat threat;
        BotAction reflex;
        float reflexAt = -1f, reflexUntil;
        bool reflexRunning;
        Vector3 dodgeDirection;

        // Moving
        Vector3 home, stuckFrom, unstickDirection;
        float stuckTime, unstickLeft, circleSide = 1f, jumpIn;
        bool wantsToMove, fleesHazard, hung;
        float boldUntil;

        /// <summary>Raised by the match when the round should end soon. 1 = normal.</summary>
        public static float Urgency { get; set; } = 1f;

        /// <summary>What it does right now, reflexes included.</summary>
        public BotAction Doing => reflexRunning ? reflex : Action;
        /// <summary>The plan of the last decision.</summary>
        public BotAction Action { get; private set; }
        public FighterCombat Target { get; private set; }
        /// <summary>Total time spent walking against something, for tests.</summary>
        public float TimeStuck { get; private set; }

        /// <summary>How often it caught an edge and climbed back, for tests.</summary>
        public int LedgeSaves { get; private set; }

        BotPersonalitySO Taste => driver.Personality;
        BotDifficultySO Skill => driver.Difficulty;
        float Aggression => Taste.Aggression * Urgency;

        public BotBrain(BotInputDriver driver, int seed)
        {
            this.driver = driver;
            self = driver.Fighter;
            eyes = new BotPerception(self);
            random = new System.Random(seed);
            Forget();
            Listen(true);
        }

        public void Dispose() => Listen(false);

        /// <summary>Joins or leaves the group of thinking bots and the combat events.</summary>
        internal void Listen(bool on)
        {
            Everyone.Remove(this);
            CombatEvents.OnStrikeHit -= OnHit;
            CombatEvents.OnThrow -= OnThrow;
            CombatEvents.OnKO -= OnKO;
            GameEvents.OnItemHit -= OnItemHit;
            GameEvents.OnFighterEliminated -= OnEliminated;
            if (self != null && self.Strikes != null)
            {
                self.Strikes.StrikeStarted -= OnStrikeStarted;
                self.Strikes.SwingStarted -= OnSwingStarted;
            }
            if (!on || self == null) return;
            Everyone.Add(this);
            CombatEvents.OnStrikeHit += OnHit;
            CombatEvents.OnThrow += OnThrow;
            CombatEvents.OnKO += OnKO;
            GameEvents.OnItemHit += OnItemHit;
            GameEvents.OnFighterEliminated += OnEliminated;
            self.Strikes.StrikeStarted += OnStrikeStarted;
            self.Strikes.SwingStarted += OnSwingStarted;
        }

        /// <summary>Drops every plan, for example between rounds.</summary>
        public void Forget()
        {
            Action = BotAction.Approach;
            Target = attacker = avoided = threat = null;
            grudge = attackCooldown = stuckTime = unstickLeft = actionTime = tauntIn = 0f;
            reflexAt = -1f;
            reflexUntil = 0f;
            strikeCount = strikeIndex = 0;
            ResetGrab();
            boldUntil = 0f;
            hung = false;
            weapon = null;
            celebrating = false;
            nextThink = now + Range(0.02f, 0.3f); // bots think at different moments
            circleSide = Chance(0.5f) ? 1f : -1f;
        }

        // ------------------------------------------------------------------ one physics step

        public CombatCommand Step(float dt)
        {
            now += dt;
            actionTime += dt;
            attackCooldown -= dt;
            grudge *= Mathf.Exp(-dt / Mathf.Max(0.5f, 9f * Taste.Grudge));
            command = default;
            wantsToMove = reflexRunning = false;

            RagdollState state = self.Controller.State;
            if (self.Health.IsKO)
            {
                Action = BotAction.WakeUpMash;
                command.Jab = Chance(Skill.MashRate * dt);
                stuckTime = 0f;
                return command;
            }
            if (state == RagdollState.KO || state == RagdollState.GettingUp)
            {
                Begin(BotAction.Approach);
                stuckTime = 0f;
                return command;
            }

            FighterCombat holder = BotPerception.HolderOf(self);
            if (holder != null || self.Grabs.IsCarried)
            {
                Struggle(holder, dt);
                return command;
            }
            if (state == RagdollState.Airborne && CatchLedge()) return command;

            if (hung && self.Controller.IsGrounded)
            {
                hung = false;
                LedgeSaves++;
            }

            if (now >= nextThink) Think();
            Watch();
            reflexRunning = RunReflex();
            if (!reflexRunning) RunAction(dt);
            TickStuck(dt);
            if (HoldsWeapon) command.GrabLeft = command.GrabRight = true; // open hands drop it
            return command;
        }

        void Begin(BotAction action)
        {
            Action = action;
            actionTime = 0f;
        }

        bool IsBusy =>
            (Action == BotAction.GrabAndThrowOffEdge && grabRunning)
            || ((IsStrike(Action) || Action == BotAction.PickupAndSwingItem) && strikeIndex < strikeCount)
            || (Action == BotAction.Taunt && actionTime < TauntSeconds);

        static bool IsStrike(BotAction action) =>
            action == BotAction.JabCrossCombo || action == BotAction.OverhandPowerStrike || action == BotAction.FrontOrRoundhouseKick;

        // ------------------------------------------------------------------ deciding

        void Think()
        {
            nextThink = now + Range(0.2f, 0.3f);
            eyes.Refresh();
            FindHome();
            CheckWeapon();

            bool danger = InDanger(out float dangerScore);
            if (IsBusy && !(danger && Action == BotAction.Taunt)) return;

            ChooseTarget();
            bestScore = 0f;
            best = BotAction.SpaceAndCircle;
            if (danger) Consider(BotAction.FleeEdgeOrHazard, dangerScore);
            int index = Target != null ? eyes.IndexOf(Target) : -1;
            if (index >= 0) ScoreFight(eyes.Others[index]);
            ScoreItems(index);
            if (tauntIn > 0f && now >= tauntIn && Closest() > 1.6f)
            {
                Consider(BotAction.Taunt, 2.5f);
                if (now > tauntIn + 1.5f) tauntIn = 0f; // the moment is over
            }

            if (celebrating && !danger) best = Action == BotAction.Taunt || Chance(0.4f) ? BotAction.Approach : BotAction.Taunt;

            if (best == Action && !IsStrike(best)) return;
            Begin(best);
            Prepare(best);
        }

        void Consider(BotAction action, float score)
        {
            if (score <= 0f) return;
            score *= 1f + Taste.Chaos * Range(-0.6f, 0.6f);
            score += Range(0f, 0.12f);
            if (score <= bestScore) return;
            bestScore = score;
            best = action;
        }

        void ChooseTarget()
        {
            FighterCombat chosen = null;
            float top = float.NegativeInfinity;
            for (int i = 0; i < eyes.Count; i++)
            {
                BotSighting s = eyes.Others[i];
                if (MatchManager.IsProtected(s.Fighter)) continue;
                float score = 1.2f / (1f + 0.4f * s.Distance);
                if (Mathf.Abs(s.Height) > 0.7f) score -= 0.4f;
                if (s.KO)
                {
                    bool inTime = s.Fighter.Health.KOTimeLeft > s.Distance / 3.5f + 0.3f;
                    score += inTime ? 0.5f * Taste.Opportunism : -0.2f;
                }
                if (s.Edge.Distance < 3.5f) score += (s.KO ? 0.45f : s.Edge.Distance < 1.5f ? 0.3f : 0f) * Taste.Opportunism * Skill.EdgeSense;
                if (s.Taken) score -= 0.6f;

                // Spread out: two on one is a brawl, three is bullying.
                int others = CountTargeting(s.Fighter);
                score -= 0.45f * others;
                if (others >= 2) score -= 1.5f;

                if (s.Fighter == attacker) score += 0.7f * grudge * Taste.Grudge;
                if (s.Fighter == Target) score += 0.25f;
                if (s.Fighter == avoided && now < avoidUntil) score -= 1.5f;
                score += Range(-0.3f, 0.3f) * Taste.Chaos;
                if (score <= top) continue;
                top = score;
                chosen = s.Fighter;
            }
            Target = chosen;
        }

        /// <summary>How many other bots go for this fighter.</summary>
        int CountTargeting(FighterCombat fighter)
        {
            int count = 0;
            for (int i = 0; i < Everyone.Count; i++)
                if (Everyone[i] != this && Everyone[i].Target == fighter && Everyone[i].self.isActiveAndEnabled) count++;
            return count;
        }

        void ScoreFight(in BotSighting t)
        {
            float stamina = self.Health.Stamina / self.Health.Settings.MaxStamina;
            bool level = Mathf.Abs(t.Height) < 0.6f;
            bool nearEdge = t.Edge.Distance < 2.2f;
            // Fresh fighters are hard to push or carry out, battered ones are an invitation.
            float battered = Mathf.Clamp01(t.Fighter.Health.DamageTaken / 140f);
            // 1 = a push from here sends the target out.
            float outward = nearEdge ? Mathf.Max(0f, Vector3.Dot((t.Position - eyes.Position).normalized, t.Edge.Direction)) * (0.3f + 0.7f * battered) : 0f;
            bool ready = attackCooldown <= 0f && level;

            if (!t.Downed && ready)
            {
                if (HoldsWeapon)
                {
                    float aim = Vector3.Angle(self.Controller.Facing, BotPerception.Flat(t.Position - eyes.Position));
                    if (t.Distance < weapon.Data.Reach + 0.35f) Consider(BotAction.PickupAndSwingItem, 1.2f);
                    else if (t.Distance > 1.8f && t.Distance < 5f && aim < 35f && !t.Taken)
                        Consider(BotAction.PickupAndSwingItem, now - armedSince > 12f ? 1.5f : 0.35f * Taste.Items + 0.3f * outward);
                }
                else if (t.Distance < PunchRange + 0.15f)
                {
                    Consider(BotAction.JabCrossCombo, 0.9f * Taste.Punches);
                    if (stamina > 0.15f) Consider(BotAction.OverhandPowerStrike, (0.55f + 0.3f * outward) * Taste.Overhands);
                }
                if (t.Distance < KickRange + 0.1f && stamina > 0.2f)
                    Consider(BotAction.FrontOrRoundhouseKick, (0.55f + 0.7f * outward * Skill.EdgeSense) * Taste.Kicks);
                else if (t.Distance > 1.5f && t.Distance < 2.6f && stamina > 0.35f && !HoldsWeapon)
                    Consider(BotAction.FrontOrRoundhouseKick, 1.5f * Taste.DropkickShare * Taste.Kicks); // flying entrance
            }

            // Throwing somebody out is the best thing a bot can do.
            if (level && !t.Taken && self.Grabs.GripFraction > 0.5f && now > noGrabUntil)
            {
                float edge = t.Edge.Distance < BotPerception.FarAway ? 1f - t.Edge.Distance / 6f : 0f;
                float score = 0f;
                if (t.KO)
                {
                    float walk = Mathf.Max(0f, t.Distance - 0.8f) / 3f + 0.5f;
                    if (t.Fighter.Health.KOTimeLeft > walk) score = (HoldsWeapon ? 0.9f : 1.2f) + 0.8f * edge * Skill.EdgeSense;
                }
                else if (!t.Downed && !HoldsWeapon && t.Distance < 1.3f && attackCooldown <= 0f && stamina > 0.25f)
                    score = 0.06f + 0.25f * battered + 0.75f * battered * edge * Skill.EdgeSense;
                Consider(BotAction.GrabAndThrowOffEdge, score * Taste.Grabs);
            }

            bool pausing = attackCooldown > 0f;
            if (t.Distance < 2.6f && level)
            {
                Consider(BotAction.SpaceAndCircle, (pausing || t.Downed ? 0.6f : 0.25f) * Taste.Spacing + (stamina < 0.25f ? 0.5f : 0f));
                if (pausing && !t.Downed && t.Distance < 1.4f)
                    Consider(BotAction.Block, 0.7f * Skill.BlockChance * Taste.Blocks);
            }
            if (t.Distance > PunchRange || !level) Consider(BotAction.Approach, 0.5f * Aggression);
        }

        /// <summary>Too close to a drop, or something is about to land here.</summary>
        bool InDanger(out float score)
        {
            score = 0f;
            fleesHazard = HazardRegistry.IsDangerous(eyes.Position, 0.5f + Skill.EdgeSense);
            if (fleesHazard) score = 3f;
            else if (now < boldUntil) return false; // enough running, time to fight back
            else if (ArenaRoutes.IsOnBridge(eyes.Position + Vector3.down * self.Rig.StandingHipsHeight)) return false; // narrow, but the way
            else if (eyes.Edge.Distance < 0.45f) score = 2.2f;
            else if (eyes.Edge.Distance < 1.1f && Closest() < 1.8f)
            {
                // Dangerous only while somebody stands on the inner side.
                for (int i = 0; i < eyes.Count; i++)
                {
                    BotSighting s = eyes.Others[i];
                    if (s.Downed || s.Distance > 1.8f || Mathf.Abs(s.Height) > 0.8f) continue;
                    if (Vector3.Dot((eyes.Position - s.Position).normalized, eyes.Edge.Direction) > 0.3f) score = 1.5f * Skill.EdgeSense;
                }
            }
            return score > 0f;
        }

        float Closest()
        {
            float closest = BotPerception.FarAway;
            for (int i = 0; i < eyes.Count; i++)
                if (!eyes.Others[i].Downed && Mathf.Abs(eyes.Others[i].Height) < 1f) closest = Mathf.Min(closest, eyes.Others[i].Distance);
            return closest;
        }

        // ------------------------------------------------------------------ reflexes

        /// <summary>Notices strikes the moment they start. The answer comes after the reaction time.</summary>
        void Watch()
        {
            for (int i = 0; i < watched.Length; i++)
            {
                FighterCombat other = i < FighterCombat.All.Count ? FighterCombat.All[i] : null;
                bool attacking = other != null && other != self && other.Strikes.IsAttacking;
                bool isNew = attacking && (watched[i] != other || !wasAttacking[i]);
                watched[i] = other;
                wasAttacking[i] = attacking;
                if (!isNew || reflexAt > now || IsBusy || self.Strikes.IsAttacking) continue;
                Vector3 to = BotPerception.Flat(BotPerception.PositionOf(self) - BotPerception.PositionOf(other));
                float reach = other.Strikes.Current == null ? 1.8f : other.Strikes.Current.Kind == StrikeKind.Dropkick ? 2.8f : 1.5f; // null = item swing
                if (to.sqrMagnitude > reach * reach || Vector3.Dot(other.Controller.Facing, to.normalized) < 0.6f) continue;

                float roll = Range(0f, 1f), block = Skill.BlockChance * Taste.Blocks * (eyes.Edge.Distance < 1.5f ? 1.8f : 1f), dodge = Skill.DodgeChance * Taste.Dodges;
                if (HoldsWeapon) block = 0f;
                if (roll >= block + dodge) continue;
                reflex = roll < block ? BotAction.Block : BotAction.Dodge;
                threat = other;
                reflexAt = now + Skill.ReactionSeconds * Range(0.8f, 1.2f);
                reflexUntil = reflexAt + (reflex == BotAction.Block ? Range(0.35f, 0.8f) : 0.28f);
            }
        }

        /// <summary>True while a block or dodge is running.</summary>
        bool RunReflex()
        {
            if (reflexAt < 0f || now < reflexAt) return false;
            if (now >= reflexUntil || threat == null || IsBusy)
            {
                reflexAt = -1f;
                return false;
            }
            Vector3 to = BotPerception.Flat(BotPerception.PositionOf(threat) - BotPerception.PositionOf(self));
            if (reflex == BotAction.Block)
            {
                command.Block = true;
                command.Move = Steer(to.normalized * 0.2f); // keep facing the attacker
            }
            else
            {
                if (now - reflexAt < Time.fixedDeltaTime * 1.5f)
                {
                    Vector3 side = Vector3.Cross(Vector3.up, to.normalized) * (Chance(0.5f) ? 1f : -1f);
                    dodgeDirection = IsSafe(side, 1.3f) ? side : IsSafe(-side, 1.3f) ? -side : Vector3.zero; // zero = duck
                    command.Dodge = true;
                }
                command.Move = dodgeDirection;
            }
            return true;
        }

        // ------------------------------------------------------------------ events

        void OnHit(HitInfo hit)
        {
            if (hit.Target == self) Remember(hit.Attacker, hit.Damage / 12f);
        }

        void OnItemHit(ItemHit hit)
        {
            if (hit.Target == self) Remember(hit.Attacker, hit.Damage / 12f);
        }

        void OnThrow(ThrowInfo info)
        {
            if (info.Target == self) Remember(info.Thrower, 1f);
        }

        void Remember(FighterCombat who, float amount)
        {
            if (who == null || who == self) return;
            if (who != attacker) grudge *= 0.4f;
            attacker = who;
            grudge = Mathf.Clamp01(grudge + amount);
        }

        void OnKO(FighterCombat fighter, float seconds)
        {
            if (fighter != self && fighter == Target && self.Strikes.LastHit.Target == fighter) PlanTaunt(0.35f);
        }

        void OnEliminated(FighterCombat fighter, FighterCombat by, Vector3 exit)
        {
            if (fighter == Target) Target = null;
            if (fighter != self && by == self) PlanTaunt(1f);
        }

        void PlanTaunt(float share)
        {
            if (Chance(Taste.TauntChance * share)) tauntIn = now + Range(0.3f, 0.7f);
        }

        // ------------------------------------------------------------------ chance

        float Range(float from, float to) => from + (to - from) * (float)random.NextDouble();
        bool Chance(float probability) => random.NextDouble() < probability;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear()
        {
            Everyone.Clear();
            Urgency = 1f;
        }
    }
}
