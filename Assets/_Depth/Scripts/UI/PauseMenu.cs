using Depths.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Depths.UI
{
    /// <summary>
    /// THE PAUSE MENU: the popup while the game is paused (Escape during the dive).
    ///   - RESUME:   back to the dive, everything exactly where it was (Escape does the same).
    ///   - END DIVE: ends the dive here and opens the results popup; the salvage is kept.
    ///
    /// Owns: showing the pause menu and its two buttons.
    /// Never does: pause, resume or end anything itself. GameFlow handles the Escape key and the freeze;
    ///       the buttons only ASK GameFlow.Resume() / GameFlow.EndDiveEarly().
    ///
    /// Visibility rule: shown while GameFlow.Current.IsPaused() (pausing is not a phase: the phase stays Diving).
    ///
    /// The layout is in _Depth/UI/Pause.uxml and its looks in Popup.uss (shared with the results popup).
    ///
    /// Setup: the PauseMenu prefab (_Depth/Prefabs/UI) in every scene with a sub: a UIDocument
    /// (Source Asset = Pause.uxml, Panel Settings assigned, Sort Order 5: above the Hud, below GameFlow's fade)
    /// and this component. The scene also needs a GameFlow.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class PauseMenu : MonoBehaviour
    {
        // Element names in Pause.uxml. If you rename an element there, change it here too.
        private const string MenuName = "pause-menu";
        private const string ResumeButtonName = "resume-button";
        private const string EndDiveButtonName = "end-dive-button";

        private VisualElement menu;

        // ---------------------------------------------------------------- Unity events

        // Start, not OnEnable: by now the UIDocument has built the menu from Pause.uxml,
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

            // A click can't be polled, so each button gets the method to run when it is clicked.
            root.Q<Button>(ResumeButtonName).clicked += Resume;
            root.Q<Button>(EndDiveButtonName).clicked += EndDive;

            menu.style.display = DisplayStyle.None;
        }

        // Visibility rule: only while the game is paused. (Update still runs while the world is frozen.)
        private void Update()
        {
            if (GameFlow.Current.IsPaused())
            {
                menu.style.display = DisplayStyle.Flex;
            }
            else
            {
                menu.style.display = DisplayStyle.None;
            }
        }

        // ---------------------------------------------------------------- Buttons

        // RESUME: only a request. GameFlow unfreezes the world and gives the sub back; Update then hides the menu.
        private void Resume()
        {
            GameFlow.Current.Resume();
        }

        // END DIVE: only a request. GameFlow ends the dive and opens the results; Update then hides the menu.
        private void EndDive()
        {
            GameFlow.Current.EndDiveEarly();
        }
    }
}
