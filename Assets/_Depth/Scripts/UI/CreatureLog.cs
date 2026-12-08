using System;
using System.Collections.Generic;
using Depths.Enemies;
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
    /// What an animation fires in the log's window, like the coral's bullets in its Attack. Each time the animation
    /// reaches Fire On Frame, one shot leaves Start and flies straight out of the window.
    /// An animation without a Picture fires nothing (most of them).
    /// </summary>
    [Serializable]
    public class CreatureShot
    {
        [Tooltip("The shot's picture, e.g. Art/Projectiles/enemy projectile (the coral's bullet). It is drawn at " +
                 "the creature's Picture Size, so a picture from the same 600 x 600 images keeps its size in the " +
                 "game. Empty = this animation fires nothing.")]
        public Sprite picture;

        [Tooltip("The picture of the animation's first part the shot leaves on (0 = its first picture). It fires " +
                 "each time the animation loops through it.")]
        [Min(0)]
        public int fireOnFrame;

        [Tooltip("Where the shot starts, measured like a part's Offset: in picture sizes from the window's centre " +
                 "(x right, y up). (0, 0) = the window's centre.")]
        public Vector2 start = Vector2.zero;

        [Tooltip("Which way it flies, in degrees: 0 = right, 90 = up, 180 = left.")]
        public float angle = 30f;

        [Tooltip("Each shot flies up to this many degrees off Angle, at random (like the enemy's aim error).")]
        [Min(0f)]
        public float aimError = 15f;

        [Tooltip("How fast it flies, in picture sizes per second. A 600 x 600 picture is 6 m in the game, so a " +
                 "bullet of 3 m/s (the coral's) is 0.5.")]
        [Min(0.01f)]
        public float speed = 0.5f;
    }

    /// <summary>
    /// One animation of a creature in the log ("Idle", "Attack"): its parts, how fast it plays and what it fires.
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

        [Tooltip("What it fires while it plays, e.g. the coral's bullets in its Attack. No Picture = nothing.")]
        public CreatureShot shot = new CreatureShot();
    }

    /// <summary>
    /// One creature's page in the log: its id, name, notes, stats and animations.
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

        [Tooltip("The species' EnemyData asset (Data/Enemies): its Field Notes beside the window (toughness, speed, " +
                 "touch damage, which claw, what its core is worth) are read from it, so they always match the game. " +
                 "Empty = no stats.")]
        public EnemyData stats;

        [Tooltip("How big each picture is drawn, in window heights: 1 = as tall as the window. The art is drawn " +
                 "inside 600 x 600 pictures with empty space around it, so a small creature needs more (the fish " +
                 "about 2.4), one that fills its picture about 1.")]
        [Min(0.1f)]
        public float pictureSize = 1f;

        [Tooltip("Its animations. The first one plays when its page opens (its idle), and its first pictures are " +
                 "the small window on its card in the list. The arrow inside the window goes to the next one. " +
                 "One animation = no arrow.")]
        public List<CreatureAnimation> animations = new List<CreatureAnimation>();
    }

    /// <summary>
    /// [data] CREATURE LOG: every creature of the base's Creature Log page, in the order they are listed.
    /// Only data: the BaseScreen shows it, and the Profile says which ones are unlocked (their core was extracted).
    ///
    /// To change...
    ///   - a creature's name, notes, pictures or animations:  its entry in the asset (Inspector).
    ///   - what an animation fires (the coral's bullets):     the animation's Shot, in the asset.
    ///   - a creature's stats:                                 its EnemyData asset (the entry's Stats field points to it).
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
