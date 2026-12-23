using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Brawler
{
    public enum KeybindPreset { Desktop, Laptop }

    /// <summary>One rebindable control: an action, or one direction of Move, with up to two keys.</summary>
    public sealed class Keybind
    {
        public const int Slots = 2;

        public string Label { get; }
        public string Action { get; }
        /// <summary>Composite part for Move (up, down, left, right), otherwise null.</summary>
        public string Part { get; }

        internal readonly string[] Desktop, Laptop;
        internal readonly string[] Current = { "", "" };

        internal Keybind(string label, string action, string part, string[] desktop, string[] laptop)
        {
            Label = label;
            Action = action;
            Part = part;
            Desktop = desktop;
            Laptop = laptop;
        }

        /// <summary>Input System path, or an empty string for a free slot.</summary>
        public string Path(int slot) => Current[slot];
    }

    /// <summary>
    /// Keyboard and mouse bindings: two presets, the player's own changes, conflicts and saving. Works on the
    /// BrawlerControls asset through binding overrides, so running fighters feel a change at once.
    /// </summary>
    public static class KeybindManager
    {
        public const float ListenSeconds = 5f;
        const string MapName = "Fighter", Scheme = "KeyboardMouse", FileName = "keybinds.json", PrefsKey = "Brawler.Keybinds";
        const string Keys = "<Keyboard>/", Mice = "<Mouse>/";

        static readonly Keybind[] Table =
        {
            Bind("Move Up", "Move", Two("w", "upArrow"), Two("w"), "up"),
            Bind("Move Down", "Move", Two("s", "downArrow"), Two("s"), "down"),
            Bind("Move Left", "Move", Two("a", "leftArrow"), Two("a"), "left"),
            Bind("Move Right", "Move", Two("d", "rightArrow"), Two("d"), "right"),
            Bind("Sprint", "Sprint", Two("leftShift", "rightShift"), Two("leftShift")),
            Bind("Jump", "Jump", Two("space"), Two("space")),
            Bind("Dodge", "Dodge", Two("leftCtrl", "c"), Two("v")),
            Bind("Block", "Block", Two("leftAlt", "b"), Two("n", "m")),
            Bind("Jab", "Jab", new[] { Mice + "leftButton", Keys + "j" }, Two("j")),
            Bind("Cross", "Cross", new[] { Mice + "rightButton", Keys + "k" }, Two("k")),
            Bind("Overhand", "Overhand", Two("u"), Two("i")),
            Bind("Front Kick", "FrontKick", Two("q"), Two("u")),
            Bind("Roundhouse", "Roundhouse", Two("e"), Two("o")),
            Bind("Headbutt", "Headbutt", Two("t"), Two("y")),
            Bind("Grab Left Hand", "GrabLeft", new[] { Keys + "f", Mice + "backButton" }, Two("l")),
            Bind("Grab Right Hand", "GrabRight", new[] { Keys + "g", Mice + "forwardButton" }, Two("l")),
            Bind("Lift / Throw", "Lift", Two("r"), Two("h")),
            Bind("Taunt", "Taunt", Two("x"), Two("x"))
        };

        static readonly List<PlayerInputDriver> Drivers = new List<PlayerInputDriver>();

        [Serializable]
        class Saved
        {
            public string preset = "Desktop";
            public List<SavedBind> binds = new List<SavedBind>();
        }

        [Serializable]
        class SavedBind
        {
            public string action = "", part = "", first = "", second = "";
        }

        static InputActionAsset actions;
        static KeybindPreset preset;
        static bool loaded;
        static InputActionRebindingExtensions.RebindingOperation listening;
        static InputAction scratch;

        /// <summary>A binding or the device in use changed: refresh prompts.</summary>
        public static event Action Changed;

        /// <summary>Every rebindable control in display order.</summary>
        public static IReadOnlyList<Keybind> All { get { Load(); return Table; } }
        /// <summary>The preset the current bindings started from.</summary>
        public static KeybindPreset Preset { get { Load(); return preset; } }
        /// <summary>The last button came from a gamepad, so prompts name gamepad buttons.</summary>
        public static bool UsingGamepad { get; private set; }
        public static bool IsListening => listening != null;

        /// <summary>The shared actions asset with the player's bindings on it. Null (with an error) when it is missing.</summary>
        public static InputActionAsset Actions
        {
            get
            {
                if (actions != null) return actions;
                actions = Resources.Load<InputActionAsset>("BrawlerControls");
                if (actions == null) Debug.LogError("Resources/BrawlerControls.inputactions is missing. Choose Brawler > Setup Project.");
                else ApplyTo(actions);
                return actions;
            }
        }

        static Keybind Bind(string label, string action, string[] desktop, string[] laptop, string part = null) => new Keybind(label, action, part, desktop, laptop);

        static string[] Two(string first, string second = null) => new[] { Keys + first, second == null ? "" : Keys + second };

        // ------------------------------------------------------------------ changing

        /// <summary>Forgets the player's own changes and starts from a preset.</summary>
        public static void ApplyPreset(KeybindPreset next)
        {
            Load();
            preset = next;
            CopyPreset(next);
            Commit();
        }

        /// <summary>True while nothing differs from the preset.</summary>
        public static bool IsUnchanged
        {
            get
            {
                Load();
                for (int i = 0; i < Table.Length; i++)
                    for (int s = 0; s < Keybind.Slots; s++)
                        if (Table[i].Current[s] != PresetOf(Table[i], preset)[s]) return false;
                return true;
            }
        }

        /// <summary>Puts a key into a slot. An empty path frees it. Does not look for conflicts.</summary>
        public static void Set(Keybind bind, int slot, string path)
        {
            Load();
            bind.Current[slot] = path ?? "";
            // The same key twice in one row is no conflict, just a wasted slot.
            if (bind.Current[slot] != "" && bind.Current[1 - slot] == bind.Current[slot]) bind.Current[1 - slot] = "";
            Commit();
        }

        /// <summary>Takes a key away from whoever uses it. The former owner gets the key that was in this slot.</summary>
        public static void Swap(Keybind bind, int slot, string path)
        {
            Load();
            string old = bind.Current[slot];
            bind.Current[slot] = "";
            for (int i = 0; i < Table.Length; i++) // more than one owner is possible: both grabs may share a key
                for (int s = 0; s < Keybind.Slots; s++)
                    if (Table[i] != bind && string.Equals(Table[i].Current[s], path, StringComparison.OrdinalIgnoreCase))
                        Table[i].Current[s] = FindConflict(Table[i], old, out _, out _) ? "" : old;
            Set(bind, slot, path);
        }

        /// <summary>Another control that already uses this key. One key for both grabs is allowed: it grabs with both hands.</summary>
        public static bool FindConflict(Keybind bind, string path, out Keybind other, out int otherSlot)
        {
            Load();
            for (int i = 0; i < Table.Length; i++)
            {
                other = Table[i];
                if (other == bind || (IsGrab(other) && IsGrab(bind))) continue;
                for (otherSlot = 0; otherSlot < Keybind.Slots; otherSlot++)
                    if (path != "" && string.Equals(other.Current[otherSlot], path, StringComparison.OrdinalIgnoreCase)) return true;
            }
            other = null;
            otherSlot = -1;
            return false;
        }

        static bool IsGrab(Keybind bind) => bind.Action == "GrabLeft" || bind.Action == "GrabRight";

        /// <summary>
        /// Waits for the next key or mouse button. Ends with its path, or with null after Escape or five seconds.
        /// The press is swallowed, so it does nothing else.
        /// </summary>
        public static void Listen(Action<string> done)
        {
            StopListening();
            // A stand-in action, because rebinding refuses actions that are switched on, and a paused match keeps its actions on.
            if (scratch == null) scratch = new InputAction("Rebind", InputActionType.Button, Keys + "space");
            string found = null;
            listening = scratch.PerformInteractiveRebinding(0)
                .WithExpectedControlType("Button")
                .WithControlsHavingToMatchPath("<Keyboard>")
                .WithControlsHavingToMatchPath("<Mouse>")
                .WithControlsExcluding("<Keyboard>/anyKey")
                .WithControlsExcluding("<Mouse>/scroll")
                .WithControlsExcluding("<Mouse>/press")
                .WithCancelingThrough("<Keyboard>/escape")
                .WithTimeout(ListenSeconds)
                .OnApplyBinding((operation, path) => found = path)
                .OnComplete(operation => Finish(operation, done, found))
                .OnCancel(operation => Finish(operation, done, null));
            listening.Start();
        }

        /// <summary>Gives up waiting. The callback hears null.</summary>
        public static void StopListening()
        {
            if (listening != null) listening.Cancel();
        }

        static void Finish(InputActionRebindingExtensions.RebindingOperation operation, Action<string> done, string path)
        {
            listening = null;
            operation.Dispose();
            done?.Invoke(path);
        }

        // ------------------------------------------------------------------ applying

        internal static void Register(PlayerInputDriver driver)
        {
            if (!Drivers.Contains(driver)) Drivers.Add(driver);
            if (driver.actions != null && driver.actions != actions) ApplyTo(driver.actions);
        }

        internal static void Unregister(PlayerInputDriver driver) => Drivers.Remove(driver);

        static void Commit()
        {
            if (actions != null) ApplyTo(actions);
            for (int i = 0; i < Drivers.Count; i++) // a sandbox may use its own copy of the asset
                if (Drivers[i] != null && Drivers[i].actions != null && Drivers[i].actions != actions) ApplyTo(Drivers[i].actions);
            Save();
            Changed?.Invoke();
        }

        /// <summary>Writes the current bindings over the keyboard and mouse bindings of an asset.</summary>
        public static void ApplyTo(InputActionAsset asset)
        {
            Load();
            InputActionMap map = asset.FindActionMap(MapName);
            if (map == null) return;
            for (int i = 0; i < Table.Length; i++)
            {
                InputAction action = map.FindAction(Table[i].Action);
                if (action == null) continue;
                int slot = Table[i].Part == null ? 0 : -1;
                for (int b = 0; b < action.bindings.Count && slot < Keybind.Slots; b++)
                {
                    InputBinding binding = action.bindings[b];
                    if (Table[i].Part != null)
                    {
                        if (binding.isComposite) slot++; // WASD first, arrows second
                        else if (binding.isPartOfComposite && string.Equals(binding.name, Table[i].Part, StringComparison.OrdinalIgnoreCase))
                            Override(action, b, binding, Table[i].Current[slot]);
                    }
                    else if (binding.groups != null && binding.groups.Contains(Scheme)) Override(action, b, binding, Table[i].Current[slot++]);
                }
            }
        }

        // An empty override switches the binding off.
        static void Override(InputAction action, int index, in InputBinding binding, string path)
        {
            if (binding.effectivePath != path) action.ApplyBindingOverride(index, path);
        }

        // ------------------------------------------------------------------ saving

        static string FilePath => System.IO.Path.Combine(Application.persistentDataPath, FileName);

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            preset = KeybindPreset.Desktop;
            CopyPreset(preset);

            string json = null;
            try
            {
                if (File.Exists(FilePath)) json = File.ReadAllText(FilePath);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("Key bindings could not be read: " + e.Message);
            }
            if (!Read(json)) Read(PlayerPrefs.GetString(PrefsKey, ""));
        }

        static bool Read(string json)
        {
            if (string.IsNullOrEmpty(json)) return false;
            Saved saved;
            try
            {
                saved = JsonUtility.FromJson<Saved>(json);
            }
            catch (ArgumentException)
            {
                Debug.LogWarning("Key bindings are damaged and were ignored.");
                return false;
            }
            if (saved == null || saved.binds == null || !Enum.TryParse(saved.preset, out preset)) return false;
            CopyPreset(preset); // controls that a newer version added
            for (int i = 0; i < saved.binds.Count; i++)
            {
                SavedBind line = saved.binds[i];
                for (int t = 0; t < Table.Length; t++)
                {
                    if (Table[t].Action != line.action || (Table[t].Part ?? "") != (line.part ?? "")) continue;
                    Table[t].Current[0] = Checked(line.first);
                    Table[t].Current[1] = Checked(line.second);
                }
            }
            return true;
        }

        static string Checked(string path) => path != null && (path.StartsWith(Keys, StringComparison.Ordinal) || path.StartsWith(Mice, StringComparison.Ordinal)) ? path : "";

        static void Save()
        {
            var saved = new Saved { preset = preset.ToString() };
            for (int i = 0; i < Table.Length; i++)
                saved.binds.Add(new SavedBind { action = Table[i].Action, part = Table[i].Part ?? "", first = Table[i].Current[0], second = Table[i].Current[1] });
            string json = JsonUtility.ToJson(saved, true);
            PlayerPrefs.SetString(PrefsKey, json);
            try
            {
                File.WriteAllText(FilePath, json);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("Key bindings are only kept in the player preferences: " + e.Message);
            }
        }

        static void CopyPreset(KeybindPreset from)
        {
            for (int i = 0; i < Table.Length; i++) Array.Copy(PresetOf(Table[i], from), Table[i].Current, Keybind.Slots);
        }

        static string[] PresetOf(Keybind bind, KeybindPreset which) => which == KeybindPreset.Laptop ? bind.Laptop : bind.Desktop;

        // ------------------------------------------------------------------ names for prompts

        /// <summary>What to press for an action of the Fighter map, for the device in use: "Space", "LMB", "A".</summary>
        public static string DisplayName(string action)
        {
            Load();
            if (UsingGamepad) return GamepadName(action);
            if (action == "Pause") return "Esc";
            if (action == "Move")
                return KeyName(Table[0].Current[0]) + KeyName(Table[2].Current[0]) + KeyName(Table[1].Current[0]) + KeyName(Table[3].Current[0]);
            for (int i = 0; i < Table.Length; i++)
                if (Table[i].Action == action) return KeyName(Table[i].Current[0] != "" ? Table[i].Current[0] : Table[i].Current[1]);
            return "?";
        }

        static string GamepadName(string action)
        {
            switch (action)
            {
                case "Move": return "Stick";
                case "Sprint": return "L3";
                case "Jump": return PadButton("buttonSouth", "A");
                case "Jab": return PadButton("buttonWest", "X");
                case "Cross": return PadButton("buttonNorth", "Y");
                case "FrontKick": return PadButton("buttonEast", "B");
                case "Overhand": return PadButton("rightTrigger", "RT");
                case "Block": return PadButton("leftTrigger", "LT");
                case "GrabLeft": return PadButton("leftShoulder", "LB");
                case "GrabRight": return PadButton("rightShoulder", "RB");
                case "Roundhouse": return "R3";
                case "Dodge": return "R-Stick";
                case "Headbutt": return "D-Up";
                case "Lift": return "D-Down";
                case "Taunt": return "D-Right";
                case "Pause": return "Start";
                default: return "?";
            }
        }

        // Sony pads call their buttons Cross and Square, which would clash with a punch. Shapes are not in the font, so spell them short.
        static string PadButton(string control, string xbox)
        {
            var found = Gamepad.current != null ? Gamepad.current.TryGetChildControl(control) : null;
            if (found == null || string.IsNullOrEmpty(found.shortDisplayName)) return xbox;
            return found.shortDisplayName.Length <= 4 ? found.shortDisplayName : xbox;
        }

        /// <summary>A short name for a binding path. Letters follow the keyboard layout. "-" for a free slot.</summary>
        public static string KeyName(string path)
        {
            if (string.IsNullOrEmpty(path)) return "-";
            switch (path)
            {
                case Mice + "leftButton": return "LMB";
                case Mice + "rightButton": return "RMB";
                case Mice + "middleButton": return "MMB";
                case Mice + "backButton": return "Mouse 4";
                case Mice + "forwardButton": return "Mouse 5";
                case Keys + "leftShift": return "L Shift";
                case Keys + "rightShift": return "R Shift";
                case Keys + "leftCtrl": return "L Ctrl";
                case Keys + "rightCtrl": return "R Ctrl";
                case Keys + "leftAlt": return OnMac ? "L Option" : "L Alt";
                case Keys + "rightAlt": return OnMac ? "R Option" : "R Alt";
                case Keys + "leftMeta": return OnMac ? "L Cmd" : "L Win";
                case Keys + "rightMeta": return OnMac ? "R Cmd" : "R Win";
                case Keys + "upArrow": return "Up";
                case Keys + "downArrow": return "Down";
                case Keys + "leftArrow": return "Left";
                case Keys + "rightArrow": return "Right";
                case Keys + "space": return "Space";
                case Keys + "enter": return "Enter";
                case Keys + "backspace": return "Back";
            }
            string name = null;
            if (Keyboard.current != null && path.StartsWith(Keys, StringComparison.Ordinal))
            {
                var key = Keyboard.current.TryGetChildControl(path.Substring(Keys.Length));
                if (key != null) name = key.displayName;
            }
            if (string.IsNullOrEmpty(name)) name = InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice);
            return name.Length == 1 ? name.ToUpperInvariant() : name;
        }

        static bool OnMac => Application.platform == RuntimePlatform.OSXPlayer || Application.platform == RuntimePlatform.OSXEditor;

        /// <summary>Notices a switch between keyboard and gamepad. The menus and the match call it once per frame.</summary>
        internal static void PollDevice()
        {
            Gamepad pad = Gamepad.current;
            bool now = UsingGamepad, touched = Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame;
            if (touched) TouchInput.NoticeTouch();
            if (touched) now = false;
            else if (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame) now = false;
            else if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) now = false;
            else if (pad != null && !now)
                now = pad.leftStick.ReadValue().sqrMagnitude > 0.25f || pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame
                    || pad.buttonWest.wasPressedThisFrame || pad.buttonNorth.wasPressedThisFrame || pad.startButton.wasPressedThisFrame
                    || pad.leftShoulder.wasPressedThisFrame || pad.rightShoulder.wasPressedThisFrame || pad.dpad.ReadValue().sqrMagnitude > 0.25f;
            if (now == UsingGamepad) return;
            UsingGamepad = now;
            Changed?.Invoke();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear()
        {
            Drivers.Clear();
            actions = null;
            listening = null;
            scratch = null;
            loaded = UsingGamepad = false;
            Changed = null;
        }
    }
}
