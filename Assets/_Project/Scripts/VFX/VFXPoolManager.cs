using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// All effects of the arena, driven by CombatEvents, GameEvents, the match and the fighters' movement.
    /// Everything is built once at start; playing an effect allocates nothing.
    /// </summary>
    [DefaultExecutionOrder(110)] // after the camera, so words and halos face the final view
    [DisallowMultipleComponent]
    public class VFXPoolManager : MonoBehaviour, IFighterMotionListener
    {
        public const int MaxFighters = 8, HaloStars = 4;
        const int TrailCount = 6;

        sealed class Trail
        {
            public TrailRenderer Renderer;
            public Transform Target;
            public Vector3 Local;
            public float Left;
        }

        static readonly Color Cream = ToyMaterials.Rgb(0xFFF6E0), Dust = new Color(0.93f, 0.86f, 0.76f, 0.8f), Yellow = ToyMaterials.Rgb(0xFFC928),
            Orange = ToyMaterials.Rgb(0xFB7A28), Red = ToyMaterials.Rgb(0xE84A4A), Sky = ToyMaterials.Rgb(0x5AC8FF), GlassBlue = new Color(0.72f, 0.92f, 1f, 0.9f),
            Water = ToyMaterials.Rgb(0x6FC8FF), Wood = ToyMaterials.Rgb(0xC98F55), Steel = ToyMaterials.Rgb(0xC3C9D2), Spark = new Color(1f, 0.8f, 0.4f, 1f);

        static readonly Color[] Party =
        {
            ToyMaterials.Rgb(0xE84A4A), ToyMaterials.Rgb(0xFFC928), ToyMaterials.Rgb(0x4CC26A), ToyMaterials.Rgb(0x3A86FF), ToyMaterials.Rgb(0xFF7BAC), ToyMaterials.Rgb(0x8A4FE8)
        };

        ParticleKit kit;
        ComicWords words;
        FighterMotionWatch watch;
        readonly Trail[] trails = new Trail[TrailCount];
        readonly ParticleSystem.Particle[] halo = new ParticleSystem.Particle[MaxFighters * HaloStars];
        int haloCount;
        MatchManager match;
        Transform eye;

        FighterCombat fallen, killer;
        Vector3 fallenAt;
        float fallenAge = 100f;
        bool pillarOwed;
        float sweatClock, windDebt, partyLeft, partyDebt;
        FighterCombat winner;

        public ParticleKit Kit => kit;

        public static VFXPoolManager Create() => new GameObject("VFX").AddComponent<VFXPoolManager>();

        // ------------------------------------------------------------------ life

        void Awake()
        {
            kit = new ParticleKit(transform);
            words = new ComicWords(transform);
            watch = new FighterMotionWatch(this);
            for (int i = 0; i < trails.Length; i++) trails[i] = NewTrail();
            ReadSettings();
        }

        Trail NewTrail()
        {
            var go = new GameObject("Swoosh");
            go.transform.SetParent(transform, false);
            var r = go.AddComponent<TrailRenderer>();
            r.emitting = false;
            r.time = 0.2f;
            r.minVertexDistance = 0.06f;
            r.numCapVertices = 3;
            r.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.1f));
            r.sharedMaterial = ParticleKit.TrailMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return new Trail { Renderer = r };
        }

        void OnEnable()
        {
            GameSettings.Changed += ReadSettings;
            CombatEvents.OnStrikeHit += Struck;
            CombatEvents.OnHeavyKO += HeavyKnockout;
            CombatEvents.OnKO += Knockout;
            CombatEvents.OnWakeUp += WokeUp;
            CombatEvents.OnThrow += Thrown;
            GameEvents.OnItemHit += ItemStruck;
            GameEvents.OnItemBroken += ItemBroke;
            GameEvents.OnFighterEliminated += Eliminated;
            GameEvents.OnArenaCue += Cue;
            GameEvents.OnTaunt += Taunted;
        }

        void OnDisable()
        {
            GameSettings.Changed -= ReadSettings;
            CombatEvents.OnStrikeHit -= Struck;
            CombatEvents.OnHeavyKO -= HeavyKnockout;
            CombatEvents.OnKO -= Knockout;
            CombatEvents.OnWakeUp -= WokeUp;
            CombatEvents.OnThrow -= Thrown;
            GameEvents.OnItemHit -= ItemStruck;
            GameEvents.OnItemBroken -= ItemBroke;
            GameEvents.OnFighterEliminated -= Eliminated;
            GameEvents.OnArenaCue -= Cue;
            GameEvents.OnTaunt -= Taunted;
            Bind(null);
        }

        void ReadSettings()
        {
            if (kit != null) kit.Density = GameSettings.GraphicsQuality == 0 ? 0.45f : GameSettings.GraphicsQuality == 1 ? 0.75f : 1f;
        }

        void Bind(MatchManager next)
        {
            if (match is object)
            {
                match.RoundEnded -= RoundWon;
                match.MatchEnded -= MatchWon;
                match.PhaseChanged -= PhaseChanged;
            }
            match = next;
            if (match == null) return;
            match.RoundEnded += RoundWon;
            match.MatchEnded += MatchWon;
            match.PhaseChanged += PhaseChanged;
        }

        void LateUpdate()
        {
            if (match != MatchManager.Current) Bind(MatchManager.Current);
            if (eye == null)
            {
                Camera main = Camera.main;
                eye = main != null ? main.transform : null;
            }
            float dt = Time.deltaTime;
            UpdateHalos();
            words.Tick(dt, eye);
            if (dt <= 0f) return;
            watch.Tick(dt);
            UpdateTrails(dt);
            UpdateSweat(dt);
            UpdateWind(dt);
            UpdateParty(dt);

            // Without a match nobody sends the "pillar" cue, so the blast comes from here.
            fallenAge += dt;
            if (pillarOwed && fallenAge > 0.12f) Pillar(fallenAt);
        }

        // ------------------------------------------------------------------ building blocks

        /// <summary>A little toward the camera, so that flat effects are not buried in the body.</summary>
        Vector3 InFront(Vector3 point, float by = 0.35f) => eye == null ? point : point + (eye.position - point).normalized * by;

        static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, a);

        void Puffs(Vector3 point, int count, float size, float speed, Color color, float life)
        {
            count = kit.Scaled(count);
            for (int i = 0; i < count; i++)
                kit.Emit(Look.Puff, point + Random.insideUnitSphere * (size * 0.4f), Random.onUnitSphere * (speed * Random.Range(0.5f, 1f)), size * Random.Range(0.7f, 1.15f), color,
                    life * Random.Range(0.75f, 1.1f), Random.Range(0f, 360f));
        }

        /// <summary>Dust that rolls away along the floor.</summary>
        void FloorDust(Vector3 floor, int count, float size, float speed)
        {
            count = kit.Scaled(count);
            float turn = Random.Range(0f, 6.28f);
            for (int i = 0; i < count; i++)
            {
                float angle = turn + i * 6.283f / count;
                var way = new Vector3(Mathf.Cos(angle), 0.18f, Mathf.Sin(angle));
                kit.Emit(Look.Puff, floor + way * 0.15f + Vector3.up * 0.06f, way * (speed * Random.Range(0.6f, 1f)), size * Random.Range(0.7f, 1.1f), Dust, Random.Range(0.35f, 0.55f), Random.Range(0f, 360f));
            }
        }

        void Fling(Look look, Vector3 point, Vector3 toward, float spread, int count, float size, float speed, Color color, float life)
        {
            count = kit.Scaled(count);
            for (int i = 0; i < count; i++)
                kit.Emit(look, point, (toward + Random.insideUnitSphere * spread) * (speed * Random.Range(0.5f, 1f)), size * Random.Range(0.7f, 1.2f), color, life * Random.Range(0.7f, 1.1f), Random.Range(0f, 360f));
        }

        void Confetti(Vector3 point, Vector3 toward, float spread, int count, float speed, Color first, Color second)
        {
            count = kit.Scaled(count);
            for (int i = 0; i < count; i++)
                kit.EmitConfetti(point, (toward + Random.insideUnitSphere * spread) * (speed * Random.Range(0.35f, 1f)), Random.Range(0.1f, 0.17f),
                    (i & 1) == 0 ? first : (i & 2) == 0 ? second : Party[i / 2 % Party.Length], Random.Range(1.6f, 2.8f));
        }

        Color ColorOf(FighterCombat fighter)
        {
            if (fighter == null) return Yellow;
            MatchEntrant entrant = match != null ? match.EntrantOf(fighter) : null;
            if (entrant != null) return entrant.Color;
            return fighter.TryGetComponent(out CharacterLook look) ? CharacterLook.ColorOf(look.Character) : Yellow;
        }

        // ------------------------------------------------------------------ hits

        void Struck(HitInfo hit)
        {
            Vector3 point = InFront(hit.Point);
            if (hit.Blocked)
            {
                // Cool and flat: a ring and sparks that bounce back.
                kit.Emit(Look.Ring, point, Vector3.zero, 0.8f, Sky, 0.22f);
                Fling(Look.Streak, point, -hit.Direction, 0.9f, 5, 0.07f, 5f, Sky, 0.2f);
                Puffs(point, 1, 0.22f, 0.5f, WithAlpha(Cream, 0.6f), 0.25f);
                return;
            }

            float power = Mathf.Clamp01((hit.Damage - 4f) / 30f);
            bool strong = hit.Damage >= 9f;
            Vector3 away = (hit.Direction + Vector3.up * 0.5f).normalized;
            kit.Emit(Look.Glow, point, Vector3.zero, Mathf.Lerp(0.5f, 1.7f, power), WithAlpha(Cream, 0.9f), 0.12f);
            kit.Emit(Look.Ring, point, Vector3.zero, Mathf.Lerp(0.55f, 2.1f, power), strong ? ColorOf(hit.Attacker) : Cream, Mathf.Lerp(0.2f, 0.36f, power));
            if (!strong)
            {
                Puffs(point, 2, 0.22f, 1.2f, Cream, 0.28f);
                Fling(Look.Star, point, away, 0.8f, 2, 0.15f, 2.6f, Yellow, 0.38f);
                return;
            }
            kit.Emit(Look.Burst, InFront(point, 0.1f), Vector3.zero, Mathf.Lerp(0.6f, 1.45f, power), Color.Lerp(Yellow, Red, power), Mathf.Lerp(0.16f, 0.26f, power), Random.Range(0f, 360f));
            Puffs(point, 4 + (int)(6f * power), Mathf.Lerp(0.26f, 0.5f, power), Mathf.Lerp(2f, 4.5f, power), Cream, Mathf.Lerp(0.35f, 0.6f, power));
            Fling(Look.Star, point, away, 0.9f, 4 + (int)(7f * power), Mathf.Lerp(0.17f, 0.27f, power), Mathf.Lerp(3.2f, 5.5f, power), Yellow, 0.6f);
            Fling(Look.Streak, point, hit.Direction, 0.7f, 4 + (int)(6f * power), 0.09f, 9f, Spark, 0.2f);
            if (hit.Damage >= 14f && hit.Bone == BoneId.Head) Fling(Look.Drop, point, away, 0.6f, 5, 0.07f, 3.5f, Water, 0.45f); // sweat flies

            bool head = hit.Strike != null && hit.Strike.Kind == StrikeKind.Headbutt;
            if (hit.CausedKO) return; // HeavyKnockout and Knockout have their own word
            if (head) words.Show(ComicWords.Word.Bonk, Above(hit.Point), 0.85f);
            else if (hit.Damage >= 24f) words.Show(ComicWords.Word.Wham, Above(hit.Point), 1.05f);
            else if (hit.Damage >= 15f) words.Show(ComicWords.Word.Pow, Above(hit.Point), 0.85f);
        }

        Vector3 Above(Vector3 point) => InFront(point, 0.7f) + Vector3.up * 0.45f;

        void HeavyKnockout(HitInfo hit)
        {
            Vector3 point = InFront(hit.Point);
            words.Show(ComicWords.Word.Kapow, Above(hit.Point), 1.4f, true);
            kit.Emit(Look.Burst, InFront(point, 0.1f), Vector3.zero, 2.2f, Red, 0.34f, Random.Range(0f, 360f));
            kit.Emit(Look.Ring, point, Vector3.zero, 3.4f, Yellow, 0.45f);
            Fling(Look.Star, point, Vector3.up * 0.6f, 1f, 12, 0.3f, 6f, Yellow, 0.9f);
        }

        void Knockout(FighterCombat fighter, float seconds)
        {
            if (fighter == null) return;
            Vector3 head = fighter.Rig.Bone(BoneId.Head).position;
            Fling(Look.Star, head, Vector3.up, 0.8f, 6, 0.2f, 3f, Yellow, 0.7f);
            words.Show(ComicWords.Word.Bonk, Above(head), 1f);
        }

        void WokeUp(FighterCombat fighter)
        {
            if (fighter != null) Fling(Look.Star, fighter.Rig.Bone(BoneId.Head).position, Vector3.up, 0.9f, 4, 0.13f, 2f, Cream, 0.45f);
        }

        void Thrown(ThrowInfo info)
        {
            if (info.Target == null) return;
            StartTrail(info.Target.Rig.Bone(BoneId.Chest), Vector3.zero, 0.55f, 0.75f, 0.3f, WithAlpha(Color.Lerp(ColorOf(info.Target), Color.white, 0.4f), 0.55f));
            Puffs(info.Target.Rig.Bone(BoneId.Hips).position, 3, 0.3f, 1.5f, Cream, 0.4f);
        }

        void Taunted(FighterCombat fighter)
        {
            if (fighter != null) Fling(Look.Star, fighter.Rig.Bone(BoneId.Head).position + Vector3.up * 0.3f, Vector3.up, 0.8f, 4, 0.14f, 2f, ColorOf(fighter), 0.7f);
        }

        // ------------------------------------------------------------------ items

        static Color ColorOf(ItemId item)
        {
            switch (item)
            {
                case ItemId.BrickStack: return ToyMaterials.Rgb(0xC4634A);
                case ItemId.WoodPlank: return Wood;
                case ItemId.TrafficCone: return Orange;
                case ItemId.ChampionshipBelt: case ItemId.RingBell: return Yellow;
                case ItemId.LawnChair: return ToyMaterials.Rgb(0x4CC26A);
                case ItemId.Toolbox: case ItemId.FoldingChair: return Red;
                default: return Steel;
            }
        }

        static bool IsMetal(ItemId item) => item != ItemId.WoodPlank && item != ItemId.TrafficCone && item != ItemId.BrickStack && item != ItemId.ChampionshipBelt;

        void ItemStruck(ItemHit hit)
        {
            if (hit.Target == null) // scenery
            {
                Puffs(hit.Point, 2, 0.2f, 0.8f, Dust, 0.35f);
                if (IsMetal(hit.Item)) Fling(Look.Streak, hit.Point, Vector3.up * 0.6f, 0.9f, 4, 0.05f, 4f, Spark, 0.2f);
                return;
            }
            float power = Mathf.Clamp01(hit.Damage / 30f);
            Vector3 point = InFront(hit.Point);
            kit.Emit(Look.Glow, point, Vector3.zero, Mathf.Lerp(0.8f, 1.8f, power), WithAlpha(Cream, 0.9f), 0.12f);
            kit.Emit(Look.Burst, InFront(point, 0.1f), Vector3.zero, Mathf.Lerp(0.8f, 1.6f, power), Orange, 0.24f, Random.Range(0f, 360f));
            kit.Emit(Look.Ring, point, Vector3.zero, Mathf.Lerp(1.1f, 2.4f, power), Cream, 0.32f);
            Puffs(point, 4, 0.34f, 2.8f, Cream, 0.45f);
            Fling(Look.Chip, point, Vector3.up * 0.7f, 0.9f, 5, 0.12f, 4.5f, ColorOf(hit.Item), 0.7f);
            if (IsMetal(hit.Item)) Fling(Look.Streak, point, Vector3.up * 0.3f, 1f, 9, 0.08f, 9f, Spark, 0.25f);
            if (hit.Item == ItemId.SpitBucket) Splash(hit.Point, 0.7f);
            if (hit.Damage >= 10f) words.Show(IsMetal(hit.Item) ? ComicWords.Word.Clang : ComicWords.Word.Bonk, Above(hit.Point), 0.95f);
        }

        void ItemBroke(ItemId item, Vector3 point)
        {
            Color color = ColorOf(item);
            Fling(Look.Chip, point, Vector3.up * 0.8f, 1f, 16, 0.18f, 4.8f, color, 1f);
            Fling(Look.Chip, point, Vector3.up * 0.6f, 1f, 8, 0.1f, 5.5f, Color.Lerp(color, Color.black, 0.35f), 0.9f);
            Puffs(point, 7, 0.45f, 2.5f, Dust, 0.6f);
            kit.Emit(Look.Ring, InFront(point), Vector3.zero, 1.7f, Cream, 0.3f);
        }

        // ------------------------------------------------------------------ elimination and victory

        void Eliminated(FighterCombat fighter, FighterCombat attacker, Vector3 exit)
        {
            fallen = fighter;
            killer = attacker;
            fallenAt = exit;
            fallenAge = 0f;
            pillarOwed = true;
        }

        void Pillar(Vector3 point)
        {
            bool known = pillarOwed || fallenAge < 0.4f;
            pillarOwed = false;
            Color color = known ? ColorOf(fallen) : Yellow, second = known && killer != null ? ColorOf(killer) : Cream;
            Vector3 foot = new Vector3(point.x, Mathf.Min(point.y, 0f) - 2f, point.z);
            kit.EmitBeam(Look.BeamBody, foot, 3.4f, 19f, WithAlpha(color, 0.75f), 0.95f);
            kit.EmitBeam(Look.BeamGlow, foot, 2.7f, 19f, WithAlpha(color, 0.9f), 0.8f);
            kit.EmitBeam(Look.BeamGlow, foot, 1f, 19f, Color.white, 0.6f);

            // Everything else sprays back into the arena.
            ArenaRuntime arena = ArenaRuntime.Current;
            Vector3 center = arena != null && arena.Definition != null ? arena.Definition.BlastZoneBounds.center : Vector3.zero;
            Vector3 inward = new Vector3(center.x - point.x, 0f, center.z - point.z);
            inward = inward.sqrMagnitude > 0.01f ? inward.normalized : Vector3.zero;
            Vector3 mouth = new Vector3(point.x, Mathf.Clamp(point.y, 0.3f, 5f), point.z);
            kit.Emit(Look.Glow, mouth, Vector3.zero, 6f, WithAlpha(color, 0.8f), 0.3f);
            kit.Emit(Look.Ring, mouth, Vector3.zero, 6f, Color.white, 0.5f);
            kit.Emit(Look.Ring, mouth, Vector3.zero, 4f, second, 0.65f);
            Vector3 spray = inward * 0.45f + Vector3.up * 0.9f;
            Confetti(mouth, spray, 0.55f, 70, 13f, color, second);
            Fling(Look.Star, mouth, spray, 0.6f, 14, 0.38f, 8f, Yellow, 1.1f);
            Fling(Look.Streak, mouth, Vector3.up, 0.35f, 12, 0.16f, 16f, color, 0.45f);
            Puffs(mouth, 9, 0.9f, 4f, Color.Lerp(color, Color.white, 0.55f), 0.8f);
        }

        void RoundWon(MatchEntrant entrant) => Celebrate(entrant, 2.6f);
        void MatchWon(MatchEntrant entrant) => Celebrate(entrant, 7f);

        void Celebrate(MatchEntrant entrant, float seconds)
        {
            if (entrant == null || entrant.Fighter == null) return;
            winner = entrant.Fighter;
            partyLeft = seconds;
            Vector3 chest = winner.Rig.Bone(BoneId.Chest).position;
            Confetti(chest + Vector3.right * 1.1f, new Vector3(0.1f, 1f, 0f), 0.35f, 26, 8f, entrant.Color, Yellow);
            Confetti(chest + Vector3.left * 1.1f, new Vector3(-0.1f, 1f, 0f), 0.35f, 26, 8f, entrant.Color, Yellow);
        }

        void PhaseChanged(MatchPhase phase)
        {
            if (phase == MatchPhase.Countdown) partyLeft = 0f;
        }

        /// <summary>Paper rain over the winner.</summary>
        void UpdateParty(float dt)
        {
            if (partyLeft <= 0f || winner == null) return;
            partyLeft -= dt;
            partyDebt += dt * 32f * kit.Density;
            Color color = ColorOf(winner);
            Vector3 over = winner.Rig.Bone(BoneId.Chest).position + Vector3.up * 3.2f;
            for (; partyDebt >= 1f; partyDebt -= 1f)
                kit.EmitConfetti(over + new Vector3(Random.Range(-2.6f, 2.6f), Random.Range(0f, 0.6f), Random.Range(-1.6f, 1.6f)), new Vector3(Random.Range(-0.5f, 0.5f), -1f, Random.Range(-0.5f, 0.5f)),
                    Random.Range(0.1f, 0.16f), Random.value < 0.4f ? color : Party[Random.Range(0, Party.Length)], Random.Range(2.4f, 3.4f));
        }

        // ------------------------------------------------------------------ arena

        void Splash(Vector3 point, float strength)
        {
            Fling(Look.Drop, point, Vector3.up * 0.9f, 0.75f, 8 + (int)(16f * strength), 0.13f, 4.5f, Water, 0.7f);
            kit.Emit(Look.GroundRing, point + Vector3.up * 0.04f, Vector3.zero, 1.6f, WithAlpha(Water, 0.8f), 0.45f);
            Puffs(point, 3, 0.35f, 1.4f, WithAlpha(GlassBlue, 0.6f), 0.4f);
        }

        void Splinters(Vector3 point, Color color, int count, float speed)
        {
            Fling(Look.Chip, point, Vector3.up * 0.7f, 1f, count, 0.15f, speed, color, 0.9f);
            Puffs(point, 1 + count / 3, 0.34f, 1.8f, Dust, 0.5f);
        }

        void Cue(string cue, Vector3 point, float strength)
        {
            strength = Mathf.Clamp01(strength);
            switch (cue)
            {
                case "pillar":
                    Pillar(point);
                    break;
                case "glass_crack":
                    Fling(Look.Shard, point, Vector3.up * 0.8f, 0.7f, 4 + (int)(5f * strength), 0.1f, 2.6f, GlassBlue, 0.6f);
                    break;
                case "glass_break":
                    Fling(Look.Shard, point, Vector3.up * 0.8f, 1f, 34, 0.22f, 5.5f, GlassBlue, 1.1f);
                    kit.Emit(Look.Glow, point, Vector3.zero, 2.2f, GlassBlue, 0.2f);
                    kit.Emit(Look.GroundRing, point + Vector3.up * 0.05f, Vector3.zero, 2.8f, GlassBlue, 0.4f);
                    words.Show(ComicWords.Word.Crash, Above(point), 1.1f);
                    break;
                case "rail_break":
                    Splinters(point, Steel, 12, 4.5f);
                    Fling(Look.Streak, point, Vector3.up * 0.4f, 1f, 8, 0.08f, 7f, Spark, 0.25f);
                    words.Show(ComicWords.Word.Crash, Above(point), 1f);
                    break;
                case "rope_bounce":
                    kit.Emit(Look.Ring, InFront(point), Vector3.zero, 1.2f + strength, Cream, 0.28f);
                    if (strength > 0.55f) words.Show(ComicWords.Word.Boing, Above(point), 0.8f);
                    break;
                case "rope_break":
                    Splinters(point, Red, 9, 4f);
                    kit.Emit(Look.Ring, InFront(point), Vector3.zero, 2f, Cream, 0.3f);
                    break;
                case "bell":
                    kit.Emit(Look.Ring, InFront(point), Vector3.zero, 1.6f, Yellow, 0.4f);
                    Fling(Look.Star, point, Vector3.up * 0.5f, 0.9f, 4, 0.15f, 2.5f, Yellow, 0.5f);
                    break;
                case "shockwave_warn":
                    kit.Emit(Look.GroundRing, point + Vector3.up * 0.06f, Vector3.zero, 3.5f, WithAlpha(Red, 0.8f), 0.6f);
                    break;
                case "shockwave":
                    kit.Emit(Look.GroundRing, point + Vector3.up * 0.08f, Vector3.zero, 11f, Cream, 0.6f);
                    kit.Emit(Look.GroundRing, point + Vector3.up * 0.1f, Vector3.zero, 8.5f, Orange, 0.75f);
                    kit.Emit(Look.Glow, point + Vector3.up * 0.4f, Vector3.zero, 5f, Orange, 0.25f);
                    FloorDust(point, 22, 0.6f, 9f);
                    break;
                case "beam_warn":
                    Fling(Look.Streak, point, Vector3.zero, 1f, 8, 0.1f, 3f, Orange, 0.4f);
                    break;
                case "beam_hit":
                    kit.Emit(Look.Burst, InFront(point), Vector3.zero, 1.8f, Orange, 0.28f, Random.Range(0f, 360f));
                    kit.Emit(Look.Ring, InFront(point), Vector3.zero, 2.8f, Cream, 0.36f);
                    Puffs(point, 8, 0.5f, 4f, Cream, 0.55f);
                    Fling(Look.Streak, point, Vector3.up * 0.3f, 1f, 12, 0.1f, 10f, Spark, 0.25f);
                    words.Show(ComicWords.Word.Clang, Above(point), 1.2f, true);
                    break;
                case "plank_crack":
                    Splinters(point, Wood, 5, 2.5f);
                    break;
                case "plank_fall":
                    Splinters(point, Wood, 14, 4f);
                    break;
                case "splash":
                    Splash(point, strength);
                    if (strength > 0.5f) words.Show(ComicWords.Word.Splat, Above(point), 0.8f);
                    break;
                case "slip":
                    Fling(Look.Drop, point + Vector3.down * 0.4f, Vector3.up * 0.4f, 0.8f, 7, 0.09f, 3f, Water, 0.45f);
                    break;
                case "wind_warn":
                    WindStreaks(point, 6, 0.35f, 5f);
                    break;
            }
        }

        /// <summary>Streaks around a point, blowing toward the middle of the arena. Used before the arena reports real wind.</summary>
        void WindStreaks(Vector3 point, int count, float alpha, float speed)
        {
            var way = new Vector3(-point.x, 0f, -point.z);
            if (way.sqrMagnitude < 0.01f) return;
            way.Normalize();
            for (int i = kit.Scaled(count); i > 0; i--)
                kit.Emit(Look.Streak, point + new Vector3(Random.Range(-3f, 3f), Random.Range(-0.6f, 2f), Random.Range(-3f, 3f)), way * speed, 0.07f, WithAlpha(Cream, alpha), 0.8f);
        }

        /// <summary>While the arena blows: long pale streaks that cross it.</summary>
        void UpdateWind(float dt)
        {
            ArenaRuntime arena = ArenaRuntime.Current;
            if (arena == null || arena.Definition == null) return;
            Vector3 wind = arena.Wind;
            float force = wind.magnitude;
            if (force < 0.3f) return;
            windDebt += dt * 45f * kit.Density * Mathf.Clamp01(force / 4f);
            Bounds box = arena.Definition.CameraBounds;
            Vector3 way = wind / force;
            for (; windDebt >= 1f; windDebt -= 1f)
            {
                var from = new Vector3(Random.Range(box.min.x, box.max.x), Random.Range(0.15f, 2.8f), Random.Range(box.min.z, box.max.z));
                kit.Emit(Look.Streak, from - way * 2.5f, way * Random.Range(12f, 17f), Random.Range(0.05f, 0.1f), WithAlpha(Cream, 0.45f), Random.Range(0.35f, 0.6f));
            }
        }

        // ------------------------------------------------------------------ on the fighters

        /// <summary>Stars that circle over everybody who is knocked out. The particles are placed by hand every frame.</summary>
        void UpdateHalos()
        {
            int used = 0;
            for (int i = 0; i < FighterCombat.All.Count && used + HaloStars <= halo.Length; i++)
            {
                FighterCombat fighter = FighterCombat.All[i];
                if (fighter.Health == null || !fighter.Health.IsKO) continue;
                float left = fighter.Health.KOTimeLeft, size = 0.2f * Mathf.Clamp01(left / 0.35f);
                Vector3 center = fighter.Rig.Bone(BoneId.Head).position + Vector3.up * 0.42f;
                for (int s = 0; s < HaloStars; s++)
                {
                    float angle = Time.time * 4.2f + s * 6.2832f / HaloStars + i;
                    ParticleSystem.Particle p = halo[used];
                    p.position = center + new Vector3(Mathf.Cos(angle) * 0.36f, 0.05f * Mathf.Sin(angle * 2f + i), Mathf.Sin(angle) * 0.36f);
                    p.velocity = Vector3.zero;
                    p.startSize = size * (s % 2 == 0 ? 1f : 0.75f);
                    p.startColor = s % 2 == 0 ? Yellow : Cream;
                    p.startLifetime = p.remainingLifetime = 10f;
                    p.rotation = Mathf.Sin(Time.time * 6f + s) * 20f;
                    halo[used++] = p;
                }
            }
            if (used == 0 && haloCount == 0) return;
            haloCount = used;
            kit[Look.Halo].SetParticles(halo, used);
        }

        void UpdateSweat(float dt)
        {
            sweatClock += dt;
            if (sweatClock < 0.24f) return;
            sweatClock = 0f;
            for (int i = 0; i < FighterCombat.All.Count; i++)
            {
                FighterCombat fighter = FighterCombat.All[i];
                if (fighter.Health == null || fighter.Health.IsKO || fighter.Health.Settings == null) continue;
                if (fighter.Health.Stamina > fighter.Health.Settings.MaxStamina * 0.14f) continue;
                Vector3 head = fighter.Rig.Bone(BoneId.Head).position + Vector3.up * 0.28f;
                for (int s = -1; s <= 1; s += 2)
                    kit.Emit(Look.Drop, head, new Vector3(s * Random.Range(0.8f, 1.5f), Random.Range(1.6f, 2.4f), Random.Range(-0.5f, 0.5f)), 0.1f, Water, 0.5f);
            }
        }

        void StartTrail(Transform target, Vector3 local, float seconds, float width, float time, Color color)
        {
            Trail best = trails[0];
            for (int i = 1; i < trails.Length; i++)
                if (trails[i].Left < best.Left) best = trails[i];
            best.Target = target;
            best.Local = local;
            best.Left = seconds;
            TrailRenderer r = best.Renderer;
            r.transform.position = target.TransformPoint(local);
            r.Clear();
            r.time = time;
            r.widthMultiplier = width;
            r.startColor = color;
            r.endColor = WithAlpha(color, 0f);
            r.emitting = true;
        }

        void UpdateTrails(float dt)
        {
            for (int i = 0; i < trails.Length; i++)
            {
                Trail t = trails[i];
                if (t.Left <= 0f) continue;
                t.Left -= dt;
                if (t.Target == null) t.Left = 0f;
                else
                {
                    Vector3 next = t.Target.TransformPoint(t.Local);
                    if ((next - t.Renderer.transform.position).sqrMagnitude > 9f) t.Left = 0f; // teleported
                    else t.Renderer.transform.position = next;
                }
                if (t.Left <= 0f) t.Renderer.emitting = false;
            }
        }

        void IFighterMotionListener.FighterSwung(FighterCombat fighter, StrikeDataSO strike)
        {
            if (strike.BaseDamage < 8f) return; // only the power moves draw a swoosh
            BoneId left = BoneId.LowerArm_L, right = BoneId.LowerArm_R;
            if (strike.Limb == StrikeLimb.Foot || strike.Limb == StrikeLimb.BothFeet) { left = BoneId.Shin_L; right = BoneId.Shin_R; }
            else if (strike.Limb == StrikeLimb.Knee) { left = BoneId.Thigh_L; right = BoneId.Thigh_R; }
            else if (strike.Limb == StrikeLimb.Head) left = right = BoneId.Head;
            // The striking side is the one that moves.
            BoneId bone = fighter.Rig.Body(left).linearVelocity.sqrMagnitude > fighter.Rig.Body(right).linearVelocity.sqrMagnitude ? left : right;
            StartTrail(fighter.Rig.Bone(bone), fighter.Rig.Body(bone).centerOfMass * 1.7f, strike.Active + 0.05f, 0.3f, 0.16f, WithAlpha(Cream, 0.5f));
        }

        void IFighterMotionListener.FighterLanded(FighterCombat fighter, Vector3 floor, float speed) => FloorDust(floor, 3 + (int)Mathf.Min(speed, 6f), 0.24f, 1.8f);

        void IFighterMotionListener.FighterSlammed(FighterCombat fighter, Vector3 point, float speed)
        {
            Vector3 floor = point + Vector3.down * 0.2f;
            FloorDust(floor, 6 + (int)Mathf.Min(speed, 8f), 0.36f, 2.6f);
            if (speed < 5f) return;
            kit.Emit(Look.GroundRing, floor + Vector3.up * 0.05f, Vector3.zero, 2f, WithAlpha(Cream, 0.8f), 0.35f);
            if (speed > 7f) words.Show(ComicWords.Word.Splat, Above(point), 0.9f);
        }

        void IFighterMotionListener.FighterStepped(FighterCombat fighter, Vector3 floor, float speed)
        {
            if (speed < 3f) return;
            Vector3 back = -fighter.Controller.Facing;
            kit.Emit(Look.Puff, floor + Vector3.up * 0.06f, back * 0.8f + Vector3.up * 0.5f, 0.2f, WithAlpha(Dust, 0.6f), 0.35f, Random.Range(0f, 360f));
        }

        void IFighterMotionListener.FighterAppeared(FighterCombat fighter, Vector3 point)
        {
            Color color = ColorOf(fighter);
            kit.Emit(Look.Glow, point, Vector3.zero, 2f, WithAlpha(color, 0.8f), 0.3f);
            kit.Emit(Look.Ring, InFront(point), Vector3.zero, 2f, color, 0.4f);
            Fling(Look.Star, point, Vector3.up * 0.5f, 1f, 8, 0.16f, 3f, Cream, 0.6f);
            for (int i = kit.Scaled(8); i > 0; i--) // rising sparkle
                kit.Emit(Look.Glow, point + new Vector3(Random.Range(-0.4f, 0.4f), Random.Range(-0.5f, 0.3f), Random.Range(-0.4f, 0.4f)), Vector3.up * Random.Range(1f, 2.4f), 0.16f, Cream, Random.Range(0.4f, 0.8f));
        }
    }
}
