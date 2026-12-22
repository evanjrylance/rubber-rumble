using System.Collections.Generic;
using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// A weapon that lies around, is grabbed by its handles, swung, thrown and broken. GrabController moves it while it
    /// is held; this class owns everything else: who it belongs to, its flight, its hits and its end.
    /// </summary>
    [DisallowMultipleComponent]
    public class GrabbableItem : MonoBehaviour
    {
        const float MemorySeconds = 5f;    // the last holder still gets the credit
        const float RestSpeed = 2f;        // slower than this counts as lying around
        const float CatchSpeed = 5f;       // hands cannot take anything faster
        const float FlightEndSpeed = 3f;   // a slower item hurts nobody
        const float MaxFlight = 4f;        // s
        const float PassSeconds = 0.35f;   // passes through whoever let go of it for at least this long
        const float KnockSpeed = 3f;       // sudden change of speed that counts as a knock against scenery
        const float HatSeconds = 2f;
        const float MaxImpulse = 560f;     // N·s, after the bonus for battered fighters
        const float SquashSeconds = 0.18f;
        const float WorldBottom = -40f;

        static readonly List<GrabbableItem> Everything = new List<GrabbableItem>();
        static readonly Dictionary<Mesh, Mesh> Shells = new Dictionary<Mesh, Mesh>();
        static Material shellMaterial;
        static GrabbableItem highlighted;

        Collider[] colliders;
        FighterCombat lastHolder;
        float sinceHeld = 1000f;
        FighterCombat passing; // no collisions with this fighter for now
        float passTime;
        bool passBall;

        bool flying;
        float flightTime;
        Vector3 lastVelocity;
        float knockQuiet;      // no knocks for this long, because something else changes the speed
        bool full = true;      // spit bucket: still has water; trash can: still has its lid

        FighterCombat wearer;  // traffic cone on a head
        float hatLeft;

        Transform model, lid;
        Renderer shell;
        float squashLeft;
        FighterCombat puller;  // the item hops toward this fighter's hand
        float pullLeft;

        /// <summary>Every live item.</summary>
        public static IReadOnlyList<GrabbableItem> All => Everything;

        public ItemId Item { get; internal set; }
        public ItemDataSO Data { get; private set; }
        public Rigidbody Body { get; internal set; }
        internal ItemHitbox Hitbox { get; private set; }
        /// <summary>Who holds it right now, or null.</summary>
        public FighterCombat Holder { get; internal set; }
        /// <summary>The holder, or whoever held it in the last five seconds. Null when nobody can be credited.</summary>
        public FighterCombat LastHolder => Holder != null ? Holder : sinceHeld < MemorySeconds && lastHolder != null ? lastHolder : null;
        /// <summary>World position to walk to and reach for.</summary>
        public Vector3 GrabPoint => Body != null ? Body.worldCenterOfMass : transform.position;
        /// <summary>Nobody holds it, it is not broken and it is nearly at rest, or just hopping into a hand.</summary>
        public bool IsAvailable => Holder == null && !IsBroken && wearer == null && Body != null
            && (pullLeft > 0f || Body.linearVelocity.sqrMagnitude < RestSpeed * RestSpeed);
        /// <summary>Hits left before it breaks.</summary>
        public int Durability { get; private set; } = 1;
        public bool IsBroken { get; private set; }
        /// <summary>Thrown and still dangerous.</summary>
        public bool IsFlying => flying;
        /// <summary>The fighter that wears this traffic cone as a hat, or null.</summary>
        public FighterCombat Wearer => wearer;

        // ------------------------------------------------------------------ life

        /// <summary>Called once by ItemFactory, after the colliders were added.</summary>
        internal void Setup(ItemDataSO data, Rigidbody body, Transform look, Transform lidLook)
        {
            Data = data;
            Item = data.Item;
            Body = body;
            Durability = data.DurabilityHits;
            colliders = GetComponents<Collider>();
            Hitbox = new ItemHitbox(body, data.Solids);
            model = look;
            lid = lidLook;
        }

        void OnEnable() => Everything.Add(this);

        void OnDisable()
        {
            Everything.Remove(this);
            if (highlighted == this) SetHighlight(null);
            if (Holder != null) Holder.Grabs.DropItem(this);
            flying = false;
            wearer = null;
            passing = null; // Unity forgets ignored pairs of disabled colliders by itself
        }

        void FixedUpdate()
        {
            if (Body == null || IsBroken) return;
            float dt = Time.fixedDeltaTime;
            sinceHeld = Holder != null ? 0f : sinceHeld + dt;
            knockQuiet -= dt;
            pullLeft -= dt;
            TickPassing(dt);
            if (wearer is object) { TickHat(dt); return; }
            if (Holder != null || Body.isKinematic) return;

            if (flying) TickFlight(dt);
            if (IsBroken || wearer is object) return;
            CheckKnock(dt);
            if (IsBroken) return;
            if (Body.position.y < WorldBottom) Destroy(gameObject);
        }

        /// <summary>Falls apart now. The pieces lie around for a few seconds.</summary>
        public void Break()
        {
            if (IsBroken) return;
            IsBroken = true;
            Durability = 0;
            Vector3 point = Body.worldCenterOfMass;
            if (Holder != null) Holder.Grabs.DropItem(this);
            if (Data.Quirk == ItemQuirk.Splash) Splash(point);
            ItemDebris.Scatter(Data, Body, model != null);
            GameEvents.ItemBroken(Item, point);
            Data.RaiseBroke(this, point);
            gameObject.SetActive(false); // gone at once, Destroy waits for the end of the frame
            Destroy(gameObject);
        }

        // ------------------------------------------------------------------ hands

        internal Vector3 HandlePosition(int handle) => Body.position + Body.rotation * Data.Handles[handle].position;

        /// <summary>Free, slow enough and not already hopping toward somebody else.</summary>
        internal bool CanBeTakenBy(FighterCombat fighter) =>
            Holder == null && !IsBroken && wearer == null && Body != null && !Body.isKinematic
            && (pullLeft > 0f ? puller == fighter : Body.linearVelocity.sqrMagnitude < CatchSpeed * CatchSpeed);

        /// <summary>Hops toward a reaching hand. Call every step.</summary>
        internal void PullTo(FighterCombat fighter, int handle, Vector3 hand, Quaternion rotation)
        {
            flying = false;
            if (passing != fighter) PassThrough(fighter);
            passTime = 0f;
            puller = fighter;
            pullLeft = 0.1f;
            Drive(Data.Handles[handle].position, hand, rotation, Vector3.zero, 9f, 4.5f, 60f * Body.mass);
        }

        /// <summary>Held, thrown or pulled by this fighter a moment ago, so the two do not touch each other.</summary>
        internal bool Passes(FighterCombat fighter) => passing is object && passing == fighter;

        internal void Grabbed(FighterCombat by)
        {
            Holder = lastHolder = by;
            flying = false;
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            if (passing != by) PassThrough(by);
        }

        /// <summary>Let go without a throw.</summary>
        internal void Released()
        {
            if (Holder == null) return;
            lastHolder = Holder;
            Holder = null;
            sinceHeld = passTime = 0f;
            knockQuiet = 0.1f;
            if (!gameObject.activeInHierarchy) return; // on its way out
            // Dropped in the middle of a swing: no accidental missile.
            Body.linearVelocity = Vector3.ClampMagnitude(Body.linearVelocity, 3f);
            Body.angularVelocity = Vector3.ClampMagnitude(Body.angularVelocity, 6f);
            lastVelocity = Body.linearVelocity;
        }

        internal void Launch(FighterCombat thrower, Vector3 velocity, Vector3 spin)
        {
            Released();
            lastHolder = thrower;
            flying = true;
            flightTime = 0f;
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Body.linearVelocity = velocity;
            Body.angularVelocity = spin;
            lastVelocity = velocity;
            Hitbox.Begin(thrower, 1.2f);
        }

        /// <summary>
        /// Pushes the item so that a point of it goes to a world position and it turns to a rotation.
        /// Returns the force, so that the carrier can take the opposite one.
        /// </summary>
        internal Vector3 Drive(Vector3 localPoint, Vector3 target, Quaternion rotation, Vector3 carrierVelocity, float gain, float maxSpeed, float maxForce)
        {
            float dt = Time.fixedDeltaTime;
            Quaternion turn = rotation * Quaternion.Inverse(Body.rotation);
            if (turn.w < 0f) turn = new Quaternion(-turn.x, -turn.y, -turn.z, -turn.w);
            var axis = new Vector3(turn.x, turn.y, turn.z);
            float sin = axis.magnitude;
            Vector3 spin = sin > 0.0001f ? axis * (2f * Mathf.Atan2(sin, turn.w) / sin * gain) : Vector3.zero;
            spin = Vector3.ClampMagnitude(spin, 28f);
            Body.AddTorque((spin - Body.angularVelocity) * 0.6f, ForceMode.VelocityChange);

            Vector3 center = target + rotation * (Body.centerOfMass - localPoint);
            Vector3 wanted = carrierVelocity + Vector3.ClampMagnitude((center - Body.worldCenterOfMass) * gain, maxSpeed);
            Vector3 force = (wanted - Body.linearVelocity) * (0.7f * Body.mass / dt) - Physics.gravity * Body.mass;
            force = Vector3.ClampMagnitude(force, maxForce);
            Body.AddForce(force);
            return force;
        }

        // ------------------------------------------------------------------ collisions with the holder

        void PassThrough(FighterCombat fighter)
        {
            if (passing != null) SetIgnored(false);
            passing = fighter;
            passTime = 0f;
            SetIgnored(true);
        }

        void TickPassing(float dt)
        {
            if (passing is null) return;
            if (passing == null || !passing.isActiveAndEnabled)
            {
                passing = null;
                return;
            }
            // Unity forgets ignored pairs when a collider is switched off, and the helper ball comes and goes.
            bool ball = passing.Rig.HelperBall.enabled;
            if (ball && !passBall) SetIgnored(true);
            passBall = ball;
            if (Holder == passing) return;
            passTime += dt;
            if (passTime < PassSeconds) return;
            float clear = 0.5f + colliders[0].bounds.extents.magnitude;
            if (passTime < 2.5f && (Body.worldCenterOfMass - passing.Rig.CenterOfMass).sqrMagnitude < clear * clear) return;
            SetIgnored(false);
            passing = null;
        }

        void SetIgnored(bool ignore)
        {
            Collider[] others = passing.Grabs.Colliders;
            if (others == null) return;
            for (int a = 0; a < colliders.Length; a++)
            {
                if (!colliders[a].enabled) continue;
                for (int b = 0; b < others.Length; b++)
                    if (others[b] != null && others[b].enabled && others[b].gameObject.activeInHierarchy)
                        Physics.IgnoreCollision(colliders[a], others[b], ignore);
            }
            passBall = passing.Rig.HelperBall.enabled;
        }

        // ------------------------------------------------------------------ flight

        void TickFlight(float dt)
        {
            flightTime += dt;
            int hits = Hitbox.Sweep();
            for (int i = 0; i < hits && flying; i++) HitThrown(Hitbox[i]);
            if (!flying || (Body.linearVelocity.sqrMagnitude > FlightEndSpeed * FlightEndSpeed && flightTime < MaxFlight)) return;
            EndFlight();
        }

        void EndFlight()
        {
            flying = false;
            if (!Body.isKinematic) Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        }

        void HitThrown(in ItemHitbox.Contact contact)
        {
            float damage = 1.05f * contact.Speed * Mathf.Sqrt(Data.Mass) * Data.ThrowDamageScale * HitboxDetector.WeakPoint(contact.Bone);
            float impulse = Mathf.Clamp(contact.Speed * Data.Mass * 3.2f * Data.KnockbackMultiplier, 45f, 330f);
            LandHit(contact, LastHolder, damage, impulse, true, true);
        }

        /// <summary>Noise, dust and wear when it bangs against scenery. Seen as a sudden change of speed.</summary>
        void CheckKnock(float dt)
        {
            Vector3 velocity = Body.linearVelocity;
            float change = (velocity - lastVelocity - Physics.gravity * dt).magnitude;
            lastVelocity = velocity;
            if (change < KnockSpeed || knockQuiet > 0f) return;
            knockQuiet = 0.2f;
            Vector3 point = Body.worldCenterOfMass;
            GameEvents.ItemHit(new ItemHit { Item = Item, Attacker = LastHolder, Point = point, Impulse = change * Body.mass, Thrown = flying });
            Squash();
            if (!flying) return;
            Quirks(default, point, change, true);
            // Fragile loads do not survive a hard landing.
            if (!IsBroken && Data.ThrowWear > 1 && change > 4.5f) Wear(Data.ThrowWear);
        }

        // ------------------------------------------------------------------ hitting

        /// <summary>One swing or throw arrives on a fighter: damage, knockback, events, quirk and wear.</summary>
        internal HitInfo LandHit(in ItemHitbox.Contact contact, FighterCombat attacker, float damage, float impulse, bool heavy, bool thrown)
        {
            FighterCombat target = contact.Target;
            var hit = new HitInfo
            {
                Attacker = attacker, Target = target, Bone = contact.Bone, Point = contact.Point, Speed = contact.Speed,
                Direction = PushDirection(contact, attacker, thrown), Damage = Mathf.Min(damage, Data.MaxDamage), Impulse = impulse
            };
            if (Data.Quirk == ItemQuirk.Ring) hit.Impulse = Mathf.Max(hit.Impulse, 150f);
            hit.Impulse = Mathf.Min(hit.Impulse, MaxImpulse / target.Health.KnockbackScale); // battered fighters fly far, but not like bullets
            target.Health.ReceiveHit(ref hit);
            if (!hit.Blocked) target.Strikes.Soften(Data.SoftenSeconds);
            if (hit.Damage > 0f) HitstopService.ForDamage(hit.Damage);
            GameEvents.ItemHit(new ItemHit
            {
                Item = Item, Attacker = attacker, Target = target, Point = hit.Point, Damage = hit.Damage, Impulse = hit.Impulse, Thrown = thrown
            });
            if (hit.CausedKO && hit.Damage >= 40f) CombatEvents.HeavyKO(hit);

            knockQuiet = 0.2f;
            Squash();
            if (thrown && !Body.isKinematic) Body.linearVelocity *= 0.45f; // bounces off instead of ploughing on
            lastVelocity = Body.linearVelocity;
            Quirks(hit, hit.Point, contact.Speed, heavy);
            if (!IsBroken && wearer == null) Wear(thrown ? Data.ThrowWear : 1);
            return hit;
        }

        static Vector3 PushDirection(in ItemHitbox.Contact contact, FighterCombat attacker, bool thrown)
        {
            Vector3 swing = contact.Velocity;
            swing.y = 0f;
            Vector3 push = swing.normalized;
            if (attacker != null && !thrown)
            {
                // Mostly away from the attacker, so a swing never pulls the target closer.
                Vector3 away = contact.Target.Rig.Body(BoneId.Chest).position - attacker.Rig.Body(BoneId.Chest).position;
                away.y = 0f;
                push = push * 0.7f + away.normalized;
            }
            if (push.sqrMagnitude < 0.01f) push = attacker != null ? attacker.Controller.Facing : Vector3.forward;
            return (push.normalized + Vector3.up * 0.18f).normalized;
        }

        void Quirks(in HitInfo hit, Vector3 point, float speed, bool heavy)
        {
            switch (Data.Quirk)
            {
                case ItemQuirk.Ring:
                    GameEvents.ArenaCue("bell", point, Mathf.Clamp01(speed / 8f));
                    break;
                case ItemQuirk.Splash:
                    Splash(point);
                    break;
                case ItemQuirk.Lid:
                    if (!full) break;
                    full = false;
                    ItemDebris.Spawn(Data.Pieces[0], Body, model != null);
                    if (lid != null) lid.gameObject.SetActive(false);
                    break;
                case ItemQuirk.Hat:
                    if (hit.Target != null && hit.Bone == BoneId.Head && heavy && !hit.Blocked && hit.Damage > 0f && !WearsHat(hit.Target)) PutOnHead(hit.Target);
                    break;
            }
        }

        /// <summary>The water is gone after the first splash.</summary>
        void Splash(Vector3 point)
        {
            if (!full) return;
            if (SlipperyPatch.Spill(point, model != null) == null) return;
            full = false;
            if (lid != null) lid.gameObject.SetActive(false);
        }

        void Wear(int hits)
        {
            Durability = Mathf.Max(0, Durability - hits);
            if (Durability == 0) Break();
        }

        // ------------------------------------------------------------------ traffic cone hat

        static bool WearsHat(FighterCombat fighter)
        {
            for (int i = 0; i < Everything.Count; i++)
                if (Everything[i].wearer == fighter) return true;
            return false;
        }

        void PutOnHead(FighterCombat target)
        {
            if (Holder != null) Holder.Grabs.DropItem(this);
            EndFlight();
            wearer = target;
            hatLeft = HatSeconds;
            Body.linearVelocity = Body.angularVelocity = Vector3.zero;
            Body.interpolation = RigidbodyInterpolation.None; // follows the drawn head instead
            Body.isKinematic = true;
            passing = null;
            for (int i = 0; i < colliders.Length; i++) colliders[i].enabled = false;
        }

        void TickHat(float dt)
        {
            hatLeft -= dt;
            if (hatLeft > 0f && wearer != null && wearer.isActiveAndEnabled) return;
            FighterCombat from = wearer;
            wearer = null;
            // The wearer may lie on its head, so the hat pops off above it and never inside the floor.
            if (from != null && from.isActiveAndEnabled) transform.SetPositionAndRotation(from.Rig.Body(BoneId.Head).worldCenterOfMass + Vector3.up * 0.45f, Quaternion.Euler(0f, transform.eulerAngles.y, 0f));
            for (int i = 0; i < colliders.Length; i++) colliders[i].enabled = true;
            Body.isKinematic = false;
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            if (from != null && from.isActiveAndEnabled) PassThrough(from);
            Body.linearVelocity = transform.up * 2.2f + new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f));
            Body.angularVelocity = new Vector3(Random.Range(-4f, 4f), 0f, Random.Range(-4f, 4f));
            lastVelocity = Body.linearVelocity;
            knockQuiet = 0.1f;
        }

        void LateUpdate()
        {
            if (wearer == null) return;
            Transform head = wearer.Rig.Bone(BoneId.Head);
            // The base rests a little below the top of the head, tilted like a party hat.
            Quaternion tilt = head.rotation * Quaternion.Euler(-6f, 0f, 9f);
            transform.SetPositionAndRotation(head.position + head.rotation * new Vector3(0f, 0.29f, 0f) + tilt * new Vector3(0f, 0.21f, 0f), tilt);
        }

        // ------------------------------------------------------------------ look

        void Squash() => squashLeft = model != null && Data.Squash > 0f ? SquashSeconds : 0f;

        void Update()
        {
            if (squashLeft > 0f)
            {
                squashLeft = Mathf.Max(0f, squashLeft - Time.deltaTime);
                float t = squashLeft / SquashSeconds;
                float amount = Data.Squash * t * Mathf.Cos((1f - t) * 9f); // one springy wobble
                Vector3 flat = new Vector3(Mathf.Abs(Data.Face.x), Mathf.Abs(Data.Face.y), Mathf.Abs(Data.Face.z));
                model.localScale = Vector3.one + (Vector3.one * 0.5f - flat * 1.5f) * amount;
            }
            if (highlighted == this && shellMaterial != null)
            {
                float pulse = 0.75f + 0.45f * Mathf.Sin(Time.unscaledTime * 5f);
                shellMaterial.SetColor("_EmissionColor", ToyMaterials.ColorOf("yellow") * pulse);
            }
        }

        /// <summary>Outlines the one item that the local player could grab now. Null removes the outline.</summary>
        public static void SetHighlight(GrabbableItem item)
        {
            if (item == highlighted) return;
            if (highlighted != null && highlighted.shell != null) highlighted.shell.enabled = false;
            highlighted = item;
            if (item == null || item.model == null) return;
            if (item.shell == null) item.shell = item.CreateShell();
            if (item.shell != null) item.shell.enabled = true;
        }

        /// <summary>The model once more, slightly inflated and turned inside out, so only its rim shows.</summary>
        Renderer CreateShell()
        {
            var filter = model.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) return null;
            if (shellMaterial == null)
            {
                shellMaterial = ToyMaterials.Create("ItemHighlight", ToyMaterials.ColorOf("yellow"), 0f, 0f, 1f);
                shellMaterial.SetFloat("_Cull", 1f); // front faces off
            }
            Mesh source = filter.sharedMesh;
            if (!Shells.TryGetValue(source, out Mesh mesh) || mesh == null) Shells[source] = mesh = Inflate(source, 0.014f);

            var go = new GameObject("Highlight");
            go.transform.SetParent(model, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = shellMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return renderer;
        }

        /// <summary>Moves every vertex outward along the average normal of its place, so hard edges stay closed.</summary>
        static Mesh Inflate(Mesh source, float amount)
        {
            Vector3[] vertices = source.vertices, normals = source.normals;
            var smooth = new Dictionary<Vector3, Vector3>(vertices.Length);
            for (int i = 0; i < vertices.Length; i++)
            {
                smooth.TryGetValue(vertices[i], out Vector3 sum);
                smooth[vertices[i]] = sum + normals[i];
            }
            var triangles = new List<int>();
            for (int part = 0; part < source.subMeshCount; part++) triangles.AddRange(source.GetTriangles(part));
            for (int i = 0; i < vertices.Length; i++) normals[i] = smooth[vertices[i]].normalized;
            for (int i = 0; i < vertices.Length; i++) vertices[i] += normals[i] * amount;
            var mesh = new Mesh { name = source.name + " Outline", vertices = vertices, normals = normals };
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear()
        {
            Everything.Clear();
            Shells.Clear();
            shellMaterial = null;
            highlighted = null;
        }
    }
}
