using UnityEngine;

namespace Depths.Combat
{
    /// <summary>
    /// How one kind of creature fights the claw in a tug of war. Numbers only: TugDuel runs the rules.
    /// By default it pulls steadily. Its Phases add everything else, each one an asset of its own.
    /// Each profile is one asset (e.g. CrabTug.asset) in _Depth/Data/Extraction. Several species can share one.
    /// How each number is used in the physics: see "HOW THE PHYSICS WORKS" in TugDuel's header.
    ///
    /// Create one: right-click in the Project window > Create > Depths > Tug Profile.
    /// Use it: drag the asset into the Tug Profile field of a species' EnemyData.
    /// </summary>
    [CreateAssetMenu(fileName = "NewTugProfile", menuName = "Depths/Tug Profile")]
    public class TugProfile : ScriptableObject
    {
        [Header("Steady pull")]
        [Tooltip("Creature speed = the player's pull + this offset, in units per second. " +
                 "Negative = the creature fights back. Must be weaker than the claw's Pull Speed, or the player can never gain.")]
        public float steadyOffset = -2.9f;

        [Tooltip("How quickly the creature changes speed, in units per second, per second. Lower = heavier.")]
        public float creatureAcceleration = 18f;

        [Header("Phases")]
        [Tooltip("Played in this order, starting over at the end. Empty = a steady pull for the whole duel.")]
        public TugPhase[] phases = new TugPhase[0];

        [Tooltip("Seconds of steady pull at the start of the duel and between phases.")]
        public float steadyTime = 1f;

        [Header("Winning and losing")]
        [Tooltip("How far the creature must be dragged toward the sub to tear the core out, in units. " +
                 "The bar starts half full, so the same distance the other way lets it break free.")]
        public float distanceToWin = 8f;

        [Tooltip("Extra speed away from the sub while the player isn't pulling, in units per second. " +
                 "Raise it with Distance To Win, so that letting go still loses quickly. 0 = no extra speed.")]
        public float letGoSpeed = 0f;

        [Tooltip("Seconds the player has to tear the core out. When they run out, the creature breaks free. " +
                 "0 = no limit. Leave room: about 1.5 times as long as a perfect duel.")]
        [Min(0f)] public float timeLimit = 0f;

        [Header("Looks (only the art moves, the fight doesn't change; unused by a species with its own, like the worm)")]
        [Tooltip("How far the art shakes while the rope is under full load, in units.")]
        public float strainShake = 0.04f;

        [Tooltip("How far the art shakes just before a move hits, in units.")]
        public float warningShake = 0.1f;

        [Tooltip("How much bigger the art grows just before a move hits. 0.3 = 30% bigger.")]
        public float warningSwell = 0.3f;

        [Tooltip("How much smaller the art gets while tired. 0.08 = 8% smaller.")]
        public float tiredSag = 0.08f;

        [Tooltip("How far the art rattles at the biggest kick, in units. Smaller moments scale it down.")]
        public float kickShake = 0.25f;
    }
}
