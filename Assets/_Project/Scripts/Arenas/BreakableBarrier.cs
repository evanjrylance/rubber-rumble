using System;
using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// Something solid that gives way after enough hard impacts: a safety rail, and the base of ropes and skylights.
    /// Impacts are judged from how fast a fighter was before the barrier stopped it, so a crowd leaning on it does no harm.
    /// </summary>
    [DisallowMultipleComponent]
    public class BreakableBarrier : MonoBehaviour
    {
        protected const float MaxShove = 330f; // N·s, just below the knockdown threshold

        [Tooltip("Slower impacts do nothing (m/s).")]
        public float MinSpeed = 3f;
        public float MaxHealth = 100f;
        [Tooltip("Damage per m/s above Min Speed, plus the same again for any impact that counts.")]
        public float DamagePerSpeed = 20f;
        [Tooltip("Damage per N·s of a thrown or swung item.")]
        public float DamagePerImpulse = 0.5f;

        readonly float[] rest = new float[ArenaRuntime.MaxFighters];
        protected ArenaRuntime arena;
        protected BoxCollider box;
        /// <summary>Unit vector through the barrier, away from the arena.</summary>
        protected Vector3 outward;
        GameObject whole;
        string breakCue, debrisModel;
        Vector3 debrisSize;
        int debrisCount;

        public float Health { get; private set; }
        public bool IsBroken { get; private set; }
        public event Action<BreakableBarrier> Broken;

        /// <param name="wholeModel">Seen until it breaks. Null = nothing to see.</param>
        internal void Init(ArenaRuntime runtime, Vector3 outwardDirection, GameObject wholeModel, string cue, string debris, Vector3 pieceSize, int pieces)
        {
            arena = runtime;
            box = GetComponent<BoxCollider>();
            outward = outwardDirection.normalized;
            whole = wholeModel;
            breakCue = cue;
            debrisModel = debris;
            debrisSize = pieceSize;
            debrisCount = pieces;
            Health = MaxHealth;
            arena.ArenaReset += Restore;
        }

        protected virtual void OnDestroy()
        {
            if (arena != null) arena.ArenaReset -= Restore;
        }

        void FixedUpdate()
        {
            if (arena == null) return;
            if (!IsBroken)
            {
                for (int i = 0; i < arena.Tracks.Count && !IsBroken; i++)
                {
                    rest[i] -= Time.fixedDeltaTime;
                    FighterTrack track = arena.Tracks[i];
                    if (rest[i] > 0f || track.Fighter is null || !Touches(track)) continue;
                    // It works from both sides.
                    Vector3 direction = Vector3.Dot(track.Chest - transform.position, outward) > 0f ? -outward : outward;
                    if (!track.WasStopped(direction, MinSpeed, out float speed)) continue;
                    rest[i] = 0.4f;
                    Impact(track, direction, speed);
                }
            }
            Step(Time.fixedDeltaTime);
        }

        protected virtual void Step(float dt) { }

        protected virtual bool Touches(FighterTrack track) =>
            ArenaParts.DistanceToBox(track.Chest, transform.position, transform.rotation, box.size) < 0.30f
            || ArenaParts.DistanceToBox(track.Hips, transform.position, transform.rotation, box.size) < 0.34f;

        /// <summary>A fighter hit the barrier at this speed.</summary>
        protected virtual void Impact(FighterTrack track, Vector3 direction, float speed)
        {
            Damage((speed - MinSpeed + 1f) * DamagePerSpeed, track.Chest);
            if (IsBroken) CarryThrough(track.Fighter, direction, speed);
        }

        /// <summary>The barrier took most of the speed. Whoever broke it still tumbles through.</summary>
        protected static void CarryThrough(FighterCombat fighter, Vector3 direction, float speed) =>
            fighter.Controller.ApplyShove(direction * Mathf.Min(MaxShove, fighter.Rig.TotalMass * speed * 0.6f));

        public void Damage(float amount, Vector3 point)
        {
            if (IsBroken || !(amount > 0f)) return;
            float before = Health;
            Health = Mathf.Max(0f, Health - amount);
            if (Health <= 0f) Break(point);
            else Damaged(before, point);
        }

        protected virtual void Damaged(float before, Vector3 point) { }

        void Break(Vector3 point)
        {
            IsBroken = true;
            box.enabled = false;
            if (whole != null) whole.SetActive(false);
            if (debrisCount > 0)
                ArenaDebris.Scatter(transform.position, transform.rotation, box.size, debrisSize, whole != null ? debrisModel : null, debrisCount, outward * 2f);
            GameEvents.ArenaCue(breakCue, point, 1f);
            OnBroken();
            Broken?.Invoke(this);
        }

        protected virtual void OnBroken() { }

        public virtual void Restore()
        {
            Health = MaxHealth;
            IsBroken = false;
            box.enabled = true;
            if (whole != null) whole.SetActive(true);
        }

        // Fighters are judged above. This is for thrown and swung things.
        void OnCollisionEnter(Collision collision)
        {
            if (arena == null || collision.rigidbody == null || collision.gameObject.layer != LayerMask.NameToLayer(ToyShapes.PropLayer)) return;
            float impulse = collision.impulse.magnitude;
            if (impulse > 10f) Damage(impulse * DamagePerImpulse, collision.GetContact(0).point);
        }
    }
}
