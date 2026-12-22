using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Brawler.Tests
{
    /// <summary>
    /// Phase 1 gate: one test per combat scenario. Each scenario builds its own two fighters from
    /// RagdollRigFactory and FighterCombat.Attach, so no scene is needed.
    /// </summary>
    public class Phase1CombatTests
    {
        const float FastForward = 8f;      // more frames per second of test time, the physics step stays the same
        const float LongestScenario = 240f; // s of simulated time

        static readonly WaitForFixedUpdate PhysicsStep = new WaitForFixedUpdate();

        GameObject floor;
        CombatScenario scenario;
        float timeScaleBefore;
        bool hitstopBefore;

        [SetUp]
        public void SetUp()
        {
            timeScaleBefore = Time.timeScale;
            hitstopBefore = HitstopService.Enabled;
            HitstopService.Enabled = false; // it changes the time scale
            floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor";
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(100f, 1f, 100f);
            Time.timeScale = FastForward;
        }

        [TearDown]
        public void TearDown()
        {
            scenario?.Dispose();
            scenario = null;
            Object.DestroyImmediate(floor);
            HitstopService.Enabled = hitstopBefore;
            Time.timeScale = timeScaleBefore;
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator Punches() => Run(CombatTest.Punches);

        [UnityTest, Timeout(300000)]
        public IEnumerator Kicks() => Run(CombatTest.Kicks);

        [UnityTest, Timeout(300000)]
        public IEnumerator ClinchKnee() => Run(CombatTest.ClinchKnee);

        [UnityTest, Timeout(300000)]
        public IEnumerator Headbutt() => Run(CombatTest.Headbutt);

        [UnityTest, Timeout(300000)]
        public IEnumerator GrabAndRelease() => Run(CombatTest.GrabAndRelease);

        [UnityTest, Timeout(300000)]
        public IEnumerator LiftAndThrow() => Run(CombatTest.LiftAndThrow);

        [UnityTest, Timeout(300000)]
        public IEnumerator Suplex() => Run(CombatTest.Suplex);

        [UnityTest, Timeout(300000)]
        public IEnumerator BlockAndDodge() => Run(CombatTest.BlockAndDodge);

        [UnityTest, Timeout(300000)]
        public IEnumerator KnockoutLoop() => Run(CombatTest.KnockoutLoop);

        [UnityTest, Timeout(300000)]
        public IEnumerator LongBrawl() => Run(CombatTest.LongBrawl);

        IEnumerator Run(CombatTest test)
        {
            scenario = new CombatScenario(test);
            for (float t = 0f; !scenario.Finished && t < LongestScenario; t += Time.fixedDeltaTime)
            {
                yield return PhysicsStep;
                scenario.Tick(Time.fixedDeltaTime);
            }
            Debug.Log("Phase 1 " + test + " " + scenario.Report);
            Assert.IsTrue(scenario.Finished, $"{test} did not end within {LongestScenario:F0} s of simulated time");
            Assert.IsTrue(scenario.Report.Passed, string.Join("\n", scenario.Report.Failures));
        }
    }
}
