using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Brawler.Tests
{
    /// <summary>Whole matches between five bots: they end, somebody wins, nobody gets lost or torn.</summary>
    public class BotAndMatchRulesTests : ScenarioTest
    {
        [UnityTest, Timeout(600000)]
        public IEnumerator FiveBotsFinishAMatch([Values] ArenaId arena, [Values] MatchMode mode, [Values(1, 2)] int seed)
        {
            var scenario = new MatchScenario(arena, mode, seed, look: true);
            var characters = new HashSet<CharacterId>();
            foreach (MatchEntrant e in scenario.Match.Entrants) characters.Add(e.Character);
            int fighters = scenario.Match.Entrants.Count;
            while (!scenario.Finished)
            {
                yield return PhysicsStep;
                scenario.Tick(Time.fixedDeltaTime);
            }
            MatchReport report = scenario.Report;
            scenario.Dispose();
            yield return null;
            Debug.Log($"Match {arena} {mode} {seed}: {report}");
            Assert.AreEqual(5, fighters);
            Assert.AreEqual(5, characters.Count, "characters repeat");
            Assert.IsTrue(report.Passed, string.Join("\n", report.Failures));
        }
    }
}
