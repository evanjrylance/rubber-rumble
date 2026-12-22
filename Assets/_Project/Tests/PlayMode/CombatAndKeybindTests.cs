using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Brawler.Tests
{
    /// <summary>Breaking out of a grab, hit-stop and the key bindings.</summary>
    public class CombatAndKeybindTests : ScenarioTest
    {
        [UnityTest, Timeout(300000)]
        public IEnumerator MashingBreaksAGrabSooner()
        {
            LayFloor();
            float calm = 0f, quick = 0f;
            yield return HeldFor(false, t => calm = t);
            yield return HeldFor(true, t => quick = t);
            Debug.Log($"Held for {calm:F1} s without and {quick:F1} s with mashing");
            Assert.Greater(quick, 0.4f, "a grab has to last a moment");
            Assert.Less(quick, 3f, "mashing does not free the victim");
            Assert.Less(quick, calm * 0.6f, "mashing hardly helps");
        }

        static IEnumerator HeldFor(bool mashing, System.Action<float> done)
        {
            FighterCombat holder = FighterSpawner.Spawn(CharacterId.ChefSlam, Vector3.zero, Vector3.forward);
            FighterCombat victim = FighterSpawner.Spawn(CharacterId.DiscoDan, new Vector3(0f, 0f, 0.75f), Vector3.back);
            yield return Seconds(1f);
            var grab = new CombatCommand { GrabLeft = true, GrabRight = true };
            float waited = 0f, held = 0f;
            for (; holder.Grabs.HeldFighter == null && waited < 4f; waited += Time.fixedDeltaTime)
            {
                holder.SetCommand(grab);
                yield return PhysicsStep;
            }
            bool caught = holder.Grabs.HeldFighter == victim;
            for (int step = 0; holder.Grabs.HeldFighter == victim && held < 30f; step++)
            {
                holder.SetCommand(grab);
                victim.SetCommand(new CombatCommand { Jump = mashing && step % 9 == 0 }); // 6 to 7 presses per second
                yield return PhysicsStep;
                held += Time.fixedDeltaTime;
            }
            Object.Destroy(holder.gameObject);
            Object.Destroy(victim.gameObject);
            yield return null;
            Assert.IsTrue(caught, "the grab did not catch the victim");
            done(held);
        }

        [UnityTest]
        public IEnumerator OnlyHeavyHitsStopTheGame()
        {
            Time.timeScale = 1f;
            HitstopService.Enabled = true;
            yield return null;
            HitstopService.ForDamage(4f);
            Assert.IsFalse(HitstopService.IsActive, "a light hit stopped the game");
            HitstopService.ForDamage(25f);
            Assert.IsTrue(HitstopService.IsActive, "a heavy hit did not stop the game");
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.IsFalse(HitstopService.IsActive);
            Assert.AreEqual(1f, Time.timeScale, 0.001f);
        }

        [Test]
        public void KeybindsChangeSwapAndSurvive()
        {
            KeybindPreset preset = KeybindManager.Preset;
            var before = new List<string>();
            foreach (Keybind bind in KeybindManager.All) before.Add(bind.Path(0));
            try
            {
                KeybindManager.ApplyPreset(KeybindPreset.Laptop);
                Assert.AreEqual(KeybindPreset.Laptop, KeybindManager.Preset);
                Assert.IsTrue(KeybindManager.IsUnchanged);
                KeybindManager.ApplyPreset(KeybindPreset.Desktop);
                Keybind jump = null;
                foreach (Keybind bind in KeybindManager.All) if (bind.Action == "Jump") jump = bind;
                Assert.IsNotNull(jump);
                KeybindManager.Set(jump, 0, "<Keyboard>/p");
                Assert.AreEqual("<Keyboard>/p", jump.Path(0));
                Assert.IsFalse(KeybindManager.IsUnchanged);
                foreach (Keybind bind in KeybindManager.All) Assert.AreNotEqual("?", KeybindManager.DisplayName(bind.Action), bind.Action);
            }
            finally
            {
                KeybindManager.ApplyPreset(preset);
                for (int i = 0; i < before.Count; i++)
                    if (KeybindManager.All[i].Path(0) != before[i]) KeybindManager.Set(KeybindManager.All[i], 0, before[i]);
            }
        }

        [Test]
        public void EveryRecordingIsThere()
        {
            foreach (string track in MusicComposer.Tracks) Assert.IsNotNull(SoundFiles.Song(track, out _), "no music for " + track);
            foreach (Sfx sound in new[] { Sfx.PunchLight, Sfx.PunchHeavy, Sfx.Bonk, Sfx.KOWhistle, Sfx.Cheer, Sfx.Boom, Sfx.CrowdLoop })
            {
                List<AudioClip> raw = SoundFiles.Recordings(sound);
                Assert.IsNotEmpty(raw, sound + " has no recording");
                foreach (AudioClip clip in raw) Assert.IsNotNull(SoundFiles.Prepare(sound, clip), clip.name + " cannot be read");
            }
        }
    }
}
