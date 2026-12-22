using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Brawler
{
    /// <summary>Outcome of one bots-only match.</summary>
    public class MatchReport
    {
        /// <summary>True only when the match ended by itself and nothing failed.</summary>
        public bool Passed;
        public readonly List<string> Failures = new List<string>();
        public readonly List<float> RoundSeconds = new List<float>();
        /// <summary>Indexed by ExitCause.</summary>
        public readonly int[] Exits = new int[5];
        /// <summary>Slips without any attacker or hazard.</summary>
        public int SelfFalls;
        public int Steps, Hits, ItemHits, Knockouts, Throws, Grabs, Draws, SuddenDeaths, Taunts, LedgeSaves;
        public float FightSeconds, StuckSeconds, PeakJointSeparation, WideJointSeconds, Damage;
        /// <summary>Fighting time with 0, 1, 2, 3 or more bots after the same victim.</summary>
        public readonly float[] CrowdSeconds = new float[4];
        /// <summary>How often each action was chosen, indexed by BotAction.</summary>
        public readonly float[] ActionSeconds = new float[12];
        public readonly List<string> Feed = new List<string>();
        public string Winner = "nobody";
        public int WinnerIndex = -1;
        /// <summary>Eliminations, falls and round wins by seat.</summary>
        public readonly int[] Eliminations = new int[5], Falls = new int[5], RoundWins = new int[5];

        public int TotalExits => Exits[0] + Exits[1] + Exits[2] + Exits[3] + Exits[4];

        public override string ToString()
        {
            var text = new System.Text.StringBuilder();
            text.Append(Passed ? "PASSED" : "FAILED").Append(" winner ").Append(Winner);
            text.Append("\n   rounds (s):");
            foreach (float s in RoundSeconds) text.Append(' ').Append(s.ToString("F0"));
            text.Append($"  draws {Draws}, sudden deaths {SuddenDeaths}");
            text.Append($"\n   exits {TotalExits}: strike {Exits[1]}, throw {Exits[2]}, item {Exits[3]}, hazard {Exits[4]}, slip {Exits[0]} (own fault {SelfFalls}), climbed back {LedgeSaves}, item hits {ItemHits}");
            text.Append($"\n   hits {Hits}, damage {Damage:F0}, KOs {Knockouts}, grabs {Grabs}, throws {Throws}, taunts {Taunts}, stuck {StuckSeconds:F0} s of {FightSeconds:F0} s");
            float crowd = Mathf.Max(0.01f, CrowdSeconds[1] + CrowdSeconds[2] + CrowdSeconds[3]);
            text.Append($"\n   bots per target: one {CrowdSeconds[1] / crowd:P0}, two {CrowdSeconds[2] / crowd:P0}, more {CrowdSeconds[3] / crowd:P0}");
            text.Append($"\n   joints: worst {PeakJointSeparation * 100f:F1} cm, over 6 cm for {WideJointSeconds:F2} s\n   time:");
            float all = 0.01f;
            foreach (float s in ActionSeconds) all += s;
            for (int i = 0; i < ActionSeconds.Length; i++) text.Append($" {(BotAction)i} {ActionSeconds[i] / all:P0}");
            foreach (string failure in Failures) text.Append("\n - ").Append(failure);
            return text.ToString();
        }
    }

    /// <summary>
    /// Plays one whole match with bots only and watches it. Builds the arena and the match itself. Call Tick once after
    /// every physics step until Finished, then Dispose. Used by the headless check; it also runs in an empty scene.
    /// </summary>
    public class MatchScenario : IDisposable
    {
        const float MaxSelfFallShare = 0.34f, MaxStuckShare = 0.06f;
        const float MaxWideJointShare = 0.002f; // of all fighter seconds, with joints over CombatScenario.MaxJointSeparation

        readonly GameObject arena, match;
        readonly float limit;
        readonly HashSet<string> reported = new HashSet<string>();
        bool disposed;
        float time;

        public MatchManager Match { get; }
        public MatchReport Report { get; } = new MatchReport();
        public bool Finished { get; private set; }

        /// <param name="levels">One difficulty per seat, null = Mid for all.</param>
        /// <param name="human">Seat 0 belongs to the player, who does nothing unless somebody plays.</param>
        public MatchScenario(ArenaId arenaId, MatchMode mode, int seed = 1, int fighters = 5, BotDifficulty[] levels = null,
            int roundsToWin = 2, float limitSeconds = 900f, bool look = false, bool human = false)
        {
            limit = limitSeconds;
            arena = ArenaBuilder.Build(arenaId, look).gameObject;
            match = new GameObject("Match");
            Match = match.AddComponent<MatchManager>();
            Match.Look = look;
            Match.Seed = seed;
            Match.KillFeed += OnFeed;
            Match.RoundEnded += OnRound;
            Match.MatchEnded += OnMatch;
            Match.SuddenDeathStarted += OnSuddenDeath;
            CombatEvents.OnStrikeHit += OnHit;
            CombatEvents.OnKO += OnKO;
            CombatEvents.OnThrow += OnThrow;
            CombatEvents.OnGrab += OnGrab;
            GameEvents.OnTaunt += OnTaunt;
            GameEvents.OnItemHit += OnItemHit;
            Match.Begin(new MatchSetup
            {
                Arena = arenaId, Mode = mode, RoundsToWin = roundsToWin, Stocks = 3, Bots = human ? fighters - 1 : fighters, HasPlayer = human, Difficulty = BotDifficulty.Mid
            });
            for (int i = 0; levels != null && i < Match.Entrants.Count; i++)
                if (Match.InputOf(Match.Entrants[i]) is BotInputDriver bot) bot.DifficultyOverride = BotDifficultySO.Get(levels[i % levels.Length]);
        }

        public void Tick(float dt)
        {
            if (Finished) return;
            time += dt;
            Report.Steps++;
            Watch(dt);
            if (Match.Phase == MatchPhase.MatchOver) End();
            else if (time > limit)
            {
                Fail("the match did not end");
                End();
            }
        }

        void Watch(float dt)
        {
            bool fighting = Match.Phase == MatchPhase.Fighting;
            if (fighting) Report.FightSeconds += dt;
            for (int i = 0; i < Match.Entrants.Count; i++)
            {
                MatchEntrant e = Match.Entrants[i];
                RagdollRig rig = e.Fighter.Rig;
                Vector3 hips = rig.Body(BoneId.Hips).position;
                if (!(Mathf.Abs(hips.x + hips.y + hips.z) < 10000f)) Fail(e.Name + " has an invalid position");
                if (e.IsOut && e.Fighter.isActiveAndEnabled) Fail(e.Name + " is out but still fights");
                if (!e.IsInArena) continue;
                if (hips.y < -30f) Fail(e.Name + " fell out of the world");

                float worst = 0f;
                for (int b = 1; b < Bones.Count; b++) worst = Mathf.Max(worst, rig.JointGap((BoneId)b));
                Report.PeakJointSeparation = Mathf.Max(Report.PeakJointSeparation, worst);
                if (worst > CombatScenario.MaxJointSeparation) Report.WideJointSeconds += dt;

                if (!fighting) continue;
                int after = 0;
                for (int k = 0; k < Match.Entrants.Count; k++)
                    if (Match.Entrants[k].IsInArena && Match.InputOf(Match.Entrants[k]) is BotInputDriver bot && bot.Brain.Target == e.Fighter) after++;
                Report.CrowdSeconds[Mathf.Min(3, after)] += dt;
                if (Match.InputOf(e) is BotInputDriver own) Report.ActionSeconds[(int)own.Brain.Doing] += dt;
            }
        }

        void End()
        {
            Finished = true;
            float fighterSeconds = 0f;
            foreach (float s in Report.ActionSeconds) fighterSeconds += s;
            for (int i = 0; i < Match.Entrants.Count; i++)
            {
                MatchEntrant e = Match.Entrants[i];
                Report.Eliminations[i] = e.Eliminations;
                Report.Falls[i] = e.Falls;
                Report.RoundWins[i] = e.RoundWins;
                Report.Damage += e.DamageDealt;
                if (Match.InputOf(e) is BotInputDriver bot)
                {
                    Report.StuckSeconds += bot.Brain.TimeStuck;
                    Report.LedgeSaves += bot.Brain.LedgeSaves;
                }
            }
            if (Report.TotalExits > 5 && Report.SelfFalls > MaxSelfFallShare * Report.TotalExits) Fail("too many bots fall by themselves");
            if (Report.StuckSeconds > MaxStuckShare * fighterSeconds) Fail("bots are stuck too long");
            if (Report.WideJointSeconds > MaxWideJointShare * fighterSeconds) Fail("joints are pulled apart too often");
            Report.Passed = Report.Failures.Count == 0;
        }

        void Fail(string message)
        {
            if (reported.Add(message)) Report.Failures.Add($"{time:F1} s: {message}");
        }

        void OnFeed(string sentence, MatchEntrant attacker, MatchEntrant victim)
        {
            Report.Feed.Add($"{Match.RoundTime,5:F1} {sentence}");
            if (victim == null) return;
            Report.Exits[(int)Match.LastExitCause]++;
            if (attacker == null && Match.LastExitCause == ExitCause.Slip) Report.SelfFalls++;
        }

        void OnRound(MatchEntrant winner)
        {
            Report.RoundSeconds.Add(Match.RoundTime);
            if (winner == null) Report.Draws++;
        }

        void OnMatch(MatchEntrant winner)
        {
            if (winner == null) return;
            Report.Winner = winner.Name;
            Report.WinnerIndex = winner.Index;
        }

        void OnSuddenDeath() => Report.SuddenDeaths++;
        void OnHit(HitInfo hit) => Report.Hits++;
        void OnItemHit(ItemHit hit)
        {
            if (hit.Target == null) return;
            Report.Hits++;
            Report.ItemHits++;
        }
        void OnKO(FighterCombat fighter, float seconds) => Report.Knockouts++;
        void OnThrow(ThrowInfo info) => Report.Throws++;
        void OnGrab(FighterCombat fighter, Rigidbody body) => Report.Grabs++;
        void OnTaunt(FighterCombat fighter) => Report.Taunts++;

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            CombatEvents.OnStrikeHit -= OnHit;
            CombatEvents.OnKO -= OnKO;
            CombatEvents.OnThrow -= OnThrow;
            CombatEvents.OnGrab -= OnGrab;
            GameEvents.OnTaunt -= OnTaunt;
            GameEvents.OnItemHit -= OnItemHit;
            match.SetActive(false);
            arena.SetActive(false);
            for (int i = 0; i < Match.Entrants.Count; i++)
            {
                MatchEntrant e = Match.Entrants[i];
                if (e.Platform != null) Object.Destroy(e.Platform.gameObject);
                if (e.Fighter == null) continue;
                e.Fighter.gameObject.SetActive(false);
                Object.Destroy(e.Fighter.gameObject);
            }
            for (int i = GrabbableItem.All.Count - 1; i >= 0; i--) Object.Destroy(GrabbableItem.All[i].gameObject);
            Object.Destroy(match);
            Object.Destroy(arena);
        }
    }
}
