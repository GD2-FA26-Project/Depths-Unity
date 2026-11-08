using UnityEngine;

namespace Depths.Combat
{
    /// <summary>
    /// A charge: the creature stops pulling, winds up and rams straight at the sub. The answer is not to pull
    /// harder but to get out of its line.
    ///
    ///   WIND-UP (aims at the sub)   LOCKED (aim fixed)   CHARGE ════▶   missed: DAZED  /  hit: RECOVER
    ///
    ///   - Wind-up: the creature holds still and glows purple, building up. It keeps aiming at the sub.
    ///   - Locked:  fully purple. The aim is fixed: it will charge at where the sub is now. Swim out of that line.
    ///   - Charge:  a straight line at Charge Speed that ignores the rope, Overshoot past the aim point.
    ///              If its body touches the sub, it rams it: it stops dead, the sub is shoved and the bar loses
    ///              Hit Cost. Otherwise it misses and thunders past.
    ///   - Dazed:   after a miss. It barely fights while the player drags it in, and the bar fills by Dazed
    ///              Reward on top of that, spread over the dazed time. Its time only runs while the rope is tight,
    ///              so swimming away to tighten the rope first never wastes it.
    ///   - Recover: after a hit. It stops and gathers itself, then the phase ends.
    /// Swimming is enough to get out of the line, and a dodge makes it easy, so the charge never waits for the dodge.
    ///
    /// The numbers below decide how the creature feels. Create one: right-click in the Project window >
    /// Create > Depths > Charge Phase. Use it: drag the asset into the Phases list of a TugProfile.
    /// </summary>
    [CreateAssetMenu(fileName = "NewChargePhase", menuName = "Depths/Charge Phase")]
    public class ChargePhase : TugPhase
    {
        // How quickly the creature stops after a charge that misses, in units per second, per second. High: it brakes hard.
        private const float SuddenAcceleration = 40f;

        // After a ram it stops dead, within one physics step, so it doesn't keep shoving the sub.
        private const float StopDeadAcceleration = 1000f;

        // The warning color of a charge. Not the surge's red, because the answer is different.
        private static readonly Color ChargeWarningColor = new Color(0.7f, 0.3f, 1f);

        private enum Move
        {
            WindUp,
            Locked,
            Charge,
            Dazed,
            Recover,
        }

        [Header("Warning")]
        [Tooltip("Seconds the creature winds up while it aims at the sub. Its purple glow builds up.")]
        public float windUpTime = 0.7f;

        [Tooltip("Seconds it stays fully purple with its aim fixed, before it charges. The player's head start to " +
                 "get out of the line. The sub swims sideways slowest when the line is level (it must go up or down).")]
        public float lockedTime = 0.7f;

        [Header("Charge")]
        [Tooltip("How fast it charges, in units per second. Faster than the sub, so outrunning it doesn't work.")]
        public float chargeSpeed = 10f;

        [Tooltip("How far past the aim point it charges, in units. At least the creature's size, so it clearly passes.")]
        public float overshoot = 4f;

        [Header("Hit")]
        [Tooltip("How hard a hit shoves the sub, in units per second.")]
        public float hitPush = 6f;

        [Tooltip("How much of the bar a hit takes. 0.15 = 15%.")]
        public float hitCost = 0.15f;

        [Tooltip("Seconds it holds still after a hit, before the phase ends.")]
        public float recoverTime = 0.6f;

        [Header("Missed")]
        [Tooltip("How long it stays dazed after a miss, in seconds of tight rope.")]
        public float dazedTime = 1.2f;

        [Tooltip("Creature speed = the player's pull + this offset while dazed, in units per second. " +
                 "0 = it doesn't fight at all, below 0 = it still fights back. Above 0 it comes in faster than the " +
                 "player pulls, but only as fast as the sub swims away, since a slack rope drags nothing.")]
        public float dazedOffset = 0f;

        [Tooltip("Extra bar a miss earns, on top of dragging the creature in. 0.15 = 15%. It fills over the dazed " +
                 "time while the rope is tight, so a longer daze doesn't earn more, it only fills slower.")]
        public float dazedReward = 0.15f;

        /// <summary>
        /// Starts the phase. Called by the TugDuel.
        /// </summary>
        /// <param name="duel">The tug of war this phase plays in.</param>
        /// <returns>The phase, playing.</returns>
        public override TugPhaseRun Begin(TugDuel duel)
        {
            return new Run(this, duel);
        }

        // One charge while it plays.
        private class Run : TugPhaseRun
        {
            private readonly ChargePhase phase;

            private Move move;
            private float moveTimeLeft;
            private Vector2 aimPoint;          // where the sub was when the aim locked
            private Vector2 chargeDirection;   // length 1
            private bool finished;

            public Run(ChargePhase phase, TugDuel duel) : base(duel)
            {
                this.phase = phase;
                StartMove(Move.WindUp, phase.windUpTime);
            }

            public override void Step()
            {
                if (move == Move.Charge && IsTouchingSub())
                {
                    RamSub();
                    return;
                }
                if (move == Move.Dazed)
                {
                    if (!duel.IsRopeTight())
                    {
                        return; // Dazed time only runs while the player can drag it in.
                    }
                    duel.GainBar(phase.dazedReward * Time.fixedDeltaTime / Mathf.Max(phase.dazedTime, 0.01f));
                }

                moveTimeLeft -= Time.fixedDeltaTime;
                if (moveTimeLeft > 0f)
                {
                    return;
                }

                if (move == Move.WindUp)
                {
                    LockAim();
                }
                else if (move == Move.Locked)
                {
                    float distance = Vector2.Distance(duel.GetCorePosition(), aimPoint);
                    StartMove(Move.Charge, (distance + phase.overshoot) / phase.chargeSpeed);
                }
                else if (move == Move.Charge)
                {
                    duel.ReportMoment(TugMoment.ChargeMissed);
                    StartMove(Move.Dazed, phase.dazedTime);
                }
                else
                {
                    finished = true; // Dazed or Recover was the last move.
                }
            }

            // It holds still, except while dazed. The charge itself is a free move (GetFreeVelocity).
            public override float GetWantedSpeed(float playerPull)
            {
                if (move == Move.Dazed)
                {
                    return playerPull + phase.dazedOffset;
                }
                return 0f;
            }

            public override bool IsFinished()
            {
                return finished;
            }

            public override float GetAcceleration()
            {
                if (move == Move.Recover)
                {
                    return StopDeadAcceleration;
                }
                if (move == Move.Dazed)
                {
                    return SuddenAcceleration; // Brakes hard after it thunders past.
                }
                return base.GetAcceleration();
            }

            public override bool IsMovingFreely()
            {
                return move == Move.Charge;
            }

            public override Vector2 GetFreeVelocity()
            {
                return chargeDirection * phase.chargeSpeed;
            }

            // The glow builds up during the wind-up and stays full from the moment the aim locks until the charge ends.
            public override float GetWarning()
            {
                if (move == Move.WindUp)
                {
                    return Mathf.Clamp01(1f - moveTimeLeft / Mathf.Max(phase.windUpTime, 0.01f));
                }
                if (move == Move.Locked || move == Move.Charge)
                {
                    return 1f;
                }
                return 0f;
            }

            public override Color GetWarningColor()
            {
                return ChargeWarningColor;
            }

            // From the wind-up to the end of the charge it aims at its target, so a creature that can turn (the worm)
            // swims around and charges head first. During the wind-up that's the sub, from the lock on the locked
            // point, so it doesn't turn after the sub as it passes.
            public override bool HasAim()
            {
                return move == Move.WindUp || move == Move.Locked || move == Move.Charge;
            }

            public override Vector2 GetAimPoint()
            {
                if (move == Move.WindUp)
                {
                    return duel.GetSubPosition();
                }
                return aimPoint;
            }

            public override bool IsResting()
            {
                return move == Move.Dazed;
            }

            // From here on it will charge at where the sub is now, wherever the sub goes.
            private void LockAim()
            {
                aimPoint = duel.GetSubPosition();
                chargeDirection = (aimPoint - duel.GetCorePosition()).normalized;
                StartMove(Move.Locked, phase.lockedTime);
            }

            private bool IsTouchingSub()
            {
                return duel.IsCreatureTouchingSub();
            }

            private void RamSub()
            {
                duel.ReportMoment(TugMoment.ChargeHit);
                duel.PushSub(chargeDirection * phase.hitPush);
                duel.LoseBar(phase.hitCost);
                StartMove(Move.Recover, phase.recoverTime);
            }

            private void StartMove(Move newMove, float time)
            {
                move = newMove;
                moveTimeLeft = time;
            }
        }
    }
}
