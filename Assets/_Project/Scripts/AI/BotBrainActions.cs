using UnityEngine;

namespace Brawler
{
    // The doing half of BotBrain: turns the chosen action into stick and buttons, step by step.
    public partial class BotBrain
    {
        const float TauntSeconds = TauntController.Seconds + 0.2f, LiftReady = 0.45f;

        // Strikes
        readonly StrikeKind[] strikes = new StrikeKind[8];
        int strikeCount, strikeIndex;
        float strikeWait, strikeDistance;

        // Grabbing
        bool grabRunning, held, clever;
        float reachTime, holdTime, liftTime, noGrabUntil;
        int kneesLeft, throwSteps;
        Vector3 throwDirection;

        // Items
        GrabbableItem weapon, wantedItem;
        float armedSince, pickupTime, noItemUntil;
        bool throwItem;

        float tauntIn;
        bool celebrating;

        bool HoldsWeapon => weapon != null && weapon.Holder == self;

        /// <summary>Called once when an action starts.</summary>
        void Prepare(BotAction action)
        {
            strikeCount = strikeIndex = 0;
            strikeWait = 0f;
            float sloppy = (1f - Skill.Accuracy) * Range(0f, 0.5f); // strikes from too far away
            switch (action)
            {
                case BotAction.JabCrossCombo:
                    int length = 1 + random.Next(Skill.ComboLength);
                    for (int i = 0; i < length; i++) strikes[strikeCount++] = i % 2 == 0 ? StrikeKind.Jab : StrikeKind.Cross;
                    if (length >= 2 && Chance(0.45f * Taste.Overhands)) strikes[strikeCount++] = StrikeKind.Overhand;
                    else if (length >= 2 && Chance(0.35f * Taste.Kicks)) strikes[strikeCount++] = StrikeKind.FrontKick;
                    strikeDistance = PunchRange + sloppy;
                    break;
                case BotAction.OverhandPowerStrike:
                    strikes[strikeCount++] = Chance(0.2f) ? StrikeKind.Headbutt : StrikeKind.Overhand;
                    strikeDistance = PunchRange + sloppy;
                    break;
                case BotAction.FrontOrRoundhouseKick:
                    bool flying = CanDropkick() && (TargetDistance() > KickRange + 0.2f || Chance(Taste.DropkickShare * 0.4f));
                    strikes[strikeCount++] = flying ? StrikeKind.Dropkick : Chance(0.55f) ? StrikeKind.FrontKick : StrikeKind.Roundhouse;
                    strikeDistance = flying ? 2.6f : KickRange + sloppy;
                    break;
                case BotAction.GrabAndThrowOffEdge:
                    ResetGrab();
                    weapon = null; // hands free
                    grabRunning = true;
                    clever = Chance(Skill.EdgeSense);
                    kneesLeft = Chance(0.35f) ? 1 + random.Next(2) : 0;
                    break;
                case BotAction.PickupAndSwingItem:
                    PrepareItem(sloppy);
                    break;
                case BotAction.SpaceAndCircle:
                    if (Chance(0.3f)) circleSide = -circleSide;
                    break;
                case BotAction.Taunt:
                    tauntIn = 0f;
                    weapon = null; // it takes both hands
                    break;
            }
        }

        void RunAction(float dt)
        {
            switch (Action)
            {
                case BotAction.Approach: Approach(dt); break;
                case BotAction.SpaceAndCircle: Circle(); break;
                case BotAction.JabCrossCombo:
                case BotAction.OverhandPowerStrike:
                case BotAction.FrontOrRoundhouseKick: Strike(dt); break;
                case BotAction.GrabAndThrowOffEdge: GrabAndThrow(dt); break;
                case BotAction.PickupAndSwingItem: UseItem(dt); break;
                case BotAction.Block:
                    command.Block = true;
                    if (Target != null) command.Move = Steer(ToTarget().normalized * 0.2f);
                    break;
                case BotAction.FleeEdgeOrHazard: Flee(); break;
                case BotAction.Taunt: DoTaunt(); break;
                default: Begin(BotAction.Approach); break;
            }
        }

        Vector3 ToTarget() => BotPerception.Flat(BotPerception.PositionOf(Target) - BotPerception.PositionOf(self));
        float TargetDistance() => Target != null ? ToTarget().magnitude : BotPerception.FarAway;
        bool TargetGone => Target == null || !Target.isActiveAndEnabled;

        // ------------------------------------------------------------------ walking

        void Approach(float dt)
        {
            if (TargetGone)
            {
                // Nobody left to fight: stroll around.
                Vector3 back = BotPerception.Flat(home - BotPerception.PositionOf(self));
                if (back.magnitude > 1.2f) command.Move = Steer(back.normalized * 0.5f);
                return;
            }

            Vector3 position = BotPerception.PositionOf(self), to = ToTarget();
            float distance = to.magnitude;
            if (!IsTargetFlying() && FollowRoute(position)) return;

            // Come from the inner side, so that every hit pushes the target out.
            ArenaEdge edge = BotPerception.EdgeOf(Target);
            if (edge.Distance < 2.5f && distance > 0.5f && Vector3.Dot(to / distance, edge.Direction) < 0.2f)
                to -= edge.Direction * (0.9f * Skill.EdgeSense);

            if (distance < PunchRange * 0.85f)
            {
                command.Move = Steer(to.normalized * 0.2f);
                return;
            }
            wantsToMove = true;
            command.Move = Steer(to.normalized * (distance > 1.6f ? 1f : 0.75f));
            command.Sprint = distance > 2.8f && self.Health.Stamina > 35f;

            // Pure high spirits.
            jumpIn -= dt;
            if (jumpIn > 0f) return;
            jumpIn = Range(1.5f, 5f) / (0.4f + 2f * Taste.Chaos);
            if (distance > 2.5f && Chance(0.5f) && IsSafe(command.Move, 1.6f)) command.Jump = true;
        }

        bool IsTargetFlying() =>
            Target.Controller.State == RagdollState.Airborne || Target.Grabs.IsCarried;

        void Circle()
        {
            if (TargetGone) return;
            Vector3 to = ToTarget();
            float distance = to.magnitude;
            if (distance < 0.05f) return;
            Vector3 toward = to / distance, side = Vector3.Cross(Vector3.up, toward);

            // Drift to the inner side of a target near an edge.
            ArenaEdge edge = BotPerception.EdgeOf(Target);
            if (edge.Distance < 2.5f && Mathf.Abs(Vector3.Dot(side, edge.Direction)) > 0.2f) circleSide = -Mathf.Sign(Vector3.Dot(side, edge.Direction));

            float wanted = 1.6f + 0.3f * Mathf.Sin(now * 1.3f);
            Vector3 move = side * circleSide + toward * Mathf.Clamp((distance - wanted) * 1.5f, -1f, 1f);
            ArenaEdge own = BotPerception.EdgeOf(self);
            if (own.Distance < 1.7f) move -= own.Direction * (1.7f - own.Distance); // the middle is healthier
            wantsToMove = true;
            Vector3 steered = Steer(move.normalized * 0.75f);
            if (Vector3.Dot(steered, move) < 0f) circleSide = -circleSide;
            command.Move = steered;
        }

        void Flee()
        {
            Vector3 position = BotPerception.PositionOf(self);
            Vector3 to;
            if (fleesHazard)
            {
                Vector3 goal = ArenaRuntime.Current != null ? ArenaRuntime.Current.SafestPointNear(position) : home;
                to = BotPerception.Flat(goal - position);
            }
            else
            {
                // Inward, and past whoever stands there.
                to = -BotPerception.EdgeOf(self).Direction;
                if (Target != null && TargetDistance() < 1.2f) to += Vector3.Cross(Vector3.up, ToTarget().normalized) * (0.8f * circleSide);
                if (actionTime > 0.8f) boldUntil = now + 2f;
            }
            if (to.sqrMagnitude < 0.04f) return;
            wantsToMove = true;
            command.Move = Steer(to.normalized);
            command.Sprint = true;
        }

        /// <summary>The round is over. The winner enjoys it.</summary>
        public void Celebrate(bool winner)
        {
            strikeCount = strikeIndex = 0;
            ResetGrab();
            Target = null;
            tauntIn = winner ? now + 0.2f : 0f;
            celebrating = winner;
        }

        void DoTaunt()
        {
            if (actionTime < 0.3f) command.Taunt = !self.Grabs.IsGrabbing;
            if (actionTime >= TauntSeconds) Begin(BotAction.Approach);
        }

        // ------------------------------------------------------------------ striking

        void Strike(float dt)
        {
            if (TargetGone || strikeIndex >= strikeCount || Target.Controller.State == RagdollState.KO)
            {
                EndStrikes();
                return;
            }
            Vector3 to = ToTarget();
            float distance = to.magnitude;
            StrikeKind kind = strikes[strikeIndex];
            strikeWait += dt;
            if (strikeWait > 0.6f || distance > strikeDistance + 0.9f)
            {
                EndStrikes();
                return;
            }

            Vector3 direction = distance > 0.05f ? to / distance : self.Controller.Facing;
            // Keep walking only as far as needed, but always turn toward the target.
            command.Move = Steer(direction * (distance > 0.8f ? 0.8f : 0.2f));
            if (distance > strikeDistance || Vector3.Angle(self.Controller.Facing, direction) > 35f) return;
            Press(kind);
        }

        void EndStrikes()
        {
            strikeCount = strikeIndex = 0;
            attackCooldown = Skill.AttackPause * Range(0.6f, 1.5f) / Aggression;
            Begin(BotAction.SpaceAndCircle);
            nextThink = Mathf.Min(nextThink, now + 0.1f);
        }

        void OnStrikeStarted(StrikeDataSO strike)
        {
            strikeWait = 0f;
            if (Action == BotAction.GrabAndThrowOffEdge) kneesLeft--;
            else if (strikeIndex < strikeCount) strikeIndex++;
        }

        void OnSwingStarted(GrabbableItem item, bool heavy)
        {
            strikeWait = 0f;
            if (strikeIndex < strikeCount) strikeIndex++;
        }

        void Press(StrikeKind kind)
        {
            switch (kind)
            {
                case StrikeKind.Jab: command.Jab = true; break;
                case StrikeKind.Cross: command.Cross = true; break;
                case StrikeKind.Overhand: command.Overhand = true; break;
                case StrikeKind.FrontKick: command.FrontKick = true; break;
                case StrikeKind.Roundhouse: command.Roundhouse = true; break;
                case StrikeKind.Headbutt: command.Headbutt = true; break;
                case StrikeKind.Dropkick: command.Jump = command.FrontKick = true; break;
            }
        }

        /// <summary>A missed dropkick flies on for metres, so there must be floor behind the target.</summary>
        bool CanDropkick()
        {
            if (TargetGone || self.Health.Stamina < 30f) return false;
            Vector3 to = ToTarget();
            return to.magnitude > 1.1f && IsSafe(to.normalized, 3.4f);
        }

        // ------------------------------------------------------------------ grabbing and throwing

        void ResetGrab()
        {
            grabRunning = held = clever = false;
            reachTime = holdTime = liftTime = 0f;
            throwSteps = 0;
        }

        void EndGrab(float pause)
        {
            ResetGrab();
            noGrabUntil = now + pause;
            attackCooldown = Mathf.Max(attackCooldown, 0.3f);
            Begin(BotAction.SpaceAndCircle);
            nextThink = Mathf.Min(nextThink, now + 0.1f);
        }

        void GrabAndThrow(float dt)
        {
            if (throwSteps > 0) // hands are open, keep the stick outward for a moment
            {
                command.Move = throwDirection;
                if (--throwSteps == 0) EndGrab(1f);
                return;
            }
            FighterCombat victim = self.Grabs.HeldFighter;
            if (victim == null) Reach(dt);
            else Carry(victim, dt);
        }

        void Reach(float dt)
        {
            if (actionTime > 0.2f && self.Grabs.HeldItem != null)
            {
                Arm(self.Grabs.HeldItem); // an item lay in the way: also nice
                EndGrab(0.5f);
                return;
            }
            if (held || TargetGone || actionTime > 4f || reachTime > 1.2f || BotPerception.HolderOf(Target, self) != null)
            {
                EndGrab(held ? 0.6f : 1.5f);
                return;
            }
            Vector3 position = BotPerception.PositionOf(self);
            Vector3 to = BotPerception.Flat(Target.Rig.Body(BoneId.Chest).position - position);
            float distance = to.magnitude;
            Vector3 direction = distance > 0.05f ? to / distance : self.Controller.Facing;
            if (distance > GrabRange)
            {
                wantsToMove = true;
                command.Move = Steer(direction);
                command.Sprint = distance > 2f;
                return;
            }
            reachTime += dt;
            command.GrabLeft = command.GrabRight = true;
            // Hands and a small lunge find the way by themselves once it looks at the victim.
            if (Vector3.Angle(self.Controller.Facing, direction) > 20f || distance > 0.75f) command.Move = Steer(direction * 0.3f);
        }

        void Carry(FighterCombat victim, float dt)
        {
            if (!held)
            {
                held = true;
                Target = victim; // perhaps somebody else stumbled into the hands
            }
            holdTime += dt;
            command.GrabLeft = command.GrabRight = true;
            if (!self.Grabs.IsClinching && holdTime < 0.35f) return; // the second hand is on its way

            if (victim.CanAct && kneesLeft > 0 && holdTime < 1.6f)
            {
                if (Chance(0.25f)) command.Headbutt = true;
                else command.FrontKick = true;
                return;
            }

            Vector3 position = BotPerception.PositionOf(self);
            command.Lift = true;
            if (self.Grabs.IsLifting) liftTime += dt;
            else if (holdTime > 2.4f)
            {
                Release(self.Controller.Facing);
                return;
            }

            ArenaEdge edge = BotPerception.EdgeOf(self);
            bool nearEdge = edge.Distance < BotPerception.FarAway;
            Vector3 direction = nearEdge ? edge.Direction : BotPerception.Flat(position - home);
            direction = direction.sqrMagnitude > 0.09f ? direction.normalized : self.Controller.Facing;
            if (!clever)
            {
                direction = self.Controller.Facing;
                if (liftTime > 0.9f) Release(direction);
                else command.Move = Steer(direction * 0.6f);
                return;
            }

            wantsToMove = true;
            command.Move = nearEdge && edge.Distance < 1.1f ? direction * 0.12f : Steer(direction);
            if (liftTime < LiftReady) return;
            if (nearEdge && edge.Distance <= ThrowRange) Release(direction);
            else if (self.Grabs.GripFraction < 0.18f) Release(Bowling(position, direction));
        }

        void Release(Vector3 direction)
        {
            command.GrabLeft = command.GrabRight = command.Lift = false;
            command.Move = throwDirection = direction;
            throwSteps = 4;
        }

        /// <summary>No edge in reach: throw the victim at somebody else.</summary>
        Vector3 Bowling(Vector3 position, Vector3 otherwise)
        {
            for (int i = 0; i < FighterCombat.All.Count; i++)
            {
                FighterCombat other = FighterCombat.All[i];
                if (other == self || other == Target || other.Controller.State == RagdollState.KO) continue;
                Vector3 to = BotPerception.Flat(BotPerception.PositionOf(other) - position);
                if (to.sqrMagnitude < 12f && to.sqrMagnitude > 0.5f && Vector3.Dot(to.normalized, self.Controller.Facing) > -0.3f) return to.normalized;
            }
            return otherwise;
        }

        // ------------------------------------------------------------------ in trouble

        /// <summary>Held or carried: wriggle, hit and pull toward the middle.</summary>
        void Struggle(FighterCombat holder, float dt)
        {
            stuckTime = 0f;
            Vector3 away = BotPerception.Flat(home - BotPerception.PositionOf(self));
            if (holder != null && away.sqrMagnitude < 1f) away = BotPerception.Flat(BotPerception.PositionOf(self) - BotPerception.PositionOf(holder));
            command.Move = away.normalized;
            if (!Chance(Skill.MashRate * dt)) return;
            float roll = Range(0f, 1f);
            if (roll < 0.35f) command.Jump = true;
            else if (roll < 0.7f) command.Headbutt = true;
            else command.Jab = true;
        }

        /// <summary>Falling past an edge: grab it and climb. True while hanging or falling over the drop.</summary>
        bool CatchLedge()
        {
            Vector3 position = BotPerception.PositionOf(self);
            bool hanging = self.Grabs.IsWrestling && self.Grabs.HeldBody(true) == null && self.Grabs.HeldBody(false) == null;
            hung |= hanging;
            if (!hanging && BotPerception.IsFloor(position, 1.6f)) return false;
            command.Move = BotPerception.Flat(home - position).normalized;
            command.GrabLeft = command.GrabRight = true;
            command.Lift = hanging;
            return true;
        }

        void TickStuck(float dt)
        {
            Vector3 position = BotPerception.PositionOf(self);
            if (unstickLeft > 0f)
            {
                unstickLeft -= dt;
                command = new CombatCommand { Move = Steer(unstickDirection), Jump = unstickLeft > 0.65f };
                return;
            }
            if (!wantsToMove || self.Controller.State == RagdollState.Staggered || self.Strikes.IsAttacking
                || (position - stuckFrom).sqrMagnitude > StuckDistance * StuckDistance)
            {
                stuckTime = 0f;
                stuckFrom = position;
                return;
            }
            stuckTime += dt;
            if (stuckTime < StuckSeconds) return;

            // Hop sideways and look for somebody else for a while.
            TimeStuck += stuckTime;
            stuckTime = 0f;
            unstickLeft = 0.8f;
            float angle = Range(60f, 140f) * (Chance(0.5f) ? 1f : -1f);
            Vector3 blocked = Target != null ? ToTarget() : self.Controller.Facing;
            unstickDirection = Quaternion.AngleAxis(angle, Vector3.up) * (blocked.sqrMagnitude > 0.01f ? blocked.normalized : self.Controller.Facing);
            avoided = Target;
            avoidUntil = now + 3f;
            if (grabRunning) EndGrab(1f);
        }

        // ------------------------------------------------------------------ safe steps

        /// <summary>A safe place inside: the middle of the spawn points on this level.</summary>
        void FindHome()
        {
            ArenaRuntime arena = ArenaRuntime.Current;
            if (arena == null || arena.Definition == null || arena.Definition.SpawnPoints.Length == 0) return;
            Vector3[] points = arena.Definition.SpawnPoints;
            Vector3 sum = Vector3.zero, nearest = points[0];
            float shortest = float.MaxValue;
            int count = 0;
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 point = points[i] + Vector3.up * self.Rig.StandingHipsHeight;
                bool level = Mathf.Abs(point.y - eyes.Position.y) < 0.8f;
                float distance = (point - eyes.Position).sqrMagnitude + (level ? 0f : 100f);
                if (HazardRegistry.IsDangerous(point, 1f)) continue;
                if (distance < shortest)
                {
                    shortest = distance;
                    nearest = point;
                }
                if (!level) continue;
                sum += point;
                count++;
            }
            home = count > 0 ? sum / count : nearest;
            if (count > 0 && (!BotPerception.IsFloor(home) || HazardRegistry.IsDangerous(home, 1f))) home = nearest;
        }

        /// <summary>Bends a wanted step around drops, walls and hazards. Never returns a step off the edge.</summary>
        Vector3 Steer(Vector3 wanted)
        {
            float size = wanted.magnitude;
            if (size < 0.01f) return Vector3.zero;
            if (!self.Controller.IsGrounded) return wanted;
            Vector3 direction = wanted / size;
            Vector3 velocity = BotPerception.Flat(self.Rig.CenterOfMassVelocity);
            float look = 0.5f + 0.2f * velocity.magnitude;

            // Sliding toward a drop beats every plan.
            if (velocity.sqrMagnitude > 0.5f && !BotPerception.IsFloor(BotPerception.PositionOf(self) + velocity * 0.35f))
                return BotPerception.Flat(home - BotPerception.PositionOf(self)).normalized;

            if (IsSafe(direction, look)) return wanted;
            for (int angle = 30; angle <= 150; angle += 30)
            {
                Vector3 one = Quaternion.AngleAxis(angle * circleSide, Vector3.up) * direction;
                if (IsSafe(one, look)) return one * size;
                Vector3 other = Quaternion.AngleAxis(-angle * circleSide, Vector3.up) * direction;
                if (IsSafe(other, look)) return other * size;
            }
            return BotPerception.Flat(home - BotPerception.PositionOf(self)).normalized * size;
        }

        /// <summary>Floor, no wall and no new danger along a straight step.</summary>
        bool IsSafe(Vector3 direction, float distance)
        {
            Vector3 from = BotPerception.PositionOf(self);
            for (float d = Mathf.Min(0.5f, distance); ; d = Mathf.Min(d + 0.6f, distance))
            {
                if (!BotPerception.IsFloor(from + direction * d)) return false;
                if (d >= distance) break;
            }
            if (BotPerception.IsWallBetween(from, direction, 0.45f)) return false;
            return !HazardRegistry.IsDangerous(from + direction * distance, 0.4f) || HazardRegistry.IsDangerous(from, 0.4f);
        }

        /// <summary>Way to a target on another deck. False = no detour needed.</summary>
        bool FollowRoute(Vector3 position)
        {
            Vector3 feet = Vector3.down * self.Rig.StandingHipsHeight;
            if (!ArenaRoutes.TryNext(position + feet, BotPerception.PositionOf(Target) + feet, out Vector3 next, out bool jump)) return false;
            Vector3 to = BotPerception.Flat(next - position);
            if (to.sqrMagnitude < 0.0025f) return false;
            Vector3 direction = to.normalized;
            wantsToMove = true;
            if (!jump)
            {
                // On the way over a plank the plan is exact, so only a hole stops it.
                bool open = BotPerception.IsFloor(position + direction * Mathf.Min(0.55f, to.magnitude));
                command.Move = open ? direction : Steer(direction);
                return true;
            }
            // A run-up, then the leap from the last bit of floor.
            command.Sprint = true;
            command.Move = direction;
            if (!self.Controller.IsGrounded || BotPerception.IsFloor(position + direction * 0.45f)) return true;
            Vector3 velocity = BotPerception.Flat(self.Rig.CenterOfMassVelocity);
            bool fastEnough = Vector3.Dot(velocity, direction) > 1.8f && to.magnitude < 2.6f;
            if (fastEnough) command.Jump = true;
            else command.Move = BotPerception.Flat(home - position).normalized;
            return true;
        }

        // ------------------------------------------------------------------ items

        void Arm(GrabbableItem item)
        {
            weapon = item;
            armedSince = now;
        }

        void CheckWeapon()
        {
            GrabbableItem inHand = self.Grabs.HeldItem;
            if (inHand == weapon) return;
            if (inHand != null) Arm(inHand);
            else weapon = null;
        }

        void ScoreItems(int targetIndex)
        {
            GrabbableItem item = eyes.NearestItem;
            if (HoldsWeapon || item == null || eyes.ItemDistance > 5f || now < noItemUntil || !self.Controller.IsGrounded) return;
            if (ArenaRoutes.TryNext(eyes.Position, item.GrabPoint, out _, out _)) return; // on another deck
            float score = 0.75f * (1f - eyes.ItemDistance / 7f);
            if (Closest() < 1.3f) score *= 0.4f; // not in the middle of a punch-up
            // Do not walk past the target for it.
            if (targetIndex >= 0 && eyes.ItemDistance > eyes.Others[targetIndex].Distance + 1.5f) score *= 0.5f;
            Consider(BotAction.PickupAndSwingItem, score * Skill.ItemUse * Taste.Items);
        }

        void PrepareItem(float sloppy)
        {
            pickupTime = 0f;
            throwItem = false;
            wantedItem = HoldsWeapon ? null : eyes.NearestItem;
            if (!HoldsWeapon) return;
            throwItem = TargetDistance() > weapon.Data.Reach + 0.4f;
            if (throwItem) return;
            int length = 1 + random.Next(Mathf.Max(1, Skill.ComboLength - 1));
            for (int i = 0; i < length; i++) strikes[strikeCount++] = StrikeKind.Jab;
            if (Chance(0.35f * Taste.Overhands)) strikes[strikeCount++] = StrikeKind.Overhand;
            strikeDistance = weapon.Data.Reach + 0.2f + sloppy;
        }

        void UseItem(float dt)
        {
            if (!HoldsWeapon) PickUp(dt);
            else if (throwItem) ThrowItem();
            else Strike(dt); // jab and overhand swing whatever is in the hands
        }

        void PickUp(float dt)
        {
            GrabbableItem inHand = self.Grabs.HeldItem;
            if (inHand != null)
            {
                Arm(inHand);
                Begin(BotAction.Approach);
                return;
            }
            if (wantedItem == null || !wantedItem.IsAvailable || pickupTime > 1.6f || actionTime > 4f)
            {
                if (wantedItem != null && wantedItem.IsAvailable) noItemUntil = now + 4f;
                Begin(BotAction.Approach);
                return;
            }
            Vector3 to = BotPerception.Flat(wantedItem.GrabPoint - BotPerception.PositionOf(self));
            float distance = to.magnitude;
            Vector3 direction = distance > 0.05f ? to / distance : self.Controller.Facing;
            if (distance > 0.75f)
            {
                wantsToMove = true;
                command.Move = Steer(direction * (distance > 1.2f ? 1f : 0.6f));
                command.Sprint = distance > 2.5f && self.Health.Stamina > 40f;
            }
            if (distance > 1.05f) return;
            pickupTime += dt;
            command.GrabLeft = command.GrabRight = true;
            if (distance <= 0.75f && Vector3.Angle(self.Controller.Facing, direction) > 25f) command.Move = Steer(direction * 0.25f);
        }

        void ThrowItem()
        {
            if (TargetGone || actionTime > 1.2f)
            {
                Begin(BotAction.Approach);
                return;
            }
            Vector3 direction = ToTarget().normalized;
            command.Move = Steer(direction * 0.3f);
            bool aimed = Vector3.Angle(self.Controller.Facing, direction) < 8f + 25f * (1f - Skill.Accuracy);
            if (aimed && !self.Grabs.IsThrowingItem) command.Lift = true;
        }
    }
}
