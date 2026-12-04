# Dev Log: The UI gets its look, a salvage journal

*Waldron Wang · December 4, 2026*

A month ago the base screen got its layout ([the base screen dev log](../2026-11-03-BaseUI/DEVLOG_BaseUI.md)).
It was built with a placeholder look on purpose. This week every screen got a real look: the base, the upgrades
page, the dive HUD, and a brand-new main menu. Everything now looks like a diver's field journal: paper
cards taped on, typewriter text, and a rust-red ink stamp for the things that matter most.

---

## 1. Why the UI needed a look

The placeholder UI was flat and web-like: rounded slate boxes, a bright orange button and a sans-serif font. The
layout worked, but the look didn't belong to our game. Our sprites are hand-inked, with thick black outlines and a
slate / mint / orange palette, and the UI looked like it came from somewhere else.

| Shore (November, placeholder look) | Loadout (November, placeholder look) |
|---|---|
| ![The November shore: slate buttons and a bright orange Go Diving button](../2026-11-03-BaseUI/final-shore.png) | ![The November loadout: slate blocks with orange labels](../2026-11-03-BaseUI/final-loadout.png) |

*The layout we kept. Only the look changes in this log.*

## 2. Picking a direction

We mocked three directions:

| | Direction | The idea |
|---|---|---|
| A | Inked cartoon | The UI drawn like the sprites: thick outlines, flat colours |
| B | Instrument panel | The UI as the sub's own dials and gauges |
| **C** | **Salvage journal** | **The UI as a diver's notebook: paper cards, tape, a typewriter, an ink stamp** |

We picked **C**. It gives the game a voice: you're a diver writing down what you find. For the colours we chose
**warm paper with a rust stamp** over a cooler paper with an orange stamp:

| Colour | Used for |
|---|---|
| paper `#e9e0c9` | cards, panels, buttons |
| ink `#3a2a22` | text, outlines, bar fills |
| stamp `#b8410f` | the main actions (Go Diving, Buy), "Owned", the selected thing |
| tape `#c9b88f` | tape strips, tabs that aren't showing |
| dim `#9a8f7a` | locked or not available yet, like faded pencil |

The font is **Special Elite**, a typewriter font. In the first pass, numbers used a plain font. Now every piece of
text uses the typewriter font, so size and colour alone say what matters.

---

## 3. The base screen

### Shore

| First paper pass | Tape added | Now |
|---|---|---|
| ![Paper cards over the shore, no tape, a "Salvage 0" tag](shore-1-first-paper.webp) | ![The same cards held on with tape, and a taped salvage tag](shore-2-tape.webp) | ![The salvage tag shows the coin and the number only](shore-3-coin.webp) |

- **Paper cards.** Upgrades and Creature Log are paper cards, and the Creature Log is faded because it isn't
  ready yet. Go Diving is the stamp: a rust double frame and rust text.
- **Tape.** Strips of see-through tape hold the cards on, each at its own angle, like notes stuck on by hand.
- **The salvage tag** dropped the word "Salvage". The coin icon already says it, and the upgrades page and the
  HUD show it the same way.

![Close-up: tape over the corners of the salvage tag and the cards](shore-tape-closeup.webp)

### Loadout

The two weapon blocks became paper cards taped to the screen, with the turret drawn upright and the names typed
underneath.

| First try: circled | Now: underlined |
|---|---|
| ![The equipped gun circled with a big rust oval](loadout-1-circle.png) | ![The gun's name underlined in rust](loadout-2-underline.png) |

The first try circled the chosen weapon in rust, like a pen mark. The circle was big and covered the turret
picture. Now hovering a weapon lifts it a little and underlines its name in rust, which is a much smaller pen mark.

![The whole loadout view: the sub, the two taped cards and Go Diving](loadout-full.webp)

### Upgrades

| First pass | Now |
|---|---|
| ![Upgrades page: plain-text requirements, words for depth and salvage, a big Owned button](upgrades-1-first.webp) | ![Upgrades page: lock icons, icons for depth and salvage, the details showing 9 → 11](upgrades-2-selected.webp) |

The page is one big taped sheet: tabs at the top, the three branches as columns, and a details note at the bottom.
From the first pass to now:

- **Locked upgrades show a lock** and their requirement ("Reach 100 m", "Needs Torpedo") in faded pencil.
  Owned ones get a rust **Owned** stamp.
- **The details show the change, not just a description.** "Harpoon range 9 → 11": the old value in faded pencil,
  the new one in rust. The description moved under it, smaller.
- **The header uses icons**: a depth line for the deepest dive and the coin for salvage, instead of words.
- The button follows the same rule: it says what's stopping you (a lock and "Reach 100 m") or what you can do.

![The upgrades page before anything is picked: the details note says "Pick an upgrade"](upgrades-2-nothing-picked.webp)

---

## 4. The dive HUD

During the dive, the UI has to stay out of the way. So the HUD is just **small paper tags at the screen edges**,
and the middle of the screen stays clear.

![The dive: hull top left, salvage and depth top right, weapons bottom left, oxygen bottom right](hud-dive.webp)

| Weapon tag | Oxygen |
|---|---|
| ![The gun's card with a rust Q badge and a rust outline](hud-weapon-tag.png) | ![A tall ink box with pencil hatching at 61%](hud-oxygen.png) |

- **Bars are ink boxes filled with pencil hatching**: the hull along the top, the oxygen standing up.
- **Weapons** are cards with the turret drawn on its side. The active slot has a rust outline and a rust **Q** /
  **E** badge; the other slot is faded. When a slot has two weapons, the second card peeks out behind the first.
- **Reloading** shows as pencil hatching over the card that clears from left to right as the cooldown runs out.
- Only one tag tilts and uses the stamp colour: **"EXTRACTING - PULL AWAY!"**, because that's the moment that needs
  the player's attention.

---

## 5. A main menu: the sinking journal

The game didn't have a main menu, so we designed one around the journal idea. We tried an open journal, a closed
cover with tabs, and a contents page. We liked the **contents page**, but not on a desk. After trying a few
backgrounds we chose the one with the most mood: **a single journal page sinking through the deep sea.**

Then we made it part of the story. The page is torn from the field journal of a **former researcher** who went down
before you. Their name is washed out, and their last entry fades into a smudge: *"Day 41. The lights below the last
marker are not ours. Going down to see. If anyone finds this..."* It's the first clue, before the player even
starts. (The text is a placeholder for now.)

![The first version: a stained page with circles, a rust rectangle, dotted lines and a circled "Continue the dive"](menu-1-first.webp)
*The first version in Unity.*

The first version had too much on it, so we cleaned it up:

- **The contents are just the four entries now.** The dotted lines, the hints on the right ("dive 1", "p. 1",
  "inside cover", "close it") and the circle around Continue the dive are gone. Continue stands out by being
  bigger and in rust ink.
- **The page was redrawn.** The rings, the rectangle and the fold line didn't mean anything, and the outline looked
  like a polygon with sharp corners. The new page has soft, slightly wavy edges and rounded corners, one torn edge
  where it was ripped out of the journal, faint uneven aging, and a bottom soaked by the sea.

![The redrawn page: soft wavy edges, a torn left edge, ruled lines and a sea-stained bottom](menu-2-page-redrawn.png)

**Motion:** the page drifts and rocks slowly while bubbles rise past it. **Continue** makes the page float up and
fade out over the base.

**Going to Settings** took a few tries:

| Try | What happened |
|---|---|
| The page squeezes to a thin line and back, like a flip | It didn't look like a page turning. (UI Toolkit can't turn a page in 3D, so a squeeze was all it could be.) |
| A loose note floats in over the dimmed page | We built it to compare it with the ink wash, and kept the ink wash. |
| **The ink washes out** | **The one we kept.** The page stays put; the old text fades and runs down a little, like ink in water, and the new text soaks in. It suits a page that's been underwater. |

The same ink wash is used for **Start a new journal**, which first asks *"Tear out every page?"* before it deletes
the save.

---

## 6. A tool for testing: the dev cheats panel

To test all of this (and everything else) faster, debug builds now have a cheats panel. **F1** opens it, and
number keys run a cheat: god mode, endless air, no cooldowns, more salvage, stun every creature nearby, win the tug
of war, teleport to the next room or the exit, own every upgrade, or delete the save. It's switched off in normal
builds.

![The dev cheats panel over the shore, listing the cheats and their keys](dev-cheats.webp)

---

## 7. What's in Unity

| File | What changed |
|---|---|
| `Base.uss`, `Hud.uss`, `Popup.uss`, `Map.uss` | The journal look: paper cards, tape, ink and stamp colours, the typewriter font, pencil hatching. |
| `Art/UI` | Paper cards (plain, faded, stamp), tape, pencil hatching, the lock; the main menu's sea, page and ink smudge. |
| `Art/Fonts` | Special Elite. |
| `MainMenu.uxml` / `.uss`, `MainMenu.cs` | The new main menu: the sinking page, bubbles, the ink wash, Continue / New journal / Settings / Quit. |
| `GameFlow.cs` | A new **MainMenu** phase at the start of the game, before the intro and the base. |
| `DevCheats.cs` | The cheats panel. |

The main menu shows once each time the game starts. To skip it while developing, untick **Show Main Menu At Game
Start** on the GameFlow prefab.
