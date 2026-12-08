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
| **Header** | "Creature Log", and under it how many are studied, e.g. **Studied 3 / 6**, lined up with the right edge of the cards |
| **The list** | One **big card** per creature: there are only six, so each card has room for a small window with the creature in it, its number ("No. 3") and its name |
| **The window** | The picked creature's animation, smaller than the tutorial page's: here the notes matter too. Its idle plays when the page opens, and the animation's name ("IDLE") is written under the window |
| **The arrow** | A small paper arrow inside the window's right edge, for a creature with more than one animation. Clicking it plays the next one (the name under the window changes to "ATTACK"), and clicking again goes back |
| **Field notes** | Beside the window: the creature's **Toughness**, **Speed**, **Touch damage**, the **Tool requirement** (which claw extracts it), and what its **Core** is worth (section 3) |
| **The note** | "SPECIMEN No. 3", the creature's name, big and in the stamp colour, and the researcher's notes about it. Long notes scroll inside the note, so the page never changes size |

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
| 2 | Coral | the coral | Idle, **Attack** |
| 3 | Worm | the worm | Idle |
| 4 | Crab | the crab | Idle |
| 5 | Crawler | the Crawler | Idle, **Attack** |
| 6 | Ancient Lionfish | the boss | Idle |

The **Coral**'s Attack is its shot: it swells up, its trunk glows, and a bullet flies out of the glow and off the
window, the same bullet picture it fires in the dive, at the same speed. One shot every 1.25 seconds, each a little
off its line (up to 15 degrees, like its aim in the dive), so no two look the same.

The **Crawler** is the one from [the Crawler dev log](../2026-12-08-Crawler/DEVLOG_Crawler.md) (its notes call it a
sea pig). Its Attack is its leap, played as the artist drew it: it crouches, jumps up the window and lands upside down on a ceiling.

### Field notes

The numbers beside the window are read from each creature's enemy data, so they always match the game:

| Stat | From | Example |
|---|---|---|
| **Toughness** | how much stun knocks it out (Stun Threshold) | Fish 24, Crawler 65, Lionfish 400 |
| **Speed** | its top speed (Move Speed) | Worm 6 m/s; the coral and the lionfish "Stationary" |
| **Touch damage** | hull lost when it touches the sub (Contact Damage) | Crawler 25; the fish "Peace and Love" |
| **Tool requirement** | which claw extracts it | Harpoon or Hook |
| **Core worth** | the salvage its core brings back | Fish 3, Lionfish 300 |

A locked creature shows **???** for each of them.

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
| **Stats** | The creature's enemy data, where the field notes are read from |
| **Picture Size** | How big the creature is drawn. Most of the art sits small in the middle of a big picture, so a small creature needs more (Fish 2.4, Worm 2.2), one that fills its picture about 1 |
| **Animations** | Each with a name, a speed and its parts: the pictures, and an **Offset** to move art that is drawn off-centre (the coral is drawn low in its picture, so it is raised) |
| **Shot** (in an animation) | What it fires: the **Picture**, the picture it fires on (**Fire On Frame**), where it starts (**Start**, measured like Offset), which way it flies (**Angle**, 0 = right, 90 = up), how far off that line a shot may go (**Aim Error**) and its **Speed**. No Picture = no shots |

Which creature unlocks which page is the new **Creature Log Id** field on each enemy's data
(`Data/Enemies/...asset`).

To add the arrow to another creature, give it a second animation in the asset.

The coral's Attack plays its three attack pictures and then rests on its idle picture for seven more, so it fires
once per loop instead of without a break: the rest is the idle picture listed seven times. Fewer of them fire faster.

## 6. Telling the player about a new page

A new page shouldn't wait for the player to wander into the log, so it's pointed out twice: once in the dive, the
moment it happens, and once at the base, until the page has been read.

### In the dive: the new page tag

The **first time ever** a creature's core comes out, a small paper tag slides in from the right edge, just under the
salvage and depth tag:

| Part | What it shows |
|---|---|
| **The window** | The creature, drawn exactly like its card's small window in the log |
| **The text** | "No. 3 in the creature log", and the creature's name under it |
| **The stamp** | A rust **NEW** stamp on the tag's top right corner |

It stays **3 seconds** and slides back out. It sits at the screen's edge like the other HUD tags, so it doesn't
cover the tug of war. Some details:

- **Only the first time.** Extracting a second worm, in this dive or a later one, shows nothing.
- **It waits while the game is frozen.** If a tutorial card freezes the world right after the extraction, the tag's
  3 seconds stop counting until the game goes on, so it isn't missed behind the card.
- **Two at once** (two new creatures extracted close together) show one after the other.
- The page is still only saved when the dive ends (section 2): the tag only says what the save will hold.

### At the base: NEW stamps

- **On the CREATURE LOG button**, a rust **NEW** stamp, while any unlocked page hasn't been looked at yet.
- **On each such card** in the log, the same stamp.
- **Opening the log goes to the first new page.** Picking a card takes its stamp off; when none are left, the button's
  goes too.
- **It's saved the moment a page is looked at**, so the stamps don't come back after quitting.

Saves from before this change don't know which pages were read, so their pages start without stamps.

## 7. Testing

The F1 cheat panel has a new line, **L: Open every creature log page**. It unlocks all six and saves; the page shows
them the next time it's opened. **B (Beat the boss)** now unlocks the lionfish's page too, like a real extraction.

The six pages opened by **L** all start with a NEW stamp, which is a quick way to see the stamps. To see the dive's
tag, delete the save file and extract a fish in a dive.

To see the locked pages again, delete the save file (**Del** in the cheat panel).

---

## Still open

- **Not played yet.** The page, the new page tag and the NEW stamps were checked only by building the code outside
  Unity. They need one look in Play mode.
- **One drag in Unity:** the CreatureLog asset goes into the **Creature Log** field of the **BaseScreen** prefab
  (until then the button stays greyed out), and into DevCheats' **Creature Log** field on the GameFlow prefab for
  the L cheat.
- **Picture sizes are first guesses**, made from the pictures alone. Each creature should be checked in the window
  and its Picture Size or Offset adjusted.
- **The tag's place** (140 px from the top, under the salvage tag) was worked out from the tag sizes, not seen.
  If it overlaps the salvage tag, change `top` in `.new-page-tag` (Hud.uss).
- **A screenshot of the page** for this log, once it has been played.
