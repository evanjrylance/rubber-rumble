using System;
using System.Collections.Generic;
using UnityEngine;

namespace Brawler
{
    public enum MatchPhase { Idle, Countdown, Fighting, RoundOver, MatchOver }

    /// <summary>One line of the scoreboard.</summary>
    public class MatchEntrant
    {
        public int Index;
        public CharacterId Character;
        public string Name;
        public Color Color;
        public bool IsPlayer;
        public FighterCombat Fighter;
        /// <summary>Out for this round (Rounds) or for good (Stocks).</summary>
        public bool IsOut;
        public int RoundWins, StocksLeft, Eliminations, Falls;
        public float DamageDealt;
        /// <summary>False while out or waiting for the respawn: the fighter is parked far below the arena.</summary>
        public bool IsInArena { get; internal set; }

        // Bookkeeping of the match
        internal IFighterInputSource Input;
        internal float RespawnIn, ProtectedFor, Outside, LastHitAge = 1000f;
        internal int OutOrder; // higher = survived longer
        internal bool Leaving;
        internal FighterCombat LastAttacker;
        internal ExitCause LastCause;
        internal bool LastWasKick;
        internal ItemId LastItem;
        internal RespawnPlatform Platform;
    }

    /// <summary>
    /// Runs the match: spawning, countdown, rounds or stocks, eliminations, winner. Works in physics time, so it
    /// slows down and pauses together with the fight. Fighters are reused, never destroyed.
    /// </summary>
    [DefaultExecutionOrder(-100)] // before anybody's physics step, so nobody is parked in the middle of one
    [DisallowMultipleComponent]
    public class MatchManager : MonoBehaviour
    {
        const float CountdownSeconds = 3f, CelebrationSeconds = 3f;
        const float SuddenDeathAfter = 75f, StocksSuddenDeathAfter = 150f, OvertimeSeconds = 45f;
        const float PhotoFinish = 0.5f;     // both gone within this time = draw
        const float RespawnDelay = 2f, RespawnProtection = 2.5f + 1.35f; // the ride down comes on top
        const float CreditSeconds = 5f;     // how long the last attacker gets the credit
        const float HazardSeconds = 2.5f, HazardDistance = 5f; // a local hazard gets the blame this long and this far
        const float WideHazardSeconds = 4.5f;                 // wind and shockwave reach everybody
        const float OutsideGrace = 0.15f;   // the arena's own blast zone goes first

        static readonly Vector3[] FallbackSpawns =
            { new Vector3(-2f, 0f, -2f), new Vector3(2f, 0f, -2f), new Vector3(2f, 0f, 2f), new Vector3(-2f, 0f, 2f), Vector3.zero };

        struct Exit
        {
            public MatchEntrant Victim;
            public FighterCombat Attacker;
            public Vector3 Point;
        }

        public static MatchManager Current { get; private set; }

        readonly List<MatchEntrant> entrants = new List<MatchEntrant>();
        readonly List<MatchEntrant> ranking = new List<MatchEntrant>();
        readonly List<Exit> exits = new List<Exit>();
        readonly List<int> spawnOrder = new List<int>();
        System.Random random;
        float timer, endTimer;
        int outCount;
        MatchEntrant roundWinner;
        string hazard;
        bool hazardIsWide;
        Vector3 hazardPoint;
        float hazardAge = 1000f;

        public MatchSetup Setup { get; private set; }
        public MatchPhase Phase { get; private set; }
        public IReadOnlyList<MatchEntrant> Entrants => entrants;
        /// <summary>Best first. Valid after every round and at the end.</summary>
        public IReadOnlyList<MatchEntrant> Ranking => ranking;
        /// <summary>The human, or null in a bots-only match.</summary>
        public MatchEntrant Player { get; private set; }
        /// <summary>1 for the first round.</summary>
        public int Round { get; private set; }
        public float RoundTime { get; private set; }
        /// <summary>Whole seconds left before the fight, 0 = "Fight!".</summary>
        public int CountdownNumber { get; private set; }
        public bool IsSuddenDeath { get; private set; }
        /// <summary>Set before Begin. False = no meshes, for headless tests.</summary>
        public bool Look { get; set; } = true;
        /// <summary>Set before Begin to repeat a match exactly. 0 = random.</summary>
        public int Seed { get; set; }

        public event Action<MatchPhase> PhaseChanged;
        public event Action<int> CountdownTick;
        /// <summary>Round winner, or null for a draw.</summary>
        public event Action<MatchEntrant> RoundEnded;
        public event Action<MatchEntrant> MatchEnded;
        /// <summary>A finished sentence for the kill feed, with attacker (may be null) and victim (null for announcements).</summary>
        public event Action<string, MatchEntrant, MatchEntrant> KillFeed;
        public event Action SuddenDeathStarted;

        void Awake() => Current = this;

        void OnEnable()
        {
            GameEvents.OnFighterEliminated += OnEliminated;
            GameEvents.OnItemHit += OnItemHit;
            GameEvents.OnArenaCue += OnArenaCue;
            CombatEvents.OnStrikeHit += OnStrikeHit;
            CombatEvents.OnThrow += OnThrow;
        }

        void OnDisable()
        {
            GameEvents.OnFighterEliminated -= OnEliminated;
            GameEvents.OnItemHit -= OnItemHit;
            GameEvents.OnArenaCue -= OnArenaCue;
            CombatEvents.OnStrikeHit -= OnStrikeHit;
            CombatEvents.OnThrow -= OnThrow;
        }

        void OnDestroy()
        {
            if (Current != this) return;
            Current = null;
            BotBrain.Urgency = 1f;
        }

        // ------------------------------------------------------------------ start

        /// <summary>Spawns everybody into ArenaRuntime.Current and starts the first countdown.</summary>
        public void Begin(MatchSetup setup)
        {
            if (Phase != MatchPhase.Idle)
            {
                Debug.LogWarning("The match is already running. A rematch loads the scene again.", this);
                return;
            }
            Setup = setup;
            random = Seed != 0 ? new System.Random(Seed) : new System.Random();
            BotDifficultySO.SetGlobal(setup.Difficulty);
            if (ArenaRuntime.Current != null) ArenaItemSpawner.Attach(ArenaRuntime.Current, Look);

            int count = Mathf.Clamp(setup.Bots, 1, setup.HasPlayer ? 4 : 5) + (setup.HasPlayer ? 1 : 0);
            if (!setup.HasPlayer) count = Mathf.Max(2, count);
            CharacterId[] characters = CharacterSpawnService.PickUnique(count, setup.HasPlayer ? setup.PlayerCharacter : null, random);
            int personality = random.Next(5);
            ShuffleSpawns();
            for (int i = 0; i < count; i++)
            {
                Vector3 position = SpawnPoint(i);
                CharacterId character = characters[i];
                var entrant = new MatchEntrant
                {
                    Index = i, Character = character, Name = CharacterLook.NameOf(character), Color = CharacterLook.ColorOf(character),
                    IsPlayer = setup.HasPlayer && i == 0, StocksLeft = setup.Mode == MatchMode.Stocks ? Mathf.Max(1, setup.Stocks) : 0,
                    IsInArena = true,
                    Fighter = FighterSpawner.Spawn(character, position, Center() - position, Look)
                };
                if (entrant.IsPlayer)
                {
                    Player = entrant;
                    entrant.Input = PlayerSetup.Attach(entrant.Fighter);
                }
                else entrant.Input = BotInputDriver.Create(entrant.Fighter, BotPersonalitySO.Get((BotPersonality)((personality + i) % 5)), random.Next());
                entrants.Add(entrant);
                ranking.Add(entrant);
            }
            StartCountdown();
        }

        // ------------------------------------------------------------------ clock

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            hazardAge += dt;
            for (int i = 0; i < entrants.Count; i++) entrants[i].LastHitAge += dt;
            HandleExits();

            switch (Phase)
            {
                case MatchPhase.Countdown: TickCountdown(dt); break;
                case MatchPhase.Fighting: TickFight(dt); break;
                case MatchPhase.RoundOver:
                    WatchBounds(dt);
                    timer -= dt;
                    if (timer <= 0f) NextRound();
                    break;
                case MatchPhase.MatchOver: WatchBounds(dt); break;
            }
        }

        void SetPhase(MatchPhase phase)
        {
            Phase = phase;
            if (ArenaRuntime.Current != null) ArenaRuntime.Current.ClockRunning = phase == MatchPhase.Fighting;
            PhaseChanged?.Invoke(phase);
        }

        void StartCountdown()
        {
            Round++;
            RoundTime = endTimer = 0f;
            if (Setup.Mode == MatchMode.Rounds) outCount = 0;
            IsSuddenDeath = false;
            roundWinner = null;
            BotBrain.Urgency = 1f;
            SetInputs(false);
            timer = CountdownSeconds;
            CountdownNumber = Mathf.CeilToInt(CountdownSeconds);
            SetPhase(MatchPhase.Countdown);
            CountdownTick?.Invoke(CountdownNumber);
        }

        void TickCountdown(float dt)
        {
            WatchBounds(dt);
            timer -= dt;
            int number = Mathf.Max(0, Mathf.CeilToInt(timer));
            if (number == CountdownNumber) return;
            CountdownNumber = number;
            CountdownTick?.Invoke(number);
            if (number > 0) return;
            SetInputs(true);
            SetPhase(MatchPhase.Fighting);
        }

        void SetInputs(bool on)
        {
            for (int i = 0; i < entrants.Count; i++)
                if (entrants[i].Input != null) entrants[i].Input.InputEnabled = on && entrants[i].IsInArena;
        }

        void TickFight(float dt)
        {
            RoundTime += dt;
            WatchBounds(dt);
            for (int i = 0; i < entrants.Count; i++)
            {
                TickRespawn(entrants[i], dt);
                TickProtection(entrants[i], dt);
            }

            float limit = Setup.Mode == MatchMode.Stocks ? StocksSuddenDeathAfter : SuddenDeathAfter;
            if (!IsSuddenDeath && RoundTime >= limit)
            {
                IsSuddenDeath = true;
                if (ArenaRuntime.Current != null) ArenaRuntime.Current.SuddenDeath = true;
                SuddenDeathStarted?.Invoke();
            }
            // A knocked out human should not wait long, and sudden death should be one.
            BotBrain.Urgency = IsSuddenDeath ? 1.8f : Player != null && Player.IsOut ? 1.6f : 1f;

            int alive = CountAlive(out MatchEntrant last);
            if (alive <= 1)
            {
                endTimer += dt;
                if (endTimer >= PhotoFinish || alive == 0) EndRound(last);
            }
            else if (RoundTime >= limit + OvertimeSeconds)
            {
                MatchEntrant best = LeastBattered();
                KillFeed?.Invoke(best.Name + " wins on points!", null, null);
                EndRound(best);
            }
        }

        int CountAlive(out MatchEntrant last)
        {
            int alive = 0;
            last = null;
            for (int i = 0; i < entrants.Count; i++)
            {
                if (entrants[i].IsOut) continue;
                alive++;
                last = entrants[i];
            }
            return alive;
        }

        MatchEntrant LeastBattered()
        {
            MatchEntrant best = null;
            for (int i = 0; i < entrants.Count; i++)
            {
                MatchEntrant e = entrants[i];
                if (e.IsOut) continue;
                if (best == null || e.StocksLeft > best.StocksLeft
                    || (e.StocksLeft == best.StocksLeft && e.Fighter.Health.DamageTaken < best.Fighter.Health.DamageTaken)) best = e;
            }
            return best;
        }

        void EndRound(MatchEntrant winner)
        {
            roundWinner = winner;
            if (winner != null)
            {
                winner.RoundWins++;
                Cheer(winner, true);
            }
            Rank();
            timer = CelebrationSeconds;
            for (int i = 0; i < entrants.Count; i++)
                if (entrants[i].Input is BotInputDriver bot && bot.Brain != null) bot.Brain.Celebrate(entrants[i] == winner);
            SetPhase(MatchPhase.RoundOver);
            RoundEnded?.Invoke(winner);
        }

        void NextRound()
        {
            bool over = Setup.Mode == MatchMode.Stocks ? roundWinner != null : roundWinner != null && roundWinner.RoundWins >= Setup.RoundsToWin;
            if (over)
            {
                if (Player != null) Player.Input.InputEnabled = false;
                SetPhase(MatchPhase.MatchOver);
                MatchEnded?.Invoke(roundWinner);
                return;
            }

            // Two last stocks lost together are settled in one more round between those two.
            if (ArenaRuntime.Current != null) ArenaRuntime.Current.ResetArena();
            ShuffleSpawns();
            for (int i = 0; i < entrants.Count; i++)
            {
                MatchEntrant e = entrants[i];
                if (Setup.Mode == MatchMode.Stocks)
                {
                    if (e.OutOrder < outCount - 1) continue; // only the two who fell together
                    e.StocksLeft = 1;
                }
                e.IsOut = false;
                e.RespawnIn = e.ProtectedFor = 0f;
                if (e.Platform != null) e.Platform.Hide();
                Enter(e, SpawnPoint(i));
            }
            exits.Clear();
            StartCountdown();
        }

        /// <summary>Rounds: most wins. Stocks: who stayed longest. Then eliminations, falls and damage.</summary>
        void Rank() => ranking.Sort(Setup.Mode == MatchMode.Stocks ? ByStocks : ByRounds);

        static readonly Comparison<MatchEntrant> ByRounds = (a, b) => a.RoundWins != b.RoundWins ? b.RoundWins.CompareTo(a.RoundWins) : ByFighting(a, b);

        static readonly Comparison<MatchEntrant> ByStocks = (a, b) =>
            a.RoundWins != b.RoundWins ? b.RoundWins.CompareTo(a.RoundWins)
            : a.StocksLeft != b.StocksLeft ? b.StocksLeft.CompareTo(a.StocksLeft)
            : a.OutOrder != b.OutOrder ? b.OutOrder.CompareTo(a.OutOrder) : ByFighting(a, b);

        static int ByFighting(MatchEntrant a, MatchEntrant b) =>
            a.Eliminations != b.Eliminations ? b.Eliminations.CompareTo(a.Eliminations)
            : a.Falls != b.Falls ? a.Falls.CompareTo(b.Falls)
            : a.DamageDealt != b.DamageDealt ? b.DamageDealt.CompareTo(a.DamageDealt) : a.Index.CompareTo(b.Index);

        // ------------------------------------------------------------------ in and out

        static void Cheer(MatchEntrant e, bool on)
        {
            if (e.Fighter.TryGetComponent(out CharacterLook look)) look.SetVictory(on);
        }

        void Enter(MatchEntrant e, Vector3 floor)
        {
            Cheer(e, false);
            FighterParking.Place(e.Fighter, floor, Center() - floor);
            if (BlastZoneEliminator.Current != null) BlastZoneEliminator.Current.Revive(e.Fighter);
            e.IsInArena = true;
            e.Leaving = false;
            e.Outside = 0f;
            e.LastAttacker = null;
            e.LastHitAge = 1000f;
        }

        void Leave(MatchEntrant e)
        {
            if (e.Input != null) e.Input.InputEnabled = false;
            if (e.Platform != null) e.Platform.Hide();
            FighterParking.Park(e.Fighter, e.Index);
            e.IsInArena = false;
        }

        void OnEliminated(FighterCombat fighter, FighterCombat attacker, Vector3 point)
        {
            MatchEntrant e = EntrantOf(fighter);
            if (e == null || e.Leaving || !e.IsInArena) return;
            e.Leaving = true; // carried out before the next physics step
            exits.Add(new Exit { Victim = e, Attacker = attacker, Point = point });
        }

        /// <summary>Safety net for arenas without their own blast zone.</summary>
        void WatchBounds(float dt)
        {
            ArenaRuntime arena = ArenaRuntime.Current;
            if (arena == null || arena.Definition == null) return;
            for (int i = 0; i < entrants.Count; i++)
            {
                MatchEntrant e = entrants[i];
                if (!e.IsInArena || e.Leaving) continue;
                Vector3 position = e.Fighter.Rig.Body(BoneId.Hips).position;
                e.Outside = arena.Definition.BlastZoneBounds.Contains(position) ? 0f : e.Outside + dt;
                if (e.Outside > OutsideGrace) GameEvents.FighterEliminated(e.Fighter, Creditor(e), position);
            }
        }

        FighterCombat Creditor(MatchEntrant e) => e.LastHitAge < CreditSeconds ? e.LastAttacker : null;

        void HandleExits()
        {
            for (int i = 0; i < exits.Count; i++) HandleExit(exits[i]);
            exits.Clear();
        }

        void HandleExit(in Exit exit)
        {
            MatchEntrant victim = exit.Victim;
            if (!victim.IsInArena) return;
            GameEvents.ArenaCue("pillar", exit.Point, 1f);

            // Before and after the fight, or under protection, it does not count.
            if (Phase != MatchPhase.Fighting || victim.ProtectedFor > 0f)
            {
                Enter(victim, SpawnPoint(victim.Index));
                return;
            }

            FighterCombat by = exit.Attacker != null ? exit.Attacker : Creditor(victim);
            MatchEntrant attacker = by != null && by != victim.Fighter ? EntrantOf(by) : null;
            victim.Falls++;
            if (attacker != null) attacker.Eliminations++;
            string sentence = Describe(victim, attacker, exit.Point);

            Leave(victim);
            if (Setup.Mode == MatchMode.Stocks) victim.StocksLeft--;
            if (Setup.Mode == MatchMode.Stocks && victim.StocksLeft > 0) victim.RespawnIn = RespawnDelay;
            else
            {
                victim.IsOut = true;
                victim.OutOrder = ++outCount;
            }
            KillFeed?.Invoke(sentence, attacker, victim);
        }

        string Describe(MatchEntrant victim, MatchEntrant attacker, Vector3 point)
        {
            bool byHazard = hazardIsWide ? hazardAge < WideHazardSeconds
                : hazardAge < HazardSeconds && (hazardPoint - point).sqrMagnitude < HazardDistance * HazardDistance;
            ExitCause cause = victim.LastHitAge < CreditSeconds && attacker != null ? victim.LastCause : ExitCause.Slip;
            if (byHazard && hazardAge < victim.LastHitAge) cause = ExitCause.Hazard;
            LastExitCause = cause == ExitCause.Slip && attacker != null ? ExitCause.Strike : cause;
            return KillFeedText.Write(LastExitCause, attacker?.Name, victim.Name,
                cause == ExitCause.Hazard ? hazard : KillFeedText.NameOf(victim.LastItem), victim.LastWasKick, random);
        }

        /// <summary>Why the last fighter went out. Valid inside KillFeed.</summary>
        public ExitCause LastExitCause { get; private set; }

        // ------------------------------------------------------------------ respawn

        void TickRespawn(MatchEntrant e, float dt)
        {
            if (e.RespawnIn <= 0f) return;
            e.RespawnIn -= dt;
            if (e.RespawnIn > 0f) return;
            Vector3 floor = QuietSpawn();
            if (e.Platform == null) e.Platform = RespawnPlatform.Create(Look);
            e.Platform.Ride(floor);
            Enter(e, RespawnPlatform.TopOf(floor));
            e.ProtectedFor = RespawnProtection;
            e.Fighter.Health.Protect(RespawnProtection);
            if (e.Input != null) e.Input.InputEnabled = true;
        }

        /// <summary>The health layer refuses the damage. An exit under protection costs nothing.</summary>
        void TickProtection(MatchEntrant e, float dt)
        {
            if (e.ProtectedFor > 0f) e.ProtectedFor -= dt;
        }

        /// <summary>True just after a respawn. Bots leave such fighters alone.</summary>
        public static bool IsProtected(FighterCombat fighter)
        {
            MatchEntrant e = Current != null ? Current.EntrantOf(fighter) : null;
            return e != null && e.ProtectedFor > 0f;
        }

        // ------------------------------------------------------------------ places

        Vector3[] Spawns
        {
            get
            {
                ArenaRuntime arena = ArenaRuntime.Current;
                return arena != null && arena.Definition != null && arena.Definition.SpawnPoints.Length > 0 ? arena.Definition.SpawnPoints : FallbackSpawns;
            }
        }

        void ShuffleSpawns()
        {
            spawnOrder.Clear();
            for (int i = 0; i < Spawns.Length; i++) spawnOrder.Insert(random.Next(i + 1), i);
        }

        Vector3 SpawnPoint(int index)
        {
            Vector3 point = Spawns[spawnOrder[index % spawnOrder.Count]];
            return index < spawnOrder.Count ? point : point + new Vector3(0.9f, 0f, 0f); // more fighters than points
        }

        Vector3 Center()
        {
            Vector3 sum = Vector3.zero;
            for (int i = 0; i < Spawns.Length; i++) sum += Spawns[i];
            return sum / Spawns.Length;
        }

        /// <summary>The spawn point with the most room around it, on solid and safe ground.</summary>
        Vector3 QuietSpawn()
        {
            Vector3 best = Spawns[0];
            float most = float.NegativeInfinity;
            for (int i = 0; i < Spawns.Length; i++)
            {
                Vector3 point = Spawns[i];
                float room = 100f;
                for (int k = 0; k < entrants.Count; k++)
                    if (entrants[k].IsInArena) room = Mathf.Min(room, (entrants[k].Fighter.Rig.Body(BoneId.Hips).position - point).sqrMagnitude);
                if (HazardRegistry.IsDangerous(point, 2f)) room -= 200f;
                if (ArenaRuntime.Current != null && !ArenaRuntime.Current.HasFloor(point + Vector3.up * 0.2f)) room -= 1000f;
                if (room <= most) continue;
                most = room;
                best = point;
            }
            return best;
        }

        // ------------------------------------------------------------------ who did what

        void OnStrikeHit(HitInfo hit)
        {
            if (hit.Damage <= 0f && hit.Impulse <= 0f) return;
            MatchEntrant attacker = Blame(hit.Target, hit.Attacker, ExitCause.Strike);
            if (attacker == null) return;
            attacker.DamageDealt += hit.Damage;
            MatchEntrant target = EntrantOf(hit.Target);
            if (target == null || hit.Strike == null) return;
            StrikeKind kind = hit.Strike.Kind;
            target.LastWasKick = kind == StrikeKind.FrontKick || kind == StrikeKind.Roundhouse || kind == StrikeKind.Dropkick;
        }

        void OnThrow(ThrowInfo info) => Blame(info.Target, info.Thrower, ExitCause.Throw);

        void OnItemHit(ItemHit hit)
        {
            if (hit.Target == null) return;
            MatchEntrant attacker = Blame(hit.Target, hit.Attacker, ExitCause.Item);
            if (attacker == null) return;
            attacker.DamageDealt += hit.Damage;
            MatchEntrant target = EntrantOf(hit.Target);
            if (target != null) target.LastItem = hit.Item;
        }

        /// <summary>Remembers who touched the target last. Returns the attacker's entry.</summary>
        MatchEntrant Blame(FighterCombat target, FighterCombat by, ExitCause cause)
        {
            if (by == null || by == target) return null;
            MatchEntrant victim = EntrantOf(target);
            if (victim != null)
            {
                victim.LastAttacker = by;
                victim.LastCause = cause;
                victim.LastHitAge = 0f;
            }
            return EntrantOf(by);
        }

        void OnArenaCue(string cue, Vector3 point, float strength)
        {
            string name = KillFeedText.HazardOf(cue);
            if (name == null) return;
            if (hazardIsWide && hazardAge < 0.5f) return; // the gust that broke the rail
            hazard = name;
            hazardIsWide = cue == "wind" || cue == "shockwave";
            hazardPoint = point;
            hazardAge = 0f;
        }

        public MatchEntrant EntrantOf(FighterCombat fighter)
        {
            for (int i = 0; i < entrants.Count; i++)
                if (entrants[i].Fighter == fighter) return entrants[i];
            return null;
        }

        /// <summary>Whoever steers this fighter: a BotInputDriver or the player's driver.</summary>
        public IFighterInputSource InputOf(MatchEntrant entrant) => entrant.Input;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() => Current = null;
    }
}
