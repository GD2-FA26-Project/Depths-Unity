# Dev Log: The core and weapon art, and the extraction rope

*Waldron Wang · November 14, 2026*

The artist's new art is in the game. After a won extraction the core now rides back to the sub on the claw, the
HUD shows the core instead of the word "Salvage", and the Hook and the Harpoon fire their real claws on real
chains. Putting real art on the rope showed up a run of problems with where the rope is tied, how the turret aims
and how the chain is drawn. This log covers the design first, then the eleven problems we found while
playtesting and how we fixed each one.

![The Hook's real chain during a tug of war, coming out of the weapon on the turret](hook-chain-tug.webp)

---

## 1. The design

### The core

![The core art riding back to the sub at the claw's tip, on the old plain line](core-on-claw.png)

When the player wins the tug of war, the core art appears at the claw's tip and travels back to the sub with it.
The salvage is added when the claw arrives, as before.

The top-right HUD panel now shows the core icon and a number, lined up with the depth:

```
(core):  12
Depth:   340 m
```

- **On the claw:** **Core Size** and **Core Tip Offset** on `Claw.prefab` set how big the core is and how far
  into the jaws it sits.
- **On the HUD:** the icon is set under `.core-icon` in `Hud.uss`. The left part of each row is 72px wide, so
  both numbers start at the same edge.

### The weapon art

The artist gave each weapon its own folder, `Art/Submarine/Hook/` and `Art/Submarine/Harpoon/`. Every piece is
drawn on the sub's 600 × 600 canvas, pointing down, with the turret's mount at the center, so they all line up.

Both weapons share one `Claw.prefab`. Each weapon's art is set on its own asset in `Data/Weapons`:

| Field | Hook | Harpoon |
|---|---|---|
| **Turret Sprite** | `submarine_hook` | `submarine_harpoon` |
| **Turret Empty Sprite** (while the claw is out) | `submarine_hook-empty` | `submarine_harpoon-empty` |
| **Claw Sprite** | `submarine_hook-shot` | `harpoon-head` (a slice of `submarine_harpoon-tip`) |
| **Chain Sprite** (repeated along the rope) | `submarine_hook-chain` | `harpoon-shaft` (a slice of `submarine_harpoon-tip`) |

A new claw weapon only needs its sprites dragged into these fields. The steps are under "Add a weapon" in
`ARCHITECTURE.md`.

### Draw order

Back to front: the hull (0), the rope or chain (1), the claw (2), the carried core (3), the weapon on the
turret (4), and the sparks (5). The chain is drawn over the hull and comes out from under the weapon.

### The rope and the aim

- **The rope is tied at the barrel's mouth** (**Rope Start** on each weapon), not at the sub's center. The chain
  is never drawn further into the turret than that.
- **The claw reels back to Muzzle Distance**, where the loaded turret art draws it, so it disappears just as the
  loaded art comes back.
- **Rope tight:** the mouse can't turn the turret. It points along the rope at the claw.
- **Rope slack:** the turret follows the mouse, but stops at the angle where the barrel would pull the rope tight
  again. More slack means more freedom.
- **Q and E** do nothing while a claw is out, so the weapon holding the rope stays on the turret.
- **The claw hangs along the rope,** but never turns more than 90° from pointing away from the sub, so it never
  faces the sub. The chain always ends at the claw's back.

The tug of war itself didn't change. It still measures the rope from the sub's center. The drawn rope just leaves
out the part inside the turret, so it looks tight exactly when the fight treats it as tight.

### How to tune it

On each weapon asset (values save, even when changed in Play mode):

- **Chain Spacing** (Hook 0.68, Harpoon 0.27): if the links show gaps or bunch up.
- **Chain Claw Gap** (0.3): if the chain sits inside the claw or stops short of it. The harpoon head's back is
  about 0.33 behind its grip.
- **Rope Start** (Hook 0.8, Harpoon 0.78): if the chain starts outside or inside the barrel. Smaller tucks it in.
- **Muzzle Distance** (1.08): if the claw jumps when it's put away.

In code: `RopeLookBack`, `ClawMaxTurnFromSub` and `ClawTurnSpeed` at the top of `Claw.cs`, and
`RopeTurretTurnSpeed` at the top of `Submarine.Weapons.cs`.

---

## 2. Problems from playtesting

### Problem 1: the core didn't show

**What we saw:** the HUD icon was broken, and no core appeared on the claw after an extraction.

**Why:** `core.png` is a 600 × 600 canvas with an 80 × 75 px core in the middle. It was imported as a **Single**
sprite, so Unity treated the whole canvas as the core. Scaled to 0.5 units, the visible core came out about 0.07
units wide. The HUD pointed at a cropped slice, `core_0`, which doesn't exist while the import is Single.

**Fix:** we set the Sprite Mode to **Multiple**, so the existing `core_0` slice became the real sprite, and
pointed `Claw.prefab`'s Core Sprite at it.

### Problems 2 to 5: the first playtest with the real chain

![The chain starts under the hull at the sub's nose, while the turret aims down and to the left](problem-chain-under-hull.webp)

![The turret points one way while the chain comes out from under the hull](problem-chain-from-hull.png)

One playtest turned up four problems at once.

**Problem 2, the chain was behind the sub.** The rope's sorting order was −1 and the hull's is 0. **Fix:** the
draw order above.

**Problem 3, the claw faced the sub for a moment.** The claw pointed along the last bit of rope, which can whip
past the claw for one frame. **Fix (first try):** the claw always pointed along the line from the sub's center
out to the claw. This caused problem 11 and was replaced there.

**Problem 4, the chain was tied to the sub's center.** **Fix:** the rope is tied at the end of the weapon, and the
claw reels back to that point. We set Muzzle Distance on both weapons to 1.08 (it was 1 and 1.25), where the
loaded art draws the claw, so putting it away doesn't jump.

**Problem 5, the mouse turned the turret freely during extraction.** The turret pointed at the mouse while the
rope pulled the other way. **Fix:** the tight and slack rules in "The rope and the aim" above. The slack limit
comes from the barrel's length, the rope left over and the distance to the claw.

### Problem 6: the Harpoon had no rope art

![Before: the Harpoon fired its tip on a plain grey line](harpoon-plain-line.webp)

**What we saw:** the Harpoon's art came as one piece, a tip with a short shaft, so its rope stayed a plain line.

**Fix:** we cut `submarine_harpoon-tip.png` into two slices in its import settings, without touching the PNG.
`harpoon-head` is the arrowhead and became the Claw Sprite. `harpoon-shaft` is a plain bit of the shaft and became
the Chain Sprite, repeated every 0.27 units.

### Problem 7: the rope wasn't attached to the weapon

![The Harpoon's shaft starts below the hull, with a gap between it and the end of the barrel](problem-rope-gap.png)

**What we saw:** a gap between the end of the barrel and the start of the rope.

**Why:** the rope started at the muzzle point, 1.08 units from the turret's center, but the empty barrel ends
sooner. The last whole chain piece could also stop up to half a piece short of that point.

**Fix (first try):** we drew the chain on past the muzzle to the turret's center, so the weapon art would hide
the extra part. This caused problem 10 and was replaced there.

### Problem 8: the rope looked unnatural near the weapon

**What we saw:** the rope kinked sharply where it left the barrel.

**Why:** the rope left the barrel at whatever angle its physics gave it.

**Fix:**

- The first three rope points are pulled toward the barrel's direction (by 1, 0.67 and 0.33 of the way), so the
  rope bends away gradually. The old points move by the same amount, so the rope doesn't gain any speed.
- While a claw is out, the turret turns toward where the rope allows at up to 540° per second, instead of
  jumping there in one frame.

### Problem 9: the rope disappeared

**What we saw:** with both weapons, often but not every time, the whole rope vanished for the rest of the shot.

**How we found it:** we first ruled out the usual suspects:

- **Lighting:** the global light is white at full strength and reaches the chain everywhere.
- **Draw order:** only the weapon on the turret draws above the chain. Only the Worm has a sorting group.
- **Background:** it draws behind everything and can't cover the rope.
- **The claw hitting the sub:** the claw can't collide with the sub.
- **Errors:** none. Unity's live log is `Logs/Editor.log` in the project folder; the copy under `%LOCALAPPDATA%` is
  an old one.

Reading the rope code again found nothing either. What cracked it was the live game: we paused while the rope was
missing and opened **Claw(Clone)** in the Hierarchy.

![The paused Hierarchy: Claw(Clone) with Visuals and only three Chain Pieces](problem-three-chain-pieces.png)

It had exactly three Chain Pieces, which is how many the Harpoon makes on its first frame. So the rope stopped
updating right after launch.

**Why:** when the rope was moved to the muzzle (problem 4), the claw started spawning exactly where the rope is
tied. If the sub was standing still when the player fired, the rope's length and its distance were both zero on
the first physics step. Working out how tight the rope is then divided zero by zero, which gives an invalid number
(NaN). That spread to every point of the rope, and the chain code couldn't measure it, so it hid every piece.

**Fix:** a rope with no length now counts as fully tight, so nothing divides by zero. Part of the kink in
problem 8 may also have been this bug.

### Problem 10: the chain showed through the turret

![Chain links showing around the narrow barrel of the turret](problem-chain-through-turret.png)

**What we saw:** bits of chain showing around the weapon.

**Why:** the extra chain we drew into the turret for problem 7 is wider than the empty barrel, so it showed
around it. It showed more while the turret was still turning to follow the rope (problem 8).

**Fix:** a new field on each weapon, **Rope Start**: where the empty barrel's mouth is, measured from the art (Hook
0.8, Harpoon 0.78). The rope is tied there and never drawn further in.

- Whole chain pieces are laid from the claw's back toward the weapon, as long as a whole piece still fits.
- One last piece is placed so its end sits exactly at the mouth, overlapping the piece before it.
- The claw still reels back to Muzzle Distance (1.08), and the turret's slack limit measures from the mouth.

### Problem 11: the claw came off the chain when a creature rushed the sub

![The harpoon head points one way while the shaft arrives from the side, with a gap between them](problem-claw-off-chain.png)

**What we saw:** when a creature rushed toward the sub, the claw wasn't connected to the chain and didn't point
along it.

**Why:** the rope goes slack and curves in from the side, but the claw still pointed straight away from the sub's
center (the fix for problem 3). The chain was also measured along the rope instead of from the claw's back, so the
two drifted apart.

**Fix:**

- The claw points the way the last 0.6 units of rope run into it. Looking back that far keeps one wobbling rope
  point from flipping it.
- It stays within 90° of pointing away from the sub, so it still never faces the sub, and turns at most 720° per
  second.
- The drawn rope always ends at the claw's back (Chain Claw Gap behind the grip). Any bit of rope that would sit
  inside the claw is trimmed off.

This last fix hasn't been playtested yet. If a creature passes right by the sub, the claw may hit the 90° limit;
the chain will still meet the claw's back, but with a bend there.
