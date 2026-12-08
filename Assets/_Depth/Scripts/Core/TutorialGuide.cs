using System.Collections.Generic;
using Depths.Combat;
using Depths.Enemies;
using Depths.Player;
using Depths.World;
using UnityEngine;

namespace Depths.Core
{
    /// <summary>
    /// TUTORIAL GUIDE: pops up tutorial cards at the right moments. Every "which cards show when" is in one place,
    /// in two lists below:
    ///   - TUTORIAL STEPS ('tutorialSteps'): the tutorial dive ("enter room 2 → Shoot, Stun"). Only on a dive that
    ///     starts with the tutorial not beaten (GameFlow.IsTutorialDone) in a level with tutorial rooms; each step
    ///     once per dive, not saved (losing the sub in the tutorial replays it, cards and all). It keeps guiding
    ///     after the tutorial is beaten in that dive, so the last step ("Air & hull", in Zone 1's entrance) shows.
    ///   - LASTING STEPS ('lastingSteps'): once ever, on any dive or at the base, e.g. "Dash is bought → Dash".
    ///     Each has an id; once its cards have shown, GameFlow saves the id in the Profile and they never show again.
    /// A step the player skips waits: its cards show whenever its condition happens later.
    ///
    /// So a card never comes as a jolt: a step waits until the camera has settled (the room view of its room, no
    /// blend playing), then for Show Delay more seconds with its condition still true, and only then asks for the
    /// cards. GameFlow then slows the world to a stop and the PauseMenu fades the cards in.
    ///
    /// Owns: the two step lists (which cards show, and when), and which tutorial steps have shown this dive.
    /// Never does: pause or show anything itself (it ASKS GameFlow.ShowTutorialCards; the PauseMenu draws the cards),
    ///       save (it asks GameFlow.MarkTutorialStepSeen), or know what a card says (the Tutorials asset; cards are
    ///       named by their title there).
    ///
    /// It reads: GameFlow (phase, paused, tutorial beaten, upgrades owned, lasting steps seen), the DiveDirector
    /// (the tutorial rooms, Zone 1's entrance, which room the sub is in), the CameraDirector (has the camera
    /// settled), the sub (position, claw tugging) and Enemy.AnyStunned().
    ///
    /// To change...
    ///   - the beat before the cards:               Show Delay (Inspector). The slow-down and fade: GameFlow
    ///                                              (Card Slow Down Seconds) and PauseMenu (CardFadeSeconds).
    ///   - which cards show when, or their order:  the two lists below. A card's title must match the Tutorials
    ///                                              asset exactly (the PauseMenu logs an error for a title it can't
    ///                                              find). A lasting step's id is saved: don't rename it, or players
    ///                                              who saw it see it again.
    ///   - a new kind of condition:                a value in Trigger, and a case in IsReady().
    ///   - a card's text or animation:             _Depth/Data/Tutorials/Tutorials.asset.
    ///
    /// Setup: on the GameFlow prefab, next to GameFlow. Nothing to assign.
    /// </summary>
    public class TutorialGuide : MonoBehaviour
    {
        [Tooltip("How long a step's moment lasts before its cards pop up, in seconds, counted once the camera has " +
                 "settled: a beat to see the room (or the stunned creature, or the bought upgrade) first.")]
        [Min(0f)]
        [SerializeField] private float showDelay = 0.6f;

        // What makes a step's cards show.
        private enum Trigger
        {
            InTutorialRoom,   // diving, the sub is in tutorial room number 'room' (1 = the top one)
            AnyStunned,       // diving, a creature is stunned
            ClawTugging,      // diving, a claw has latched on and the tug of war runs
            HookTugging,      // diving, the Hook has latched onto a crab or a worm and the tug of war runs
            InZone1,          // diving, the sub is in Zone 1's entrance room (this beats the tutorial)
            UpgradeOwned,     // at the base or diving, the player owns the upgrade 'upgrade' (e.g. just bought it)
        }

        // One step: when it happens, and the cards it shows (titles in the Tutorials asset, in order).
        private class Step
        {
            public string id;         // lasting steps only: saved once shown, so they never show again. null = a tutorial step
            public Trigger trigger;
            public int room;          // only for InTutorialRoom: 1 = the top tutorial room
            public string upgrade;    // only for UpgradeOwned: an id from the UpgradeTree asset
            public string[] cards;
            public bool shown;        // tutorial steps only: shown this dive already

            // A tutorial step (once per tutorial dive, not saved).
            public Step(Trigger trigger, int room, params string[] cards)
            {
                this.trigger = trigger;
                this.room = room;
                this.cards = cards;
            }

            // A lasting step (once ever, saved under 'id').
            public Step(string id, Trigger trigger, string upgrade, params string[] cards)
            {
                this.id = id;
                this.trigger = trigger;
                this.upgrade = upgrade;
                this.cards = cards;
            }
        }

        // THE TUTORIAL STEPS: the tutorial dive only. Checked first, top to bottom.
        private readonly Step[] tutorialSteps =
        {
            new Step(Trigger.InTutorialRoom, 1, "Movement", "Pause", "Map"),
            new Step(Trigger.InTutorialRoom, 2, "Shoot", "Stun"),
            new Step(Trigger.AnyStunned, 0, "Change weapon", "Aiming"),
            new Step(Trigger.ClawTugging, 0, "Extracting"),
            new Step(Trigger.InTutorialRoom, 3, "Tool Requirement"),
            new Step(Trigger.InZone1, 0, "Air & hull"),
        };

        // THE LASTING STEPS: once ever, on any dive or at the base. Checked after the tutorial steps, top to bottom.
        //            id (saved)    when                  upgrade   cards
        private readonly Step[] lastingSteps =
        {
            new Step("dash",      Trigger.UpgradeOwned, "dash",   "Dash"),
            new Step("hook",      Trigger.UpgradeOwned, "hook",   "Tool Requirement"),
            new Step("hook duel", Trigger.HookTugging,  null,     "Lunge", "Escape"),
        };

        private bool guiding;                 // this dive started in the tutorial: the tutorial steps run
        private bool wasDiving;               // was the phase Diving last frame? (to notice the dive starting)
        private List<Room> tutorialRooms;     // the level's tutorial rooms, top to bottom (read when the dive starts)
        private CameraDirector cameraDirector; // to wait for the camera to settle; null = don't wait (at the base)

        private Step waitingStep;             // the step whose moment is happening, waiting for Show Delay to pass
        private float waitingSince;           // when it started waiting (a Time.time value: stands still while paused)

        // ---------------------------------------------------------------- Unity events

        // Every frame at the base or diving: decide when the dive starts whether to guide it through the tutorial,
        // then show the next step that is ready. (Pausing isn't a phase: the phase stays the same while cards show.)
        private void Update()
        {
            GameFlow flow = GameFlow.Current;
            if (flow == null)
            {
                return;
            }

            bool diving = flow.GetPhase() == GamePhase.Diving;
            if (diving && !wasDiving)
            {
                StartGuiding();
            }
            wasDiving = diving;

            bool atBase = flow.GetPhase() == GamePhase.AtBase;
            if ((!diving && !atBase) || flow.IsPaused())
            {
                return;
            }

            // The first step that is ready starts waiting; if another one becomes the first ready, the wait starts over.
            Step ready = FindReadyStep(diving);
            if (ready != waitingStep)
            {
                waitingStep = ready;
                waitingSince = Time.time;
            }
            if (waitingStep != null && Time.time >= waitingSince + showDelay)
            {
                // If GameFlow can't show them right now, the step stays waiting and is tried again next frame.
                if (flow.ShowTutorialCards(waitingStep.cards))
                {
                    MarkShown(waitingStep);
                    waitingStep = null;
                }
            }
        }

        // ---------------------------------------------------------------- Steps

        // The dive has started (the launch is over): guide it through the tutorial only if the tutorial isn't beaten
        // yet and the level has tutorial rooms.
        private void StartGuiding()
        {
            DiveDirector level = DiveDirector.Current;
            guiding = !GameFlow.Current.IsTutorialDone() && level != null && level.HasTutorial();
            waitingStep = null;
            cameraDirector = level != null ? level.GetComponent<CameraDirector>() : null;
            if (guiding)
            {
                tutorialRooms = level.GetTutorialRooms();
            }
        }

        // The first step not shown yet that is ready: the tutorial steps first (only while guiding a dive), then the
        // lasting ones. null if none.
        private Step FindReadyStep(bool diving)
        {
            if (diving && guiding)
            {
                foreach (Step step in tutorialSteps)
                {
                    if (!step.shown && IsReady(step, diving))
                    {
                        return step;
                    }
                }
            }
            foreach (Step step in lastingSteps)
            {
                if (!GameFlow.Current.HasSeenTutorialStep(step.id) && IsReady(step, diving))
                {
                    return step;
                }
            }
            return null;
        }

        // A tutorial step is shown for this dive; a lasting step is saved as seen for good.
        private void MarkShown(Step step)
        {
            if (step.id != null)
            {
                GameFlow.Current.MarkTutorialStepSeen(step.id);
            }
            else
            {
                step.shown = true;
            }
        }

        // Whether the step's condition holds right now and the camera has settled for it: room steps wait for the
        // room view of their room, the others for any blend to finish. Every condition but UpgradeOwned needs a dive.
        private bool IsReady(Step step, bool diving)
        {
            if (step.trigger == Trigger.UpgradeOwned)
            {
                return GameFlow.Current.OwnsUpgrade(step.upgrade) && !IsCameraBlending();
            }
            if (!diving || Submarine.Current == null)
            {
                return false;
            }

            switch (step.trigger)
            {
                case Trigger.InTutorialRoom:
                    return IsSettledIn(GetTutorialRoom(step.room));
                case Trigger.AnyStunned:
                    return Enemy.AnyStunned() && !IsCameraBlending();
                case Trigger.ClawTugging:
                    return Submarine.Current.IsClawTugging() && !IsCameraBlending();
                case Trigger.HookTugging:
                    return Submarine.Current.IsClawTugging(ClawKind.Hook) && !IsCameraBlending();
                case Trigger.InZone1:
                    return DiveDirector.Current != null && IsSettledIn(DiveDirector.Current.GetEntranceRoom());
                default:
                    return false;
            }
        }

        // Tutorial room number 'number' (1 = the top one), or null if the level has fewer.
        private Room GetTutorialRoom(int number)
        {
            int index = number - 1;
            if (tutorialRooms == null || index < 0 || index >= tutorialRooms.Count)
            {
                return null;
            }
            return tutorialRooms[index];
        }

        // Whether the sub is in this room and the camera shows the whole room, still. False for null.
        private bool IsSettledIn(Room room)
        {
            if (room == null || DiveDirector.Current == null)
            {
                return false;
            }
            if (DiveDirector.Current.FindRoomAt(Submarine.Current.transform.position) != room)
            {
                return false;
            }
            return cameraDirector == null || cameraDirector.IsSettledOn(room);
        }

        private bool IsCameraBlending()
        {
            return cameraDirector != null && cameraDirector.IsBlending();
        }
    }
}
