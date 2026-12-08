# Dev Log: Finishing the boss, and the story's intro and ending

*Waldron Wang · December 8, 2026*

The game now has a beginning and an end. A new journal opens on the researcher's first entry, and extracting the
boss's core closes on their last one. Before that, the boss itself needed work: a few rule bugs, a camera
trigger that never fired, the real art for its spikes and lightning, and an intro so the fight doesn't start before
the sub is in the room. As usual it was built in small steps, each one played before the next. This log goes
through them in order.

---

## 1. Boss rules

### Fire rate after spikes are destroyed

**What we saw:** the boss should fire faster with every spike destroyed, but once all of them were gone its fire
rate slowly drifted back to normal.

**Why:** the cooldown was multiplied by a difficulty factor and written back into the same field every frame, so
the change kept stacking until it ran away.

**Fix:** the cooldown is now worked out from the base value each time, by how many spikes are left:

| Spikes left | 4 | 3 | 2 | 1 | 0 |
|---|---|---|---|---|---|
| Cooldown | × 1 | × 0.9 | × 0.85 | × 0.8 | × 0.75 |

Both of its attacks use it.

### Shooting a spike hurt the boss

**What we saw:** a torpedo that hit a spike also filled the boss's stun meter.

**Why:** the spikes are children of the boss. A torpedo looks for something it can hit in the object it touched
*and its parents*, and the spike had nothing of its own, so the hit went up to the boss.

**Fix:** the spike now takes hits itself. Each hit takes 10 off its 100 health, and the hit stops there. This also
fixed an older bug where a spike needed one hit more than it should.

### The boss can't be hurt before its spikes are gone

A team rule: the sub's shots do nothing to the boss while any spike is still standing.

---

## 2. The boss room camera

The boss room has its own camera that shows the whole room, and a trigger just inside the top door that switches
to it.

**What we saw:** entering the room did nothing.

**Why:** a merge clash. Two branches had each added a new physics layer in the same slot (14): one called it
**BossCameraTrigger**, the other **BossSpike**. After the merge, both names pointed at the same layer, and the
Physics 2D settings had two different collision tables, so the trigger never met the sub.

**Fix:** the triggers moved to their own layer, 15. In **Project Settings → Physics 2D**, the collision table must
have:

- BossCameraTrigger ↔ Player: **on**
- BossSpike ↔ PlayerProjectile: **on**
- BossSpike ↔ Player: **off**

---

## 3. The boss's art

The placeholder spikes, daggers and laser were replaced with the real animations.

- **The daggers** (the lightning between the boss and each spike) use the LIGHTNING_BEAM frames. Each frame is
  stretched to the dagger's length, so the art always reaches from the boss to the spike.
- **The spikes point at the boss.**

### The beams didn't show

**What we saw:** after setting up the art, no beams appeared.

**Why:** the prefabs had saved with the art's link empty.

**Fix:** the dagger and the laser now find their own picture (the child with the sprite) when the game starts.
There's nothing to drag in.

### The spikes' stun meters were hidden

**What we saw:** a spike's stun meter sat behind the walls, or behind the spike itself.

**Fix:** the meter now sits just past the spike's tip, on the boss's side, in open water. It is also drawn above
the walls and spikes. Each spike also finds its own meter. That matters because, while fixing this, re-adding the
meter left its link empty, and resetting the collider switched off its "is trigger".

### The laser was far too long

![The boss's laser reaching far out of the room, across the whole map](problem-laser-too-long.png)

**What we saw:** the laser crossed the whole level.

**Fix:** a fixed, shorter length. **Beam Length** on Boss.prefab goes from 200 to **15**.

---

## 4. The boss intro

The boss used to start fighting as soon as the level was built, before the sub had even reached its room. Now:

1. The sub crosses the trigger inside the top door. The boss camera takes over and a door closes the entrance
   behind it.
2. Once the camera has **fully** moved to the boss room, the sub is **held**: the player can't steer or fire.
3. The boss plays its intro. Until now the spikes have been resting against its body as part of it. After a short
   pause (0.5 s), they **launch out** to their places (0.6 s), and the **lightning grows** from the boss to each
   spike (0.5 s).
4. The fight begins: the boss starts to spin and attack, the spikes can be hit, and the player gets the sub back.

Before the intro the boss doesn't attack, spin or take hits, and its spikes can't be hit. The intro's timings are
on the boss, under **Intro**. For test scenes without a boss room, tick **Fight At Once**.

---

## 5. The story

The design document has an intro and an ending story. Both now show on the same journal paper as the main menu.

### Where they come in

- **The goal popup is gone.** It used to open at the start of the game.
- **The intro** shows **before the main menu, once per journal**: the first time the game is played, and again
  after "Start a new journal". **Turn the page** goes on to the main menu.
- **The ending** shows when the **boss's core is extracted**. The game waits 4 seconds so you can watch the boss
  sink. Then the dive's salvage is banked and saved, and the screen fades to black and back in on the ending.
  **Close the journal** fades out and opens the main menu.

### Scrolling

Neither story fits on one page. After a 4-second pause the text scrolls up slowly by itself (14 pixels a second),
and the mouse wheel scrolls it either way. The button is always under the text, so the player can move on at any
time. It turns rust red once the end has been read.

![The first try: the text runs into the date and is cut off at the bottom](problem-story-cut-off.webp)

**What we saw:** the text slid up under the date line, and at the top and bottom of the page it was sliced through
the middle of a line.

**Fix:** the text is now split into single lines. Each line **fades out before it reaches the top or bottom edge**
and fades in as it comes up from below, so a line is never shown cut in half. There is also a clear band between
the date and the first line.

### The real sea behind the pages

Both stories, and now the main menu too, show the **real game sea** behind the paper instead of a picture. That
means the same water colour, background layers and marine snow as a dive, plus bubbles rising through it.

- **The intro sinks.** The sea starts just below the surface and goes down into the deep as the text scrolls
  (scrolling back up brings it back up).
- **The ending rises.** It starts deep, where the boss was, and comes back up toward the surface as the text
  scrolls.
- **The main menu sits at your deepest depth.** A new journal shows water just below the surface; the deeper the
  player has been, the darker the menu gets.

The sea is filmed by its own camera, off to the side of the level.

**What we saw:** rooms and walls showed up behind the pages.

**Why:** the camera went down at a fixed spot (X −200), but the level is built differently each game and can reach
that far.

**Fix:** each time the sea turns on, it measures where the leftmost thing in the level is (walls, rooms, seabed,
base) and looks at water beyond it, with 20 units to spare.

### Moving between the pages and the base

- **Intro → main menu:** a quick camera move (1.6 s) from the intro's depth to the menu's depth, while the old page
  floats away and the menu page sinks in.
- **Main menu → base (Continue), and back (BACK on the shore):** at first this was a camera move too. It travelled
  all the way across from the sea camera to the base, and we didn't want it. Now it is a **dip through dark
  water**: deep-blue water covers the screen (0.4 s), the view jumps behind it, then the water clears (1.2 s).

---

## 6. Testing cheats (F1)

- **0 Teleport to the end room** went to the wrong room once the tutorial rooms were added to the level's room list.
  It now asks the level for the end room itself. **9 Teleport to the next room** follows the same order as the
  level: sea → entrance → … → end room.
- **B Beat the boss** (new): extracts the boss's core from anywhere in the dive, as if the claw had won, so the
  ending plays without fighting the boss.
- To see the intro again: **Delete Save File** on the Profile asset (⋮ menu), or **Start a new journal**.

---

## 7. How to change things

| What | Where |
|---|---|
| The story text | `UI/MainMenu.uxml`, one paragraph per label (intro and ending) |
| Scroll speed, pause before scrolling | **Story Screen** on the MainMenu prefab |
| How deep each story's sea starts and ends | **Story Screen**: Start Y / End Y, Ending Start Y / Ending End Y |
| The sea's margin from the level, the quick move, the bubbles | **Sea Backdrop** on the MainMenu prefab |
| How fast the water covers the screen | **Main Menu**: Cover Seconds (clearing: Leave Seconds) |
| The pause to watch the boss sink | **GameFlow**: Ending Delay |
| Turning the intro off while working | **GameFlow**: untick Show Story Intro |
