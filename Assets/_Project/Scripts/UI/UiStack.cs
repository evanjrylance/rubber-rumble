using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Brawler
{
    /// <summary>One page of a menu. Subclasses build themselves once and react to being opened.</summary>
    abstract class UiScreen : MonoBehaviour
    {
        CanvasGroup group;
        GameObject lastSelected;

        protected UiStack Stack { get; private set; }
        /// <summary>The control that is selected when the page opens.</summary>
        protected Selectable First { get; set; }
        /// <summary>The page below stays visible.</summary>
        public virtual bool IsOverlay => false;
        /// <summary>False for a page that Escape cannot close.</summary>
        protected virtual bool CanGoBack => true;

        protected static T Create<T>(UiStack stack) where T : UiScreen
        {
            var screen = UiKit.Fill(UiKit.Empty(typeof(T).Name, stack.transform)).gameObject.AddComponent<T>();
            if (TouchInput.IsActive) SafeArea.On((RectTransform)screen.transform);
            screen.Stack = stack;
            screen.group = screen.gameObject.AddComponent<CanvasGroup>();
            screen.Build();
            screen.gameObject.SetActive(false);
            return screen;
        }

        protected abstract void Build();
        /// <summary>Called each time the page comes to the front, also after a page above it closed.</summary>
        protected virtual void OnShown(bool opened) { }
        protected virtual void OnClosed() { }

        /// <summary>Escape or B.</summary>
        public virtual void Back()
        {
            if (!CanGoBack) return;
            AudioManager.PlayUI("ui_back");
            Stack.Pop();
        }

        internal void Show(bool opened)
        {
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            group.interactable = group.blocksRaycasts = true;
            if (opened) lastSelected = null;
            OnShown(opened);
            RestoreSelection();
        }

        internal void Cover(bool visible)
        {
            GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (selected != null && selected.transform.IsChildOf(transform)) lastSelected = selected;
            group.interactable = group.blocksRaycasts = false;
            gameObject.SetActive(visible);
        }

        internal void Close()
        {
            OnClosed();
            gameObject.SetActive(false);
        }

        internal void RestoreSelection()
        {
            if (EventSystem.current == null) return;
            GameObject wanted = lastSelected != null && lastSelected.activeInHierarchy ? lastSelected : First != null ? First.gameObject : null;
            UiStack.SelectQuietly(wanted);
        }
    }

    /// <summary>The open pages of one canvas: who is on top, going back, and never losing the selection.</summary>
    [DisallowMultipleComponent]
    sealed class UiStack : MonoBehaviour
    {
        static bool silent;
        static int quietUntil;

        readonly List<UiScreen> open = new List<UiScreen>();
        InputSystemUIInputModule module;

        /// <summary>True right after a page changed or a key was rebound (the same press must not count twice) and during scene changes.</summary>
        public static bool IsQuiet => silent || Time.frameCount <= quietUntil || GameFlow.IsBusy;

        public bool IsOpen => open.Count > 0;
        public UiScreen Top => open.Count > 0 ? open[open.Count - 1] : null;

        public static UiStack Create(string name, Transform parent, int order)
        {
            var stack = UiKit.Canvas(name, parent, order).gameObject.AddComponent<UiStack>();
            stack.module = UiKit.EnsureEventSystem();
            return stack;
        }

        /// <summary>Ignores buttons for the rest of this frame and a few more.</summary>
        public static void Quiet(int frames) => quietUntil = Mathf.Max(quietUntil, Time.frameCount + frames);

        public void Push(UiScreen screen)
        {
            if (open.Contains(screen)) return;
            if (Top != null) Top.Cover(screen.IsOverlay);
            open.Add(screen);
            screen.Show(true);
            Quiet(0);
        }

        public void Pop()
        {
            if (open.Count == 0) return;
            UiScreen closing = Top;
            open.RemoveAt(open.Count - 1);
            closing.Close();
            if (Top != null) Top.Show(false);
            else SelectQuietly(null);
            Quiet(0);
        }

        public void CloseAll()
        {
            while (open.Count > 0) Pop();
        }

        internal static void SelectQuietly(GameObject target)
        {
            if (EventSystem.current == null) return;
            silent = true;
            EventSystem.current.SetSelectedGameObject(target);
            silent = false;
        }

        void Update()
        {
            KeybindManager.PollDevice();
            if (Top == null || IsQuiet) return;
            GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (selected == null || !selected.activeInHierarchy) Top.RestoreSelection();
            if (module != null && module.cancel != null && module.cancel.action.WasPressedThisFrame()) Top.Back();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear()
        {
            silent = false;
            quietUntil = -1;
        }
    }
}
