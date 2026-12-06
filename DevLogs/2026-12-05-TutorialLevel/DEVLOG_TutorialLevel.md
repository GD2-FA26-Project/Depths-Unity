# Dev Log: The first dive teaches you to dive

*Waldron Wang · December 5, 2026*

This morning the pause menu got a Tutorial page with 13 short animations
([the tutorials dev log](../2026-12-05-Tutorials/DEVLOG_Tutorials.md)). But a page only helps a player who opens it,
and a new player doesn't know there's anything to look up. So the first dive is now a **tutorial level**: four small
rooms above Zone 1, where each thing is taught at the moment the player needs it, then the game gets out of the way.

This log is about how it feels to play: what the player sees, when, and why.

---

## 1. The idea: learn in real rooms, at the right moment

Three rules shaped everything:

- **It's the real game.** The tutorial rooms are built exactly like Zone 1's rooms: the same cave walls, the same
  doors, the same fish and coral. Nothing has to be unlearned when the real zone starts.
- **Teach one thing at the moment it matters.** The "Shoot" card shows when the first fish is on screen, not before.
  The "Pull" card shows when the claw has actually caught something.
- **Never block the player.** The doors never lock. If a player swims past the fish without stunning it, nothing
  breaks: that step just waits and its cards show the first time anything gets stunned.

## 2. Four small rooms

The tutorial is a short vertical stack of rooms. Its last door opens straight into Zone 1's entrance, so the end of
the tutorial *is* the start of the game.

| Room | Size | What's in it | What it teaches |
|---|---|---|---|
| 1 | 32 × 18, one screen | Nothing: open water and a small rock | Swimming, and the two keys you'll want later (pause, map) |
| 2 | 32 × 18, one screen | A fish | Shoot, stun, fire the claw, pull |
| 3 | 32 × 36, a tall shaft | Coral | The other Harpoon creature |
| 4 | 32 × 18, one screen | A fish and coral | Nothing new: do it on your own |

<!-- Screenshot: the four tutorial rooms in the Scene view, stacked above Zone 1's entrance (the cyan gizmo boxes). -->

- **Small rooms, one screen if possible.** In a one-screen room the camera shows the whole room, so the player
  always sees the creature, the walls and the way out. There are no surprises off screen while they're still
  learning the controls.
- **Room 1 is empty on purpose.** The launch drops the player into a calm room with nothing in it: a place to try
  the controls with nothing chasing them.
- **Every room is one screen wide**, room 1 too. Its top door is in the middle, so the view at the door shows exactly
  the room under the seabed. The seabed doesn't reach down beside it, but that's never on screen: only the door
  has to join up, and it does.
- **Room 4 has no cards.** It's the exam: a fish and coral together, and the player uses what they just learned.

## 3. The cards

At each step the game pauses and shows one or more cards from the Tutorial page: the same animation and the same
caption, just without the list. The player sees the same pictures again later if they open the Tutorial page.

| When | Cards |
|---|---|
| The launch lands in room 1 | Move, Pause, Map |
| Entering room 2 (the fish) | Shoot, Stun |
| A creature is stunned for the first time | Change weapon, Fire the claw |
| The claw catches its first core (the tug of war starts) | Pull |
| Entering room 3 (the coral) | Which claw |
| Reaching Zone 1's entrance (the tutorial is beaten) | Air & hull |

<!-- Screenshot: a tutorial card in the dive (e.g. Shoot), showing "Tutorial 1 / 2" and the NEXT button. -->

- **Pause and Map come first.** They first went in room 4. We moved them to room 1 next to Move: room 1 is the only
  quiet moment in the tutorial, and they're the two keys a lost or overwhelmed player reaches for.
- **The cards follow the fight, not the rooms.** "Change weapon" and "Fire the claw" wait for the first stun, because
  the claw only makes sense once there's a stunned creature with a glowing core in front of you.
- **"Air & hull" comes last**, at the moment the real dive starts. Until then the player has more than enough of
  both; from here on, air is the clock of the whole game.

## 4. Making the pop-up feel good

The first version simply froze the game and put the cards up the instant a step happened. In play it felt bad, for
two reasons.

**The pause came out of nowhere.** One frame you're swimming, the next the world has stopped and a card covers the
screen. It felt like the game had crashed. Now there are three softer steps:

1. **A beat first.** When a step happens, the game waits 0.6 seconds before showing anything, so the player gets to
   see the room or the stunned fish first.
2. **The world slows down** to a stop over 0.4 seconds instead of stopping dead. The sub drifts to a halt.
3. **The card fades in** over the same 0.4 seconds.

**The camera was still moving.** Going through a door, the camera blends from the door view into the next room.
The card for the new room showed in the middle of that blend, with the room half on screen. Now a room's cards wait
until the camera shows the whole room and has stopped moving. A player who hangs around a door simply gets the card
a moment later, once they swim into the room.

## 5. Not losing a card to a misclick

Room 1 shows three cards in a row, and players click through popups fast. Two things went wrong:

- **A misclick skipped a card**, and there was no way back.
- **A double click on NEXT** went to the last card *and* clicked GOT IT on it, so the last card closed before anyone
  read it.

So the buttons now sit in three fixed slots that never move:

| Card | Left | Middle | Right |
|---|---|---|---|
| First | | | NEXT |
| In between | BACK | | NEXT |
| Last | BACK | **GOT IT** | |
| Only one card | | GOT IT | |

- **BACK** goes to the card before.
- **GOT IT is only on the last card, in the middle**, away from where NEXT was. A second click on NEXT lands on an
  empty slot and does nothing.
- **The heading counts the cards**: "Tutorial 2 / 3", so the player knows how many are left.
- **Escape** still closes everything at once, for players who already know the game.

<!-- Screenshot: the last card (Map, 3 / 3) with BACK on the left and GOT IT in the middle. -->

## 6. Cards for upgrades, when they're bought

Dash, Lunge and Surge aren't in the tutorial: they need upgrades a new player doesn't have. Those cards now show
**when they become useful**, once ever:

| When | Where | Cards |
|---|---|---|
| Buying **Dash** | At the base, right after the purchase | Dash |
| Buying the **Hook** | At the base, right after the purchase | Which claw |
| The Hook catches its first stunned crab or worm | In the dive, as the tug of war starts | Lunge, Surge |

- **Dash and the Hook show at the base**, over the upgrade page, a moment after buying. The player has just made the
  choice, so it's the best time to say what it does. Which claw comes back here because now it's *their* Hook it's
  talking about.
- **Lunge and Surge wait for the first real crab or worm duel.** They explain the two moves a crab can make on the
  rope, so they show right before the first one can happen.
- **Once ever.** The game remembers each of these, so they never interrupt a later dive.

<!-- Screenshot: the Dash card over the upgrades page at the base. -->

## 7. Leaving the tutorial behind

Beating the tutorial should feel like a step forward, and it shouldn't be in the way afterwards.

- **Beating it means reaching Zone 1.** At that moment the hull and air are refilled, so the first real run starts
  like every later one. The dive doesn't end there: the player keeps going into Zone 1.
- **Later dives skip it.** Every dive still launches from the base (the launch is part of the game's feel), but once
  the tutorial is beaten the screen fades to black on the way down and fades back in at Zone 1's entrance, with the
  player in control. It costs a couple of seconds, not a replay of four rooms.
- **It stays on the map.** The tutorial rooms are always part of the level, and once beaten the map shows them in
  full above Zone 1. Opening the map, the player sees where they came from and knows they're past it.
- **Losing the sub inside the tutorial** means the next dive plays it again, cards and all. It's short enough that
  this doesn't hurt.

<!-- Screenshot: the map after beating the tutorial: the four tutorial rooms fully drawn above an unexplored Zone 1. -->

### Depth stays honest

The tutorial sits on top of Zone 1, so Zone 1 now starts 90 m deeper than before (about 100 m down). We kept the **real depth** everywhere (the
surface is 0 m) rather than counting from Zone 1, so the number on the HUD never jumps. The upgrade depth needs moved
down by the same 90 m, so they still mean the same place in the zone:

| Needs | Before | Now |
|---|---|---|
| Second row of the skill tree | 100 m | 190 m |
| Third row of the skill tree | 180 m | 270 m |
| Oxygen levels 1 / 2 / 3 | 60 / 120 / 180 m | 150 / 210 / 270 m |

---

## 8. What's in Unity

| File | What changed |
|---|---|
| `Editor/TutorialRoomMaker.cs` | Menu **Depths > Rooms > Create Tutorial Rooms**: builds the four rooms and adds them to Zone 1. |
| `ZoneData.cs`, `Zone 1.asset` | A zone's **Tutorial Rooms** list, stacked above its entrance, top to bottom. |
| `DiveDirector.cs`, `Game.unity` | Stacks the tutorial rooms above the entrance every dive. The DiveDirector moved down 90 units. |
| `GameFlow.cs` | The two launches (into the tutorial, or the fade to Zone 1), beating the tutorial, and the card pause: the slow-down (**Card Slow Down Seconds**) and cards at the base. |
| `TutorialGuide.cs` (new) | Which cards show when: both lists from sections 3 and 6, and the wait for the camera (**Show Delay**). |
| `PauseMenu.cs`, `Pause.uxml`, `Popup.uss` | The cards: BACK / GOT IT / NEXT, the "2 / 3" count, the fade-in. |
| `CameraDirector.cs` | The camera cuts after the fade to Zone 1, and tells the guide when it has settled. |
| `MapScreen.cs` | Shows the tutorial rooms in full once the tutorial is beaten. |
| `Profile.cs` | Saves whether the tutorial is beaten and which upgrade cards have shown. |
| `UpgradeTree.asset` | Every depth need raised by 90 m. |
| `DevCheats.cs` | **T** switches "tutorial beaten" on and off (saves and reloads). |

**Setup:** the **TutorialGuide** component goes on the GameFlow prefab, next to GameFlow (nothing to assign).

**To play the tutorial again:** F1, then T until it says `[off]`. To see the upgrade cards again, delete the save
(F1, then Delete).
