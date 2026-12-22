using UnityEngine;

namespace Brawler
{
    /// <summary>What FighterMotionWatch reports. Effects and sound both listen.</summary>
    public interface IFighterMotionListener
    {
        /// <summary>Came down on its feet. Speed in m/s, floor = point under the hips.</summary>
        void FighterLanded(FighterCombat fighter, Vector3 floor, float speed);
        /// <summary>A limp body hit something. Point = hips.</summary>
        void FighterSlammed(FighterCombat fighter, Vector3 point, float speed);
        void FighterStepped(FighterCombat fighter, Vector3 floor, float speed);
        /// <summary>A strike left its wind-up.</summary>
        void FighterSwung(FighterCombat fighter, StrikeDataSO strike);
        /// <summary>Entered the arena: first spawn, respawn or new round.</summary>
        void FighterAppeared(FighterCombat fighter, Vector3 point);
    }

    /// <summary>
    /// Watches all fighters once per frame and turns their movement into moments: steps, landings, slams, swings.
    /// Reads only, never allocates while running.
    /// </summary>
    public sealed class FighterMotionWatch
    {
        const float Stride = 0.85f;

        sealed class Track
        {
            public FighterCombat Fighter;
            public bool Seen, Swinging, WasAirborne;
            public Vector3 Position, Velocity;
            public float Walked, Quiet;
            public StrikeDataSO Strike;
        }

        readonly Track[] tracks = new Track[16];
        readonly IFighterMotionListener listener;

        public FighterMotionWatch(IFighterMotionListener listener)
        {
            this.listener = listener;
            for (int i = 0; i < tracks.Length; i++) tracks[i] = new Track();
        }

        /// <summary>dt = game time of this frame.</summary>
        public void Tick(float dt)
        {
            if (dt <= 0f) return;
            for (int i = 0; i < tracks.Length; i++) tracks[i].Seen = false;
            for (int i = 0; i < FighterCombat.All.Count; i++)
            {
                FighterCombat fighter = FighterCombat.All[i];
                if (fighter.Controller == null || fighter.Rig == null || fighter.Strikes == null) continue;
                Track track = Find(fighter, out bool isNew);
                if (track == null) continue;
                track.Seen = true;
                Watch(track, dt, isNew);
            }
            for (int i = 0; i < tracks.Length; i++)
                if (!tracks[i].Seen) tracks[i].Fighter = null;
        }

        Track Find(FighterCombat fighter, out bool isNew)
        {
            Track free = null;
            isNew = false;
            for (int i = 0; i < tracks.Length; i++)
            {
                if (ReferenceEquals(tracks[i].Fighter, fighter)) return tracks[i];
                if (free == null && tracks[i].Fighter is null) free = tracks[i];
            }
            if (free == null) return null;
            isNew = true;
            free.Fighter = fighter;
            return free;
        }

        void Watch(Track t, float dt, bool isNew)
        {
            FighterCombat fighter = t.Fighter;
            Rigidbody hips = fighter.Rig.Body(BoneId.Hips);
            Vector3 position = hips.position, velocity = hips.linearVelocity;
            RagdollState state = fighter.Controller.State;
            bool grounded = fighter.Controller.IsGrounded, airborne = state == RagdollState.Airborne;

            if (isNew || (position - t.Position).sqrMagnitude > 4f) // spawned or teleported
            {
                t.Position = position;
                t.Velocity = velocity;
                t.Walked = t.Quiet = 0f;
                t.WasAirborne = t.Swinging = false;
                listener.FighterAppeared(fighter, position);
                return;
            }

            t.Quiet -= dt;
            Vector3 before = t.Velocity;
            float lost = (before - velocity).magnitude;
            if (t.WasAirborne && !airborne && grounded && state != RagdollState.KO)
            {
                if (before.y < -1.2f && t.Quiet <= 0f)
                {
                    t.Quiet = 0.25f;
                    listener.FighterLanded(fighter, FloorUnder(fighter, position), -before.y);
                }
            }
            else if (state == RagdollState.KO && t.Quiet <= 0f && before.sqrMagnitude > 3f && lost > 1.6f && velocity.sqrMagnitude < before.sqrMagnitude * 0.7f)
            {
                t.Quiet = 0.4f;
                listener.FighterSlammed(fighter, position, before.magnitude);
            }

            if (state == RagdollState.Moving && grounded)
            {
                float dx = position.x - t.Position.x, dz = position.z - t.Position.z;
                t.Walked += Mathf.Sqrt(dx * dx + dz * dz);
                if (t.Walked > Stride)
                {
                    t.Walked = 0f;
                    listener.FighterStepped(fighter, FloorUnder(fighter, position), new Vector2(velocity.x, velocity.z).magnitude);
                }
            }

            StrikeDataSO strike = fighter.Strikes.IsActivePhase ? fighter.Strikes.Current : null;
            if (strike != null && (!t.Swinging || strike != t.Strike)) listener.FighterSwung(fighter, strike);
            t.Swinging = strike != null;
            t.Strike = strike;

            t.WasAirborne = airborne;
            t.Position = position;
            t.Velocity = velocity;
        }

        static Vector3 FloorUnder(FighterCombat fighter, Vector3 hips) => hips + Vector3.down * (fighter.Rig.StandingHipsHeight - 0.03f);
    }
}
