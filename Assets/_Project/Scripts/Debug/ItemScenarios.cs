using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Brawler
{
    public enum ItemTest { PickUp, Carry, Swing, KickWhileHolding, Throw, BreakAndDrop, Quirks, Spawner, Taunt, Brawl }

    /// <summary>
    /// Scripted checks of the items, in the style of CombatScenario and with its limits. Every test runs through all
    /// twelve items. Expects flat floor on the Ground layer within about 40 m of the origin. Call Tick once after every
    /// physics step and Dispose at the end.
    /// </summary>
    public class ItemScenario : IDisposable
    {
        const int Attempts = 10, NeededHits = 9;
        const float SettleSeconds = 0.4f;
        const float ThrowDistance = 3f;
        const float MaxItemSpeed = 22.5f;

        class Side
        {
            public string Name;
            public FighterCombat Fighter;
            public CombatCommand Command; // presses are cleared after every step, held buttons stay
            public readonly Vector3[] LastPositions = new Vector3[Bones.Count];
            public readonly float[] BelowFloor = new float[Bones.Count];
            public float DownTime, NextDecision, HoldUntil;
            public int Plan;
            public Vector3 Wander;
        }

        readonly List<Side> sides = new List<Side>();
        readonly List<GrabbableItem> items = new List<GrabbableItem>();
        readonly Stack<IEnumerator> script = new Stack<IEnumerator>();
        readonly HashSet<string> reported = new HashSet<string>();
        readonly List<ItemHit> hits = new List<ItemHit>();
        readonly Dictionary<string, int> cues = new Dictionary<string, int>();
        readonly List<ItemId> broken = new List<ItemId>();
        readonly Vector3 origin;
        readonly System.Random random;
        readonly MuscleProfileLibrarySO muscles = MuscleProfileLibrarySO.CreateDefault();
        readonly StrikeLibrarySO strikes = StrikeLibrarySO.CreateDefault();
        readonly ItemTest test;
        readonly ItemId? only;
        int strikeHits, taunts;
        float time, stepTime;
        string stage = "";
        bool disposed;

        public CombatReport Report { get; } = new CombatReport();
        public bool Finished { get; private set; }

        /// <param name="only">Null = all twelve items.</param>
        public ItemScenario(ItemTest test, Vector3 origin = default, int seed = 1, ItemId? only = null)
        {
            this.test = test;
            this.origin = origin;
            this.only = only;
            random = new System.Random(seed);
            GameEvents.OnItemHit += OnItemHit;
            GameEvents.OnItemBroken += OnBroken;
            GameEvents.OnArenaCue += OnCue;
            GameEvents.OnTaunt += OnTaunt;
            CombatEvents.OnStrikeHit += OnStrikeHit;
            CombatEvents.OnKO += OnKO;
            CombatEvents.OnGrab += OnGrab;
            script.Push(Script());
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            GameEvents.OnItemHit -= OnItemHit;
            GameEvents.OnItemBroken -= OnBroken;
            GameEvents.OnArenaCue -= OnCue;
            GameEvents.OnTaunt -= OnTaunt;
            CombatEvents.OnStrikeHit -= OnStrikeHit;
            CombatEvents.OnKO -= OnKO;
            CombatEvents.OnGrab -= OnGrab;
            RemoveAll();
        }

        IEnumerator Script()
        {
            switch (test)
            {
                case ItemTest.PickUp: return Each(PickUp);
                case ItemTest.Carry: return Each(CarryAround);
                case ItemTest.Swing: return Each(SwingAt);
                case ItemTest.KickWhileHolding: return Each(Kick);
                case ItemTest.Throw: return Each(ThrowAt);
                case ItemTest.BreakAndDrop: return Each(BreakAndDrop);
                case ItemTest.Quirks: return Quirks();
                case ItemTest.Spawner: return Spawner();
                case ItemTest.Taunt: return Taunt();
                default: return Brawl();
            }
        }

        IEnumerator Each(Func<ItemId, IEnumerator> check)
        {
            foreach (ItemId item in Enum.GetValues(typeof(ItemId)))
                if (only == null || only == item) yield return check(item);
        }

        // ------------------------------------------------------------------ one step

        public void Tick(float dt)
        {
            if (Finished) return;
            time += dt;
            stepTime = dt;
            Report.Steps++;
            foreach (Side side in sides)
                if (!Check(side, dt)) { Finish(); return; }
            CheckItems();
            while (script.Count > 0)
            {
                if (!script.Peek().MoveNext()) script.Pop();
                else if (script.Peek().Current is IEnumerator inner) script.Push(inner);
                else break;
            }
            if (script.Count == 0) { Finish(); return; }
            foreach (Side side in sides)
            {
                if (side.Fighter == null) continue;
                side.Fighter.SetCommand(side.Command);
                CombatCommand c = side.Command;
                c.Jump = c.Jab = c.Cross = c.Overhand = c.FrontKick = c.Roundhouse = c.Headbutt = c.Dodge = c.Taunt = false;
                side.Command = c;
            }
        }

        void Finish()
        {
            Finished = true;
            Report.Passed = Report.Failures.Count == 0;
        }

        bool Check(Side side, float dt)
        {
            if (side.Fighter == null) return true;
            RagdollRig rig = side.Fighter.Rig;
            for (int i = 0; i < Bones.Count; i++)
            {
                Rigidbody body = rig.Bodies[i];
                var bone = (BoneId)i;
                Vector3 p = body.position, v = body.linearVelocity, w = body.angularVelocity;
                if (!IsFinite(p) || !IsFinite(v) || !IsFinite(w))
                {
                    Fail("nan", $"{side.Name} {bone} has an invalid position or speed");
                    return false;
                }
                float speed = v.magnitude;
                bool torso = bone <= BoneId.Head;
                if (torso) Report.PeakTorsoSpeed = Mathf.Max(Report.PeakTorsoSpeed, speed);
                else Report.PeakLimbSpeed = Mathf.Max(Report.PeakLimbSpeed, speed);
                if (speed > (torso ? CombatScenario.MaxTorsoSpeed : CombatScenario.MaxLimbSpeed)) Fail("speed" + bone, $"{side.Name} {bone} flies at {speed:F1} m/s");
                float moved = (p - side.LastPositions[i]).magnitude;
                if (moved > 20f * dt + 0.1f) Fail("teleport", $"{side.Name} {bone} jumped {moved:F2} m in one step");
                side.LastPositions[i] = p;

                float height = body.worldCenterOfMass.y - origin.y;
                side.BelowFloor[i] = height < 0f ? side.BelowFloor[i] + dt : 0f;
                if (height < -CombatScenario.MaxFloorDip || side.BelowFloor[i] > 0.1f) Fail("floor", $"{side.Name} {bone} sank {-height:F2} m below the floor");
                if (height > CombatScenario.MaxHeight) Fail("launch", $"{side.Name} {bone} was thrown {height:F1} m up");
                float gap = rig.JointGap(bone);
                if (gap > Report.PeakJointSeparation)
                {
                    Report.PeakJointSeparation = gap;
                    Report.PeakSeparationAt = $"{side.Name} {bone} at {time:F2} s, {stage}";
                }
                if (gap > CombatScenario.MaxJointSeparation) Fail("gap" + bone, $"{side.Name} {bone} is pulled {gap * 100f:F1} cm out of its joint");
            }
            side.DownTime = IsDown(side) ? side.DownTime + dt : 0f;
            Report.LongestDown = Mathf.Max(Report.LongestDown, side.DownTime);
            if (side.DownTime > CombatScenario.MaxDownSeconds) Fail("stuck", $"{side.Name} has been down for {CombatScenario.MaxDownSeconds:F0} s");
            return true;
        }

        void CheckItems()
        {
            foreach (GrabbableItem item in items)
            {
                if (item == null || item.IsBroken || item.Wearer != null) continue;
                Vector3 p = item.Body.position, v = item.Body.linearVelocity;
                if (!IsFinite(p) || !IsFinite(v)) Fail("itemnan" + item.Item, $"{item.Item} has an invalid position or speed");
                if (v.magnitude > MaxItemSpeed) Fail("itemspeed" + item.Item, $"{item.Item} flies at {v.magnitude:F1} m/s");
                if (item.Body.worldCenterOfMass.y - origin.y < -0.05f) Fail("itemfloor" + item.Item, $"{item.Item} sank through the floor");
            }
        }

        void Fail(string key, string message)
        {
            if (reported.Add(key + stage)) Report.Failures.Add($"{time:F2} s, {(stage.Length > 0 ? stage : test.ToString())}: {message}");
        }

        void Note(string line) => Report.Numbers.Add(line);

        static bool IsFinite(Vector3 v) => !float.IsNaN(v.x + v.y + v.z) && !float.IsInfinity(v.x + v.y + v.z);

        // ------------------------------------------------------------------ events

        void OnItemHit(ItemHit hit)
        {
            hits.Add(hit);
            if (hit.Target == null) return;
            Report.Hits++;
            if (hit.Target == hit.Attacker) Fail("self", $"{hit.Item} hit its own user");
        }

        void OnBroken(ItemId item, Vector3 point) => broken.Add(item);
        void OnCue(string cue, Vector3 point, float strength) => cues[cue] = (cues.TryGetValue(cue, out int count) ? count : 0) + 1;
        void OnTaunt(FighterCombat fighter) => taunts++;
        void OnStrikeHit(HitInfo hit) => strikeHits++;
        void OnKO(FighterCombat fighter, float seconds) => Report.Knockouts++;
        void OnGrab(FighterCombat fighter, Rigidbody body) => Report.Grabs++;

        void ClearLog()
        {
            hits.Clear();
            cues.Clear();
            broken.Clear();
            strikeHits = taunts = 0;
        }

        int HitsOn(Side target, bool thrown)
        {
            int count = 0;
            foreach (ItemHit hit in hits)
                if (hit.Target == target.Fighter && hit.Thrown == thrown) count++;
            return count;
        }

        // ------------------------------------------------------------------ set

        Side Add(string name, Vector3 position, float yaw)
        {
            GameObject root = RagdollRigFactory.Build(origin + position, Quaternion.Euler(0f, yaw, 0f), muscles, false);
            root.name = "Fighter " + name;
            var side = new Side { Name = name, Fighter = FighterCombat.Attach(root, strikes) };
            for (int i = 0; i < Bones.Count; i++) side.LastPositions[i] = side.Fighter.Rig.Bodies[i].position;
            sides.Add(side);
            return side;
        }

        GrabbableItem Put(ItemId item, Vector3 position, float yaw = 0f)
        {
            GrabbableItem made = ItemFactory.Spawn(item, origin + position, Quaternion.Euler(0f, yaw, 0f), false);
            items.Add(made);
            return made;
        }

        void RemoveAll()
        {
            foreach (Side side in sides)
            {
                if (side.Fighter == null) continue;
                side.Fighter.gameObject.SetActive(false);
                Object.Destroy(side.Fighter.gameObject);
            }
            sides.Clear();
            foreach (GrabbableItem item in items)
                if (item != null) Object.Destroy(item.gameObject);
            items.Clear();
        }

        static bool IsDown(Side side) =>
            side.Fighter.Controller.State == RagdollState.KO || side.Fighter.Controller.State == RagdollState.GettingUp;

        static int ExtraJoints(Side side) => side.Fighter.GetComponentsInChildren<Joint>(true).Length - (Bones.Count - 1);

        IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds; t += stepTime) yield return null;
        }

        IEnumerator WaitUntil(Func<bool> condition, float timeout)
        {
            for (float t = 0f; t < timeout && !condition(); t += stepTime) yield return null;
        }

        static bool Holds(Side side, GrabbableItem item, bool left, bool right)
        {
            GrabController grabs = side.Fighter.Grabs;
            if (item == null || grabs.HeldItem != item || item.Holder != side.Fighter) return false;
            return left && right ? grabs.HoldsItemWithBothHands : true;
        }

        /// <summary>Lays the item in front of the fighter and holds the buttons until it is in the hands.</summary>
        IEnumerator Take(Side side, GrabbableItem item, bool left, bool right, float timeout = 2f)
        {
            side.Command.GrabLeft = left;
            side.Command.GrabRight = right;
            yield return WaitUntil(() => Holds(side, item, left, right), timeout);
        }

        // ------------------------------------------------------------------ holding

        IEnumerator PickUp(ItemId id)
        {
            int taken = 0;
            float slowest = 0f;
            for (int i = 0; i < 9; i++)
            {
                bool left = i % 3 != 1, right = i % 3 != 0; // left, right, both
                stage = $"{id} {(left && right ? "both" : left ? "left" : "right")} {i / 3 + 1}";
                RemoveAll();
                ClearLog();
                float angle = (i / 3 - 1) * 30f;
                Side a = Add("A", Vector3.zero, 0f);
                GrabbableItem item = Put(id, Quaternion.Euler(0f, angle, 0f) * Vector3.forward * (0.5f + 0.12f * (i / 3)) + Vector3.up * 0.55f, i * 47f);
                item.Body.rotation = Quaternion.Euler(i % 2 * 80f, i * 47f, 0f); // standing and lying
                yield return Wait(0.9f);
                float start = time;
                yield return Take(a, item, left, right);
                if (!Holds(a, item, left, right))
                {
                    Fail("take", $"not in the hands after 2 s (held {a.Fighter.Grabs.HeldItem != null}, item at {item.Body.position - origin})");
                    continue;
                }
                taken++;
                slowest = Mathf.Max(slowest, time - start);
                if (item.IsAvailable) Fail("available", "a held item says it is available");
                if (ExtraJoints(a) != (left && right ? 2 : 1)) Fail("joints", $"{ExtraJoints(a)} joints for the grip");
                yield return Wait(0.6f);
                if (!Holds(a, item, left, right)) { Fail("lost", "slipped out of the hands while standing still"); continue; }
                float height = item.Body.worldCenterOfMass.y - origin.y;
                if (height < 0.4f || height > 1.7f) Fail("pose", $"carried at a height of {height:F2} m");
                if (a.Fighter.Controller.UprightAngle > 25f) Fail("lean", $"leans {a.Fighter.Controller.UprightAngle:F0} deg while holding");

                a.Command.GrabLeft = a.Command.GrabRight = false;
                yield return Wait(0.1f);
                if (a.Fighter.Grabs.IsGrabbing || item.Holder != null) Fail("release", "still held 0.1 s after letting go");
                if (ExtraJoints(a) != 0) Fail("leftover", $"{ExtraJoints(a)} joints left after letting go");
                if (item.LastHolder != a.Fighter) Fail("credit", "the last holder is not remembered");
                yield return Wait(1f);
                if (!item.IsAvailable) Fail("free", "a dropped item is not available after 1 s");
                if (IsDown(a)) Fail("fell", "fell over after dropping the item");
            }
            stage = id.ToString();
            Note($"{id}: taken {taken}/9, slowest {slowest:F2} s");
        }

        IEnumerator CarryAround(ItemId id)
        {
            foreach (bool both in new[] { false, true })
            {
                stage = $"{id} carried {(both ? "with both hands" : "with one hand")}";
                RemoveAll();
                Side a = Add("A", Vector3.zero, 0f);
                GrabbableItem item = Put(id, new Vector3(0f, 0.6f, 0.5f));
                yield return Wait(0.6f);
                yield return Take(a, item, both, true);
                if (!Holds(a, item, both, true)) { Fail("take", "could not pick it up"); continue; }
                float worstLean = 0f, worstOffset = 0f, covered = 0f, highest = 0f;
                for (int leg = 0; leg < 4; leg++)
                {
                    Vector3 way = Quaternion.Euler(0f, leg * 110f, 0f) * Vector3.forward;
                    Vector3 from = a.Fighter.Rig.CenterOfMass;
                    a.Command.Move = way;
                    a.Command.Sprint = leg == 3;
                    a.Command.Jump = leg == 2;
                    for (float t = 0f; t < 1.2f; t += stepTime)
                    {
                        worstLean = Mathf.Max(worstLean, a.Fighter.Controller.UprightAngle);
                        worstOffset = Mathf.Max(worstOffset, (item.Body.worldCenterOfMass - a.Fighter.Rig.Body(BoneId.Chest).position).magnitude);
                        highest = Mathf.Max(highest, a.Fighter.Rig.Body(BoneId.Hips).position.y - origin.y);
                        yield return null;
                    }
                    covered += Vector3.Dot(a.Fighter.Rig.CenterOfMass - from, way);
                }
                a.Command.Move = Vector3.zero;
                a.Command.Sprint = false;
                yield return Wait(0.8f);
                if (!Holds(a, item, both, true)) Fail("lost", "lost it while walking");
                if (IsDown(a) || a.Fighter.Controller.UprightAngle > 25f) Fail("fell", "not standing after the walk");
                if (worstLean > 50f) Fail("lean", $"leaned {worstLean:F0} deg while walking");
                if (worstOffset > 0.95f) Fail("drag", $"the item trailed {worstOffset:F2} m from the chest");
                if (covered < 5f) Fail("slow", $"walked only {covered:F1} m in 4.8 s");
                if (highest > 1.7f) Fail("fly", $"hips rose to {highest:F1} m");
                Note($"{stage}: {covered:F1} m, lean {worstLean:F0} deg, item within {worstOffset:F2} m");
            }
        }

        // ------------------------------------------------------------------ hitting

        IEnumerator SwingAt(ItemId id)
        {
            ItemDataSO data = ItemDataSO.Get(id);
            int landed = 0, fell = 0;
            string missed = "";
            float quickMin = 999f, quickMax = 0f, heavyMin = 999f, heavyMax = 0f, push = 0f;
            for (int i = 0; i < Attempts; i++)
            {
                bool heavy = i % 2 == 1, both = i % 4 < 2;
                float distance = Mathf.Lerp(0.6f, data.Reach + 0.25f, i * 7 % Attempts / (Attempts - 1f));
                float yaw = Mathf.Lerp(-22f, 22f, i * 3 % Attempts / (Attempts - 1f));
                stage = $"{id} {(heavy ? "overhead" : "quick")} {(both ? "two hands" : "one hand")} {distance:F2} m {yaw:F0} deg";
                RemoveAll();
                Side a = Add("A", Vector3.zero, yaw);
                GrabbableItem item = Put(id, Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, 0.6f, 0.45f));
                yield return Wait(0.4f);
                yield return Take(a, item, both || i % 4 == 3, both || i % 4 == 2);
                if (a.Fighter.Grabs.HeldItem != item) { Fail("take", "could not pick it up"); continue; }
                Vector3 hips = a.Fighter.Rig.Body(BoneId.Hips).position - origin;
                Side b = Add("B", new Vector3(hips.x, 0f, hips.z + distance), 180f);
                yield return Wait(0.5f);
                ClearLog();
                if (heavy) a.Command.Overhand = true;
                else a.Command.Jab = true;
                bool swung = false;
                for (float t = 0f; t < 1.4f; t += stepTime)
                {
                    swung |= a.Fighter.Strikes.IsSwingingItem;
                    yield return null;
                }
                int count = HitsOn(b, false);
                if (!swung) Fail("noswing", "the press did not start a swing");
                if (count > 1) Fail("double", $"one swing hit {count} times");
                if (IsDown(a)) fell++;
                if (count == 0) { missed += $" [{stage}]"; continue; }
                landed++;
                foreach (ItemHit hit in hits)
                {
                    if (hit.Target != b.Fighter || hit.Thrown) continue;
                    if (hit.Attacker != a.Fighter) Fail("credit", "the swing is credited to nobody");
                    if (!(hit.Damage > 0f)) Fail("nodamage", "landed without damage");
                    if (heavy) { heavyMin = Mathf.Min(heavyMin, hit.Damage); heavyMax = Mathf.Max(heavyMax, hit.Damage); }
                    else { quickMin = Mathf.Min(quickMin, hit.Damage); quickMax = Mathf.Max(quickMax, hit.Damage); }
                    push = Mathf.Max(push, hit.Impulse);
                }
            }
            stage = id.ToString();
            Note($"{id}: landed {landed}/{Attempts}, quick {quickMin:F0}-{quickMax:F0}, overhead {heavyMin:F0}-{heavyMax:F0} damage, up to {push:F0} N·s{(missed.Length > 0 ? ", missed" + missed : "")}");
            if (landed < NeededHits) Fail("landed", $"landed {landed} of {Attempts}, needs {NeededHits}");
            if (fell > 0) Fail("fell", $"the swinger fell over {fell} times");
        }

        /// <summary>Feet and head stay weapons while the hands are full.</summary>
        IEnumerator Kick(ItemId id)
        {
            stage = $"{id} kick and headbutt";
            int kicks = 0, butts = 0;
            for (int i = 0; i < 4; i++)
            {
                RemoveAll();
                Side a = Add("A", Vector3.zero, 0f);
                GrabbableItem item = Put(id, new Vector3(0f, 0.6f, 0.45f));
                yield return Wait(0.4f);
                yield return Take(a, item, i % 2 == 0, true);
                Vector3 hips = a.Fighter.Rig.Body(BoneId.Hips).position - origin;
                Add("B", new Vector3(hips.x, 0f, hips.z + (i < 2 ? 0.8f : 0.65f)), 180f);
                yield return Wait(0.5f);
                ClearLog();
                if (i < 2) a.Command.FrontKick = true;
                else a.Command.Headbutt = true;
                yield return Wait(1f);
                if (strikeHits > 0) { if (i < 2) kicks++; else butts++; }
                if (a.Fighter.Grabs.HeldItem != item) Fail("lost", "lost the item by kicking");
            }
            Note($"{id}: kicks {kicks}/2, headbutts {butts}/2");
            if (kicks == 0) Fail("kick", "no kick landed while holding it");
        }

        IEnumerator ThrowAt(ItemId id)
        {
            int landed = 0;
            float min = 999f, max = 0f;
            string missed = "";
            for (int i = 0; i < Attempts; i++)
            {
                bool both = i % 2 == 0;
                float yaw = (i % 5 - 2) * 8f;
                stage = $"{id} thrown {i + 1} {yaw:F0} deg";
                RemoveAll();
                Side a = Add("A", Vector3.zero, yaw);
                GrabbableItem item = Put(id, Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, 0.6f, 0.45f));
                yield return Wait(0.4f);
                yield return Take(a, item, both, true);
                Vector3 hips = a.Fighter.Rig.Body(BoneId.Hips).position - origin;
                Side b = Add("B", new Vector3(hips.x, 0f, hips.z + ThrowDistance), 180f);
                yield return Wait(0.5f);
                ClearLog();
                a.Command.Lift = true;
                yield return null;
                yield return null;
                a.Command.Lift = false;
                yield return Wait(0.3f);
                a.Command.GrabLeft = a.Command.GrabRight = false;
                if (a.Fighter.Grabs.IsGrabbing) Fail("stuck", "still in the hands after the throw");
                if (ExtraJoints(a) != 0) Fail("leftover", $"{ExtraJoints(a)} joints left after the throw");
                yield return Wait(1f);
                if (IsDown(a)) Fail("fell", "the thrower fell over");
                int count = HitsOn(b, true);
                if (count > 1) Fail("double", $"one throw hit {count} times");
                if (count == 0) { missed += $" {i + 1}"; continue; }
                landed++;
                foreach (ItemHit hit in hits)
                {
                    if (hit.Target != b.Fighter) continue;
                    if (hit.Attacker != a.Fighter) Fail("credit", "the throw is credited to nobody");
                    min = Mathf.Min(min, hit.Damage);
                    max = Mathf.Max(max, hit.Damage);
                }
            }
            stage = id.ToString();
            Note($"{id}: thrown, hit {landed}/{Attempts} at {ThrowDistance:F0} m, damage {min:F0}-{max:F0}{(missed.Length > 0 ? ", missed" + missed : "")}");
            if (landed < NeededHits) Fail("landed", $"hit {landed} of {Attempts}, needs {NeededHits}");
        }

        // ------------------------------------------------------------------ the end of an item

        IEnumerator BreakAndDrop(ItemId id)
        {
            stage = $"{id} breaks";
            RemoveAll();
            Side a = Add("A", Vector3.zero, 0f);
            GrabbableItem item = Put(id, new Vector3(0f, 0.6f, 0.45f));
            yield return Wait(0.4f);
            yield return Take(a, item, true, true);
            if (!Holds(a, item, true, true)) Fail("take", "could not pick it up");
            ClearLog();
            int swings = 0, limit = ItemDataSO.Get(id).DurabilityHits;
            Vector3 stand = a.Fighter.Rig.Body(BoneId.Hips).position - origin;
            Side b = null;
            // Fresh victims, because a hit fighter is thrown out of reach.
            while (item != null && !item.IsBroken && swings < limit * 2 + 3)
            {
                if (item.Wearer != null || a.Fighter.Grabs.HeldItem != item)
                {
                    yield return Wait(2.2f);
                    yield return Take(a, item, true, true);
                    if (a.Fighter.Grabs.HeldItem != item) { item.Body.position = a.Fighter.Rig.Body(BoneId.Chest).position + a.Fighter.Controller.Facing * 0.5f; yield return Wait(0.3f); }
                }
                stand = a.Fighter.Rig.Body(BoneId.Hips).position - origin;
                Vector3 ahead = a.Fighter.Controller.Facing * 0.8f;
                b = Add("B" + swings, new Vector3(stand.x + ahead.x, 0f, stand.z + ahead.z), Mathf.Atan2(-ahead.x, -ahead.z) * Mathf.Rad2Deg);
                yield return Wait(0.35f);
                swings++;
                a.Command.Jab = true;
                yield return Wait(0.9f);
                b.Fighter.gameObject.SetActive(false);
                Object.Destroy(b.Fighter.gameObject);
                sides.Remove(b);
                yield return null;
            }
            yield return Wait(0.2f);
            if (item != null || broken.Count != 1) Fail("whole", $"not broken after {swings} swings ({broken.Count} events)");
            if (a.Fighter.Grabs.IsGrabbing || a.Fighter.Grabs.HeldItem != null) Fail("ghost", $"still holds {(a.Fighter.Grabs.HeldBody(true) != null ? a.Fighter.Grabs.HeldBody(true).name : "something")}");
            if (ExtraJoints(a) != 0) Fail("leftover", $"{ExtraJoints(a)} joints left after it broke");
            string life = $"broke after {swings} swings (durability {limit})";

            stage = $"{id} holder knocked out";
            RemoveAll();
            a = Add("A", Vector3.zero, 0f);
            item = Put(id, new Vector3(0f, 0.6f, 0.45f));
            yield return Wait(0.4f);
            yield return Take(a, item, true, true);
            var blow = new HitInfo { Target = a.Fighter, Bone = BoneId.Chest, Point = a.Fighter.Rig.Body(BoneId.Chest).position, Direction = Vector3.back, Speed = 8f, Damage = 1000f, Impulse = 200f };
            a.Fighter.Health.ReceiveHit(ref blow);
            yield return Wait(0.1f);
            if (a.Fighter.Grabs.IsGrabbing || item.Holder != null) Fail("ko", "a knocked out fighter still holds it");
            if (ExtraJoints(a) != 0) Fail("leftover", $"{ExtraJoints(a)} joints left after the knockout");
            a.Command = default;
            yield return Wait(0.5f);

            stage = $"{id} held item destroyed";
            RemoveAll();
            a = Add("A", Vector3.zero, 0f);
            item = Put(id, new Vector3(0f, 0.6f, 0.45f));
            yield return Wait(0.4f);
            yield return Take(a, item, true, true);
            Object.Destroy(item.gameObject);
            yield return Wait(0.2f);
            if (a.Fighter.Grabs.IsGrabbing || ExtraJoints(a) != 0) Fail("ghost", $"still holds on to {(a.Fighter.Grabs.HeldBody(true) != null ? a.Fighter.Grabs.HeldBody(true).name : a.Fighter.Grabs.HeldBody(false) != null ? a.Fighter.Grabs.HeldBody(false).name : "nothing")} ({ExtraJoints(a)} joints)");

            stage = $"{id} holder destroyed";
            RemoveAll();
            a = Add("A", Vector3.zero, 0f);
            item = Put(id, new Vector3(0f, 0.6f, 0.45f));
            yield return Wait(0.4f);
            yield return Take(a, item, true, true);
            Object.Destroy(a.Fighter.gameObject);
            a.Fighter = null;
            sides.Clear();
            yield return Wait(1f);
            if (item == null || item.Holder != null || !item.IsAvailable) Fail("orphan", "not free after its holder vanished");
            Note($"{id}: {life}");
        }

        IEnumerator Quirks()
        {
            stage = "Grabbed holder";
            Side a = Add("A", Vector3.zero, 0f);
            GrabbableItem item = Put(ItemId.WoodPlank, new Vector3(0f, 0.6f, 0.45f));
            yield return Wait(0.4f);
            yield return Take(a, item, true, true);
            Vector3 hips = a.Fighter.Rig.Body(BoneId.Hips).position - origin;
            Side b = Add("B", new Vector3(hips.x, 0f, hips.z - 0.65f), 0f);
            yield return Wait(0.3f);
            b.Command.GrabLeft = b.Command.GrabRight = true;
            yield return WaitUntil(() => b.Fighter.Grabs.HeldFighter == a.Fighter, 2f);
            yield return Wait(0.1f);
            if (b.Fighter.Grabs.HeldFighter != a.Fighter) Fail("grab", "the holder could not be grabbed");
            else if (item.Holder == a.Fighter) Fail("keep", "a grabbed fighter keeps its item");

            stage = "Fighter closer than item";
            RemoveAll();
            a = Add("A", Vector3.zero, 0f);
            b = Add("B", Vector3.forward * 0.6f, 180f);
            Put(ItemId.SteelPipe, new Vector3(0.75f, 0.1f, 0.75f));
            yield return Wait(SettleSeconds);
            a.Command.GrabLeft = a.Command.GrabRight = true;
            yield return WaitUntil(() => a.Fighter.Grabs.IsGrabbing, 2f);
            if (a.Fighter.Grabs.HeldFighter != b.Fighter) Fail("choice", "took the item although the fighter was closer");

            stage = "Bucket puddle";
            RemoveAll();
            ClearLog();
            item = Put(ItemId.SpitBucket, new Vector3(0f, 1f, 0f));
            a = Add("A", new Vector3(0f, 0f, -2.5f), 0f);
            yield return Wait(0.5f);
            item.Break();
            yield return Wait(0.1f);
            if (!cues.ContainsKey("splash")) Fail("splash", "no puddle");
            if (!HazardRegistry.IsDangerous(origin, 0.5f)) Fail("hazard", "bots are not warned of the puddle");
            a.Command.Move = Vector3.forward;
            a.Command.Sprint = true;
            yield return Wait(1.5f);
            a.Command.Move = Vector3.zero;
            if (!cues.ContainsKey("slip")) Fail("slip", "a runner did not slip");
            yield return Wait(5f);
            if (HazardRegistry.IsDangerous(origin, 0.5f)) Fail("dry", "the puddle never dries");

            stage = "Cone hat";
            int hats = 0;
            for (int i = 0; i < 6; i++)
            {
                RemoveAll();
                a = Add("A", Vector3.zero, 0f);
                item = Put(ItemId.TrafficCone, new Vector3(0f, 0.6f, 0.45f));
                yield return Wait(0.4f);
                yield return Take(a, item, i % 2 == 0, true);
                hips = a.Fighter.Rig.Body(BoneId.Hips).position - origin;
                b = Add("B", new Vector3(hips.x, 0f, hips.z + 0.7f + 0.05f * i), 180f);
                yield return Wait(0.4f);
                a.Command.Overhand = true;
                yield return WaitUntil(() => item.Wearer != null, 1f);
                if (item.Wearer == null) continue;
                hats++;
                a.Command = default;
                yield return Wait(1f);
                float top = (item.transform.position - b.Fighter.Rig.Bone(BoneId.Head).position).magnitude;
                if (top > 0.65f) Fail("hat", $"the hat is {top:F2} m from the head");
                yield return Wait(2.5f);
                if (item.Wearer != null || !item.IsAvailable) Fail("hatoff", "the hat never came off");
            }
            Note($"Cone landed on the head {hats}/6");
            if (hats < 2) Fail("nohat", $"only {hats} of 6 overhead bonks put it on the head");

            stage = "Bell";
            RemoveAll();
            ClearLog();
            a = Add("A", Vector3.zero, 0f);
            item = Put(ItemId.RingBell, new Vector3(0f, 0.6f, 0.45f));
            yield return Wait(0.4f);
            yield return Take(a, item, true, true);
            hips = a.Fighter.Rig.Body(BoneId.Hips).position - origin;
            b = Add("B", new Vector3(hips.x, 0f, hips.z + 0.7f), 180f);
            yield return Wait(0.4f);
            a.Command.Jab = true;
            bool staggered = false;
            for (float t = 0f; t < 1f; t += stepTime)
            {
                staggered |= b.Fighter.Controller.State == RagdollState.Staggered || IsDown(b);
                yield return null;
            }
            if (!cues.ContainsKey("bell")) Fail("silent", "the bell did not ring");
            if (!staggered) Fail("stagger", "the bell did not stagger");
        }

        IEnumerator Spawner()
        {
            var arena = new GameObject("Item Arena").AddComponent<ArenaRuntime>();
            var definition = ScriptableObject.CreateInstance<ArenaDefinitionSO>();
            definition.BlastZoneBounds = new Bounds(origin, new Vector3(40f, 30f, 40f));
            definition.ItemSpawnTable = (ItemId[])Enum.GetValues(typeof(ItemId));
            arena.Definition = definition;
            var points = new Vector3[8];
            for (int i = 0; i < points.Length; i++) points[i] = origin + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * 4f;
            arena.ItemSpawnPoints = points;
            ArenaItemSpawner.Attach(arena, false);
            yield return Wait(4f);
            int first = GrabbableItem.All.Count;
            yield return Wait(60f);
            int later = GrabbableItem.All.Count;
            arena.ResetArena();
            yield return Wait(0.2f);
            int after = GrabbableItem.All.Count;
            yield return Wait(4f);
            Note($"Spawner: {first} at the start, {later} after a minute, {after} right after a reset, {GrabbableItem.All.Count} 4 s later");
            if (first != 3) Fail("first", $"{first} items at the start");
            if (later != 5) Fail("cap", $"{later} items after a minute, the cap is 5");
            if (after != 0) Fail("reset", $"{after} items survived the reset");
            if (GrabbableItem.All.Count != 3) Fail("again", "no new items after the reset");
            Object.Destroy(arena.gameObject);
            yield return Wait(0.1f);
            if (GrabbableItem.All.Count != 0) Fail("left", "items outlive their arena");
        }

        IEnumerator Taunt()
        {
            Side a = Add("A", Vector3.zero, 0f);
            yield return Wait(SettleSeconds);
            for (int i = 0; i < 6; i++)
            {
                ClearLog();
                a.Command.Taunt = true;
                yield return Wait(0.6f);
                if (!a.Fighter.Taunts.IsTaunting || taunts != 1) Fail("start", $"no taunt ({taunts} events)");
                yield return Wait(0.8f);
                if (a.Fighter.Taunts.IsTaunting) Fail("end", "a taunt lasts longer than 1.2 s");
                if (IsDown(a) || a.Fighter.Controller.UprightAngle > 30f) Fail("fell", "fell over from taunting");
            }
            a.Command.Taunt = true;
            yield return Wait(0.3f);
            a.Command.Jab = true;
            yield return Wait(0.1f);
            if (a.Fighter.Taunts.IsTaunting) Fail("action", "a punch does not end the taunt");
            yield return Wait(1f);
            a.Command.Taunt = true;
            yield return Wait(0.3f);
            a.Fighter.Health.ApplyDamage(5f, BoneId.Chest, Vector3.back * 20f);
            yield return Wait(0.1f);
            if (a.Fighter.Taunts.IsTaunting) Fail("hit", "a hit does not end the taunt");
        }

        // ------------------------------------------------------------------ brawl

        /// <summary>Four fighters and eight items for a minute of random fighting. The checks of every step do most of the work.</summary>
        IEnumerator Brawl()
        {
            for (int i = 0; i < 4; i++) Add(((char)('A' + i)).ToString(), Quaternion.Euler(0f, i * 90f, 0f) * Vector3.forward * 2f, i * 90f + 180f);
            int swings = 0, thrown = 0, taken = 0, brokenCount = 0;
            for (float t = 0f; t < 60f; t += stepTime)
            {
                items.RemoveAll(item => item == null);
                if (items.Count < 8)
                {
                    var id = (ItemId)random.Next(0, 12);
                    Put(id, new Vector3(Roll() * 6f - 3f, 1.8f, Roll() * 6f - 3f), Roll() * 360f);
                }
                hits.Clear();
                broken.Clear();
                foreach (Side side in sides) Improvise(side, ref taken);
                yield return null;
                foreach (ItemHit hit in hits)
                    if (hit.Target != null) { if (hit.Thrown) thrown++; else swings++; }
                brokenCount += broken.Count;
            }
            foreach (Side side in sides) side.Command = default;
            yield return Wait(0.3f);
            foreach (Side side in sides)
                if (ExtraJoints(side) != 0) Fail("leftover", $"{ExtraJoints(side)} joints left on {side.Name}");
            Note($"Brawl: {taken} steps with an item in hand, {swings} swings and {thrown} throws landed, {brokenCount} items broken, {Report.Knockouts} knockouts");
            if (swings < 10 || thrown < 5) Fail("quiet", $"only {swings} swings and {thrown} throws landed");
        }

        void Improvise(Side me, ref int taken)
        {
            Side other = null;
            float gap = float.MaxValue;
            Vector3 at = me.Fighter.Rig.Body(BoneId.Hips).position;
            foreach (Side side in sides)
            {
                if (side == me || side.Fighter.Health.IsKO) continue;
                float d = Flat(side.Fighter.Rig.Body(BoneId.Hips).position - at).magnitude;
                if (d < gap) { gap = d; other = side; }
            }
            CombatCommand c = me.Command;
            GrabbableItem held = me.Fighter.Grabs.HeldItem;
            c.Lift = false;
            if (held != null)
            {
                taken++;
                c.Move = other == null ? Vector3.zero : Flat(other.Fighter.Rig.Body(BoneId.Hips).position - at).normalized;
                if (time < me.NextDecision) { me.Command = c; return; }
                me.NextDecision = time + 0.3f + 0.5f * Roll();
                float roll = Roll();
                if (gap < 1.3f && roll < 0.45f) c.Jab = true;
                else if (gap < 1.3f && roll < 0.65f) c.Overhand = true;
                else if (roll < 0.75f && gap < 5f) c.Lift = true;
                else if (roll < 0.8f) c.FrontKick = true;
                else if (roll < 0.83f) c.GrabLeft = c.GrabRight = false;
                else if (roll < 0.88f) c.Jump = true;
                me.Command = c;
                return;
            }

            GrabbableItem near = null;
            float best = float.MaxValue;
            foreach (GrabbableItem item in items)
            {
                if (item == null || !item.IsAvailable) continue;
                float d = Flat(item.GrabPoint - at).magnitude;
                if (d < best) { best = d; near = item; }
            }
            bool reach = near != null && best < 0.9f;
            c.GrabLeft = reach && me.Name != "B";
            c.GrabRight = reach && me.Name != "C";
            c.Move = near == null || best < 0.35f ? Vector3.zero : Flat(near.GrabPoint - at).normalized;
            if (time >= me.NextDecision)
            {
                me.NextDecision = time + 0.3f + 0.5f * Roll();
                if (gap < 1f && Roll() < 0.4f)
                {
                    int plan = random.Next(0, 4);
                    if (plan == 0) c.Jab = true;
                    else if (plan == 1) c.Overhand = true;
                    else if (plan == 2) c.FrontKick = true;
                    else c.Roundhouse = true;
                }
            }
            me.Command = c;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        float Roll() => (float)random.NextDouble();
    }
}
