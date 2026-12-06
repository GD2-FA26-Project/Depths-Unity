using System.Collections.Generic;
using Depths.Enemies;
using Depths.Player;
using Depths.World;
using UnityEngine;

namespace Depths.Core
{
    /// <summary>
    /// TUTORIAL GUIDE: during the tutorial dive, pops up tutorial cards at each step ("enter room 2 → Shoot, Stun").
    /// The whole list of steps is in one place: 'steps' below. Each step shows its cards once, the first time its
    /// condition holds; a step the player skips waits (its cards show whenever the condition happens later).
    ///
    /// Only guides a dive that starts with the tutorial not beaten (GameFlow.IsTutorialDone) in a level that has
    /// tutorial rooms. It keeps guiding after the tutorial is beaten in that dive, so the last step ("Air & hull",
    /// on reaching Zone 1's entrance) can show. Which cards were shown isn't saved: losing the sub in the tutorial
    /// replays it, cards and all.
    ///
    /// Owns: the step list (which cards show, and when), and which steps have shown this dive.
    /// Never does: pause or show anything itself (it ASKS GameFlow.ShowTutorialCards; the PauseMenu draws the cards),
    ///       or know what a card says (the Tutorials asset; cards are named by their title there).
    ///
    /// It reads: GameFlow (phase, paused, tutorial beaten), the DiveDirector (the tutorial rooms, Zone 1's entrance,
    /// which room the sub is in), the sub (position, claw tugging) and Enemy.AnyStunned().
    ///
    /// To change...
    ///   - which cards show when, or their order:  'steps' below. A card's title must match the Tutorials asset
    ///                                              exactly (the PauseMenu logs an error for a title it can't find).
    ///   - a new kind of condition:                a value in Trigger, and a case in IsHappening().
    ///   - a card's text or animation:             _Depth/Data/Tutorials/Tutorials.asset.
    ///
    /// Setup: on the GameFlow prefab, next to GameFlow. Nothing to assign.
    /// </summary>
    public class TutorialGuide : MonoBehaviour
    {
        // What makes a step's cards show.
        private enum Trigger
        {
            InTutorialRoom,   // the sub is in tutorial room number 'room' (1 = the top one)
            AnyStunned,       // a creature is stunned
            ClawTugging,      // the claw has latched on and the tug of war runs
            InZone1,          // the sub is in Zone 1's entrance room (this beats the tutorial)
        }

        // One step: when it happens, and the cards it shows (titles in the Tutorials asset, in order).
        private class Step
        {
            public Trigger trigger;
            public int room;          // only for InTutorialRoom: 1 = the top tutorial room
            public string[] cards;
            public bool shown;        // shown this dive already

            public Step(Trigger trigger, int room, params string[] cards)
            {
                this.trigger = trigger;
                this.room = room;
                this.cards = cards;
            }
        }

        // THE STEP LIST. Checked every frame, top to bottom; the first step not shown yet whose condition holds shows
        // its cards (one step at a time: the others wait for the next frame after the cards close).
        private readonly Step[] steps =
        {
            new Step(Trigger.InTutorialRoom, 1, "Move"),
            new Step(Trigger.InTutorialRoom, 2, "Shoot", "Stun"),
            new Step(Trigger.AnyStunned, 0, "Change weapon", "Fire the claw"),
            new Step(Trigger.ClawTugging, 0, "Pull"),
            new Step(Trigger.InTutorialRoom, 3, "Which claw"),
            new Step(Trigger.InTutorialRoom, 4, "Pause", "Map"),
            new Step(Trigger.InZone1, 0, "Air & hull"),
        };

        private bool guiding;                 // this dive started in the tutorial: the steps run
        private bool wasDiving;               // was the phase Diving last frame? (to notice the dive starting)
        private List<Room> tutorialRooms;     // the level's tutorial rooms, top to bottom (read when the dive starts)

        // ---------------------------------------------------------------- Unity events

        // Every frame: decide when the dive starts whether to guide it, then show the next step that is happening.
        // (Pausing isn't a phase: the phase stays Diving while cards are showing.)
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

            if (!guiding || !diving || flow.IsPaused() || Submarine.Current == null)
            {
                return;
            }

            foreach (Step step in steps)
            {
                if (!step.shown && IsHappening(step))
                {
                    // If GameFlow can't show them right now, the step stays waiting and is tried again next frame.
                    step.shown = flow.ShowTutorialCards(step.cards);
                    return;
                }
            }
        }

        // ---------------------------------------------------------------- Steps

        // The dive has started (the launch is over): guide it only if the tutorial isn't beaten yet and the level
        // has tutorial rooms.
        private void StartGuiding()
        {
            DiveDirector level = DiveDirector.Current;
            guiding = !GameFlow.Current.IsTutorialDone() && level != null && level.HasTutorial();
            if (guiding)
            {
                tutorialRooms = level.GetTutorialRooms();
            }
        }

        // Whether the step's condition holds right now.
        private bool IsHappening(Step step)
        {
            switch (step.trigger)
            {
                case Trigger.InTutorialRoom:
                    return IsSubIn(GetTutorialRoom(step.room));
                case Trigger.AnyStunned:
                    return Enemy.AnyStunned();
                case Trigger.ClawTugging:
                    return Submarine.Current.IsClawTugging();
                case Trigger.InZone1:
                    return IsSubIn(DiveDirector.Current.GetEntranceRoom());
                default:
                    return false;
            }
        }

        // Tutorial room number 'number' (1 = the top one), or null if the level has fewer.
        private Room GetTutorialRoom(int number)
        {
            int index = number - 1;
            if (index < 0 || index >= tutorialRooms.Count)
            {
                return null;
            }
            return tutorialRooms[index];
        }

        // Whether the sub is inside this room. False for null.
        private static bool IsSubIn(Room room)
        {
            if (room == null)
            {
                return false;
            }
            return DiveDirector.Current.FindRoomAt(Submarine.Current.transform.position) == room;
        }
    }
}
