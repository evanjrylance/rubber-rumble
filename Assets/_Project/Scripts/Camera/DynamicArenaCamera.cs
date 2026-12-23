using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Brawler
{
    /// <summary>
    /// The arena camera: keeps everybody who is in play in the picture and never loses the player. ArenaFraming does
    /// the math; this component collects the fighters, listens for hits and moves the camera.
    /// </summary>
    [DefaultExecutionOrder(100)] // after everything that moves fighters
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public class DynamicArenaCamera : MonoBehaviour
    {
        const float ThumbRoom = 0.88f; // on a phone thumbs cover the sides, so fighters stay nearer the middle
        const float CloseUpDelay = 0.9f; // the last elimination is seen before the camera turns to the winner

        readonly ArenaFraming framing = new ArenaFraming();
        readonly FighterCombat[] slots = new FighterCombat[ArenaFraming.MaxSubjects];
        readonly bool[] listed = new bool[ArenaFraming.MaxSubjects];

        Camera view;
        MatchManager match;
        ArenaRuntime arena;
        FighterCombat star;
        float starClock;
        bool snapPending = true;

        public static DynamicArenaCamera Current { get; private set; }
        public ArenaFraming Framing => framing;

        /// <summary>Creates the camera rig (camera, audio listener, slow motion) for the current arena and match.</summary>
        public static DynamicArenaCamera Create()
        {
            var go = new GameObject("Main Camera") { tag = "MainCamera" };
            var camera = go.AddComponent<Camera>();
            camera.fieldOfView = 42f;
            camera.nearClipPlane = 0.15f;
            camera.farClipPlane = 260f;
            camera.allowHDR = true;
            camera.allowMSAA = true;
            UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            data.dithering = true;
            go.AddComponent<AudioListener>();
            go.transform.SetPositionAndRotation(new Vector3(0f, 6f, -10f), Quaternion.Euler(28f, 0f, 0f));
            go.AddComponent<SlowMotionDirector>();
            return go.AddComponent<DynamicArenaCamera>();
        }

        /// <summary>Adds camera trauma, 0..1.</summary>
        public void Shake(float trauma) => framing.Shake(trauma);

        /// <summary>Jumps to the right place without a pan, for example after everybody was moved.</summary>
        public void Snap() => snapPending = true;

        /// <summary>Close-up of one fighter. Null goes back to the arena.</summary>
        public void ShowStar(FighterCombat fighter)
        {
            star = fighter;
            starClock = 0f;
            if (fighter == null) framing.EndCloseUp();
        }

        void Awake()
        {
            Current = this;
            view = GetComponent<Camera>();
        }

        void OnDestroy()
        {
            if (Current == this) Current = null;
        }

        void OnEnable()
        {
            CombatEvents.OnStrikeHit += Struck;
            CombatEvents.OnHeavyKO += HeavyKnockout;
            CombatEvents.OnKO += Knockout;
            CombatEvents.OnThrow += Thrown;
            GameEvents.OnItemHit += ItemStruck;
            GameEvents.OnItemBroken += ItemBroke;
            GameEvents.OnFighterEliminated += Eliminated;
            GameEvents.OnArenaCue += Cue;
        }

        void OnDisable()
        {
            CombatEvents.OnStrikeHit -= Struck;
            CombatEvents.OnHeavyKO -= HeavyKnockout;
            CombatEvents.OnKO -= Knockout;
            CombatEvents.OnThrow -= Thrown;
            GameEvents.OnItemHit -= ItemStruck;
            GameEvents.OnItemBroken -= ItemBroke;
            GameEvents.OnFighterEliminated -= Eliminated;
            GameEvents.OnArenaCue -= Cue;
            Bind(null);
        }

        // ------------------------------------------------------------------ following

        void LateUpdate()
        {
            if (match != MatchManager.Current) Bind(MatchManager.Current);
            if (arena != ArenaRuntime.Current) ReadArena();

            Collect();
            if (snapPending && FighterCombat.All.Count > 0)
            {
                snapPending = false;
                framing.Snap(Aspect, 1.35f);
            }

            float real = Time.timeScale == 0f ? 0f : Time.unscaledDeltaTime;
            if (star != null && real > 0f)
            {
                starClock += real;
                if (starClock > CloseUpDelay) framing.CloseUp(star.Rig.Bone(BoneId.Chest).position, star.Controller.Facing);
            }
            // In slow motion the camera keeps some speed of its own, in a hitstop it freezes with the fighters.
            float dt = HitstopService.IsActive ? Time.deltaTime : real * Mathf.Lerp(0.5f, 1f, Time.timeScale);
            framing.Step(dt, real, Aspect, GameSettings.ScreenShake);

            transform.SetPositionAndRotation(framing.Eye + framing.Rotation * framing.ShakeOffset, framing.Rotation * Quaternion.Euler(framing.ShakeAngles));
            view.fieldOfView = framing.FieldOfView;
        }

        float Aspect => TouchInput.IsActive ? view.aspect * ThumbRoom : view.aspect;

        void ReadArena()
        {
            arena = ArenaRuntime.Current;
            if (arena == null || arena.Definition == null) return;
            Bounds box = arena.Definition.CameraBounds;
            if (box.size.x > 1f && box.size.z > 1f) framing.SetArena(box.min, box.max, 0f);
            snapPending = true;
        }

        void Collect()
        {
            for (int i = 0; i < listed.Length; i++) listed[i] = false;
            if (match != null && match.Entrants.Count > 0)
            {
                for (int i = 0; i < match.Entrants.Count; i++)
                {
                    MatchEntrant entrant = match.Entrants[i];
                    if (entrant.Fighter != null) Follow(entrant.Fighter, !entrant.IsOut, entrant.IsPlayer);
                }
            }
            else
            {
                for (int i = 0; i < FighterCombat.All.Count; i++) Follow(FighterCombat.All[i], true, false);
            }
            for (int i = 0; i < slots.Length; i++)
            {
                if (listed[i] || slots[i] is null) continue;
                slots[i] = null;
                framing.DropSubject(i);
            }
        }

        void Follow(FighterCombat fighter, bool inPlay, bool isPlayer)
        {
            if (fighter.Controller == null || fighter.Rig == null) return;
            int slot = -1;
            for (int i = 0; i < slots.Length && slot < 0; i++)
                if (ReferenceEquals(slots[i], fighter)) slot = i;
            for (int i = 0; i < slots.Length && slot < 0; i++)
            {
                if (!(slots[i] is null)) continue;
                slot = i;
                framing.ClearSubject(i);
                slots[i] = fighter;
            }
            if (slot < 0) return;
            listed[slot] = true;
            BlastZoneEliminator edge = BlastZoneEliminator.Current;
            inPlay = inPlay && fighter.isActiveAndEnabled && (edge == null || !edge.IsOut(fighter));
            framing.SetSubject(slot, fighter.Rig.Bone(BoneId.Hips).position, inPlay, isPlayer);
        }

        // ------------------------------------------------------------------ match

        void Bind(MatchManager next)
        {
            if (match is object)
            {
                match.PhaseChanged -= PhaseChanged;
                match.RoundEnded -= Celebrate;
                match.MatchEnded -= Celebrate;
            }
            match = next;
            if (match == null) return;
            match.PhaseChanged += PhaseChanged;
            match.RoundEnded += Celebrate;
            match.MatchEnded += Celebrate;
            snapPending = true;
        }

        void PhaseChanged(MatchPhase phase)
        {
            if (phase != MatchPhase.Countdown) return;
            ShowStar(null);
            snapPending = true; // everybody stands somewhere else now
        }

        void Celebrate(MatchEntrant winner)
        {
            FighterCombat fighter = winner != null ? winner.Fighter : null;
            if (fighter != null && star != fighter) ShowStar(fighter);
        }

        // ------------------------------------------------------------------ shake

        bool IsPlayers(FighterCombat a, FighterCombat b)
        {
            FighterCombat player = match != null && match.Player != null ? match.Player.Fighter : null;
            return player == null || a == player || b == player;
        }

        /// <summary>Fights of others shake less.</summary>
        void ShakeFor(float damage, FighterCombat a, FighterCombat b) =>
            framing.Shake(Mathf.Clamp(0.06f + damage / 50f, 0f, 0.75f) * (IsPlayers(a, b) ? 1f : 0.55f));

        void Struck(HitInfo hit) => ShakeFor(hit.Blocked ? hit.Damage * 0.5f : hit.Damage, hit.Attacker, hit.Target);
        void ItemStruck(ItemHit hit)
        {
            if (hit.Target != null) ShakeFor(hit.Damage, hit.Attacker, hit.Target);
        }

        void HeavyKnockout(HitInfo hit)
        {
            framing.Shake(0.45f);
            framing.Punch(hit.Point, 1f);
        }

        void Knockout(FighterCombat fighter, float seconds)
        {
            framing.Shake(IsPlayers(fighter, null) ? 0.3f : 0.18f);
            if (fighter != null) framing.Punch(fighter.Rig.Bone(BoneId.Hips).position, 0.45f);
        }

        void Thrown(ThrowInfo info) => framing.Shake(info.Suplex ? 0.35f : 0.12f);
        void ItemBroke(ItemId item, Vector3 point) => framing.Shake(0.15f);
        void Eliminated(FighterCombat fighter, FighterCombat attacker, Vector3 exit) => framing.Shake(0.7f);

        void Cue(string cue, Vector3 point, float strength)
        {
            float trauma;
            switch (cue)
            {
                case "shockwave": trauma = 0.65f; break;
                case "beam_hit": trauma = 0.5f; break;
                case "glass_break": case "plank_fall": trauma = 0.3f; break;
                case "rail_break": case "rope_break": trauma = 0.25f; break;
                case "rope_bounce": case "plank_crack": trauma = 0.1f; break;
                default: return;
            }
            framing.Shake(trauma * Mathf.Clamp01(strength));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() => Current = null;
    }
}
