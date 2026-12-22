using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Brawler.Tests
{
    /// <summary>The way a player goes: menu, match with four bots, results, rematch, back to the menu. Any logged error fails.</summary>
    public class FinalShipTests
    {
        const float LoadSeconds = 20f;

        [TearDown]
        public void Restore() => Time.timeScale = 1f;

        [UnityTest, Timeout(600000)]
        public IEnumerator MenuMatchResultsRematch([Values] ArenaId arena)
        {
            SceneManager.LoadScene(GameFlow.MenuScene);
            yield return null;
            yield return new WaitForSecondsRealtime(1f);
            Assert.IsNotNull(Camera.main, "the menu has no camera");

            GameFlow.StartMatch(new MatchSetup { Arena = arena, RoundsToWin = 1, Bots = 4, Difficulty = BotDifficulty.Mid });
            yield return WaitForMatch(null);
            MatchManager match = MatchManager.Current;
            Assert.IsNotNull(match, "the match did not start");
            Assert.AreEqual(5, match.Entrants.Count);
            Assert.IsNotNull(match.Player);

            // Frame rate with everything on screen, at normal speed.
            while (match.Phase == MatchPhase.Countdown) yield return null;
            int frames = 0;
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 5f)
            {
                frames++;
                yield return null;
            }
            float rate = frames / (Time.realtimeSinceStartup - start);
            Debug.Log($"Frame rate {arena} with five fighters: {rate:F0} per second");
            Assert.Greater(rate, 30f, "too slow");

            for (float waited = 0f; match.Phase != MatchPhase.MatchOver && waited < 200f; waited += Time.unscaledDeltaTime)
            {
                if (Time.timeScale == 1f) Time.timeScale = 4f; // slow motion and hit-stop bring back 1
                yield return null;
            }
            Assert.AreEqual(MatchPhase.MatchOver, match.Phase, "the match did not end");
            Time.timeScale = 1f;
            yield return new WaitForSecondsRealtime(3f);
            Assert.IsNotNull(Object.FindFirstObjectByType<ResultsUI>(), "no results screen");

            GameFlow.Rematch();
            yield return WaitForMatch(match);
            Assert.IsNotNull(MatchManager.Current, "the rematch did not start");
            Assert.AreNotSame(match, MatchManager.Current);

            GameFlow.ToMenu();
            yield return new WaitForSecondsRealtime(3f);
            Assert.AreEqual(GameFlow.MenuScene, SceneManager.GetActiveScene().name);
        }

        static IEnumerator WaitForMatch(MatchManager old)
        {
            for (float waited = 0f; waited < LoadSeconds; waited += Time.unscaledDeltaTime)
            {
                MatchManager now = MatchManager.Current;
                if (now != null && now != old && now.Entrants.Count > 0) break;
                yield return null;
            }
            yield return new WaitForSecondsRealtime(1f); // the wipe
        }
    }
}
