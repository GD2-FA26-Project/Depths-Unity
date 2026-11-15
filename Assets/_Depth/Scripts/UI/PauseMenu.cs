using Depths.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Depths.UI
{
    /// <summary>
    /// THE PAUSE MENU: the popup while the game is paused (Escape during the dive), and the controls page.
    ///   Pause menu page:
    ///     - RESUME:    back to the dive, everything exactly where it was (Escape does the same).
    ///     - CONTROLS:  opens the controls page.
    ///     - MAP:       opens the map (a screen of its own: the MapScreen).
    ///     - END DIVE:  ends the dive here and opens the results popup; the salvage is kept.
    ///   Controls page: the list of every key. CLOSE (or Escape) goes back to the menu, or to the dive when the page
    ///     opened by itself (GameFlow opens it the first time the player takes over the sub).
    ///
    /// Owns: showing the pause menu page and the controls page, and their buttons.
    /// Never does: pause, resume, switch pages or end anything itself. GameFlow handles the keys, the freeze and
    ///       which page shows; the buttons only ASK GameFlow (Resume, OpenPausePage, ClosePausePage, EndDiveEarly).
    ///
    /// Visibility rule: the menu page while GameFlow.Current.GetPausePage() is Menu, the controls page while it is
    /// Controls (pausing is not a phase: the phase stays Diving).
    ///
    /// To change...
    ///   - the buttons, the list of keys:  _Depth/UI/Pause.uxml (the keys are typed in by hand: see "Change or add
    ///                                     a key" in ARCHITECTURE.md). A new button also needs a line in Start.
    ///   - how it looks:                   Popup.uss (shared with the results popup).
    ///
    /// Setup: the PauseMenu prefab (_Depth/Prefabs/UI) in every scene with a sub: a UIDocument
    /// (Source Asset = Pause.uxml, Panel Settings assigned, Sort Order 5: above the Hud, below GameFlow's fade),
    /// and this component. The scene also needs a GameFlow, and the MapScreen prefab for the MAP button.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class PauseMenu : MonoBehaviour
    {
        // Element names in Pause.uxml. If you rename an element there, change it here too.
        private const string MenuName = "pause-menu";
        private const string ControlsPageName = "controls-page";
        private const string ResumeButtonName = "resume-button";
        private const string ControlsButtonName = "controls-button";
        private const string MapButtonName = "map-button";
        private const string EndDiveButtonName = "end-dive-button";
        private const string ControlsCloseButtonName = "controls-close-button";

        private VisualElement menu;
        private VisualElement controlsPage;

        // ---------------------------------------------------------------- Unity events

        // Start, not OnEnable: by now the UIDocument has built the pages from Pause.uxml,
        // and GameFlow has registered itself as GameFlow.Current (in its OnEnable).
        private void Start()
        {
            if (GameFlow.Current == null)
            {
                Debug.LogError("PauseMenu: the scene needs a GameFlow.");
                enabled = false;
                return;
            }

            VisualElement root = GetComponent<UIDocument>().rootVisualElement;
            menu = root.Q<VisualElement>(MenuName);
            controlsPage = root.Q<VisualElement>(ControlsPageName);

            // A click can't be polled, so each button gets the method to run when it is clicked.
            root.Q<Button>(ResumeButtonName).clicked += Resume;
            root.Q<Button>(ControlsButtonName).clicked += OpenControls;
            root.Q<Button>(MapButtonName).clicked += OpenMap;
            root.Q<Button>(EndDiveButtonName).clicked += EndDive;
            root.Q<Button>(ControlsCloseButtonName).clicked += ClosePage;

            ShowOnlyWhen(menu, false);
            ShowOnlyWhen(controlsPage, false);
        }

        // Visibility rule: each page only while it is GameFlow's pause page. (Update still runs while the world is frozen.)
        private void Update()
        {
            PausePage page = GameFlow.Current.GetPausePage();
            ShowOnlyWhen(menu, page == PausePage.Menu);
            ShowOnlyWhen(controlsPage, page == PausePage.Controls);
        }

        // Shows the element if 'shown' is true, hides it otherwise.
        private static void ShowOnlyWhen(VisualElement element, bool shown)
        {
            if (shown)
            {
                element.style.display = DisplayStyle.Flex;
            }
            else
            {
                element.style.display = DisplayStyle.None;
            }
        }

        // ---------------------------------------------------------------- Buttons
        // Every button is only a request: GameFlow changes the page (or ends the pause), and Update then shows
        // the right page.

        // RESUME: GameFlow unfreezes the world and gives the sub back.
        private void Resume()
        {
            GameFlow.Current.Resume();
        }

        // CONTROLS: the controls page. Its CLOSE comes back here.
        private void OpenControls()
        {
            GameFlow.Current.OpenPausePage(PausePage.Controls);
        }

        // MAP: the map (the MapScreen shows itself). Its CLOSE comes back here.
        private void OpenMap()
        {
            GameFlow.Current.OpenPausePage(PausePage.Map);
        }

        // END DIVE: GameFlow ends the dive and opens the results.
        private void EndDive()
        {
            GameFlow.Current.EndDiveEarly();
        }

        // CLOSE on the controls page: back to the menu, or to the dive if the pause started on this page.
        private void ClosePage()
        {
            GameFlow.Current.ClosePausePage();
        }
    }
}
