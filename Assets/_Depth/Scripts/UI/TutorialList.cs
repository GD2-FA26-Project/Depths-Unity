using System;
using System.Collections.Generic;
using UnityEngine;

namespace Depths.UI
{
    /// <summary>
    /// The groups of the tutorial list, top to bottom. The pause menu's Tutorial page writes a heading each time the
    /// group changes, so keep the tutorials of one group together in the list.
    /// </summary>
    public enum TutorialSection
    {
        Basics,
        Extraction,
        Duel,
        Dive,
    }

    /// <summary>
    /// One big line of a tutorial's caption: a plain part in ink and the part to remember in the stamp colour,
    /// e.g. "Fire" + "LEFT CLICK". Read from left to right.
    /// </summary>
    [Serializable]
    public class TutorialLine
    {
        [Tooltip("The plain part, in ink. E.g. \"Fire\".")]
        public string label = "";

        [Tooltip("The part to remember, big and in the stamp colour: a key, or what to watch for. E.g. \"LEFT CLICK\". " +
                 "End it with [smudge] to finish with ??? under an ink blot, for something kept secret: \"CRAB, WORM, [smudge]\".")]
        public string key = "";
    }

    /// <summary>
    /// One small tutorial: its name in the list, when it's locked, its big lines, one quiet sentence, and the
    /// animation that shows it.
    /// </summary>
    [Serializable]
    public class Tutorial
    {
        [Tooltip("The name in the list and above the caption. E.g. \"Shoot\".")]
        public string title = "New tutorial";

        [Tooltip("The group it is listed under.")]
        public TutorialSection section = TutorialSection.Basics;

        [Tooltip("The id of the upgrade that unlocks it (an id from the UpgradeTree asset, e.g. \"dash\"). " +
                 "Empty = always open.")]
        public string needsUpgrade = "";

        [Tooltip("The big lines, one or two. Players don't read: put what matters most in Key.")]
        public List<TutorialLine> lines = new List<TutorialLine>();

        [Tooltip("One short, quiet sentence under the big lines, for players who want more. May be empty.")]
        public string note = "";

        [Tooltip("The animation: a prefab with a TutorialStage on its root (see TutorialStage.cs). " +
                 "Empty = the page says the animation is coming.")]
        public TutorialStage stage;
    }

    /// <summary>
    /// [data] TUTORIAL LIST: every tutorial of the pause menu's Tutorial page, in the order they are listed.
    /// Only data: the PauseMenu shows it and decides what is locked.
    ///
    /// To change...
    ///   - a tutorial's text, lock or animation:  its entry in the asset (Inspector).
    ///   - the order, or add one:                  the list in the asset. Keep each group together.
    ///   - a new group:                            a value in TutorialSection (above).
    ///
    /// Setup: one asset, _Depth/Data/Tutorials/Tutorials.asset (Create > Depths > Tutorial List), assigned on the
    /// PauseMenu prefab.
    /// </summary>
    [CreateAssetMenu(fileName = "Tutorials", menuName = "Depths/Tutorial List")]
    public class TutorialList : ScriptableObject
    {
        [Tooltip("Every tutorial, in the order they are listed.")]
        public List<Tutorial> tutorials = new List<Tutorial>();
    }
}
