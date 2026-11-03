using Depths.Enemies;
using Depths.Player;
using UnityEngine;

namespace Depths.Combat
{
    /// <summary>
    /// THE RULES OF ONE TUG OF WAR. A plain class, not a component: the Claw creates one when it latches
    /// and calls Step every physics step until the duel is won or lost.
    ///
    /// Owns: how fast the creature moves, how hard the rope pulls the sub, the tug bar, and which phase plays.
    /// Never does: hold tuning numbers (the claw's are in WeaponData, the creature's in TugProfile and its
    ///       phases), know what a phase does (see TugPhase), decide what happens when the duel ends (the Claw
    ///       does) or draw anything.
    ///
    /// The sub keeps its normal controls. The fight comes from two rules:
    ///   - The creature's speed along the rope is the speed the player is pulling with, plus an offset.
    ///     It uses the keys, not the sub's real speed, so that pulling can change the rope's length.
    ///     While the player isn't pulling, Let Go Speed is taken off too, so letting go loses quickly.
    ///   - When the rope is stretched past its length it pulls the sub back. While the player pulls away,
    ///     the sub recovers faster (Recovery Boost), so a yank doesn't leave the rope slack for long.
    /// By default the creature pulls steadily (Steady Offset). The phases in its TugProfile play in order,
    /// with Steady Time between them, and each one decides how the creature moves while it plays.
    /// The bar follows where the creature really went, measured from its core, while the rope is tight.
    /// So walls count too: a creature held still by a wall moves the bar neither way.
    /// </summary>
    public class TugDuel
    {
        // The rope counts as tight from this fraction of its length.
        private const float TightFraction = 0.995f;

        // The player counts as pulling when steering this directly away from the creature (about 60 degrees).
        private const float PullingDot = 0.5f;

        // The rope force that counts as full load, for what the player sees (rope, creature shaking).
        private const float FullLoadForce = 22f;

        private readonly Submarine sub;
        private readonly Enemy enemy;
        private readonly Transform core;
        private readonly Rigidbody2D coreBody;   // the moving part the core sits on (a worm's core can be far from its head)
        private readonly WeaponData weapon;
        private readonly TugProfile profile;
        private readonly float ropeLength;

        private float creatureSpeed;             // along the rope, units per second: + toward the sub, - away from it
        private float progress = 0.5f;           // 0 = it breaks free, 1 = core torn out
        private Vector2 lastCorePosition;
        private float ropeForce;                 // how hard the rope pulled the sub in the last step

        private TugPhaseRun phaseRun;           // the phase playing now, null during the steady pull
        private int nextPhase;                   // where we are in the profile's Phases list
        private float steadyTimeLeft;            // seconds of steady pull before the next phase
        private int seenDodges;                  // the sub's dodge count, to notice a new dodge
        private TugMoment moment;                // what just happened, until the Claw takes it

        /// <summary>
        /// Starts a duel. The rope's length is the distance right now, but never less than the claw's Min Rope Length.
        ///
        /// Example (in Claw):  duel = new TugDuel(sub, enemy, core, weapon);
        /// </summary>
        /// <param name="sub">The sub on the near end of the rope.</param>
        /// <param name="enemy">The creature. Must have a TugProfile in its EnemyData.</param>
        /// <param name="core">The core the claw latched onto: the far end of the rope.</param>
        /// <param name="weapon">The claw weapon: the rope's numbers come from here.</param>
        public TugDuel(Submarine sub, Enemy enemy, Transform core, WeaponData weapon)
        {
            this.sub = sub;
            this.enemy = enemy;
            this.core = core;
            this.weapon = weapon;

            profile = enemy.GetTugProfile();
            coreBody = core.GetComponentInParent<Rigidbody2D>();
            lastCorePosition = GetCorePosition();
            ropeLength = Mathf.Max(Vector2.Distance(sub.GetPhysicsPosition(), lastCorePosition), weapon.minRopeLength);
            steadyTimeLeft = profile.steadyTime;
            seenDodges = sub.GetDodgeCount();
        }

        /// <summary>
        /// Runs the duel for one physics step. Call it from FixedUpdate.
        ///
        /// Example (in Claw):  duel.Step();
        /// </summary>
        public void Step()
        {
            Vector2 corePosition = GetCorePosition();
            Vector2 fromCore = sub.GetPhysicsPosition() - corePosition;
            float distance = fromCore.magnitude;
            if (distance < 0.01f)
            {
                return; // Exactly on top of each other: there is no rope direction.
            }
            Vector2 awayFromCore = fromCore / distance;

            UpdateProgress(corePosition, awayFromCore, distance);
            UpdatePhase();
            MoveCreature(awayFromCore, distance);
            PullSub(awayFromCore, distance);
        }

        /// <summary>
        /// The tug bar, for showing it on screen.
        /// </summary>
        /// <returns>0 to 1. Starts at 0.5. 0 = the creature breaks free, 1 = the core is torn out.</returns>
        public float GetProgress()
        {
            return progress;
        }

        /// <summary>Has the player torn the core out?</summary>
        /// <returns>True once the bar is full. The Claw then ends the duel.</returns>
        public bool IsWon()
        {
            return progress >= 1f;
        }

        /// <summary>Has the creature broken free?</summary>
        /// <returns>True once the bar is empty. The Claw then ends the duel.</returns>
        public bool IsLost()
        {
            return progress <= 0f;
        }

        /// <summary>
        /// Tells the duel a big moment just happened, so the Claw can show it. Phases call this.
        ///
        /// Example (in DrummerPhase):  duel.ReportMoment(TugMoment.SurgeHit);
        /// </summary>
        /// <param name="newMoment">What just happened.</param>
        public void ReportMoment(TugMoment newMoment)
        {
            moment = newMoment;
        }

        /// <summary>
        /// Picks up the last big moment. Each moment is handed out once.
        ///
        /// Example (in Claw):  PlayMoment(duel.TakeMoment());
        /// </summary>
        /// <returns>What just happened, or TugMoment.None.</returns>
        public TugMoment TakeMoment()
        {
            TugMoment taken = moment;
            moment = TugMoment.None;
            return taken;
        }

        /// <summary>The rope's length without any stretch, for drawing the rope.</summary>
        /// <returns>Length in units. It stays the same for the whole duel.</returns>
        public float GetRopeLength()
        {
            return ropeLength;
        }

        /// <summary>How hard the rope pulled the sub in the last physics step, for showing the strain.</summary>
        /// <returns>0 when the rope isn't stretched, 1 at full load.</returns>
        public float GetRopeLoad()
        {
            return Mathf.Min(ropeForce / FullLoadForce, 1f);
        }

        /// <summary>The creature's steady pull, for phases that build on it.</summary>
        /// <returns>Steady Offset from its TugProfile, in units per second.</returns>
        public float GetSteadyOffset()
        {
            return profile.steadyOffset;
        }

        /// <summary>The creature's normal acceleration, for phases that build on it.</summary>
        /// <returns>Creature Acceleration from its TugProfile, in units per second, per second.</returns>
        public float GetCreatureAcceleration()
        {
            return profile.creatureAcceleration;
        }

        /// <summary>
        /// How long until the player can dodge again. Phases use it to keep a correct dodge from being blocked.
        /// </summary>
        /// <returns>Seconds. 0 when the dodge is ready.</returns>
        public float GetDodgeCooldownLeft()
        {
            return sub.GetDodgeCooldownLeft();
        }

        // ---------------------------------------------------------------- One step

        // Moves the bar by how far the core really went since the last step. A slack rope moves nothing.
        private void UpdateProgress(Vector2 corePosition, Vector2 awayFromCore, float distance)
        {
            if (distance >= ropeLength * TightFraction)
            {
                float moved = Vector2.Dot(corePosition - lastCorePosition, awayFromCore);
                progress = Mathf.Clamp01(progress + moved / (2f * profile.distanceToWin));
            }
            lastCorePosition = corePosition;
        }

        // Plays the current phase. Without one the creature pulls steadily, until the next phase is due.
        private void UpdatePhase()
        {
            bool dodged = sub.GetDodgeCount() != seenDodges;
            seenDodges = sub.GetDodgeCount();

            if (phaseRun == null)
            {
                steadyTimeLeft -= Time.fixedDeltaTime;
                if (steadyTimeLeft <= 0f && profile.phases.Length > 0)
                {
                    phaseRun = profile.phases[nextPhase].Begin(this);
                    nextPhase = (nextPhase + 1) % profile.phases.Length;
                }
            }
            else
            {
                if (dodged)
                {
                    phaseRun.OnDodge();
                }
                phaseRun.Step();
                if (phaseRun.IsFinished())
                {
                    phaseRun = null;
                    steadyTimeLeft = profile.steadyTime;
                }
            }

            if (phaseRun == null)
            {
                enemy.ShowTugLooks(0f, GetRopeLoad(), false);
            }
            else
            {
                enemy.ShowTugLooks(phaseRun.GetWarning(), GetRopeLoad(), phaseRun.IsResting());
            }
        }

        // The creature's speed changes gradually, so it has weight. It never swims toward the sub on a
        // slack rope: it can only be dragged in by a tight one.
        private void MoveCreature(Vector2 awayFromCore, float distance)
        {
            float pull = GetPull(awayFromCore);
            if (pull > PullingDot)
            {
                sub.BoostAccelerationThisStep(weapon.recoveryBoost);
            }

            float playerPull = weapon.pullSpeed * pull;
            float targetSpeed = playerPull + profile.steadyOffset;
            float acceleration = profile.creatureAcceleration;
            if (phaseRun != null)
            {
                targetSpeed = phaseRun.GetWantedSpeed(playerPull);
                acceleration = phaseRun.GetAcceleration();
            }

            targetSpeed -= profile.letGoSpeed * (1f - pull);
            if (distance < ropeLength)
            {
                targetSpeed = Mathf.Min(0f, targetSpeed);
            }

            creatureSpeed = Mathf.MoveTowards(creatureSpeed, targetSpeed, acceleration * Time.fixedDeltaTime);
            enemy.MoveInTug(awayFromCore * creatureSpeed);
        }

        // How directly the player is steering away from the creature: 1 = straight away, 0 = sideways or no keys.
        private float GetPull(Vector2 awayFromCore)
        {
            Vector2 steering = sub.GetMoveInput();
            if (steering == Vector2.zero)
            {
                return 0f;
            }
            return Mathf.Max(0f, Vector2.Dot(steering.normalized, awayFromCore));
        }

        // A stretched rope slows the sub down like a spring. The stiffness is per fraction of the rope's
        // length, so short and long ropes feel the same. The rope can't stretch past Max Stretch at all.
        private void PullSub(Vector2 awayFromCore, float distance)
        {
            ropeForce = 0f;
            float stretch = distance / ropeLength - 1f;
            if (stretch <= 0f)
            {
                return;
            }

            float subSpeedAway = Vector2.Dot(sub.GetVelocity(), awayFromCore);
            float pullBack = weapon.ropeStiffness * stretch
                + weapon.ropeDamping * Mathf.Max(subSpeedAway - creatureSpeed, 0f);
            ropeForce = pullBack;
            float change = pullBack * Time.fixedDeltaTime;

            float longestDistance = ropeLength * (1f + weapon.maxStretch);
            float fastestAway = creatureSpeed + (longestDistance - distance) / Time.fixedDeltaTime;
            change = Mathf.Max(change, subSpeedAway - fastestAway);

            sub.AddVelocity(-awayFromCore * change);
        }

        // Where the core really is in the physics world. A transform's position can lag behind
        // while a moving part is smoothed for drawing (Interpolate).
        private Vector2 GetCorePosition()
        {
            Vector2 offsetOnPart = core.position - coreBody.transform.position;
            return coreBody.position + offsetOnPart;
        }
    }
}
