using UnityEngine;
using UnityEngine.InputSystem;

namespace Brawler
{
    /// <summary>Turns keyboard, gamepad or on-screen stick input into a FighterCommand, relative to the camera.</summary>
    [DefaultExecutionOrder(-50)] // sends the command before the fighter's own physics step
    [DisallowMultipleComponent]
    public class FighterInputReader : MonoBehaviour
    {
        const string MapName = "Fighter";

        [Tooltip("The fighter this player controls.")]
        public ActiveRagdollController fighter;
        [Tooltip("Assets/_Project/Input/BrawlerControls")]
        public InputActionAsset actions;
        [Tooltip("Movement is relative to this view. Empty = the main camera.")]
        public Transform view;

        InputAction move, sprint, jump;
        bool jumpLatched;

        void OnEnable()
        {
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
            if (fighter != null) fighter.SetCommand(default);
        }

        // A press between two physics steps waits here, so no jump gets lost.
        void LatchJump(InputAction.CallbackContext _) => jumpLatched = true;

        void FixedUpdate()
        {
            if (fighter == null || move == null) return;
            fighter.SetCommand(new FighterCommand
            {
                Move = ToWorld(Vector2.ClampMagnitude(move.ReadValue<Vector2>(), 1f)),
                Sprint = sprint.IsPressed(),
                Jump = jumpLatched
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
