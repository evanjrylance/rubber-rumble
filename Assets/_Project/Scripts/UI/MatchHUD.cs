using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Brawler
{
    /// <summary>Everything on screen during a match, including pause and results.</summary>
    [DefaultExecutionOrder(1000)] // the markers follow the camera after it moved
    [DisallowMultipleComponent]
    public class MatchHUD : MonoBehaviour
    {
        const float TouchCardScale = 0.7f, CardGap = 16f, MashPulse = 9f;

        readonly List<FighterCard> cards = new List<FighterCard>();
        MatchManager match;
        RectTransform canvas, safe; // the whole screen, and the part without notch and home bar
        UiStack menus;
        GameObject dim;
        PauseMenuUI pausePage;
        MatchBanner banner;
        KillFeedView feed;
        MatchMarkers markers;
        ControlHints hints;
        TouchPad pad;
        PlayerInputDriver driver;
        InputAction pause;

        TMP_Text clockTitle, clockText, mashText, heldText;
        RectTransform mash, held, playerCard;
        GrabbableItem heldItem;
        float scaleBeforePause = 1f;
        int shownSecond = -1;
        bool paused, mashing, mashingFree, holding, finished, ready;

        public bool IsPaused => paused;

        public static MatchHUD Create() => new GameObject("Match HUD").AddComponent<MatchHUD>();

        void Awake()
        {
            canvas = UiKit.Canvas("HUD", transform, 10);
            safe = SafeArea.Create("Safe", canvas);
            markers = new MatchMarkers(transform);
            BuildClock();
            BuildPrompts();
            feed = new KillFeedView(safe);
            banner = new MatchBanner(canvas);

            menus = UiStack.Create("Match Menus", transform, 50);
            dim = UiKit.Dim(menus.transform, 0.72f).gameObject;
            dim.SetActive(false);
            UiScreen controls = TouchInput.IsActive ? TouchControlsUI.Create(menus) : KeybindSettingsUI.Create(menus);
            pausePage = PauseMenuUI.Create(menus, controls, SettingsUI.Create(menus));

            if (KeybindManager.Actions != null)
            {
                pause = KeybindManager.Actions.FindActionMap("Fighter").FindAction("Pause");
                pause?.Enable();
            }
            KeybindManager.Changed += RefreshKeys;
            CombatEvents.OnStrikeHit += FeelHit;
            match = MatchManager.Current;
            if (match == null) return;
            match.PhaseChanged += OnPhase;
            match.CountdownTick += OnCountdown;
            match.RoundEnded += OnRoundEnded;
            match.MatchEnded += OnMatchEnded;
            match.KillFeed += OnKillFeed;
            match.SuddenDeathStarted += OnSuddenDeath;
        }

        void OnDestroy()
        {
            pause?.Disable();
            KeybindManager.Changed -= RefreshKeys;
            CombatEvents.OnStrikeHit -= FeelHit;
            GrabbableItem.SetHighlight(null);
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            if (paused) Time.timeScale = 1f;
            if (match == null) return;
            match.PhaseChanged -= OnPhase;
            match.CountdownTick -= OnCountdown;
            match.RoundEnded -= OnRoundEnded;
            match.MatchEnded -= OnMatchEnded;
            match.KillFeed -= OnKillFeed;
            match.SuddenDeathStarted -= OnSuddenDeath;
        }

        // ------------------------------------------------------------------ construction

        void BuildClock()
        {
            RectTransform plate = UiKit.Box("Clock", safe, UiKit.Fade(UiKit.PlumDark, 0.9f), 28f).rectTransform;
            if (TouchInput.IsActive) UiKit.Place(plate, UiKit.TopLeft, new Vector2(20f, -16f), new Vector2(230f, 96f)); // the cards need the middle
            else UiKit.Place(plate, UiKit.Top, new Vector2(0f, -20f), new Vector2(250f, 96f));
            clockTitle = UiKit.Place(UiKit.Label(plate, "", 25f, UiKit.Lilac), UiKit.Top, new Vector2(0f, -8f), new Vector2(226f, 32f));
            clockText = UiKit.Place(UiKit.Label(plate, "0:00", 46f, UiKit.Cream), UiKit.Bottom, new Vector2(0f, 6f), new Vector2(226f, 52f));
        }

        void BuildPrompts()
        {
            mash = UiKit.Empty("Mash", safe);
            UiKit.Place(mash, UiKit.Bottom, new Vector2(0f, 262f), new Vector2(760f, 150f));
            TMP_Text shout = UiKit.Label(mash, "MASH!", 104f, UiKit.Yellow, TextAlignmentOptions.Center, true);
            UiKit.Place(shout, UiKit.Top, Vector2.zero, new Vector2(600f, 104f));
            mashText = UiKit.Label(mash, "", 32f, UiKit.Cream, TextAlignmentOptions.Center, true);
            UiKit.Place(mashText, UiKit.Bottom, Vector2.zero, new Vector2(760f, 42f));
            mash.gameObject.SetActive(false);

            held = UiKit.Box("Held", safe, UiKit.Yellow, 24f).rectTransform;
            heldText = UiKit.Fill(UiKit.Label(held, "", 26f, UiKit.Ink), 18f, 0f, 18f);
            held.gameObject.SetActive(false);
        }

        void BuildCards()
        {
            ready = true;
            bool touch = TouchInput.IsActive;
            RectTransform row = safe;
            if (touch)
            {
                row = UiKit.Place(UiKit.Empty("Cards", safe), UiKit.Top, new Vector2(0f, -16f), new Vector2(1600f, FighterCard.Height));
                row.localScale = Vector3.one * TouchCardScale;
            }
            int count = match.Entrants.Count;
            float step = FighterCard.Width + CardGap;
            for (int i = 0; i < count; i++)
            {
                MatchEntrant e = match.Entrants[i];
                var card = new FighterCard(row, e, match.Setup);
                float x = (i - (count - 1) * 0.5f) * step;
                card.Place(x, i * 0.08f);
                cards.Add(card);
                markers.Add(e);
                if (e.IsPlayer && touch)
                {
                    UiKit.Place(held, UiKit.Top, new Vector2(x * TouchCardScale, -30f - FighterCard.Height * TouchCardScale), new Vector2(340f, 48f));
                    playerCard = card.Root;
                }
                else if (e.IsPlayer) UiKit.Place(held, UiKit.Bottom, new Vector2(x, 24f + FighterCard.Height + 14f), new Vector2(420f, 48f));
            }
            // The banner and the prompts stay in front of the cards.
            mash.SetAsLastSibling();
            if (match.Player != null && ControlHints.AreDue) hints = new ControlHints(safe);
            RefreshKeys();
            GraphicsOptions.ApplyToCameras();
        }

        // ------------------------------------------------------------------ match events

        void OnPhase(MatchPhase phase)
        {
            if (!ready && match.Entrants.Count > 0) BuildCards();
            if (phase != MatchPhase.Countdown) return;
            clockTitle.text = match.Setup.Mode == MatchMode.Stocks ? "Stocks" : "Round " + match.Round;
            clockText.color = UiKit.Cream;
            shownSecond = -1;
        }

        void OnCountdown(int number)
        {
            if (number > 0) banner.Bang(number.ToString(), number == 3 ? UiKit.Coral : number == 2 ? UiKit.Orange : UiKit.Yellow, 0.75f);
            else banner.Bang("FIGHT!", UiKit.Teal, 0.8f, 1180f);
        }

        void OnRoundEnded(MatchEntrant winner)
        {
            if (winner == null)
            {
                banner.Announce("DRAW!", "Everybody loses. Once more, please.", UiKit.Yellow, 2.6f);
                return;
            }
            int index = winner.Index;
            if (index >= 0 && index < cards.Count) cards[index].Cheer();
            bool last = match.Setup.Mode == MatchMode.Stocks || winner.RoundWins >= match.Setup.RoundsToWin;
            string line = last ? "...and with it the match!"
                : winner.RoundWins == 1 ? "First to " + match.Setup.RoundsToWin + " takes the match"
                : winner.RoundWins + " of " + match.Setup.RoundsToWin + " rounds won";
            banner.Announce(winner.IsPlayer ? "YOU WIN THE ROUND!" : winner.Name + " wins the round!", line, winner.Color, 2.6f);
        }

        void OnSuddenDeath()
        {
            clockTitle.text = "Sudden Death";
            clockText.color = UiKit.Coral;
            banner.Announce("SUDDEN DEATH!", "The arena has had enough of you", UiKit.Coral, 2.2f);
        }

        void OnKillFeed(string sentence, MatchEntrant attacker, MatchEntrant victim) => feed.Add(sentence, attacker, victim);

        void OnMatchEnded(MatchEntrant winner)
        {
            if (paused) menus.CloseAll();
            finished = true;
            banner.Hide(true);
            GrabbableItem.SetHighlight(null);
            markers.Refresh(false);
            canvas.gameObject.SetActive(false); // the results say it all
            ResultsUI results = ResultsUI.Create(menus);
            results.Fill(match, winner);
            dim.SetActive(true);
            menus.Push(results);
        }

        // ------------------------------------------------------------------ frame

        void Update()
        {
            if (match == null) return;
            float dt = Time.unscaledDeltaTime;
            UpdatePause();
            UpdateCursor();
            UpdatePad();
            if (paused || finished) return;

            banner.Tick(dt);
            feed.Tick(dt);
            for (int i = 0; i < cards.Count; i++) cards[i].Refresh();
            bool fighting = match.Phase == MatchPhase.Fighting;
            if (hints != null && !hints.Tick(dt, fighting)) hints = null;
            UpdateClock();
            UpdatePlayer(fighting);
        }

        void LateUpdate()
        {
            if (match != null) markers.Refresh(!finished && !paused);
        }

        void UpdateClock()
        {
            int second = Mathf.FloorToInt(match.RoundTime);
            if (second == shownSecond) return;
            shownSecond = second;
            clockText.text = second / 60 + (second % 60 < 10 ? ":0" : ":") + second % 60;
        }

        void UpdatePlayer(bool fighting)
        {
            FighterCombat fighter = match.Player != null && match.Player.IsInArena && !match.Player.IsOut ? match.Player.Fighter : null;
            bool knockedOut = fighter != null && fighting && fighter.Health.IsKO;
            bool gripped = !knockedOut && fighter != null && fighting && fighter.CanAct && fighter.Grabs.IsHeld;
            bool prompt = knockedOut || gripped;
            if (prompt && gripped != mashingFree)
            {
                mashingFree = gripped;
                RefreshKeys();
            }
            if (prompt != mashing)
            {
                mashing = prompt;
                mash.gameObject.SetActive(prompt);
            }
            if (pad != null) pad.Mashing = prompt;
            if (prompt)
            {
                float size = 1f + 0.07f * Mathf.Sin(Time.unscaledTime * MashPulse * 2f);
                mash.localScale = new Vector3(size, size, 1f);
                mash.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.unscaledTime * MashPulse) * 2.5f);
            }

            GrabbableItem item = fighter != null ? HeldBy(fighter) : null;
            if (item != heldItem || holding != (item != null)) // a broken item turns into null by itself
            {
                heldItem = item;
                holding = item != null;
                RefreshHeld();
                held.gameObject.SetActive(holding);
                if (holding) UiMotion.On(held).Pop();
            }
            GrabbableItem.SetHighlight(fighting && item == null && fighter != null && fighter.CanAct ? Reachable(fighter) : null);
        }

        static GrabbableItem HeldBy(FighterCombat fighter)
        {
            for (int i = 0; i < GrabbableItem.All.Count; i++)
                if (GrabbableItem.All[i].Holder == fighter) return GrabbableItem.All[i];
            return null;
        }

        /// <summary>The item the hands would find: near the shoulders and in front.</summary>
        static GrabbableItem Reachable(FighterCombat fighter)
        {
            const float slack = 0.5f; // the fighter lunges the last bit
            float range = fighter.Grabs.Settings != null ? fighter.Grabs.Settings.Reach + slack : 1.5f;
            float cone = fighter.Grabs.Settings != null ? fighter.Grabs.Settings.Cone : 65f;
            Vector3 chest = fighter.Rig.Body(BoneId.Chest).position;
            GrabbableItem best = null;
            float nearest = range * range;
            for (int i = 0; i < GrabbableItem.All.Count; i++)
            {
                GrabbableItem item = GrabbableItem.All[i];
                if (!item.IsAvailable) continue;
                Vector3 to = item.GrabPoint - chest;
                float distance = to.sqrMagnitude;
                to.y = 0f;
                if (distance >= nearest || (to.sqrMagnitude > 0.1f && Vector3.Angle(fighter.Controller.Facing, to) > cone)) continue;
                nearest = distance;
                best = item;
            }
            return best;
        }

        void RefreshKeys()
        {
            if (!ready) return;
            if (OnTouch) mashText.text = mashingFree ? "Tap anywhere to break free" : "Tap anywhere to wake up";
            else mashText.text = KeybindManager.DisplayName("Jab") + "  " + KeybindManager.DisplayName("Cross") + "  " + KeybindManager.DisplayName("Jump") + (mashingFree ? "  to break free" : "  to wake up");
            hints?.Refresh();
            RefreshHeld();
        }

        void RefreshHeld()
        {
            if (heldItem == null) return;
            string name = heldItem.Data != null && !string.IsNullOrEmpty(heldItem.Data.DisplayName) ? heldItem.Data.DisplayName : heldItem.Item.ToString();
            if (OnTouch) heldText.text = name;
            else heldText.text = name + "   [" + KeybindManager.DisplayName("Lift") + "] throw";
        }

        // ------------------------------------------------------------------ touch

        static bool OnTouch => TouchInput.IsActive && !KeybindManager.UsingGamepad;

        /// <summary>The pad is there while the player can use it and no gamepad took over.</summary>
        void UpdatePad()
        {
            bool wanted = OnTouch && ready && match.Player != null && !paused && !finished && !GameFlow.IsBusy;
            if (pad == null)
            {
                if (!wanted) return;
                pad = TouchPad.Create(transform);
                pad.PauseTapped += Pause;
                pad.TauntArea = playerCard;
            }
            pad.Show(wanted);
            FighterCombat fighter = match.Player != null ? match.Player.Fighter : null;
            if (driver == null && fighter != null) fighter.TryGetComponent(out driver);
            pad.ShowStage(driver != null ? driver.TouchStage : GrabStage.Grab);
        }

        void FeelHit(HitInfo hit)
        {
            FighterCombat player = match != null && match.Player != null ? match.Player.Fighter : null;
            if (player != null && OnTouch && (hit.Attacker == player || hit.Target == player)) TouchHaptics.Hit(hit.Damage);
        }

        // ------------------------------------------------------------------ pause

        void UpdatePause()
        {
            if (paused && !menus.IsOpen)
            {
                Resume();
                return;
            }
            if (finished || pause == null || UiStack.IsQuiet || !pause.WasPressedThisFrame()) return;
            if (!menus.IsOpen) Pause();
            else if (KeybindManager.UsingGamepad) menus.CloseAll(); // Start closes everything, Escape goes back one page
        }

        public void Pause()
        {
            if (paused || finished || match == null || match.Phase == MatchPhase.Idle) return;
            paused = true;
            scaleBeforePause = Time.timeScale;
            Time.timeScale = 0f;
            dim.SetActive(true);
            menus.Push(pausePage);
        }

        void Resume()
        {
            paused = false;
            dim.SetActive(false);
            Time.timeScale = scaleBeforePause > 0f ? scaleBeforePause : 1f;
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused && !Application.isEditor && match != null && match.Player != null) Pause();
        }

        // The mouse punches, so the pointer stays inside the window and out of the picture during a fight.
        void UpdateCursor()
        {
            if (TouchInput.IsActive) return;
            bool free = menus.IsOpen || match.Player == null;
            if (Cursor.visible == free) return;
            Cursor.visible = free;
            Cursor.lockState = free ? CursorLockMode.None : CursorLockMode.Confined;
        }
    }
}
