using Depths.Enemies;
using Depths.Player;
using UnityEngine;

namespace Depths.Combat
{
    /// <summary>
    /// THE RULES OF ONE TUG OF WAR. A plain class, not a component: the Claw creates one when it latches
    /// and calls Step every physics step until the duel is won or lost.
    ///
    /// Owns: how fast the creature moves, how hard the rope pulls the sub, the tug bar, the time limit,
    ///       and which phase plays.
    /// Never does: hold tuning numbers (the claw's are in WeaponData, the creature's in TugProfile and its
    ///       phases), know what a phase does (see TugPhase), decide what happens when the duel ends (the Claw
    ///       does) or draw anything.
    ///
    /// ---------------------------------------------------------------- HOW THE PHYSICS WORKS
    ///
    /// Everything happens on one line: the rope, from the core to the sub. Speeds along it are
    /// + toward the sub and - away from it. Sideways movement is left alone by every rule below.
    ///
    /// THE ROPE
    ///   - Its length is fixed when the claw latches: the distance at that moment, but at least Min Rope Length.
    ///     It never changes during the duel. Only the distance between the sub and the core changes.
    ///   - Stretch = distance / length - 1. At 0 or below the rope is slack and does nothing.
    ///   - It counts as tight from 99.5% of its length (TightFraction). Only a tight rope moves the bar.
    ///   - It works like a one-way spring on the sub only: it pulls the sub, never pushes it,
    ///     and never pulls the creature at all.
    ///
    /// THE CREATURE (MoveCreature)
    ///   Its velocity is set directly every step (Enemy.MoveInTug), it is not pushed by forces.
    ///   Walls still stop it as usual.
    ///     pull         = how directly the keys point away from the core: 1 = straight away, 0 = sideways or no keys
    ///     player pull  = Pull Speed (claw) * pull
    ///     wanted speed = player pull + Steady Offset                    (a playing phase replaces this line)
    ///     wanted speed = wanted speed - Let Go Speed * (1 - pull)       (letting go loses quickly)
    ///     slack rope   : wanted speed is capped at 0, so it never swims toward the sub on its own
    ///     speed        = moves toward wanted speed by Creature Acceleration per second, so it has weight
    ///   It reads the keys, not the sub's real speed, so a sub held back by the rope still counts as pulling.
    ///   Steady Offset is negative, so even at full pull the creature only comes in at Pull Speed + Steady Offset.
    ///   The one exception: while a phase moves the creature freely (a charge), it takes the phase's velocity
    ///   exactly, in any direction, and none of the lines above apply.
    ///
    /// THE SUB (PullSub)
    ///   The sub keeps its normal controls and its own physics. The rope only changes its velocity while stretched:
    ///     pull back = Rope Stiffness * stretch + Rope Damping * (how fast the gap is growing, 0 if it isn't)
    ///     the sub's velocity toward the core grows by pull back * step time
    ///   Stiffness is per fraction of the length, so short and long ropes feel the same. Damping calms the bouncing.
    ///   Then a hard limit: the sub may move away no faster than the core plus what is left before Max Stretch,
    ///   so the rope never stretches past Max Stretch. This is what makes a creature's surge yank the sub.
    ///   While the player pulls (pull above 0.5, about 60 degrees), the sub's acceleration is multiplied by
    ///   Recovery Boost, so it gets back up to speed quickly after a yank.
    ///
    /// THE TUG BAR (UpdateProgress)
    ///   Starts at 0.5. In each step the rope is tight, it reads how far the core really went toward the sub,
    ///   but it only counts new ground:
    ///     - The core slips back while the player pulls (pull above 0.5): the bar stays, and Distance Behind
    ///       remembers how far it slipped.
    ///     - The core comes in: it first makes up Distance Behind (back to old ground gains nothing),
    ///       only the rest counts.
    ///     - The core slips back while the player isn't pulling, or during a missed surge (from SurgeHit until
    ///       the creature eases off): it counts in full.
    ///     bar = bar + counted movement / (2 * Distance To Win)
    ///   So small tugs never cost bar while the player pulls, and their back and forth never earns any either.
    ///   Distance To Win toward the sub tears the core out, and the same distance away lets it break free.
    ///   It is measured from the core's real physics position, with one exception for walls: the rope is a
    ///   straight line, so it can drag a creature into a wall that stands between it and the sub. Toward the sub,
    ///   the bar counts the larger of the real movement and what the rope rules asked for (last step's creature
    ///   speed), so a creature pinned against a wall still loses ground as if the wall weren't there. Not after a
    ///   free move (a charge) and not while the creature holds on by itself (Enemy.IsHoldingOn: the coral before
    ///   it comes loose). Away from the sub only real movement counts, so a wall behind it costs the player nothing.
    ///   While the rope is slack, the core's movement is thrown away.
    ///   The direct changes: a phase can take a share of the bar for a hit that moves nothing (LoseBar), or give
    ///   a share as a reward for a correct answer (GainBar).
    ///
    /// TIME LIMIT (GetTimeLeft)
    ///   With a Time Limit in the TugProfile, the clock runs every step, never paused. When it runs out the duel
    ///   is lost, the same as an empty bar. 0 = no limit.
    ///
    /// ROPE LOAD (GetRopeLoad)
    ///   The last pull back / FullLoadForce, capped at 1. Only for looks (rope, creature shaking), changes nothing.
    ///
    /// PHASES (UpdatePhase)
    ///   Steady Time of steady pull, then the next phase in the TugProfile's list, then steady again, and so on,
    ///   starting over at the end of the list. A playing phase picks the creature's wanted speed and acceleration
    ///   (see TugPhaseRun). The Let Go Speed and slack rope rules above still apply after it, unless the phase
    ///   moves the creature freely.
    ///
    /// ONE STEP, in order: bar (from the core's movement since last step), phase, creature, sub.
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
        private readonly Collider2D subCollider;
        private readonly Enemy enemy;
        private readonly Transform core;
        private readonly Rigidbody2D coreBody;   // the moving part the core sits on (a worm's core can be far from its head)
        private readonly WeaponData weapon;
        private readonly TugProfile profile;
        private readonly float ropeLength;

        private float creatureSpeed;             // along the rope, units per second: + toward the sub, - away from it
        private bool movedFreely;                // the last step's creature movement came from a phase (a charge), not the rope rules
        private float progress = 0.5f;           // 0 = it breaks free, 1 = core torn out
        private float timeLeft;                  // seconds until the creature breaks free; unused without a Time Limit
        private float distanceBehind;            // how far the core slipped back while the player pulled, not made up yet
        private bool surgeHitting;               // a missed surge is dragging the creature away: slipping back costs bar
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
            subCollider = sub.GetComponent<Collider2D>();
            this.enemy = enemy;
            this.core = core;
            this.weapon = weapon;

            profile = enemy.GetTugProfile();
            coreBody = core.GetComponentInParent<Rigidbody2D>();
            lastCorePosition = GetCorePosition();
            ropeLength = Mathf.Max(Vector2.Distance(sub.GetPhysicsPosition(), lastCorePosition), weapon.minRopeLength);
            steadyTimeLeft = profile.steadyTime;
            seenDodges = sub.GetDodgeCount();
            timeLeft = profile.timeLimit;
        }

        /// <summary>
        /// Runs the duel for one physics step. Call it from FixedUpdate.
        ///
        /// Example (in Claw):  duel.Step();
        /// </summary>
        public void Step()
        {
            timeLeft = Mathf.Max(timeLeft - Time.fixedDeltaTime, 0f);

            Vector2 corePosition = GetCorePosition();
            Vector2 fromCore = sub.GetPhysicsPosition() - corePosition;
            float distance = fromCore.magnitude;
            if (distance < 0.01f)
            {
                return; // Exactly on top of each other: there is no rope direction.
            }
            Vector2 awayFromCore = fromCore / distance;
            float pull = GetPull(awayFromCore);

            UpdateProgress(corePosition, awayFromCore, distance, pull);
            UpdatePhase();
            MoveCreature(awayFromCore, distance, pull);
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
        /// <returns>True once the bar is empty, or the Time Limit has run out. The Claw then ends the duel.</returns>
        public bool IsLost()
        {
            bool timeIsUp = profile.timeLimit > 0f && timeLeft <= 0f;
            return progress <= 0f || timeIsUp;
        }

        /// <summary>How long the player has left to tear the core out, for showing it on screen.</summary>
        /// <returns>Seconds. -1 when the creature has no Time Limit.</returns>
        public float GetTimeLeft()
        {
            if (profile.timeLimit <= 0f)
            {
                return -1f;
            }
            return timeLeft;
        }

        /// <summary>
        /// Tells the duel a big moment just happened, so the Claw can show it. Phases call this.
        /// SurgeHit also counts for the bar: until the creature eases off, slipping back costs bar in full,
        /// even while the player pulls. So report it when the player failed a move.
        ///
        /// Example (in DrummerPhase):  duel.ReportMoment(TugMoment.SurgeHit);
        /// </summary>
        /// <param name="newMoment">What just happened.</param>
        public void ReportMoment(TugMoment newMoment)
        {
            moment = newMoment;
            if (newMoment == TugMoment.SurgeHit)
            {
                surgeHitting = true;
            }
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

        /// <summary>
        /// Extra seconds the player gets to answer a creature's move with a dash (the Reflex upgrade). 0 without it.
        /// Phases with a dodge window add it to that window.
        ///
        /// Example (in a phase):  float window = phase.dodgeWindow + duel.GetDashWindowBonus();
        /// </summary>
        /// <returns>Seconds, 0 or more.</returns>
        public float GetDashWindowBonus()
        {
            return sub.GetDashWindowBonus();
        }

        /// <summary>
        /// Where the core is in the physics world, for phases that aim or check for a hit. Its transform can lag
        /// behind while a moving part is smoothed for drawing (Interpolate), so this reads the physics body.
        /// </summary>
        /// <returns>The core's position.</returns>
        public Vector2 GetCorePosition()
        {
            Vector2 offsetOnPart = core.position - coreBody.transform.position;
            return coreBody.position + offsetOnPart;
        }

        /// <summary>Where the sub is in the physics world, for phases that aim or check for a hit.</summary>
        /// <returns>The sub's position.</returns>
        public Vector2 GetSubPosition()
        {
            return sub.GetPhysicsPosition();
        }

        /// <summary>
        /// Is the creature's body touching the sub? For phases that ram. Uses the real colliders, so it matches
        /// what the player sees, whatever the creature's size.
        /// </summary>
        /// <returns>True while they touch, as of the last physics step.</returns>
        public bool IsCreatureTouchingSub()
        {
            return subCollider != null && enemy.IsTouching(subCollider);
        }

        /// <summary>Is the rope tight right now, so the bar can move? For phases whose moves only count then.</summary>
        /// <returns>True from 99.5% of the rope's length.</returns>
        public bool IsRopeTight()
        {
            float distance = Vector2.Distance(GetSubPosition(), GetCorePosition());
            return distance >= ropeLength * TightFraction;
        }

        /// <summary>
        /// Takes a share of the bar away at once, for a failed answer that doesn't move the core (e.g. a charge
        /// that rams the sub). The only change to the bar that isn't the core's movement.
        ///
        /// Example (in ChargePhase):  duel.LoseBar(phase.hitCost);
        /// </summary>
        /// <param name="share">How much of the whole bar: 0.15 = 15%.</param>
        public void LoseBar(float share)
        {
            progress = Mathf.Clamp01(progress - share);
        }

        /// <summary>
        /// Adds a share of the bar, as a reward for a correct answer (e.g. while a creature is dazed after a missed
        /// charge). Like LoseBar, it doesn't depend on the core's movement. Reaching a full bar tears the core out.
        ///
        /// Example (in ChargePhase, every step while dazed):  duel.GainBar(share * Time.fixedDeltaTime / time);
        /// </summary>
        /// <param name="share">How much of the whole bar: 0.15 = 15%.</param>
        public void GainBar(float share)
        {
            progress = Mathf.Clamp01(progress + share);
        }

        /// <summary>
        /// Shoves the sub, for a hit. Added to its velocity; the sub's own controls ease it out again.
        ///
        /// Example (in ChargePhase):  duel.PushSub(chargeDirection * phase.hitPush);
        /// </summary>
        /// <param name="velocity">The shove, in units per second.</param>
        public void PushSub(Vector2 velocity)
        {
            sub.AddVelocity(velocity);
        }

        // ---------------------------------------------------------------- One step

        // Moves the bar by how far the core really went since the last step, but only by new ground:
        // while the player pulls, slipping back costs nothing, and coming back to where it was gains nothing.
        // A slack rope moves nothing.
        // Toward the sub, a wall can't take ground away: if the rope rules asked the creature to come in (last step's
        // creatureSpeed) but it moved less, e.g. because it is pinned against a wall between it and the sub, the
        // bar counts what was asked for. Not after a free move (a charge), and not while the creature holds on by
        // itself (the coral, still stuck to the rock): those count only their real movement.
        private void UpdateProgress(Vector2 corePosition, Vector2 awayFromCore, float distance, float pull)
        {
            if (distance >= ropeLength * TightFraction)
            {
                float moved = Vector2.Dot(corePosition - lastCorePosition, awayFromCore);
                float askedFor = creatureSpeed * Time.fixedDeltaTime;
                if (!movedFreely && !enemy.IsHoldingOn() && askedFor > moved && askedFor > 0f)
                {
                    moved = askedFor;
                }
                bool playerDoesRight = pull > PullingDot && !surgeHitting;

                if (moved < 0f && playerDoesRight)
                {
                    distanceBehind += -moved;   // Slipped back: the bar stays, but remember how far.
                    moved = 0f;
                }
                else if (moved > 0f && distanceBehind > 0f)
                {
                    float regained = Mathf.Min(moved, distanceBehind);
                    distanceBehind -= regained; // Only back to old ground: no gain for that part.
                    moved -= regained;
                }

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
                // No warning, so the color doesn't matter.
                enemy.ShowTugLooks(0f, TugPhaseRun.SurgeWarningColor, GetRopeLoad(), false);
            }
            else
            {
                enemy.ShowTugLooks(phaseRun.GetWarning(), phaseRun.GetWarningColor(), GetRopeLoad(),
                    phaseRun.IsResting());
            }
        }

        // The creature's speed changes gradually, so it has weight. It never swims toward the sub on a
        // slack rope: it can only be dragged in by a tight one. Unless a phase moves it freely (a charge).
        private void MoveCreature(Vector2 awayFromCore, float distance, float pull)
        {
            if (pull > PullingDot)
            {
                sub.BoostAccelerationThisStep(weapon.recoveryBoost);
            }

            bool aiming = false;
            Vector2 aimPoint = Vector2.zero;
            if (phaseRun != null && phaseRun.HasAim())
            {
                aiming = true;
                aimPoint = phaseRun.GetAimPoint();
            }

            movedFreely = phaseRun != null && phaseRun.IsMovingFreely();
            if (movedFreely)
            {
                Vector2 velocity = phaseRun.GetFreeVelocity();
                creatureSpeed = Vector2.Dot(velocity, awayFromCore); // So the rope rules carry on smoothly after it.
                enemy.MoveInTug(velocity, aiming, aimPoint, true);
                return;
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

            float newSpeed = Mathf.MoveTowards(creatureSpeed, targetSpeed, acceleration * Time.fixedDeltaTime);
            if (newSpeed > creatureSpeed)
            {
                surgeHitting = false; // The creature eases off, so a missed surge is over.
            }
            creatureSpeed = newSpeed;
            enemy.MoveInTug(awayFromCore * creatureSpeed, aiming, aimPoint, false);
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
    }
}
