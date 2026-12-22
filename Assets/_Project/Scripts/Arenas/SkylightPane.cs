using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// A glass roof window, flush with the floor. Hard landings and slams crack it, then it gives way.
    /// A cracked pane also wears out under anyone who stands on it. The fall below is an elimination.
    /// </summary>
    public class SkylightPane : BreakableBarrier, IHazardZone
    {
        const float CrackedBelow = 0.65f; // part of full health
        const float LoadPerSecond = 11f;  // damage by one fighter standing on cracked glass

        GameObject clearGlass, crackedGlass;
        float creak;

        public bool IsCracked => !IsBroken && Health <= MaxHealth * CrackedBelow;

        internal void SetGlass(GameObject clear, GameObject cracked)
        {
            clearGlass = clear;
            crackedGlass = cracked;
            ShowGlass();
        }

        void OnEnable() => HazardRegistry.Add(this);
        void OnDisable() => HazardRegistry.Remove(this);

        bool IsOver(Vector3 point, float margin)
        {
            Vector3 p = point - transform.position;
            return Mathf.Abs(p.x) < box.size.x * 0.5f + margin && Mathf.Abs(p.z) < box.size.z * 0.5f + margin;
        }

        public bool IsDangerous(Vector3 point, float lookAhead) =>
            box != null && (IsBroken || IsCracked) && IsOver(point, 0.25f) && point.y < 2f;

        protected override bool Touches(FighterTrack track) =>
            IsOver(track.Hips, 0.05f) && track.Hips.y > transform.position.y && track.Hips.y < transform.position.y + 0.85f;

        protected override void Impact(FighterTrack track, Vector3 direction, float speed)
        {
            // Bodies slam harder than feet.
            bool limp = track.Fighter.Controller.State == RagdollState.KO;
            float damage = (speed - MinSpeed + 1f) * DamagePerSpeed * (limp ? 1.7f : 1f) * (1f + 0.6f * arena.Intensity);
            if (!IsCracked) damage = Mathf.Min(damage, Health - 15f); // it always cracks before it breaks
            Damage(damage, track.Hips);
        }

        protected override void Step(float dt)
        {
            if (!IsCracked) return;
            int load = 0;
            for (int i = 0; i < arena.Tracks.Count; i++)
                if (!(arena.Tracks[i].Fighter is null) && Touches(arena.Tracks[i])) load++;
            if (load == 0) return;
            creak -= dt;
            if (creak <= 0f)
            {
                creak = 0.9f;
                GameEvents.ArenaCue("glass_crack", transform.position, 0.35f);
            }
            Damage(load * LoadPerSecond * (1f + arena.Intensity) * dt, transform.position);
        }

        protected override void Damaged(float before, Vector3 point)
        {
            if (before <= MaxHealth * CrackedBelow || !IsCracked) return;
            creak = 0.9f;
            ShowGlass();
            GameEvents.ArenaCue("glass_crack", point, 0.8f);
        }

        public override void Restore()
        {
            base.Restore();
            creak = 0f;
            ShowGlass();
        }

        void ShowGlass()
        {
            if (clearGlass == null || crackedGlass == null) return;
            clearGlass.SetActive(!IsCracked);
            crackedGlass.SetActive(IsCracked);
        }
    }
}
