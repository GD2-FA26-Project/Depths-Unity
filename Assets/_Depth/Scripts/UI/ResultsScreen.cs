using Depths.Core;
using Depths.Progression;
using UnityEngine;
using UnityEngine.UIElements;

namespace Depths.UI
{
    /// <summary>
    /// THE RESULTS SCREEN: the popup after a dive: why it ended, the salvage, the deepest depth,
    /// and a RETURN TO BASE button.
    ///
    /// Owns: showing the dive's results. Reads the reason from GameFlow.GetDiveEndReason() and the
    ///       numbers from the RunState.
    /// Never does: decide anything. RETURN TO BASE only ASKS GameFlow.ReturnToBase().
    ///
    /// Visibility rule: shown while GameFlow's phase is Results or ReturningToBase (it stays up while the
    /// screen fades to black, so the fade covers it).
    ///
    /// The layout is in _Depth/UI/Results.uxml and its looks in Popup.uss (shared with the pause menu).
    ///
    /// Setup: a GameObject "ResultsScreen" with a UIDocument (Source Asset = Results.uxml, Panel Settings
    /// assigned, Sort Order 5: above the Hud, below GameFlow's fade) and this component with the RunState
    /// asset assigned. The scene also needs a GameFlow.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class ResultsScreen : MonoBehaviour
    {
        [SerializeField] private RunState run;

        //Testing Result audio
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip diveCompleteClip;

        // Element names in Results.uxml. If you rename an element there, change it here too.
        private const string ScreenName = "results-screen";
        private const string TitleLabelName = "title-label";
        private const string SalvageLabelName = "salvage-label";
        private const string DepthLabelName = "depth-label";
        private const string ReturnButtonName = "return-button";

        private VisualElement screen;
        private Label titleLabel;
        private Label salvageLabel;
        private Label depthLabel;

        private bool completionSoundPlayed;

        // ---------------------------------------------------------------- Unity events

        // Start, not OnEnable: by now the UIDocument has built the screen from Results.uxml,
        // and GameFlow has registered itself as GameFlow.Current (in its OnEnable).
        private void Start()
        {
            if (GameFlow.Current == null)
            {
                Debug.LogError("ResultsScreen: the scene needs a GameFlow.");
                enabled = false;
                return;
            }

            VisualElement root = GetComponent<UIDocument>().rootVisualElement;
            UiClickSound.Watch(root);   // every button on this screen clicks (UiClickSound.cs)
            screen = root.Q<VisualElement>(ScreenName);
            titleLabel = root.Q<Label>(TitleLabelName);
            salvageLabel = root.Q<Label>(SalvageLabelName);
            depthLabel = root.Q<Label>(DepthLabelName);

            // A click can't be polled, so the button gets the method to run when it is clicked.
            root.Q<Button>(ReturnButtonName).clicked += ReturnToBase;

            screen.style.display = DisplayStyle.None;
        }

        private void Update()
        {
            // Visibility rule: only after the dive, until the scene reloads.
            GamePhase phase = GameFlow.Current.GetPhase();
            if (phase != GamePhase.Results && phase != GamePhase.ReturningToBase)
            {
                screen.style.display = DisplayStyle.None;
                return;
            }

            screen.style.display = DisplayStyle.Flex;

            if (!completionSoundPlayed
                && GameFlow.Current.GetDiveEndReason() == DiveEndReason.ReachedExit)
            {
                audioSource.PlayOneShot(diveCompleteClip);
                completionSoundPlayed = true;
            }

            ShowWhyItEnded();
            ShowNumbers();
        }

        // ---------------------------------------------------------------- Each part of the popup

        // The title says why the dive ended. A new DiveEndReason needs its title here (CHANGE CHECKLIST).
        private void ShowWhyItEnded()
        {
            switch (GameFlow.Current.GetDiveEndReason())
            {
                case DiveEndReason.ReachedExit:
                    titleLabel.text = "DIVE COMPLETE";
                    break;
                case DiveEndReason.HullDestroyed:
                    titleLabel.text = "HULL DESTROYED";
                    break;
                case DiveEndReason.OutOfOxygen:
                    titleLabel.text = "OUT OF OXYGEN";
                    break;
                case DiveEndReason.EndedEarly:
                    titleLabel.text = "DIVE ENDED";
                    break;
                case DiveEndReason.BeatBoss:
                    titleLabel.text = "CORE EXTRACTED";   // Not shown: the story's ending follows instead.
                    break;
                default:
                    titleLabel.text = "DIVE OVER";
                    break;
            }
        }

        // Salvage is kept however the dive ended (team decision, for now).
        private void ShowNumbers()
        {
            salvageLabel.text = "Salvage: " + run.Salvage;
            depthLabel.text = "Deepest point: " + Mathf.FloorToInt(run.DeepestDepth) + " m";
        }

        // ---------------------------------------------------------------- Button

        // RETURN TO BASE: only a request. GameFlow fades to black and reloads the scene.
        private void ReturnToBase()
        {
            GameFlow.Current.ReturnToBase();
        }
    }
}
