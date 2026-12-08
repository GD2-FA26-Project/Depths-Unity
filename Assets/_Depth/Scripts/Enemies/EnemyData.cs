using Depths.Combat;
using UnityEngine;

namespace Depths.Enemies
{
    /// <summary>
    /// The definition of one enemy species: how it moves, how far it sees, how hard it is to stun.
    /// Each species is one asset (e.g. Crab.asset) in _Depth/Data/Enemies.
    ///
    /// Create one: right-click in the Project window > Create > Depths > Enemy.
    /// Use it: drag the asset into the Data field of the Enemy component on that species' prefab.
    /// </summary>
    [CreateAssetMenu(fileName = "NewEnemy", menuName = "Depths/Enemy")]
    public class EnemyData : ScriptableObject
    {
        [Tooltip("Name used in the editor and in messages. (The creature log's names are in the CreatureLog asset.)")]
        public string displayName = "New Enemy";

        [Tooltip("Which page of the creature log extracting its core unlocks: a creature's Id in the CreatureLog " +
                 "asset (_Depth/Data/CreatureLog), e.g. \"crab\". Several species can share one (Crab, CrabV2). " +
                 "Empty = none.")]
        public string creatureLogId = "";

        [Header("Movement")]
        [Tooltip("Top speed while chasing, in units per second.")]
        public float moveSpeed = 2.5f;

        [Tooltip("How quickly it speeds up, slows down and recovers from knockback. Higher = snappier.")]
        public float acceleration = 6f;

        [Header("Senses")]
        [Tooltip("Starts chasing (a coral: starts shooting) when the sub comes this close, in units.")]
        public float detectionRange = 8f;

        [Tooltip("Gives up the chase (a coral: stops shooting) when the sub gets this far away, in units. " +
                 "Should be larger than Detection Range.")]
        public float loseInterestRange = 12f;

        [Header("Attack")]
        [Tooltip("Hull damage dealt to the sub when this enemy touches it.")]
        public float contactDamage = 15f;

        [Tooltip("How hard touching it pushes the sub away, in units per second.")]
        public float contactPush = 6f;

        [Tooltip("Seconds between two contact hits, so staying in contact doesn't drain the hull every frame.")]
        public float attackCooldown = 1f;

        [Header("Stun")]
        [Tooltip("How much stun it takes to stun this enemy. Each weapon hit adds its Stun value.")]
        public float stunThreshold = 100f;

        [Tooltip("How long it stays stunned, in seconds.")]
        public float stunDuration = 3f;

        [Tooltip("How fast the stun meter drains when it is not being hit, per second.")]
        public float stunDecayPerSecond = 15f;

        [Header("Extraction")]
        [Tooltip("Which claw can extract it: only an extraction weapon whose Claw Kind is this latches onto its " +
                 "core. Harpoon for most creatures; Hook for crabs and worms.")]
        public ClawKind extractedBy = ClawKind.Harpoon;

        [Tooltip("How much salvage the claw brings back when this enemy's core is extracted.")]
        public int salvageAmount = 3;

        [Tooltip("After extraction the lifeless body sinks this fast, in units per second. Walls stop it.")]
        public float sinkSpeed = 0.6f;

        [Tooltip("After extraction it darkens and crumbles to dust over this many seconds, then is gone for good.")]
        public float fadeTime = 3f;

        [Tooltip("How this species fights the claw in the tug of war. Several species can share one asset.")]
        public TugProfile tugProfile;

        [Header("Ranged Attack")]
        [Tooltip("Seconds between shots.")]
        public float coralFireRate = 3f;

        [Tooltip("Maximum random aim error in degrees.")]
        public float coralAimErrorDegrees = 15f;

        [Tooltip("Damage dealt by each coral projectile.")]
        public float coralProjectileDamage = 10f;
    }
}
