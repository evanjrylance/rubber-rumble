using UnityEngine;

namespace Brawler
{
    /// <summary>Turns a plain fighter into one of the ten characters: colours, outfit, springy parts and a face that follows the fight.</summary>
    [DisallowMultipleComponent]
    public class CharacterLook : MonoBehaviour
    {
        const float HurtSeconds = 0.38f, TauntSeconds = 1.6f;
        const float MinExpressionSeconds = 0.12f;
        const float SenseInterval = 0.15f;   // looking around and checking for floor
        const float FallSpeed = 4.5f;
        const float BlastZoneMargin = 1.5f;

        FighterCombat fighter;
        CharacterFace face;
        CharacterSprings springs;
        Transform[] springBones;
        SkinnedMeshRenderer outfit;
        FighterCombat target;
        FaceExpression? forced;
        bool victory, inDanger;
        float hurt, taunt, held, sense;

        public CharacterId Character { get; private set; }
        /// <summary>What the face shows right now.</summary>
        public FaceExpression Expression => face != null ? face.Expression : FaceExpression.Normal;

        public static CharacterLook Apply(FighterCombat fighter, CharacterId character)
        {
            if (!fighter.TryGetComponent(out CharacterLook look)) look = fighter.gameObject.AddComponent<CharacterLook>();
            look.Build(fighter, character);
            return look;
        }

        public static string NameOf(CharacterId character) => CharacterTable.Get(character).Name;
        /// <summary>One line for the character select screen.</summary>
        public static string TaglineOf(CharacterId character) => CharacterTable.Get(character).Tagline;
        /// <summary>What the winner says.</summary>
        public static string VictoryQuipOf(CharacterId character) => CharacterTable.Get(character).VictoryQuip;
        /// <summary>Main colour, also used for HUD plates.</summary>
        public static Color ColorOf(CharacterId character) => CharacterTable.Get(character).Skin;

        /// <summary>Big grin until switched off or knocked out.</summary>
        public void SetVictory(bool on) => victory = on;

        /// <summary>Holds one expression, whatever happens. Null = back to normal behaviour.</summary>
        public void ForceExpression(FaceExpression? expression) => forced = expression;

        // ---------------------------------------------------------------- Building

        void Build(FighterCombat owner, CharacterId character)
        {
            Clear();
            fighter = owner;
            Character = character;
            CharacterModel model = CharacterModel.Get(character);
            if (!TryGetComponent(out FighterVisuals visuals)) return;
            if (model == null)
            {
                visuals.SetColor(ColorOf(character)); // still playable without the model files
                return;
            }

            visuals.WearCharacter(CharacterModel.SkinOf(character), CharacterModel.AccentOf(character));
            RagdollRig rig = fighter.Rig;
            var bones = new Transform[Bones.Count];
            for (int i = 0; i < bones.Length; i++) bones[i] = ImpactSquash.SkinBone(rig, (BoneId)i);
            springBones = model.Dress(rig.transform, bones, out outfit);
            springs = new CharacterSprings(model.Springs, springBones);
            face = new CharacterFace(model, bones[(int)BoneId.Head]);
            sense = Random.value * SenseInterval; // spreads the work of several fighters over frames
        }

        void Clear()
        {
            if (face != null) face.Destroy();
            if (outfit != null) Dispose(outfit.gameObject);
            if (springBones != null)
                for (int i = 0; i < springBones.Length; i++)
                    if (springBones[i] != null) Dispose(springBones[i].gameObject);
            face = null;
            springs = null;
            springBones = null;
            outfit = null;
        }

        internal static void Dispose(GameObject go)
        {
            if (go == null) return;
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }

        // ---------------------------------------------------------------- Lifecycle

        void OnEnable()
        {
            CombatEvents.OnStrikeHit += OnStrikeHit;
            GameEvents.OnItemHit += OnItemHit;
            GameEvents.OnTaunt += OnTaunt;
        }

        void OnDisable()
        {
            CombatEvents.OnStrikeHit -= OnStrikeHit;
            GameEvents.OnItemHit -= OnItemHit;
            GameEvents.OnTaunt -= OnTaunt;
            hurt = taunt = 0f;
        }

        void OnStrikeHit(HitInfo hit)
        {
            if (hit.Target == fighter && !hit.Blocked) hurt = HurtSeconds;
        }

        void OnItemHit(ItemHit hit)
        {
            if (hit.Target != null && hit.Target == fighter) hurt = HurtSeconds;
        }

        void OnTaunt(FighterCombat who)
        {
            if (who == fighter) taunt = TauntSeconds;
        }

        void LateUpdate()
        {
            if (face == null || fighter == null) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            hurt -= dt;
            taunt -= dt;
            held += dt;
            sense -= dt;
            if (sense <= 0f)
            {
                sense = SenseInterval;
                target = Nearest();
                inDanger = IsInDanger();
            }

            FaceExpression next = forced ?? Choose();
            if (next != face.Expression && (held >= MinExpressionSeconds || next == FaceExpression.KO || next == FaceExpression.Hurt))
            {
                face.Set(next);
                held = 0f;
            }
            Vector3? look = null;
            if (target != null) look = target.Rig.Bone(BoneId.Head).position;
            face.Tick(dt, look);
            springs.Tick(dt);
        }

        // ---------------------------------------------------------------- Feelings

        FaceExpression Choose()
        {
            if (fighter.Health.IsKO) return FaceExpression.KO;
            if (victory || taunt > 0f) return FaceExpression.Victory;
            if (hurt > 0f) return FaceExpression.Hurt;
            if (inDanger || fighter.Grabs.IsCarried) return FaceExpression.Panic;
            RagdollState state = fighter.Controller.State;
            if (state == RagdollState.Staggered || state == RagdollState.GettingUp || state == RagdollState.KO) return FaceExpression.Staggered;
            if (fighter.Strikes.IsAttacking || fighter.Grabs.IsLifting) return FaceExpression.Effort;
            if (IsHeldBySomebody()) return fighter.Grabs.IsGrabbing ? FaceExpression.Effort : FaceExpression.Panic;
            return fighter.Grabs.IsClinching ? FaceExpression.Effort : FaceExpression.Normal;
        }

        bool IsHeldBySomebody()
        {
            for (int i = 0; i < FighterCombat.All.Count; i++)
            {
                FighterCombat other = FighterCombat.All[i];
                if (other != fighter && other.Grabs != null && other.Grabs.HeldFighter == fighter) return true;
            }
            return false;
        }

        FighterCombat Nearest()
        {
            FighterCombat best = null;
            float bestDistance = 36f; // 6 m
            Vector3 from = fighter.Rig.Bone(BoneId.Chest).position;
            for (int i = 0; i < FighterCombat.All.Count; i++)
            {
                FighterCombat other = FighterCombat.All[i];
                if (other == fighter || other.Controller == null || other.Rig == null) continue;
                float distance = (other.Rig.Bone(BoneId.Chest).position - from).sqrMagnitude;
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                best = other;
            }
            return best;
        }

        /// <summary>Falling fast, in the air with nothing below, or close to the edge of the blast zone.</summary>
        bool IsInDanger()
        {
            Rigidbody hips = fighter.Rig.Body(BoneId.Hips);
            bool grounded = fighter.Controller.IsGrounded;
            if (!grounded && hips.linearVelocity.y < -FallSpeed) return true;
            ArenaRuntime arena = ArenaRuntime.Current;
            if (arena == null || grounded) return false;
            if (!arena.HasFloor(hips.position, 5f)) return true;
            if (arena.Definition == null) return false;
            Bounds zone = arena.Definition.BlastZoneBounds;
            if (zone.size.sqrMagnitude < 1f) return false; // not filled in
            zone.Expand(-2f * BlastZoneMargin);
            return !zone.Contains(hips.position);
        }
    }
}
