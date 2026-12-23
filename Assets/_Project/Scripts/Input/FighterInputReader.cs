using UnityEngine;
using UnityEngine.InputSystem;

namespace Brawler
{
    /// <summary>Turns keyboard, gamepad or touch input into a FighterCommand, relative to the camera.</summary>
    [DefaultExecutionOrder(-50)] // sends the command before the fighter's own physics step
    [DisallowMultipleComponent]
    public class FighterInputReader : MonoBehaviour
    {
        const string MapName = "Fighter";

        [Tooltip("The fighter this player controls.")]
        public ActiveRagdollController fighter;
        [Tooltip("Assets/_Project/Input/BrawlerControls. Empty = the shared copy in Resources, with the player's key bindings.")]
        public InputActionAsset actions;
        [Tooltip("Movement is relative to this view. Empty = the main camera.")]
        public Transform view;

        InputAction move, sprint, jump;
        bool jumpLatched;

        void OnEnable()
        {
            if (actions == null) actions = KeybindManager.Actions;
            InputActionMap map = actions != null ? actions.FindActionMap(MapName) : null;
            if (map == null)
            {
                Debug.LogError($"FighterInputReader needs the BrawlerControls asset with a '{MapName}' map.", this);
                enabled = false;
                return;
            }

            move = map.FindAction("Move", true);
            sprint = map.FindAction("Sprint", true);
            jump = map.FindAction("Jump", true);
            // Only its own actions: the debug keys keep working while this component is off.
            move.Enable();
            sprint.Enable();
            jump.Enable();
            jump.performed += LatchJump;
            OnBound(map);
        }

        void OnDisable()
        {
            jumpLatched = false;
            if (move == null) return;
            jump.performed -= LatchJump;
            move.Disable();
            sprint.Disable();
            jump.Disable();
            move = sprint = jump = null;
            OnUnbound();
            if (HasTarget) Send(default);
        }

        // ------------------------------------------------------------------ hooks for PlayerInputDriver

        /// <summary>The Fighter map was found and the movement actions are on.</summary>
        protected virtual void OnBound(InputActionMap map) { }
        /// <summary>Movement actions are off again. A default command follows.</summary>
        protected virtual void OnUnbound() { }
        protected virtual bool HasTarget => fighter != null;
        /// <summary>Called once per physics step.</summary>
        protected virtual void Send(FighterCommand command) => fighter.SetCommand(command);

        /// <summary>False while a menu lies over the game: its buttons must not jump or punch once it closes.</summary>
        protected static bool TakesPresses => Time.timeScale > 0f;

        // A press between two physics steps waits here, so no jump gets lost.
        void LatchJump(InputAction.CallbackContext _) => jumpLatched |= TakesPresses;

        void FixedUpdate()
        {
            if (!HasTarget || move == null) return;
            Send(new FighterCommand
            {
                Move = ToWorld(Vector2.ClampMagnitude(move.ReadValue<Vector2>() + TouchInput.Stick, 1f)),
                Sprint = sprint.IsPressed() || TouchInput.Sprint,
                Jump = jumpLatched | TouchInput.Take(TouchButton.Jump)
            });
            jumpLatched = false;
        }

        Vector3 ToWorld(Vector2 stick)
        {
            if (view == null && Camera.main != null) view = Camera.main.transform;
            if (view == null) return new Vector3(stick.x, 0f, stick.y);

            // A camera looking straight down has no horizontal forward, so its up axis takes over.
            Vector3 forward = Vector3.ProjectOnPlane(view.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.ProjectOnPlane(view.up, Vector3.up);
            forward.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            return right * stick.x + forward * stick.y;
        }
    }
}
