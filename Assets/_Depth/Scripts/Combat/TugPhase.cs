using UnityEngine;

namespace Depths.Combat
{
    /// <summary>The big moments of a tug of war. Each one gets a kick: the creature rattles and the screen shakes.</summary>
    public enum TugMoment
    {
        None,
        Latched,      // the claw caught the core
        SurgeDodged,  // a correct dodge: the creature is dragged in
        SurgeHit,     // a missed surge: the creature drags the sub. Its slipping back costs bar, see TugDuel.ReportMoment
        CoreOut,      // the player won
        BrokeFree,    // the creature won
    }

    /// <summary>
    /// One phase a creature can play during a tug of war. Each kind of phase is a class that extends this one,
    /// and each set of numbers is one asset in _Depth/Data/Extraction. Several creatures can share one asset.
    ///
    /// Add a kind of phase: extend TugPhase and TugPhaseRun (see DrummerPhase), with a CreateAssetMenu line.
    /// Use it: right-click in the Project window > Create > Depths, then drag the asset into the Phases list
    /// of a TugProfile. TugDuel doesn't change.
    /// </summary>
    public abstract class TugPhase : ScriptableObject
    {
        /// <summary>
        /// Starts this phase. The asset only holds numbers, because creatures share it: everything the phase
        /// has to remember while it plays goes in the TugPhaseRun it returns.
        ///
        /// Example (in TugDuel):  phaseRun = phase.Begin(this);
        /// </summary>
        /// <param name="duel">The tug of war this phase plays in.</param>
        /// <returns>The phase, playing. The duel asks it what to do every physics step until it is finished.</returns>
        public abstract TugPhaseRun Begin(TugDuel duel);
    }

    /// <summary>
    /// One phase while it plays: it decides how the creature moves, and remembers how far along it is.
    /// A plain class, not an asset. TugDuel creates one through TugPhase.Begin and drops it when it is finished.
    /// All speeds are along the rope: + toward the sub, - away from it.
    /// GetWantedSpeed replaces only the "player pull + Steady Offset" part of the creature's speed. TugDuel still
    /// takes off Let Go Speed and still keeps a slack rope from bringing the creature in (see TugDuel's header).
    /// </summary>
    public abstract class TugPhaseRun
    {
        protected readonly TugDuel duel;

        protected TugPhaseRun(TugDuel duel)
        {
            this.duel = duel;
        }

        /// <summary>Moves the phase on by one physics step. Called by TugDuel.</summary>
        public abstract void Step();

        /// <summary>
        /// The speed the creature wants right now.
        ///
        /// Example:  return playerPull + offset;   // the creature fights the player's pull
        /// Example:  return -6f;                   // the creature ignores the player's pull
        /// </summary>
        /// <param name="playerPull">The speed the player is pulling with, in units per second.</param>
        /// <returns>Wanted speed, in units per second.</returns>
        public abstract float GetWantedSpeed(float playerPull);

        /// <summary>Has this phase ended?</summary>
        /// <returns>True once it is over. The creature then goes back to its steady pull.</returns>
        public abstract bool IsFinished();

        /// <summary>
        /// How quickly the creature reaches its wanted speed. Default: the creature's normal acceleration.
        /// </summary>
        /// <returns>Units per second, per second.</returns>
        public virtual float GetAcceleration()
        {
            return duel.GetCreatureAcceleration();
        }

        /// <summary>The sub just dodged. Default: nothing happens.</summary>
        public virtual void OnDodge()
        {
        }

        /// <summary>
        /// How strongly the creature should show that something is coming. Default: not at all.
        /// </summary>
        /// <returns>0 = normal colors, 1 = fully red.</returns>
        public virtual float GetWarning()
        {
            return 0f;
        }

        /// <summary>
        /// Is the creature resting right now? It then stops shaking and sags. Default: no.
        /// </summary>
        /// <returns>True while it should look tired.</returns>
        public virtual bool IsResting()
        {
            return false;
        }
    }
}
