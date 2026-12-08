# Dev Log: The Creature Log

*Waldron Wang · December 8, 2026*

The **Creature Log** button on the shore view ([the base UI dev log](../2026-11-03-BaseUI/DEVLOG_BaseUI.md)) was
greyed out until now. It now opens the researcher's notes on every creature
of The Gorge: all six of them, from the fish to the Ancient Lionfish. A creature's page stays a black shape and
**???** until the player extracts its core for the first time.

---

## 1. The page

The page is laid out like the pause menu's tutorial page
([the tutorials dev log](../2026-12-05-Tutorials/DEVLOG_Tutorials.md)), on the same taped paper as the Upgrades page:
the list on the left, the picked creature on the right.

| Part | What it shows |
|---|---|
| **Header** | "Creature Log", and how many are studied, e.g. **Studied 3 / 6** |
| **The list** | One **big card** per creature: there are only six, so each card has room for a small window with the creature in it, its number ("No. 3") and its name |
| **The window** | The picked creature's animation, smaller than the tutorial page's: here the notes matter too. Its idle plays when the page opens, and the animation's name ("IDLE") is written under the window |
| **The arrow** | A paper arrow to the right of the window, for a creature with more than one animation. It carries the next animation's name ("Attack"); clicking it plays that one, and clicking again goes back |
| **The note** | "SPECIMEN No. 3", the creature's name, and the researcher's notes about it. Long notes scroll inside the note, so the page never changes size |

## 2. Locked until extracted

A creature's page unlocks the **first time its core is extracted**, in any dive:

- **Locked:** in the list, the card is faded, its name is **???** and its small window shows only a **black shape**.
  Picked, the window shows that shape standing still under a lock, and the note says *"Not studied yet. Extract
  this creature's core to fill in this page."* The arrow and the animation's name stay hidden, so the player can't
  see a creature's moves before catching one.
- **Unlocked:** the name, the notes and the animations.

The page unlocks **the moment the claw wins the tug of war**, the same moment the core comes out. It is written into
the save when the dive's results are saved, however the dive ended: out of air, hull destroyed, back at the exit or
the boss beaten. So a player who extracts a worm and then runs out of air still keeps the worm's page.

Different versions of one creature unlock the same page: **Crab, CrabV2 and CrabV3** all unlock the Crab.

## 3. The six creatures

The names and notes are the researcher's journal entries from the design document.

| No. | Creature | Unlocked by extracting | Animations |
|---|---|---|---|
| 1 | Fish | the fish | Idle |
| 2 | Coral | the coral | Idle |
| 3 | Worm | the worm | Idle |
| 4 | Crab | the crab | Idle |
| 5 | Sea Pig | the Crawler | Idle, **Attack** |
| 6 | Ancient Lionfish | the boss | Idle |

The **Sea Pig** is the Crawler from [the Crawler dev log](../2026-12-08-Crawler/DEVLOG_Crawler.md). Its Attack
is its leap, played as the artist drew it: it crouches, jumps up the window and lands upside down on a ceiling.

## 4. How the animations are drawn

The tutorial page films each animation with its own camera. The creature log doesn't need that: a creature here
only stands in place and loops its pictures. So the log **plays the creature's own animation frames straight on the
page**, the same pictures the enemy plays in the dive, at the same speed (8 frames a second; the lionfish 5).

- **No new art and nothing to set up per creature.** A redrawn frame shows up in the log too.
- **The worm is drawn whole.** In the game it's five separate pieces (head, three body pieces, tail) that follow
  each other. In the log the five pieces are laid out in a row, spaced as they are on the Worm prefab, each playing
  its own frames.
- **The small window on each card** is the same drawing, held on its first frame.

## 5. Changing a creature

Everything about the pages is in one asset, `Data/CreatureLog/CreatureLog.asset`:

| Field | What it changes |
|---|---|
| **Id** | What the save file remembers it by (`fish`, `coral`, `worm`, `crab`, `seapig`, `lionfish`) |
| **Display Name** | The name once unlocked |
| **Description** | The notes. An empty line starts a new paragraph (the lionfish has two) |
| **Picture Size** | How big the creature is drawn. Most of the art sits small in the middle of a big picture, so a small creature needs more (Fish 2.4, Worm 2.2), one that fills its picture about 1 |
| **Animations** | Each with a name, a speed and its parts: the pictures, and an **Offset** to move art that is drawn off-centre (the coral is drawn low in its picture, so it is raised) |

Which creature unlocks which page is the new **Creature Log Id** field on each enemy's data
(`Data/Enemies/...asset`).

To add the arrow to another creature, give it a second animation in the asset. The coral, for example, already has
attack frames for its shot.

## 6. Testing

The F1 cheat panel has a new line, **L: Open every creature log page**. It unlocks all six and saves; the page shows
them the next time it's opened. **B (Beat the boss)** now unlocks the lionfish's page too, like a real extraction.

To see the locked pages again, delete the save file (**Del** in the cheat panel).

---

## Still open

- **Not played yet.** The page was checked only by building the code outside Unity. It needs one look in Play mode.
- **One drag in Unity:** the CreatureLog asset goes into the **Creature Log** field of the **BaseScreen** prefab
  (until then the button stays greyed out), and into DevCheats' **Creature Log** field on the GameFlow prefab for
  the L cheat.
- **Picture sizes are first guesses**, made from the pictures alone. Each creature should be checked in the window
  and its Picture Size or Offset adjusted.
- **A screenshot of the page** for this log, once it has been played.
