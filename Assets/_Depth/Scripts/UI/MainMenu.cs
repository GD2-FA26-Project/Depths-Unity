using System.Collections.Generic;
using System.Globalization;
using Depths.Core;
using Depths.Progression;
using UnityEngine;
using UnityEngine.UIElements;

namespace Depths.UI
{
    /// <summary>
    /// THE MAIN MENU: a page torn from a former researcher's field journal, sinking slowly through the deep sea.
    /// Its contents are the menu: I. Continue the dive, II. Start a new journal, III. Settings, IV. Quit.
    /// The page also shows the researcher's washed-out last entry (story text, in MainMenu.uxml) and the player's
    /// own notes: the deepest depth and the banked salvage, from the Profile.
    ///
    /// Owns: the menu's motion (the page sways, bubbles rise), changing what the page says (settings, the
    ///       "Tear out every page?" check before a new journal) and the leaving animation (the page floats up and
    ///       the menu fades out).
    /// Never does: decide phases, delete the save or quit by itself. It only ASKS GameFlow.ContinueFromMainMenu(),
    ///       GameFlow.StartNewJournal() and GameFlow.QuitGame(). It only reads the Profile.
    ///
    /// Visibility rule: shown while GameFlow's phase is MainMenu. When the phase moves on (Continue), it plays its
    /// leaving animation over the base, then hides. If the scene starts without the main menu (a return from a
    /// dive, a new journal, Show Main Menu At Game Start unticked), it stays hidden. When the phase comes back to
    /// MainMenu later (BACK on the base's shore view), the page sinks back in from above, showing its front side
    /// and the player's notes as they are now.
    ///
    /// The layout is in _Depth/UI/MainMenu.uxml and its looks in MainMenu.uss. The art is in _Depth/Art/UI
    /// (menu_sea, menu_page, ink_smudge).
    ///
    /// Setup: the MainMenu prefab (_Depth/Prefabs/UI): a UIDocument (Source Asset = MainMenu.uxml, Panel Settings
    /// assigned, Sort Order 6: above the popups, below GameFlow's fade) and this component with the Profile asset
    /// assigned. The scene also needs a GameFlow.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class MainMenu : MonoBehaviour
    {
        [Tooltip("The Profile asset (in _Depth/Settings): read for the deepest depth and the banked salvage.")]
        [SerializeField] private Profile profile;

        [Header("Sinking page")]
        [Tooltip("How far the page drifts up and down, in pixels (at 1920x1080).")]
        [SerializeField] private float swayHeight = 12f;

        [Tooltip("How far the page drifts sideways, in pixels (at 1920x1080).")]
        [SerializeField] private float swayWidth = 8f;

        [Tooltip("How far the page rocks either way, in degrees, around its -5 degree tilt.")]
        [SerializeField] private float swayDegrees = 1.5f;

        [Tooltip("Seconds for one slow up-and-down drift.")]
        [Min(0.1f)]
        [SerializeField] private float swaySeconds = 10f;

        [Header("Bubbles")]
        [Tooltip("How many bubbles rise at once.")]
        [SerializeField] private int bubbleCount = 12;

        [Tooltip("The smallest and largest bubble, in pixels.")]
        [SerializeField] private Vector2 bubbleSize = new Vector2(8f, 26f);

        [Tooltip("The slowest and fastest bubble, in pixels per second.")]
        [SerializeField] private Vector2 bubbleSpeed = new Vector2(30f, 80f);

        [Header("Changing the page and leaving")]
        [Tooltip("Seconds for the text to wash out and the new text to soak in (to settings, to the new-journal " +
                 "check, and back). Half for each.")]
        [Min(0.05f)]
        [SerializeField] private float washSeconds = 0.8f;

        [Tooltip("How far the old text runs down while it washes out, in pixels.")]
        [SerializeField] private float inkRunDistance = 10f;

        [Tooltip("Seconds for the page to float away and the menu to fade out after Continue. " +
                 "Also the seconds it takes to sink back in after BACK on the base.")]
        [Min(0.05f)]
        [SerializeField] private float leaveSeconds = 1.2f;

        [Tooltip("How far up the page floats while leaving (and comes down from when it sinks back in), in pixels.")]
        [SerializeField] private float leaveRise = 900f;

        // Element names in MainMenu.uxml. If you rename an element there, change it here too.
        private const string ScreenName = "main-menu";
        private const string BubblesName = "bubbles";
        private const string PageName = "page";
        private const string FrontName = "page-front";
        private const string BackName = "page-back";
        private const string ConfirmName = "page-confirm";
        private const string DeepestLabelName = "deepest-label";
        private const string BankedLabelName = "banked-label";
        private const string ContinueButtonName = "continue-button";
        private const string NewJournalButtonName = "new-journal-button";
        private const string SettingsButtonName = "settings-button";
        private const string QuitButtonName = "quit-button";
        private const string SettingsBackButtonName = "settings-back-button";
        private const string ConfirmNewButtonName = "confirm-new-button";
        private const string CancelNewButtonName = "cancel-new-button";

        // The class each bubble gets (its look is in MainMenu.uss).
        private const string BubbleClass = "bubble";

        // The page's tilt in MainMenu.uss (.page rotate). The sway rocks around it.
        private const float PageTilt = -5f;

        // One rising bubble: its element, where it is and how fast it rises.
        private class Bubble
        {
            public VisualElement element;
            public float x;
            public float y;
            public float speed;
            public float wobbleOffset;   // so the bubbles don't all wobble in step
        }

        private VisualElement screen;
        private VisualElement bubbleLayer;
        private VisualElement page;
        private VisualElement front;
        private VisualElement back;
        private VisualElement confirm;
        private readonly List<Bubble> bubbles = new List<Bubble>();

        private bool hasShown;            // the menu was open this scene (so it leaves with an animation)
        private bool leaving;             // playing the leaving animation
        private bool hidden;              // done: hidden until the phase is MainMenu again (BACK on the base)
        private float leaveStartTime;     // a Time.unscaledTime value
        private bool arriving;            // sinking back in from above after BACK on the base (Reopen)
        private float arriveStartTime;    // a Time.unscaledTime value

        private VisualElement shownSide;  // the side the page shows now (front, back or confirm)
        private bool washing;             // changing what the page says (StartWash)
        private VisualElement washFrom;   // the side washing out
        private VisualElement washTo;     // the side soaking in
        private bool washSwapped;         // the old side is gone, the new one is showing (the second half)
        private float washStartTime;      // a Time.unscaledTime value

        // ---------------------------------------------------------------- Unity events

        // Start, not OnEnable: by now the UIDocument has built the screen from MainMenu.uxml,
        // and GameFlow has registered itself as GameFlow.Current (in its OnEnable) and loaded the Profile (Awake).
        private void Start()
        {
            if (GameFlow.Current == null || profile == null)
            {
                Debug.LogError("MainMenu: the scene needs a GameFlow, and the Profile asset must be assigned.");
                enabled = false;
                return;
            }

            VisualElement root = GetComponent<UIDocument>().rootVisualElement;
            UiClickSound.Watch(root);   // every button on this screen clicks (UiClickSound.cs)
            screen = root.Q<VisualElement>(ScreenName);
            bubbleLayer = root.Q<VisualElement>(BubblesName);
            page = root.Q<VisualElement>(PageName);
            front = root.Q<VisualElement>(FrontName);
            back = root.Q<VisualElement>(BackName);
            confirm = root.Q<VisualElement>(ConfirmName);

            // A click can't be polled, so each button gets the method to run when it is clicked.
            root.Q<Button>(ContinueButtonName).clicked += Continue;
            root.Q<Button>(NewJournalButtonName).clicked += AskNewJournal;
            root.Q<Button>(SettingsButtonName).clicked += OpenSettings;
            root.Q<Button>(QuitButtonName).clicked += Quit;
            root.Q<Button>(SettingsBackButtonName).clicked += BackToFront;
            root.Q<Button>(ConfirmNewButtonName).clicked += ConfirmNewJournal;
            root.Q<Button>(CancelNewButtonName).clicked += BackToFront;

            ShowNotes(root);
            ShowSide(front);
            MakeBubbles();

            // Hidden until Update sees the phase (GameFlow decides it in its Start, which may run after this one).
            screen.style.display = DisplayStyle.None;
        }

        // Real time (unscaledTime), so the motion never depends on whether the world is frozen.
        private void Update()
        {
            // Visibility rule: open during MainMenu; when the phase moves on, leave with an animation.
            if (GameFlow.Current.GetPhase() == GamePhase.MainMenu)
            {
                if (hidden || leaving)
                {
                    Reopen();   // Back from the base (it was shown and left before, or never shown this scene).
                }
                hasShown = true;
                screen.style.display = DisplayStyle.Flex;
            }
            else if (hidden)
            {
                return;
            }
            else if (!hasShown)
            {
                Hide();   // The scene started without the main menu.
                return;
            }
            else if (!leaving)
            {
                leaving = true;
                arriving = false;
                leaveStartTime = Time.unscaledTime;
            }

            SwayPage();
            MoveBubbles();
            UpdateWash();
            UpdateArriving();
            UpdateLeaving();
        }

        // ---------------------------------------------------------------- What the page shows

        // The player's notes at the bottom of the page. A new journal (nothing found yet) has none.
        private void ShowNotes(VisualElement root)
        {
            Label deepestLabel = root.Q<Label>(DeepestLabelName);
            Label bankedLabel = root.Q<Label>(BankedLabelName);
            bool hasNotes = profile.DeepestDepth > 0f || profile.BankedSalvage > 0;
            deepestLabel.style.display = hasNotes ? DisplayStyle.Flex : DisplayStyle.None;
            bankedLabel.style.display = hasNotes ? DisplayStyle.Flex : DisplayStyle.None;

            deepestLabel.text = "deepest yet: " + Mathf.RoundToInt(profile.DeepestDepth) + " m";
            bankedLabel.text = "banked: " + profile.BankedSalvage.ToString("N0", CultureInfo.InvariantCulture);
        }

        // Shows one side of the page (front, back or confirm) at once and hides the other two.
        private void ShowSide(VisualElement side)
        {
            shownSide = side;
            front.style.display = side == front ? DisplayStyle.Flex : DisplayStyle.None;
            back.style.display = side == back ? DisplayStyle.Flex : DisplayStyle.None;
            confirm.style.display = side == confirm ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // ---------------------------------------------------------------- Buttons

        // Whether a click should be ignored: the page is changing, or the menu is still sinking in or already leaving.
        private bool IsBusy()
        {
            return washing || arriving || leaving;
        }

        private void Continue()
        {
            if (IsBusy())
            {
                return;
            }
            GameFlow.Current.ContinueFromMainMenu();   // Update sees the new phase and plays the leaving animation.
        }

        private void AskNewJournal()
        {
            if (IsBusy())
            {
                return;
            }
            StartWash(confirm);
        }

        private void ConfirmNewJournal()
        {
            if (IsBusy())
            {
                return;
            }
            GameFlow.Current.StartNewJournal();   // Deletes the save and reloads the scene.
        }

        private void OpenSettings()
        {
            if (IsBusy())
            {
                return;
            }
            StartWash(back);
        }

        private void BackToFront()
        {
            if (IsBusy())
            {
                return;
            }
            StartWash(front);
        }

        private void Quit()
        {
            if (IsBusy())
            {
                return;
            }
            GameFlow.Current.QuitGame();
        }

        // ---------------------------------------------------------------- Motion

        // The page drifts and rocks slowly, like paper sinking through still water. While leaving it also rises.
        private void SwayPage()
        {
            float t = Time.unscaledTime * Mathf.PI * 2f / swaySeconds;
            float x = Mathf.Sin(t * 0.7f) * swayWidth;
            float y = Mathf.Sin(t) * swayHeight;
            float angle = PageTilt + Mathf.Sin(t * 0.8f + 1f) * swayDegrees;

            if (leaving)
            {
                float progress = GetLeaveProgress();
                y -= progress * progress * leaveRise;   // Slow at first, then faster.
            }
            else if (arriving)
            {
                float stillToGo = 1f - GetArriveProgress();
                y -= stillToGo * stillToGo * leaveRise;   // Fast at first, then settles into place.
            }

            page.style.translate = new Translate(x, y);
            page.style.rotate = new Rotate(angle);
        }

        // Makes the bubbles, spread over the screen at random heights.
        private void MakeBubbles()
        {
            for (int i = 0; i < bubbleCount; i++)
            {
                float size = Random.Range(bubbleSize.x, bubbleSize.y);
                VisualElement element = new VisualElement();
                element.AddToClassList(BubbleClass);
                element.pickingMode = PickingMode.Ignore;
                element.style.width = size;
                element.style.height = size;
                element.style.borderTopLeftRadius = size / 2f;
                element.style.borderTopRightRadius = size / 2f;
                element.style.borderBottomLeftRadius = size / 2f;
                element.style.borderBottomRightRadius = size / 2f;
                bubbleLayer.Add(element);

                Bubble bubble = new Bubble();
                bubble.element = element;
                bubble.x = Random.Range(0f, 1920f);
                bubble.y = Random.Range(0f, 1080f);
                bubble.speed = Random.Range(bubbleSpeed.x, bubbleSpeed.y);
                bubble.wobbleOffset = Random.Range(0f, 10f);
                bubbles.Add(bubble);
            }
        }

        // Each bubble rises and wobbles a little; one that leaves the top starts again below the bottom.
        private void MoveBubbles()
        {
            float width = GetLayerSize(bubbleLayer.layout.width, 1920f);
            float height = GetLayerSize(bubbleLayer.layout.height, 1080f);

            foreach (Bubble bubble in bubbles)
            {
                bubble.y -= bubble.speed * Time.unscaledDeltaTime;
                if (bubble.y < -40f)
                {
                    bubble.y = height + 40f;
                    bubble.x = Random.Range(0f, width);
                }

                float wobble = Mathf.Sin(Time.unscaledTime * 1.5f + bubble.wobbleOffset) * 6f;
                bubble.element.style.left = bubble.x + wobble;
                bubble.element.style.top = bubble.y;
            }
        }

        // The layer's size once UI Toolkit has laid it out; before that (NaN or 0), the 1920x1080 reference size.
        private static float GetLayerSize(float laidOutSize, float fallback)
        {
            if (float.IsNaN(laidOutSize) || laidOutSize <= 0f)
            {
                return fallback;
            }
            return laidOutSize;
        }

        // ---------------------------------------------------------------- Changing what the page says

        // Changes what the page says (to settings, to the new-journal check, and back), like ink in water:
        // the old text runs down and washes out, then the new text soaks in. The page itself doesn't move.
        private void StartWash(VisualElement side)
        {
            washing = true;
            washFrom = shownSide;
            washTo = side;
            washSwapped = false;
            washStartTime = Time.unscaledTime;
        }

        private void UpdateWash()
        {
            if (!washing)
            {
                return;
            }

            float progress = Mathf.Clamp01((Time.unscaledTime - washStartTime) / washSeconds);

            if (progress < 0.5f)
            {
                // First half: the old text fades and runs a little downward.
                float washedOut = Mathf.SmoothStep(0f, 1f, progress * 2f);
                washFrom.style.opacity = 1f - washedOut;
                washFrom.style.translate = new Translate(0f, washedOut * inkRunDistance);
                return;
            }

            if (!washSwapped)
            {
                washSwapped = true;
                washFrom.style.opacity = 1f;
                washFrom.style.translate = new Translate(0f, 0f);
                ShowSide(washTo);
            }

            // Second half: the new text soaks in, settling the last few pixels into place.
            float soakedIn = Mathf.SmoothStep(0f, 1f, progress * 2f - 1f);
            washTo.style.opacity = soakedIn;
            washTo.style.translate = new Translate(0f, (1f - soakedIn) * -inkRunDistance * 0.5f);

            if (progress >= 1f)
            {
                washing = false;
                washTo.style.opacity = 1f;
                washTo.style.translate = new Translate(0f, 0f);
            }
        }

        // ---------------------------------------------------------------- Leaving

        // 0 when the leaving starts, 1 when it's done.
        private float GetLeaveProgress()
        {
            return Mathf.Clamp01((Time.unscaledTime - leaveStartTime) / leaveSeconds);
        }

        // The whole menu fades out while the page floats up (SwayPage); then it hides for good.
        private void UpdateLeaving()
        {
            if (!leaving)
            {
                return;
            }

            float progress = GetLeaveProgress();
            screen.style.opacity = 1f - progress;
            if (progress >= 1f)
            {
                Hide();
            }
        }

        // Hidden until the phase is MainMenu again (only BACK on the base does that; at game start it opens once).
        private void Hide()
        {
            hidden = true;
            screen.style.display = DisplayStyle.None;
        }

        // ---------------------------------------------------------------- Coming back (BACK on the base)

        // The phase is MainMenu again: the page sinks back in from above (UpdateArriving), on its front side,
        // with the player's notes as they are now (salvage may have been spent on upgrades since).
        private void Reopen()
        {
            hidden = false;
            leaving = false;
            washing = false;
            arriving = true;
            arriveStartTime = Time.unscaledTime;
            screen.style.opacity = 0f;
            ShowNotes(GetComponent<UIDocument>().rootVisualElement);
            ShowSide(front);
        }

        // 0 when the page starts sinking back in, 1 when it's in place.
        private float GetArriveProgress()
        {
            return Mathf.Clamp01((Time.unscaledTime - arriveStartTime) / leaveSeconds);
        }

        // The whole menu fades in while the page comes down into place (SwayPage).
        private void UpdateArriving()
        {
            if (!arriving)
            {
                return;
            }

            float progress = GetArriveProgress();
            screen.style.opacity = progress;
            if (progress >= 1f)
            {
                arriving = false;
            }
        }
    }
}
