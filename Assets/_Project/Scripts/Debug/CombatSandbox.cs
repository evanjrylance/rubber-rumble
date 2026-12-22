using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

namespace Brawler
{
    /// <summary>
    /// Runs the combat sandbox scene: [F10] dummy mode, [F11] slow motion, [Backspace] reset both fighters,
    /// with buttons for the same. Fighters that fall below the kill height are reset by themselves.
    /// </summary>
    [DefaultExecutionOrder(-60)] // a reset is complete before anyone sends the next command
    [DisallowMultipleComponent]
    public class CombatSandbox : MonoBehaviour
    {
        public FighterCombat player, opponent;
        public SparringDummy dummy;
        public PairCameraFramer framer;
        [Tooltip("A fighter whose hips drop below this height (world space, m) goes back to its start.")]
        [SerializeField] float killHeight = -2f;
        [SerializeField, Range(0.05f, 1f)] float slowMotion = 0.25f;

        [Header("Keys (Input System paths)")]
        [SerializeField] string dummyKey = "<Keyboard>/f10";
        [SerializeField] string slowMotionKey = "<Keyboard>/f11", resetKey = "<Keyboard>/backspace";

        InputAction toggleDummy, reset, toggleSlow;
        RectTransform canvas;
        TMP_Text message;
        Spawn playerSpawn, opponentSpawn;
        bool slow;

        /// <summary>Where a fighter started: position and facing of its root, and its bones relative to that.</summary>
        class Spawn
        {
            public FighterCombat Fighter;
            public Vector3 Position;
            public Quaternion Rotation;
            public readonly Vector3[] Bones = new Vector3[Brawler.Bones.Count];
        }

        void Awake()
        {
            // Own actions, so the player's input asset stays free of debug keys.
            toggleDummy = Key("ToggleDummy", dummyKey, ToggleDummyMode);
            reset = Key("ResetFighters", resetKey, ResetFighters);
            toggleSlow = Key("ToggleSlowMotion", slowMotionKey, ToggleSlowMotion);
        }

        // Before the first physics step, so the fighters are still in their rest pose.
        void Start()
        {
            playerSpawn = Remember(player);
            opponentSpawn = Remember(opponent);
        }

        void OnEnable()
        {
            toggleDummy.Enable();
            reset.Enable();
            toggleSlow.Enable();
            if (canvas == null)
            {
                canvas = DebugUI.Canvas("CombatSandboxCanvas", transform);
                message = DebugUI.ButtonBar(canvas, new[] { Label(toggleDummy, "Dummy mode"), Label(toggleSlow, "Slow motion"), Label(reset, "Reset") },
                    new UnityAction[] { ToggleDummyMode, ToggleSlowMotion, ResetFighters });
            }
            canvas.gameObject.SetActive(true);
            ShowStatus();
        }

        void OnDisable()
        {
            toggleDummy.Disable();
            reset.Disable();
            toggleSlow.Disable();
            SetSlowMotion(false);
            if (canvas != null) canvas.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            toggleDummy?.Dispose();
            reset?.Dispose();
            toggleSlow?.Dispose();
        }

        static InputAction Key(string name, string binding, System.Action handler)
        {
            var action = new InputAction(name, InputActionType.Button, binding);
            action.performed += _ => handler();
            return action;
        }

        static string Label(InputAction action, string text) => $"[{action.GetBindingDisplayString()}] {text}";

        void FixedUpdate()
        {
            ResetIfFallen(playerSpawn);
            ResetIfFallen(opponentSpawn);
        }

        // ------------------------------------------------------------------ actions

        public void ToggleDummyMode()
        {
            if (dummy == null) return;
            dummy.Mode = dummy.Mode == SparringDummy.DummyMode.Passive ? SparringDummy.DummyMode.ReturnFire : SparringDummy.DummyMode.Passive;
            ShowStatus();
        }

        public void ToggleSlowMotion()
        {
            SetSlowMotion(!slow);
            ShowStatus();
        }

        void SetSlowMotion(bool on)
        {
            if (slow == on) return;
            slow = on;
            Time.timeScale = on ? slowMotion : 1f; // a running hitstop notices the change and lets go
        }

        public void ResetFighters()
        {
            Respawn(playerSpawn);
            Respawn(opponentSpawn);
            if (dummy != null) dummy.Forget();
            if (framer != null) framer.Snap();
        }

        void ShowStatus()
        {
            if (message == null) return;
            bool fights = dummy != null && dummy.Mode == SparringDummy.DummyMode.ReturnFire;
            message.text = (fights ? "Dummy: returns fire" : "Dummy: passive") + (slow ? "   Slow motion" : "");
        }

        // ------------------------------------------------------------------ respawning

        static Spawn Remember(FighterCombat fighter)
        {
            if (fighter == null) return null;
            fighter.Initialize();
            Transform root = fighter.transform;
            var spawn = new Spawn { Fighter = fighter, Position = root.position, Rotation = root.rotation };
            for (int i = 0; i < Bones.Count; i++) spawn.Bones[i] = root.InverseTransformPoint(fighter.Rig.Bone((BoneId)i).position);
            return spawn;
        }

        void ResetIfFallen(Spawn spawn)
        {
            if (spawn != null && spawn.Fighter != null && spawn.Fighter.Rig.Body(BoneId.Hips).position.y < killHeight) Respawn(spawn);
        }

        /// <summary>Puts a fighter back on its feet at its start, with full health and nobody holding on.</summary>
        void Respawn(Spawn spawn)
        {
            if (spawn == null || spawn.Fighter == null) return;
            // Whoever holds this fighter must let go, or the grab would be stretched across the arena.
            for (int i = 0; i < FighterCombat.All.Count; i++) FighterCombat.All[i].Grabs.ReleaseAll();

            FighterCombat fighter = spawn.Fighter;
            ActiveRagdollController controller = fighter.Controller;
            RagdollRig rig = fighter.Rig;
            fighter.Strikes.Cancel();
            fighter.SetCommand(default);
            controller.OverrideProfile(null);

            for (int i = 0; i < Bones.Count; i++) // parents come first
            {
                Vector3 position = spawn.Position + spawn.Rotation * spawn.Bones[i];
                Rigidbody body = rig.Bodies[i];
                body.transform.SetPositionAndRotation(position, spawn.Rotation);
                body.position = position;
                body.rotation = spawn.Rotation;
                body.linearVelocity = body.angularVelocity = Vector3.zero;
            }

            controller.SetFacing(spawn.Rotation * Vector3.forward);
            controller.CurrentMuscleWeight = 1f;
            controller.Recovery.Init(controller); // full-size helper ball, no leftover get-up
            rig.SetHelperBall(1f);
            controller.FinishRecovery();
            fighter.Health.ResetFull();
        }
    }
}
