using System.Collections;
using NUnit.Framework;
using UnityEngine;

namespace Brawler.Tests
{
    /// <summary>What all gameplay tests need: fast time, no hit-stop, a floor on request.</summary>
    public abstract class ScenarioTest
    {
        protected static readonly WaitForFixedUpdate PhysicsStep = new WaitForFixedUpdate();

        GameObject floor;
        float timeScaleBefore;
        bool hitstopBefore;

        [SetUp]
        public void Prepare()
        {
            timeScaleBefore = Time.timeScale;
            hitstopBefore = HitstopService.Enabled;
            HitstopService.Enabled = false; // it changes the time scale
            Time.timeScale = 8f; // more frames per second of test time, the physics step stays the same
        }

        [TearDown]
        public void Restore()
        {
            if (floor != null) Object.DestroyImmediate(floor);
            HitstopService.Enabled = hitstopBefore;
            Time.timeScale = timeScaleBefore;
        }

        protected void LayFloor()
        {
            floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor";
            floor.layer = LayerMask.NameToLayer(ToyShapes.GroundLayer);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(100f, 1f, 100f);
        }

        protected static IEnumerator Seconds(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.fixedDeltaTime) yield return PhysicsStep;
        }

        protected static float WorstGap(FighterCombat fighter)
        {
            float worst = 0f;
            for (int b = 1; b < Bones.Count; b++) worst = Mathf.Max(worst, fighter.Rig.JointGap((BoneId)b));
            return worst;
        }
    }
}
