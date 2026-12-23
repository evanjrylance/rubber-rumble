using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Brawler
{
    /// <summary>Full player controls: the movement of FighterInputReader plus strikes, block, dodge and grabs.</summary>
    [DefaultExecutionOrder(-50)] // sends the command before the fighter's own physics step
    public class PlayerInputDriver : FighterInputReader, IFighterInputSource
    {
        [Flags]
        enum Press
        {
            None = 0, Jab = 1, Cross = 2, Overhand = 4, FrontKick = 8, Roundhouse = 16, Headbutt = 32, Dodge = 64, Taunt = 128
        }

        const float HoldForOverhand = 0.22f; // keeping a punch button down turns the next punch into an overhand

        [Tooltip("The fighter this player controls. Empty = the combat layer of Fighter above.")]
        public FighterCombat combat;

        InputAction jab, cross, overhand, frontKick, roundhouse, headbutt, dodge, taunt;
        InputAction block, grabLeft, grabRight, lift;
        readonly TouchMoves touch = new TouchMoves();
        float jabHeld, crossHeld;
        bool inputEnabled = true;
        Press pressed; // since the last physics step, so no press gets lost

        public FighterCombat Fighter
        {
            get => HasTarget ? combat : null;
            set
            {
                combat = value;
                fighter = value != null ? value.Controller : null;
            }
        }

        /// <summary>What the next tap on the touch grab button does.</summary>
        public GrabStage TouchStage => touch.Stage;

        public bool InputEnabled
        {
            get => inputEnabled;
            set
            {
                inputEnabled = value;
                if (!value) Forget();
            }
        }

        /// <summary>Adds player controls to a fighter. The key bindings come from KeybindManager.</summary>
        public static PlayerInputDriver Create(FighterCombat fighter)
        {
            if (!fighter.TryGetComponent(out PlayerInputDriver driver)) driver = fighter.gameObject.AddComponent<PlayerInputDriver>();
            driver.Fighter = fighter;
            return driver;
        }

        protected override bool HasTarget
        {
            get
            {
                if (combat == null && fighter != null) fighter.TryGetComponent(out combat);
                return combat != null;
            }
        }

        protected override void OnBound(InputActionMap map)
        {
            KeybindManager.Register(this);
            jab = Bind(map, "Jab", LatchJab);
            cross = Bind(map, "Cross", LatchCross);
            overhand = Bind(map, "Overhand", LatchOverhand);
            frontKick = Bind(map, "FrontKick", LatchFrontKick);
            roundhouse = Bind(map, "Roundhouse", LatchRoundhouse);
            headbutt = Bind(map, "Headbutt", LatchHeadbutt);
            dodge = Bind(map, "Dodge", LatchDodge);
            taunt = Bind(map, "Taunt", LatchTaunt);
            block = Bind(map, "Block");
            grabLeft = Bind(map, "GrabLeft");
            grabRight = Bind(map, "GrabRight");
            lift = Bind(map, "Lift");
        }

        protected override void OnUnbound()
        {
            Unbind(ref jab, LatchJab);
            Unbind(ref cross, LatchCross);
            Unbind(ref overhand, LatchOverhand);
            Unbind(ref frontKick, LatchFrontKick);
            Unbind(ref roundhouse, LatchRoundhouse);
            Unbind(ref headbutt, LatchHeadbutt);
            Unbind(ref dodge, LatchDodge);
            Unbind(ref taunt, LatchTaunt);
            Unbind(ref block);
            Unbind(ref grabLeft);
            Unbind(ref grabRight);
            Unbind(ref lift);
            Forget();
            KeybindManager.Unregister(this);
        }

        void Forget()
        {
            pressed = Press.None;
            jabHeld = crossHeld = 0f;
            touch.Reset();
        }

        protected override void Send(FighterCommand command)
        {
            if (!inputEnabled)
            {
                Forget();
                combat.SetCommand(default);
                return;
            }
            if (HeldLong(jab, ref jabHeld) | HeldLong(cross, ref crossHeld)) pressed |= Press.Overhand;
            var next = new CombatCommand
            {
                Move = command.Move,
                Sprint = command.Sprint,
                Jump = command.Jump,
                Jab = Pressed(Press.Jab),
                Cross = Pressed(Press.Cross),
                Overhand = Pressed(Press.Overhand),
                FrontKick = Pressed(Press.FrontKick),
                Roundhouse = Pressed(Press.Roundhouse),
                Headbutt = Pressed(Press.Headbutt),
                Dodge = Pressed(Press.Dodge),
                Taunt = Pressed(Press.Taunt),
                Block = Held(block),
                GrabLeft = Held(grabLeft),
                GrabRight = Held(grabRight),
                Lift = Held(lift)
            };
            if (TouchInput.IsActive) touch.Apply(ref next, combat, Time.fixedDeltaTime);
            combat.SetCommand(next);
            pressed = Press.None;
        }

        void LatchJab(InputAction.CallbackContext _) => Latch(Press.Jab);
        void LatchCross(InputAction.CallbackContext _) => Latch(Press.Cross);
        void LatchOverhand(InputAction.CallbackContext _) => Latch(Press.Overhand);
        void LatchFrontKick(InputAction.CallbackContext _) => Latch(Press.FrontKick);
        void LatchRoundhouse(InputAction.CallbackContext _) => Latch(Press.Roundhouse);
        void LatchHeadbutt(InputAction.CallbackContext _) => Latch(Press.Headbutt);
        void LatchDodge(InputAction.CallbackContext _) => Latch(Press.Dodge);
        void LatchTaunt(InputAction.CallbackContext _) => Latch(Press.Taunt);

        void Latch(Press button)
        {
            if (TakesPresses) pressed |= button;
        }

        /// <summary>True once per press, at the moment the button has been down long enough.</summary>
        static bool HeldLong(InputAction action, ref float held)
        {
            float before = held;
            held = Held(action) ? held + Time.fixedDeltaTime : 0f;
            return before < HoldForOverhand && held >= HoldForOverhand;
        }

        bool Pressed(Press button) => (pressed & button) != 0;
        static bool Held(InputAction action) => action != null && action.IsPressed(); // null while switching off

        static InputAction Bind(InputActionMap map, string name, Action<InputAction.CallbackContext> onPress = null)
        {
            InputAction action = map.FindAction(name, true);
            if (onPress != null) action.performed += onPress;
            action.Enable();
            return action;
        }

        static void Unbind(ref InputAction action, Action<InputAction.CallbackContext> onPress = null)
        {
            if (action == null) return;
            if (onPress != null) action.performed -= onPress;
            action.Disable();
            action = null;
        }
    }
}
