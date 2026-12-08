using System.Collections.Generic;
using Depths.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Depths.UI
{
    /// <summary>
    /// THE STORY PAGES: the journal's first entry (the story intro) and its last (the ending), on the same paper as
    /// the main menu. When the text doesn't fit on the page, it scrolls slowly up by itself after a short pause; the
    /// mouse wheel scrolls it too. No line is ever cut in half: the text is split into single lines, and each line
    /// fades out before it reaches the top or bottom edge of the text window (and fades in as it comes up from
    /// below). The button under the text (TURN THE PAGE / CLOSE THE JOURNAL) turns rust red once the end has been
    /// read.
    ///
    /// Behind the page is the real sea (SeaBackdrop, with its bubbles). How deep it is follows how far the text has
    /// scrolled (scrolling back up with the wheel brings it back): the intro sinks from the surface into the deep,
    /// the ending rises from the deep back up to the surface. After the intro the main menu takes the sea over (a
    /// quick camera move to the deepest depth the player has reached).
    ///
    /// Owns: the pages' motion (splitting the paragraphs into lines, scrolling and fading them, the gentle sway), how
    ///       deep the sea behind them is while a story shows (it asks SeaBackdrop), and the intro's leaving animation
    ///       (the page floats up and fades while the main menu sinks in).
    /// Never does: decide phases or remember that the story was read. It only ASKS GameFlow.FinishStory(): after
    ///       the intro, GameFlow marks it read and opens the main menu; after the ending, GameFlow fades to black and
    ///       reloads into the main menu.
    ///
    /// Visibility rule: the intro page shows while GameFlow's phase is StoryIntro (only in a new journal); when the
    /// phase moves on it floats away, then hides. The ending page shows while the phase is Ending (the boss is
    /// beaten); it stays until the scene reloads.
    ///
    /// The story text is in _Depth/UI/MainMenu.uxml ("story-screen": "story-intro" and "story-ending"), one Label
    /// per paragraph; its looks in MainMenu.uss ("The story page"). The paragraphs are only the source: they are
    /// swapped for lines when a page opens.
    ///
    /// Setup: on the MainMenu prefab (_Depth/Prefabs/UI), next to MainMenu and SeaBackdrop. Nothing to assign: it
    /// uses the same UIDocument and SeaBackdrop. The scene also needs a GameFlow.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class StoryScreen : MonoBehaviour
    {
        // Element names in MainMenu.uxml. Each story is one side of the page: "<name>", "<name>-viewport",
        // "<name>-text" and "<name>-button".
        private const string ScreenName = "story-screen";
        private const string PageName = "story-page";
        private const string IntroSideName = "story-intro";
        private const string EndingSideName = "story-ending";
        private const string ReadToEndClass = "menu-button--stamp";
        private const string LineClass = "story-line";
        private const string ParagraphEndClass = "story-line--paragraph-end";

        private const float PageTilt = -5f;   // degrees, as in MainMenu.uss

        [Header("Scrolling")]
        [Tooltip("Seconds the page waits before the text starts to scroll by itself.")]
        [Min(0f)]
        [SerializeField] private float scrollDelay = 4f;

        [Tooltip("How fast the text scrolls up by itself, in pixels per second (at 1920x1080).")]
        [Min(0f)]
        [SerializeField] private float scrollSpeed = 14f;

        [Tooltip("How tall the fading band is at the top and bottom of the text window, in pixels. A line is fully " +
                 "gone by the time it touches the edge.")]
        [Min(1f)]
        [SerializeField] private float fadeDistance = 48f;

        [Tooltip("How far one notch of the mouse wheel scrolls, in pixels.")]
        [SerializeField] private float wheelStep = 60f;

        [Tooltip("Seconds the end of the text has to be on the page before the button turns rust red.")]
        [Min(0f)]
        [SerializeField] private float readToEndPause = 1f;

        [Header("Page")]
        [Tooltip("How far the page drifts up and down, in pixels.")]
        [SerializeField] private float swayHeight = 8f;

        [Tooltip("How far the page rocks either way, in degrees.")]
        [SerializeField] private float swayDegrees = 1f;

        [Tooltip("Seconds for one slow drift.")]
        [Min(0.1f)]
        [SerializeField] private float swaySeconds = 12f;

        [Header("Depth")]
        [Tooltip("The intro: the sea's world Y when it opens (1 unit = 1 m; SeaBackdrop keeps it under the surface).")]
        [SerializeField] private float startY = -12f;

        [Tooltip("The intro: the sea's world Y when the end of the text is reached. DiveBackground's Deepest Y " +
                 "(-300) is as dark as it gets.")]
        [SerializeField] private float endY = -240f;

        [Tooltip("The ending: the sea's world Y when it opens (deep, where the boss was).")]
        [SerializeField] private float endingStartY = -240f;

        [Tooltip("The ending: the sea's world Y when the end of the text is reached (back up near the surface).")]
        [SerializeField] private float endingEndY = -12f;

        [Header("Leaving")]
        [Tooltip("Seconds the page takes to float away. The main menu sinks in at the same time.")]
        [Min(0.1f)]
        [SerializeField] private float leaveSeconds = 1.2f;

        [Tooltip("How far the page rises while it floats away, in pixels.")]
        [SerializeField] private float leaveRise = 900f;

        // One story: its side of the page, its parts and its text.
        private class StorySide
        {
            public VisualElement root;
            public VisualElement viewport;
            public VisualElement text;
            public Button button;
            public readonly List<string> paragraphs = new List<string>();   // the story text, from the UXML
            public float startY;   // the sea's depth at the top of the text
            public float endY;     // and at its end
        }

        private VisualElement screen;
        private VisualElement page;
        private StorySide intro;
        private StorySide ending;

        // The story showing now, and its parts (shortcuts into side).
        private StorySide side;
        private VisualElement viewport;
        private VisualElement text;
        private Button button;

        private readonly List<Label> lines = new List<Label>();          // one Label per line on the page
        private Label measurer;            // an invisible line, used to measure how wide a line of text is
        private float linesBuiltForWidth;  // the text window's width the lines were split for

        private bool showing;             // a story page is on screen
        private bool leaving;             // floating away after TURN THE PAGE
        private float shownTime;          // a Time.unscaledTime value: when the page first showed
        private float leaveStartTime;     // a Time.unscaledTime value
        private float scrollOffset;       // how far the text has moved up, in pixels
        private float endReachedTime = -1f;   // a Time.unscaledTime value, or -1 while the end isn't on the page

        private SeaBackdrop sea;

        private void Start()
        {
            if (GameFlow.Current == null)
            {
                Debug.LogError("StoryScreen: the scene needs a GameFlow.");
                enabled = false;
                return;
            }

            sea = GetComponent<SeaBackdrop>();
            VisualElement root = GetComponent<UIDocument>().rootVisualElement;
            screen = root.Q<VisualElement>(ScreenName);
            page = root.Q<VisualElement>(PageName);
            intro = FindSide(root, IntroSideName, startY, endY);
            ending = FindSide(root, EndingSideName, endingStartY, endingEndY);
            if (screen == null || page == null || intro == null || ending == null)
            {
                Debug.LogError("StoryScreen: MainMenu.uxml is missing the story pages (story-screen, story-intro, " +
                               "story-ending and their parts).");
                enabled = false;
                return;
            }

            // Hidden until Update sees the phase (GameFlow decides it in its Start, which may run after this one).
            screen.style.display = DisplayStyle.None;
        }

        // Finds one story's parts and takes its paragraphs out (they come back as lines when it opens).
        // Null if a part is missing.
        private StorySide FindSide(VisualElement root, string sideName, float fromY, float toY)
        {
            StorySide found = new StorySide();
            found.root = root.Q<VisualElement>(sideName);
            found.viewport = root.Q<VisualElement>(sideName + "-viewport");
            found.text = root.Q<VisualElement>(sideName + "-text");
            found.button = root.Q<Button>(sideName + "-button");
            if (found.root == null || found.viewport == null || found.text == null || found.button == null)
            {
                return null;
            }
            found.startY = fromY;
            found.endY = toY;

            foreach (Label paragraph in found.text.Query<Label>().ToList())
            {
                found.paragraphs.Add(paragraph.text);
            }
            found.text.Clear();
            found.text.style.paddingTop = fadeDistance;      // so the first line starts fully visible
            found.text.style.paddingBottom = fadeDistance;   // so the last line ends fully visible
            found.root.style.display = DisplayStyle.None;

            found.button.clicked += TurnPage;
            found.viewport.RegisterCallback<WheelEvent>(OnWheel);
            found.viewport.RegisterCallback<GeometryChangedEvent>(OnViewportResized);
            return found;
        }

        // Real time (unscaledTime), so the motion never depends on whether the world is frozen.
        private void Update()
        {
            // Visibility rule: the intro during StoryIntro (it floats away when the phase moves on), the ending
            // during Ending.
            GamePhase phase = GameFlow.Current.GetPhase();
            if (phase == GamePhase.StoryIntro || phase == GamePhase.Ending)
            {
                if (!showing)
                {
                    Open(phase == GamePhase.Ending ? ending : intro);
                }
            }
            else if (!showing)
            {
                return;
            }
            else if (!leaving)
            {
                leaving = true;
                leaveStartTime = Time.unscaledTime;
            }

            ScrollText();
            FollowWithSea();
            SwayPage();
            UpdateLeaving();
        }

        // Shows this story's side of the page from the top, with the sea at its starting depth (a cut: the intro
        // opens with the game, the ending behind GameFlow's black fade).
        private void Open(StorySide story)
        {
            side = story;
            viewport = story.viewport;
            text = story.text;
            button = story.button;

            showing = true;
            leaving = false;
            shownTime = Time.unscaledTime;
            scrollOffset = 0f;
            endReachedTime = -1f;
            button.RemoveFromClassList(ReadToEndClass);

            // The lines are made once the text window has its size (OnViewportResized), measured with this.
            foreach (Label line in lines)
            {
                line.RemoveFromHierarchy();
            }
            lines.Clear();
            text.Clear();
            measurer = new Label();
            measurer.AddToClassList(LineClass);
            measurer.style.position = Position.Absolute;
            measurer.style.visibility = Visibility.Hidden;
            text.Add(measurer);
            linesBuiltForWidth = 0f;

            intro.root.style.display = story == intro ? DisplayStyle.Flex : DisplayStyle.None;
            ending.root.style.display = story == ending ? DisplayStyle.Flex : DisplayStyle.None;
            page.style.opacity = 1f;
            screen.style.display = DisplayStyle.Flex;

            if (sea != null)
            {
                sea.Show(story.startY);
            }
        }

        // ---------------------------------------------------------------- Scrolling

        // After the pause, the text creeps up until its last line is at the bottom of the viewport.
        private void ScrollText()
        {
            if (!leaving && Time.unscaledTime - shownTime >= scrollDelay)
            {
                scrollOffset += scrollSpeed * Time.unscaledDeltaTime;
            }

            float maxOffset = GetMaxScroll();
            scrollOffset = Mathf.Clamp(scrollOffset, 0f, maxOffset);
            text.style.translate = new Translate(0f, -scrollOffset);
            FadeLines();

            // The button turns rust red once the end has been on the page for a moment.
            bool endOnPage = scrollOffset >= maxOffset - 1f;
            if (!endOnPage)
            {
                endReachedTime = -1f;
            }
            else if (endReachedTime < 0f)
            {
                endReachedTime = Time.unscaledTime;
            }
            else if (Time.unscaledTime - endReachedTime >= readToEndPause)
            {
                button.AddToClassList(ReadToEndClass);
            }
        }

        // How far the text can move up: its height minus the viewport's (0 if it fits, or before the first layout).
        private float GetMaxScroll()
        {
            float textHeight = text.layout.height;
            float viewportHeight = viewport.layout.height;
            if (float.IsNaN(textHeight) || float.IsNaN(viewportHeight))
            {
                return 0f;
            }
            return Mathf.Max(0f, textHeight - viewportHeight);
        }

        // Each line's opacity from where it is in the text window: 1 when it is at least fadeDistance from both
        // edges, 0 when it touches one. So a line is invisible before the window's edge could cut it.
        private void FadeLines()
        {
            float windowHeight = viewport.layout.height;
            if (float.IsNaN(windowHeight))
            {
                return;
            }

            foreach (Label line in lines)
            {
                if (float.IsNaN(line.layout.y) || float.IsNaN(line.layout.height))
                {
                    continue;   // Not laid out yet (just made): stays invisible for now.
                }
                float top = line.layout.y - scrollOffset;
                float bottom = top + line.layout.height;
                float fromEdge = Mathf.Min(top, windowHeight - bottom);
                line.style.opacity = Mathf.Clamp01(fromEdge / fadeDistance);
            }
        }

        // ---------------------------------------------------------------- Splitting into lines

        // The text window got its size (or a new one): split the paragraphs into lines that fit its width.
        private void OnViewportResized(GeometryChangedEvent change)
        {
            if (!showing || change.target != viewport)
            {
                return;   // the other story's window
            }
            float width = viewport.layout.width;
            if (float.IsNaN(width) || width <= 0f || Mathf.Approximately(width, linesBuiltForWidth))
            {
                return;
            }
            linesBuiltForWidth = width;
            BuildLines(width);
        }

        // Word wrap by hand: words go on a line until the next one would make it wider than the window.
        // The last line of each paragraph gets the paragraph gap below it.
        private void BuildLines(float width)
        {
            foreach (Label line in lines)
            {
                line.RemoveFromHierarchy();
            }
            lines.Clear();

            foreach (string paragraph in side.paragraphs)
            {
                string[] words = paragraph.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
                string current = "";
                foreach (string word in words)
                {
                    string longer = current.Length == 0 ? word : current + " " + word;
                    if (current.Length > 0 && GetTextWidth(longer) > width)
                    {
                        AddLine(current);
                        current = word;
                    }
                    else
                    {
                        current = longer;
                    }
                }
                if (current.Length > 0)
                {
                    AddLine(current).AddToClassList(ParagraphEndClass);
                }
            }
        }

        // One line of text on the page. Starts invisible; FadeLines sets its opacity.
        private Label AddLine(string words)
        {
            Label line = new Label(words);
            line.AddToClassList(LineClass);
            line.style.opacity = 0f;
            text.Add(line);
            lines.Add(line);
            return line;
        }

        // How wide this text is in the line style (font and size from MainMenu.uss).
        private float GetTextWidth(string words)
        {
            return measurer.MeasureTextSize(words, 0f, VisualElement.MeasureMode.Undefined,
                                            0f, VisualElement.MeasureMode.Undefined).x;
        }

        // The mouse wheel scrolls either way (it also keeps going by itself afterwards).
        private void OnWheel(WheelEvent wheel)
        {
            scrollOffset += Mathf.Sign(wheel.delta.y) * wheelStep;
            wheel.StopPropagation();
        }

        // ---------------------------------------------------------------- The sea behind

        // The sea moves with the text: the top of the text = the story's start depth, its end = its end depth.
        // Once the intro's page is turned the main menu moves the sea instead.
        private void FollowWithSea()
        {
            if (sea == null || leaving)
            {
                return;
            }
            float maxOffset = GetMaxScroll();
            float progress = maxOffset > 0f ? scrollOffset / maxOffset : 0f;
            sea.FollowY(Mathf.Lerp(side.startY, side.endY, progress));
        }

        // ---------------------------------------------------------------- Turning the page

        // TURN THE PAGE / CLOSE THE JOURNAL: only a request. After the intro GameFlow changes the phase to MainMenu
        // (Update then floats the page away); after the ending it fades to black and reloads the scene.
        private void TurnPage()
        {
            if (leaving)
            {
                return;
            }
            GameFlow.Current.FinishStory();
        }

        // ---------------------------------------------------------------- Motion

        // The page drifts and rocks slowly, like the main menu's. While leaving it also rises.
        private void SwayPage()
        {
            float t = Time.unscaledTime * Mathf.PI * 2f / swaySeconds;
            float y = Mathf.Sin(t) * swayHeight;
            float angle = PageTilt + Mathf.Sin(t * 0.8f + 1f) * swayDegrees;

            if (leaving)
            {
                float progress = GetLeaveProgress();
                y -= progress * progress * leaveRise;   // Slow at first, then faster.
            }

            page.style.translate = new Translate(0f, y);
            page.style.rotate = new Rotate(angle);
        }

        // 0 when the leaving starts, 1 when it's done.
        private float GetLeaveProgress()
        {
            return Mathf.Clamp01((Time.unscaledTime - leaveStartTime) / leaveSeconds);
        }

        // The page fades while it floats up (the main menu sinks in at the same time). Then the story hides.
        private void UpdateLeaving()
        {
            if (!leaving)
            {
                return;
            }

            float progress = GetLeaveProgress();
            page.style.opacity = 1f - progress;
            if (progress >= 1f)
            {
                Hide();
            }
        }

        private void Hide()
        {
            showing = false;
            leaving = false;
            screen.style.display = DisplayStyle.None;
        }
    }
}
