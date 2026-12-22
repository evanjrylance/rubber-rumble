using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Brawler.Tests
{
    /// <summary>Arenas stand and catch everybody who leaves them, items work with ragdolls, nothing tears.</summary>
    public class ArenaAndItemTests : ScenarioTest
    {
        [UnityTest, Timeout(600000)]
        public IEnumerator Items([Values] ItemTest test)
        {
            LayFloor();
            var scenario = new ItemScenario(test);
            for (float t = 0f; !scenario.Finished && t < 600f; t += Time.fixedDeltaTime)
            {
                yield return PhysicsStep;
                scenario.Tick(Time.fixedDeltaTime);
            }
            bool finished = scenario.Finished;
            CombatReport report = scenario.Report;
            scenario.Dispose();
            Debug.Log("Items " + test + " " + report);
            Assert.IsTrue(finished, test + " did not end");
            Assert.IsTrue(report.Passed, string.Join("\n", report.Failures));
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator SomebodyBelowTheArenaIsTakenOut([Values] ArenaId id)
        {
            ArenaRuntime arena = ArenaBuilder.Build(id);
            Vector3 spawn = arena.Definition.SpawnPoints[0];
            FighterCombat fighter = FighterSpawner.Spawn(CharacterId.ElLuchador, spawn, Vector3.forward);
            FighterCombat outside = null;
            void Eliminated(FighterCombat who, FighterCombat by, Vector3 point) => outside = who;
            GameEvents.OnFighterEliminated += Eliminated;
            try
            {
                yield return Seconds(2f);
                Assert.IsNull(outside, "a fighter standing on its spawn point was taken out");
                Assert.IsTrue(fighter.Controller.IsGrounded, "nothing to stand on at the spawn point");
                FighterSpawner.Teleport(fighter, spawn + Vector3.down * 4f, Vector3.forward);
                yield return Seconds(6f);
                Assert.AreSame(fighter, outside, "a fighter below the arena was not taken out");
            }
            finally
            {
                GameEvents.OnFighterEliminated -= Eliminated;
                Object.Destroy(fighter.gameObject);
                Object.Destroy(arena.gameObject);
            }
            yield return null;
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator HugeHitsDoNotTearAFighter()
        {
            LayFloor();
            FighterCombat fighter = FighterSpawner.Spawn(CharacterId.SirBonk, Vector3.zero, Vector3.forward);
            yield return Seconds(1f);
            float gap = 0f, speed = 0f, lowest = 1f;
            for (int i = 0; i < 6; i++)
            {
                fighter.Health.ApplyDamage(30f, (BoneId)(i % Bones.Count), new Vector3(i % 2 == 0 ? 90000f : -90000f, -20000f, 30000f));
                for (int step = 0; step < 90; step++)
                {
                    yield return PhysicsStep;
                    gap = Mathf.Max(gap, WorstGap(fighter));
                    foreach (Rigidbody body in fighter.Rig.Bodies)
                    {
                        speed = Mathf.Max(speed, body.linearVelocity.magnitude);
                        lowest = Mathf.Min(lowest, body.position.y);
                    }
                }
            }
            Object.Destroy(fighter.gameObject);
            Debug.Log($"Huge hits: joint gap {gap * 100f:F1} cm, speed {speed:F1} m/s, lowest bone {lowest:F2} m");
            Assert.Less(gap, 0.12f, "joints were pulled apart");
            Assert.Less(speed, 21f, "a body part was too fast");
            Assert.Greater(lowest, -0.2f, "a body part went through the floor");
        }
    }
}
