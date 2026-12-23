using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;

namespace Brawler.Tests
{
    /// <summary>The iPhone controls: stick, taps and holds, grab-lift-throw with one button, and where the buttons lie.</summary>
    public class TouchControlTests : ScenarioTest
    {
        [SetUp]
        public void PretendToBeAPhone()
        {
            TouchInput.Reset();
            TouchInput.Forced = true;
        }

        [TearDown]
        public void StopPretending()
        {
            TouchInput.Reset();
            TouchInput.Forced = false;
            SafeArea.Pretend = default;
        }

        [Test]
        public void StickHasARestAndRunsAtTheRim()
        {
            TouchInput.SetStick(new Vector2(0.1f, 0f));
            Assert.AreEqual(Vector2.zero, TouchInput.Stick, "a resting thumb must not walk");
            TouchInput.SetStick(new Vector2(0f, 0.6f));
            Assert.Greater(TouchInput.Stick.y, 0.4f);
            Assert.IsFalse(TouchInput.Sprint);
            TouchInput.SetStick(Vector2.right);
            Assert.AreEqual(1f, TouchInput.Stick.x, 0.01f);
            Assert.IsTrue(TouchInput.Sprint);
            TouchInput.SetStick(new Vector2(0.9f, 0f));
            Assert.IsTrue(TouchInput.Sprint, "running must not flicker near the rim");
            TouchInput.SetStick(new Vector2(0.7f, 0f));
            Assert.IsFalse(TouchInput.Sprint);
        }

        [UnityTest]
        public IEnumerator TapsAndHoldsGiveDifferentMoves()
        {
            LayFloor();
            FighterCombat fighter = FighterSpawner.Spawn(CharacterId.SirBonk, Vector3.zero, Vector3.forward);
            yield return Seconds(1f);
            var moves = new TouchMoves();

            TouchInput.Press(TouchButton.Punch);
            Assert.IsTrue(Next(moves, fighter).Jab, "a tap is a jab at once");
            TouchInput.Release(TouchButton.Punch);
            Next(moves, fighter);
            TouchInput.Press(TouchButton.Punch);
            Assert.IsTrue(Next(moves, fighter).Cross, "the second punch comes from the other hand");
            Assert.IsTrue(Hold(moves, fighter, 20).Overhand, "holding makes a haymaker");
            TouchInput.Release(TouchButton.Punch);

            TouchInput.Press(TouchButton.Kick);
            Assert.IsFalse(Next(moves, fighter).AnyStrike, "a kick waits to see whether it is held");
            TouchInput.Release(TouchButton.Kick);
            Assert.IsTrue(Next(moves, fighter).FrontKick);
            TouchInput.Press(TouchButton.Kick);
            CombatCommand held = Hold(moves, fighter, 20);
            Assert.IsTrue(held.Roundhouse);
            TouchInput.Release(TouchButton.Kick);
            Assert.IsFalse(Next(moves, fighter).AnyStrike, "letting go must not kick again");

            TouchInput.Press(TouchButton.Headbutt);
            Assert.IsTrue(Next(moves, fighter).Headbutt);
            TouchInput.Release(TouchButton.Headbutt);
            TouchInput.Dodge(Vector2.left);
            Assert.IsTrue(Next(moves, fighter).Dodge);
            Assert.Less(TouchInput.Stick.x, -0.9f, "the swipe gives the direction");
        }

        static CombatCommand Next(TouchMoves moves, FighterCombat fighter)
        {
            var command = new CombatCommand();
            moves.Apply(ref command, fighter, 1f / 60f);
            return command;
        }

        /// <summary>Every move that came up while the finger stayed down.</summary>
        static CombatCommand Hold(TouchMoves moves, FighterCombat fighter, int steps)
        {
            var all = new CombatCommand();
            for (int i = 0; i < steps; i++)
            {
                CombatCommand next = Next(moves, fighter);
                all.Overhand |= next.Overhand;
                all.FrontKick |= next.FrontKick;
                all.Roundhouse |= next.Roundhouse;
            }
            return all;
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator OneButtonGrabsLiftsAndThrows()
        {
            LayFloor();
            FighterCombat player = FighterSpawner.Spawn(CharacterId.ChefSlam, Vector3.zero, Vector3.forward);
            FighterCombat victim = FighterSpawner.Spawn(CharacterId.DiscoDan, new Vector3(0f, 0f, 0.75f), Vector3.back);
            PlayerInputDriver driver = PlayerInputDriver.Create(player);
            bool thrown = false;
            void Seen(ThrowInfo info) => thrown |= info.Thrower == player && info.Target == victim;
            CombatEvents.OnThrow += Seen;
            try
            {
                yield return Seconds(1f);
                yield return Tap();
                yield return Until(() => driver.TouchStage == GrabStage.Lift, 3f);
                Assert.AreEqual(victim, player.Grabs.HeldFighter, "a tap did not grab");
                yield return Seconds(0.3f);
                Assert.IsTrue(player.Grabs.IsGrabbing, "the hands have to stay closed without a finger");
                yield return Tap();
                yield return Until(() => player.Grabs.LiftAmount > 0.6f, 3f);
                Assert.AreEqual(GrabStage.Throw, driver.TouchStage, "the victim is not in the air");
                yield return Tap();
                yield return Until(() => thrown, 3f);
                Assert.IsTrue(thrown, "the third tap did not throw");
                yield return Seconds(0.2f);
                Assert.AreEqual(GrabStage.Grab, driver.TouchStage);
            }
            finally
            {
                CombatEvents.OnThrow -= Seen;
            }
        }

        static IEnumerator Tap()
        {
            TouchInput.Press(TouchButton.Grab);
            yield return Seconds(0.1f);
            TouchInput.Release(TouchButton.Grab);
            yield return PhysicsStep;
        }

        static IEnumerator Until(System.Func<bool> done, float seconds)
        {
            for (float waited = 0f; !done() && waited < seconds; waited += Time.fixedDeltaTime) yield return PhysicsStep;
        }

        [UnityTest]
        public IEnumerator ThumbsFindTheirButtons([Values(false, true)] bool leftHanded)
        {
            bool before = GameSettings.LeftHanded;
            GameSettings.LeftHanded = leftHanded;
            var host = new GameObject("Pad Test");
            try
            {
                SafeArea.Pretend = new Rect(0.07f, 0.05f, 0.86f, 0.95f); // notch and home bar
                TouchPad pad = TouchPad.Create(host.transform);
                yield return null;
                yield return null;
                var area = (RectTransform)pad.transform;
                string[] names = { "PUNCH", "KICK", "GRAB", "HEADBUTT", "JUMP" };
                for (int i = 0; i < names.Length; i++)
                {
                    var key = (RectTransform)area.Find(names[i]);
                    Vector2 point = RectTransformUtility.WorldToScreenPoint(null, key.position);
                    Assert.Greater(point.x / Screen.width, 0.07f, names[i] + " is under the notch");
                    Assert.Less(point.x / Screen.width, 0.93f, names[i] + " is under the notch");
                    PointerEventData finger = Finger(10 + i, point);
                    pad.OnPointerDown(finger);
                    Assert.IsTrue(TouchInput.IsHeld((TouchButton)i), names[i] + " does not react");
                    for (int other = 0; other < names.Length; other++)
                        if (other != i) Assert.IsFalse(TouchInput.IsHeld((TouchButton)other), names[i] + " also presses " + names[other]);
                    pad.OnPointerUp(finger);
                    Assert.IsFalse(TouchInput.IsHeld((TouchButton)i));
                }

                // Two thumbs at once: run and punch.
                float side = leftHanded ? 0.8f : 0.2f;
                PointerEventData left = Finger(1, new Vector2(Screen.width * side, Screen.height * 0.4f));
                pad.OnPointerDown(left);
                left.position += Vector2.up * Screen.height * 0.3f;
                pad.OnDrag(left);
                PointerEventData right = Finger(2, RectTransformUtility.WorldToScreenPoint(null, area.Find("PUNCH").position));
                pad.OnPointerDown(right);
                Assert.Greater(TouchInput.Stick.y, 0.9f);
                Assert.IsTrue(TouchInput.Sprint);
                Assert.IsTrue(TouchInput.IsHeld(TouchButton.Punch));
                pad.OnPointerUp(left);
                Assert.AreEqual(Vector2.zero, TouchInput.Stick);
                Assert.IsTrue(TouchInput.IsHeld(TouchButton.Punch), "lifting one thumb must not lift the other");
                pad.Show(false);
                Assert.IsFalse(TouchInput.IsHeld(TouchButton.Punch), "a hidden pad must let go");
            }
            finally
            {
                GameSettings.LeftHanded = before;
                Object.Destroy(host);
            }
        }

        static PointerEventData Finger(int id, Vector2 position) => new PointerEventData(EventSystem.current) { pointerId = id, position = position };
    }
}
