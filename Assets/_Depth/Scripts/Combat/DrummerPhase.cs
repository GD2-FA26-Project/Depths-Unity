using UnityEngine;

namespace Depths.Combat
{
    /// <summary>
    /// A long phase with its own rhythm, played like a drummer: small tugs, then a surge, again a few times.
    ///
    ///   tug tug tug  SURGE  tug tug  SURGE  tug tug tug  SURGE  TIRED
    ///
    ///   - Small tug: the creature pulls harder, then eases off. Brings the back and forth; no key to press.
    ///   - Surge:     the creature glows red. A dodge in the last moment (Dodge Window) pulls it in. A miss,
    ///                or a dodge pressed too early, lets the surge hit. The shine on the core is the cue to dodge:
    ///                it plays ShineBeforeWindow before the window opens, so a player who presses as soon as they
    ///                see it lands in the window.
    ///
    ///   Surge timing, from the first glow (Crab: Warning Time 0.8, Dodge Window 0.5):
    ///     0.0 glow starts ─── 0.15 SHINE ─── 0.3 window opens (glow full) ─────────── 0.8 SURGE hits
    ///                          └ presses land 0.2 to 0.6 s after the shine ┘  = inside 0.3 to 0.8
    ///     With the Reflex upgrade (+0.1 s, TugDuel.GetDashWindowBonus) only the end moves: the surge hits at 0.9,
    ///     so the window is 0.3 to 0.9. The glow and the shine come at the same moments.
    ///     (Players see the dodge as "Dash"; the code still calls it dodge.)
    ///   - Tired:     ends the phase, only if the player dodged the last surge. Otherwise the phase just ends.
    /// A surge waits until the player's dodge will be ready for its window, so a correct dodge is never blocked.
    ///
    /// The numbers below decide how the creature feels. Create one: right-click in the Project window >
    /// Create > Depths > Drummer Phase. Use it: drag the asset into the Phases list of a TugProfile.
    /// </summary>
    [CreateAssetMenu(fileName = "NewDrummerPhase", menuName = "Depths/Drummer Phase")]
    public class DrummerPhase : TugPhase
    {
        // How quickly the creature reaches its speed in a surge or a dodge pull, in units per second, per second.
        // High on purpose: both must feel sudden.
        private const float SuddenAcceleration = 40f;

        // How long before the dodge window opens the shine plays, in seconds. Human reaction, not a creature number:
        // nobody presses Space sooner than about 0.2 s after seeing the shine (reaction plus a frame or two of the
        // game), so 0.15 never makes a fast player too early. The window's other end is Dodge Window after it opens.
        private const float ShineBeforeWindow = 0.15f;

        private enum Move
        {
            Tug,
            Warning,
            DodgePull,
            Surge,
            Tired,
        }

        [Header("Small tugs")]
        [Tooltip("How far a tug moves the creature's speed above and below its steady pull, in units per second. " +
                 "Tugs take turns harder and softer, so this changes the feel more than the difficulty.")]
        public float tugSize = 1f;

        [Tooltip("Shortest small tug, in seconds. Low = a quick, nervous creature.")]
        public float minTugTime = 0.4f;

        [Tooltip("Longest small tug, in seconds.")]
        public float maxTugTime = 0.7f;

        [Header("Rhythm")]
        [Tooltip("Fewest small tugs before a surge. Same as the maximum = a rhythm the player can learn.")]
        [Min(0)] public int minTugsBeforeSurge = 1;

        [Tooltip("Most small tugs before a surge. Far from the minimum = hard to predict.")]
        [Min(0)] public int maxTugsBeforeSurge = 3;

        [Tooltip("Fewest surges in one phase.")]
        [Min(1)] public int minSurges = 2;

        [Tooltip("Most surges in one phase.")]
        [Min(1)] public int maxSurges = 2;

        [Header("Surge")]
        [Tooltip("Creature speed = the player's pull + this offset while it glows red, in units per second.")]
        public float warningOffset = -3f;

        [Tooltip("Seconds from the first glow until the surge hits, Dodge Window included. Raise it together with " +
                 "Dodge Window, so the glow still has time to build up before the shine.")]
        public float warningTime = 0.8f;

        [Tooltip("The last seconds of the warning, when a dodge counts. An earlier dodge is a miss. The shine plays " +
                 "0.15 s before it opens, so a press lands up to 0.15 + this after the shine. Keep it at 0.45 or more: " +
                 "a new player presses up to about 0.6 s after the shine. 0.5 lets almost everyone react in time.")]
        public float dodgeWindow = 0.5f;

        [Tooltip("How fast a surge drags the creature away, in units per second. The player's pull doesn't matter.")]
        public float surgeSpeed = 6f;

        [Tooltip("How long a surge lasts, in seconds.")]
        public float surgeTime = 0.45f;

        [Tooltip("How fast a correct dodge drags the creature in, in units per second.")]
        public float dodgePullSpeed = 5f;

        [Tooltip("How long that pull lasts, in seconds.")]
        public float dodgePullTime = 0.5f;

        [Header("Tired")]
        [Tooltip("How long the creature stays tired, in seconds.")]
        public float tiredTime = 1.5f;

        [Tooltip("Creature speed = the player's pull + this offset while it is tired, in units per second. " +
                 "0 = it stops fighting.")]
        public float tiredOffset = -1f;

        /// <summary>
        /// Starts the phase. Called by the TugDuel.
        /// </summary>
        /// <param name="duel">The tug of war this phase plays in.</param>
        /// <returns>The phase, playing.</returns>
        public override TugPhaseRun Begin(TugDuel duel)
        {
            return new Run(this, duel);
        }

        // One drummer phase while it plays. It decides the next move each time a move ends.
        private class Run : TugPhaseRun
        {
            private readonly DrummerPhase phase;
            private readonly float reflexBonus;   // the Reflex upgrade's extra seconds (0 without it); see WarningTime

            private Move move;
            private float moveTimeLeft;
            private int tugsLeft;           // small tugs before the next surge
            private int surgesLeft;         // including the one coming up or playing now
            private bool hardTug;           // tugs take turns: harder, softer, harder...
            private bool pressedTooEarly;   // this warning's dodge came before the window
            private bool shineShown;        // this warning's shine has played
            private bool finished;

            public Run(DrummerPhase phase, TugDuel duel) : base(duel)
            {
                this.phase = phase;
                reflexBonus = duel.GetDashWindowBonus();
                surgesLeft = Random.Range(phase.minSurges, phase.maxSurges + 1);
                StartRound();
            }

            public override void Step()
            {
                moveTimeLeft -= Time.fixedDeltaTime;
                if (move == Move.Warning && !shineShown && moveTimeLeft <= DodgeWindow() + ShineBeforeWindow)
                {
                    shineShown = true;
                    duel.ReportMoment(TugMoment.SurgeShine);
                }
                if (moveTimeLeft > 0f)
                {
                    return;
                }

                if (move == Move.Tug)
                {
                    StartNextBeat();
                }
                else if (move == Move.Warning)
                {
                    duel.ReportMoment(TugMoment.SurgeHit);
                    StartMove(Move.Surge, phase.surgeTime);
                }
                else if (move == Move.DodgePull)
                {
                    EndSurge(true);
                }
                else if (move == Move.Surge)
                {
                    EndSurge(false);
                }
                else
                {
                    finished = true; // Tired was the last move.
                }
            }

            public override float GetWantedSpeed(float playerPull)
            {
                if (move == Move.Surge)
                {
                    return -phase.surgeSpeed;
                }
                if (move == Move.DodgePull)
                {
                    return phase.dodgePullSpeed;
                }
                if (move == Move.Warning)
                {
                    return playerPull + phase.warningOffset;
                }
                if (move == Move.Tired)
                {
                    return playerPull + phase.tiredOffset;
                }

                if (hardTug)
                {
                    return playerPull + duel.GetSteadyOffset() - phase.tugSize;
                }
                return playerPull + duel.GetSteadyOffset() + phase.tugSize;
            }

            public override bool IsFinished()
            {
                return finished;
            }

            public override float GetAcceleration()
            {
                if (move == Move.Surge || move == Move.DodgePull)
                {
                    return SuddenAcceleration;
                }
                return base.GetAcceleration();
            }

            // Only a warning cares about a dodge. In the window it wins; before it, the chance is gone.
            public override void OnDodge()
            {
                if (move != Move.Warning || pressedTooEarly)
                {
                    return;
                }

                if (moveTimeLeft <= DodgeWindow())
                {
                    duel.ReportMoment(TugMoment.SurgeDodged);
                    StartMove(Move.DodgePull, phase.dodgePullTime);
                }
                else
                {
                    pressedTooEarly = true;
                }
            }

            // The glow builds up, and is at full strength when the dodge window opens.
            public override float GetWarning()
            {
                if (move != Move.Warning)
                {
                    return 0f;
                }
                float buildUpTime = Mathf.Max(WarningTime() - DodgeWindow(), 0.01f);
                return Mathf.Clamp01((WarningTime() - moveTimeLeft) / buildUpTime);
            }

            public override bool IsResting()
            {
                return move == Move.Tired;
            }

            // A round is some small tugs, then one surge.
            private void StartRound()
            {
                tugsLeft = Random.Range(phase.minTugsBeforeSurge, phase.maxTugsBeforeSurge + 1);
                StartNextBeat();
            }

            // One more tug, or the warning. The warning waits while the dodge wouldn't be ready in time.
            private void StartNextBeat()
            {
                if (tugsLeft > 0 || !IsDodgeReadyForWindow())
                {
                    tugsLeft--;
                    hardTug = !hardTug;
                    StartMove(Move.Tug, Random.Range(phase.minTugTime, phase.maxTugTime));
                }
                else
                {
                    pressedTooEarly = false;
                    shineShown = false;
                    StartMove(Move.Warning, WarningTime());
                }
            }

            private bool IsDodgeReadyForWindow()
            {
                float timeUntilWindow = Mathf.Max(WarningTime() - DodgeWindow(), 0f);
                return duel.GetDodgeCooldownLeft() <= timeUntilWindow;
            }

            // The Reflex upgrade adds its seconds to BOTH the warning and the dodge window: the glow and the shine
            // come exactly as without it, and the surge only hits later, so the player gets more time after the
            // shine (a late dash still counts). The wait before the window (WarningTime - DodgeWindow) doesn't
            // change, so the "dash ready in time" rule (IsDodgeReadyForWindow) stays as it is.
            private float WarningTime()
            {
                return phase.warningTime + reflexBonus;
            }

            private float DodgeWindow()
            {
                return phase.dodgeWindow + reflexBonus;
            }

            // Tired has to be earned: a missed last surge ends the phase without it.
            private void EndSurge(bool dodged)
            {
                surgesLeft--;
                if (surgesLeft > 0)
                {
                    StartRound();
                }
                else if (dodged)
                {
                    StartMove(Move.Tired, phase.tiredTime);
                }
                else
                {
                    finished = true;
                }
            }

            private void StartMove(Move newMove, float time)
            {
                move = newMove;
                moveTimeLeft = time;
            }
        }
    }
}
