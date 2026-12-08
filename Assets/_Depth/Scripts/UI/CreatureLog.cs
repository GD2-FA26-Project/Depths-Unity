using System;
using System.Collections.Generic;
using UnityEngine;

namespace Depths.UI
{
    /// <summary>
    /// One drawn part of a creature's animation: its pictures, played in a loop, and where it sits in the window.
    /// Most creatures are one part; the worm is five (tail, three body segments, head).
    /// </summary>
    [Serializable]
    public class CreaturePart
    {
        [Tooltip("The pictures, played in a loop (one picture = a part that stands still). E.g. the Fish prefab's " +
                 "Idle Frames.")]
        public Sprite[] frames = new Sprite[0];

        [Tooltip("Where the picture's centre sits, measured in picture sizes from the window's centre (x right, " +
                 "y up). (0, 0) = centred; (0, 0.2) = a fifth of the picture higher, e.g. for art drawn low in its " +
                 "picture like the coral.")]
        public Vector2 offset = Vector2.zero;
    }

    /// <summary>
    /// One animation of a creature in the log ("Idle", "Attack"): its parts and how fast it plays.
    /// </summary>
    [Serializable]
    public class CreatureAnimation
    {
        [Tooltip("Shown under the window and on the arrow that switches to it. E.g. \"Idle\".")]
        public string name = "Idle";

        [Tooltip("How fast the pictures play, in pictures per second. The enemies play at 8 (the boss at 5).")]
        [Min(0.1f)]
        public float framesPerSecond = 8f;

        [Tooltip("The drawn parts, drawn in this order: the last one is on top (for the worm: the tail first, the " +
                 "head last).")]
        public List<CreaturePart> parts = new List<CreaturePart>();
    }

    /// <summary>
    /// One creature's page in the log: its id, name, notes and animations.
    /// </summary>
    [Serializable]
    public class Creature
    {
        [Tooltip("What the save file remembers it by, and what extracting it unlocks: the Creature Log Id typed in " +
                 "the species' EnemyData asset (e.g. \"crab\"). Lower case, never changed once players have saves.")]
        public string id = "";

        [Tooltip("The name on its page and in the list once it is unlocked. E.g. \"Sea Pig\". Until then: ???.")]
        public string displayName = "New creature";

        [Tooltip("The journal notes on its page, shown once it is unlocked. An empty line starts a new paragraph.")]
        [TextArea(4, 12)]
        public string description = "";

        [Tooltip("How big each picture is drawn, in window heights: 1 = as tall as the window. The art is drawn " +
                 "inside 600 x 600 pictures with empty space around it, so a small creature needs more (the fish " +
                 "about 2.4), one that fills its picture about 1.")]
        [Min(0.1f)]
        public float pictureSize = 1f;

        [Tooltip("Its animations. The first one plays when its page opens (its idle), and its first pictures are " +
                 "the small window on its card in the list. The arrow beside the window goes to the next one. " +
                 "One animation = no arrow.")]
        public List<CreatureAnimation> animations = new List<CreatureAnimation>();
    }

    /// <summary>
    /// [data] CREATURE LOG: every creature of the base's Creature Log page, in the order they are listed.
    /// Only data: the BaseScreen shows it, and the Profile says which ones are unlocked (their core was extracted).
    ///
    /// To change...
    ///   - a creature's name, notes, pictures or animations:  its entry in the asset (Inspector).
    ///   - the order, or add one:                              the list in the asset. A new creature also needs its
    ///                                                         id typed in its species' EnemyData (Creature Log Id).
    ///   - how the page looks:                                 Base.uxml (creature-log-page) and Base.uss.
    ///
    /// Setup: one asset, _Depth/Data/CreatureLog/CreatureLog.asset (Create > Depths > Creature Log), assigned on the
    /// BaseScreen prefab (Creature Log field) and on DevCheats (the GameFlow prefab), for the cheat that opens every page.
    /// </summary>
    [CreateAssetMenu(fileName = "CreatureLog", menuName = "Depths/Creature Log")]
    public class CreatureLog : ScriptableObject
    {
        [Tooltip("Every creature, in the order they are listed.")]
        public List<Creature> creatures = new List<Creature>();
    }
}
