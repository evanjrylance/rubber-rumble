using UnityEngine;

namespace Brawler
{
    /// <summary>What the next tap on the grab button does.</summary>
    public enum GrabStage { Grab, Lift, Throw, Climb }

    /// <summary>
    /// Turns five touch buttons into the full set of moves. Taps and holds share a button, and the grab button takes a
    /// person all the way: grab, lift, throw. The hands stay closed by themselves, so the thumb is free to hit.
    /// </summary>
    public sealed class TouchMoves
    {
        const float HoldForHeavy = 0.2f;     // keeping Punch or Kick down makes it the heavy version
        const float ComboSeconds = 0.7f;     // a second punch this soon comes from the other hand
        const float ReachSeconds = 0.8f;     // a tap reaches at least this long
        const float ThrowAt = 0.6f;          // how far up somebody has to be before the throw
        const float LiftPatience = 2.5f;     // a throw that never gets high enough lets go

        float punchHeld, kickHeld, sincePunch = 10f, reach, patience;
        bool leftNext, kickPending, holding, lifting, throwing;
        int liftPulse;

        /// <summary>For the picture on the grab button.</summary>
        public GrabStage Stage { get; private set; }

        public void Reset()
        {
            punchHeld = kickHeld = reach = patience = 0f;
            sincePunch = 10f;
            kickPending = holding = lifting = throwing = leftNext = false;
            liftPulse = 0;
            Stage = GrabStage.Grab;
        }

        /// <summary>Adds the touches to a command. Once per physics step.</summary>
        public void Apply(ref CombatCommand command, FighterCombat fighter, float dt)
        {
            Punch(ref command, dt);
            Kick(ref command, fighter, dt);
            command.Headbutt |= TouchInput.Take(TouchButton.Headbutt);
            command.Dodge |= TouchInput.TakeDodge();
            command.Taunt |= TouchInput.TakeTaunt();
            command.Block |= TouchInput.Block;
            Grab(ref command, fighter, dt);
        }

        void Punch(ref CombatCommand command, float dt)
        {
            sincePunch += dt;
            if (TouchInput.Take(TouchButton.Punch))
            {
                leftNext = sincePunch > ComboSeconds || !leftNext;
                if (leftNext) command.Jab = true;
                else command.Cross = true;
                sincePunch = 0f;
            }
            command.Overhand |= HeldLong(TouchInput.IsHeld(TouchButton.Punch), ref punchHeld, dt);
        }

        /// <summary>A tap kicks when the thumb comes up, unless there is nothing to decide (in the air, in a clinch).</summary>
        void Kick(ref CombatCommand command, FighterCombat fighter, float dt)
        {
            if (TouchInput.Take(TouchButton.Kick)) kickPending = true;
            bool down = TouchInput.IsHeld(TouchButton.Kick);
            bool heavy = HeldLong(down, ref kickHeld, dt);
            if (!kickPending) return;
            if (heavy) command.Roundhouse = true;
            else if (!down || !fighter.Controller.IsGrounded || fighter.Grabs.IsClinching) command.FrontKick = true;
            else return;
            kickPending = false;
        }

        static bool HeldLong(bool down, ref float held, float dt)
        {
            float before = held;
            held = down ? held + dt : 0f;
            return before < HoldForHeavy && held >= HoldForHeavy;
        }

        void Grab(ref CombatCommand command, FighterCombat fighter, float dt)
        {
            GrabController grabs = fighter.Grabs;
            bool tapped = TouchInput.Take(TouchButton.Grab), down = TouchInput.IsHeld(TouchButton.Grab);
            if (!fighter.CanAct)
            {
                Drop();
                return;
            }

            bool gripping = grabs.IsGrabbing;
            if (holding && !gripping) Drop(); // thrown, torn loose or let go
            else if (!holding && gripping && reach > 0f)
            {
                holding = true;
                reach = 0f;
                tapped = false; // that tap was meant for the grab
            }

            if (!holding)
            {
                if (tapped) reach = ReachSeconds;
                else if (reach > 0f) reach = down ? Mathf.Max(reach, dt * 2f) : reach - dt;
                command.GrabLeft |= reach > 0f;
                command.GrabRight |= reach > 0f;
                Stage = GrabStage.Grab;
                return;
            }

            bool item = grabs.HeldItem != null, wall = !item && grabs.HeldFighter == null && grabs.HeldBody(true) == null && grabs.HeldBody(false) == null;
            if (tapped)
            {
                if (item) liftPulse = 3; // a short press of Lift throws an item
                else if (lifting)
                {
                    throwing = true;
                    patience = LiftPatience;
                }
                else lifting = true;
            }
            if (throwing) patience -= dt;
            // The hands open: high enough for a throw, out of patience, or a jump or a sidestep to get away.
            bool open = (throwing && (grabs.LiftAmount >= ThrowAt || patience <= 0f)) || (!item && !grabs.IsLifting && (command.Jump || command.Dodge));
            if (open)
            {
                Drop();
                return;
            }
            command.GrabLeft = command.GrabRight = true;
            command.Lift |= lifting || liftPulse > 0;
            if (liftPulse > 0) liftPulse--;
            Stage = item || (lifting && !wall) ? GrabStage.Throw : wall ? GrabStage.Climb : GrabStage.Lift;
        }

        void Drop()
        {
            holding = lifting = throwing = false;
            reach = 0f;
            liftPulse = 0;
            Stage = GrabStage.Grab;
        }
    }
}
