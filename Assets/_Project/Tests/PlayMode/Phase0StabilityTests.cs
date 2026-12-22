using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Brawler.Tests
{
    /// <summary>Phase 0 gate. Builds its own floor and fighter, so it does not depend on any scene.</summary>
    public class Phase0StabilityTests
    {
        const float SimulatedSeconds = 60f;
        const float FastForward = 8f; // more frames per second of test time, the physics step stays the same

        static readonly WaitForFixedUpdate PhysicsStep = new WaitForFixedUpdate();

        GameObject floor, root;
        ActiveRagdollController fighter;
        float timeScaleBefore;

        [SetUp]
        public void SetUp()
        {
            timeScaleBefore = Time.timeScale;
            floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor";
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(100f, 1f, 100f);
            root = RagdollRigFactory.Build(Vector3.zero, Quaternion.identity, MuscleProfileLibrarySO.CreateDefault(), false);
            fighter = root.GetComponent<ActiveRagdollController>();
            Time.timeScale = FastForward;
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = timeScaleBefore;
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(floor);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator SixtySecondSignOff()
        {
            var scenario = new Phase0Scenario(fighter, SimulatedSeconds);
            while (!scenario.Finished)
            {
                yield return PhysicsStep;
                scenario.Tick(Time.fixedDeltaTime);
            }
            Debug.Log("Phase 0 sign-off " + scenario.Report);
            Assert.That(scenario.Report.Steps, Is.GreaterThanOrEqualTo(Mathf.FloorToInt(SimulatedSeconds / Time.fixedDeltaTime) - 1));
            Assert.IsTrue(scenario.Report.Passed, string.Join("\n", scenario.Report.Failures));
        }

        [Test]
        public void SpawnsWithTwelveBodiesAndElevenJoints()
        {
            Assert.AreEqual(12, root.GetComponentsInChildren<Rigidbody>().Length);
            Assert.AreEqual(11, root.GetComponentsInChildren<ConfigurableJoint>().Length);
            Assert.IsNull(fighter.Rig.Joint(BoneId.Hips));
            foreach (BoneId bone in Bones.All)
            {
                Assert.AreEqual(Bones.Name(bone), fighter.Rig.Bone(bone).name);
                int parent = Bones.ParentIndex(bone);
                if (parent >= 0) Assert.AreSame(fighter.Rig.Bodies[parent], fighter.Rig.Joint(bone).connectedBody, bone + " hangs on the wrong bone");
            }
            Assert.AreEqual(FighterRigDefinition.TotalMass, fighter.Rig.TotalMass, 0.01f);
        }

        [Test]
        public void OwnCollidersIgnoreEachOther()
        {
            Collider[] colliders = fighter.Rig.GetComponentsInChildren<Collider>();
            Assert.GreaterOrEqual(colliders.Length, 13, "12 bones and the helper ball");
            for (int i = 0; i < colliders.Length; i++)
                for (int j = i + 1; j < colliders.Length; j++)
                {
                    if (colliders[i].attachedRigidbody == colliders[j].attachedRigidbody) continue; // same body never collides
                    bool ignored = Physics.GetIgnoreCollision(colliders[i], colliders[j])
                        || Physics.GetIgnoreLayerCollision(colliders[i].gameObject.layer, colliders[j].gameObject.layer);
                    Assert.IsTrue(ignored, $"{colliders[i].name} collides with {colliders[j].name}");
                }
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator StandsStillWithoutHelp()
        {
            yield return Simulate(3f);
            Assert.AreEqual(RagdollState.Standing, fighter.State);
            Assert.Less(fighter.UprightAngle, 10f);
            Assert.Greater(fighter.StableTime, 2.5f);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator KnockdownGoesLimp()
        {
            fighter.AutoGetUp = false;
            yield return Simulate(1f);
            fighter.TriggerKnockdown();
            Assert.AreEqual(RagdollState.KnockedDown, fighter.State);
            yield return Simulate(1.5f);
            Assert.Less(fighter.Rig.Body(BoneId.Chest).position.y, 0.45f, "the chest should be near the floor");
            yield return Simulate(2f);
            Assert.AreEqual(RagdollState.KnockedDown, fighter.State, "must stay down while AutoGetUp is off");
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator GetsUpWithinOneAndAHalfSeconds()
        {
            fighter.AutoGetUp = false;
            yield return Simulate(1f);
            fighter.TriggerKnockdown();
            yield return Simulate(2f);
            Assert.IsTrue(fighter.TriggerGetUp(), "TriggerGetUp refused to start");
            yield return Simulate(1.5f);
            Assert.Less(fighter.UprightAngle, 35f, "not upright in time");
            Assert.Greater(fighter.Rig.Body(BoneId.Hips).position.y, FighterRigDefinition.StandingHipsHeight * 0.8f, "hips not lifted");
            float until = Time.fixedTime + 1f;
            while (Time.fixedTime < until)
            {
                yield return PhysicsStep;
                Assert.Less(fighter.UprightAngle, 35f, "fell over again after getting up");
            }
            Assert.AreEqual(RagdollState.Standing, fighter.State);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator SurvivesAHugeShoveWithoutInvalidNumbers()
        {
            yield return Simulate(0.5f);
            fighter.ApplyShove(new Vector3(1500f, 800f, -900f), BoneId.Head);
            float until = Time.fixedTime + 3f;
            while (Time.fixedTime < until)
            {
                yield return PhysicsStep;
                foreach (Rigidbody body in fighter.Rig.Bodies)
                {
                    float sum = body.position.sqrMagnitude + body.linearVelocity.sqrMagnitude + body.angularVelocity.sqrMagnitude;
                    Assert.IsFalse(float.IsNaN(sum) || float.IsInfinity(sum), body.name + " has an invalid position or speed");
                }
            }
        }

        static IEnumerator Simulate(float seconds)
        {
            int steps = Mathf.CeilToInt(seconds / Time.fixedDeltaTime);
            for (int i = 0; i < steps; i++) yield return PhysicsStep;
        }
    }
}
