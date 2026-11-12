# Dev Log: The dive background

*Waldron Wang · November 11, 2026*

The dive now has a background behind the rooms: water that gets darker the deeper the sub goes, and three layers
of rock and kelp that move at different speeds (parallax). The art here is placeholder, made to test the system and
show what the real art needs to be. This log covers the design first, then the problems we found while
playtesting and how we fixed each one.

<video src="background-demo.mp4" controls width="100%"></video>

*If the video doesn't play above, open [background-demo.mp4](background-demo.mp4).*

---

## 1. The design

### The layers

Behind the rooms there are four things, drawn back to front:

| Layer | What it is | How much it moves with the world |
|---|---|---|
| **Water** | one plain color, filling the screen | doesn't move |
| **Far** | faint distant rock | 0.1 (barely moves) |
| **Mid** | rock arches and spires | 0.3 |
| **Near-back** | kelp | 0.6 |

The walls of the rooms move with the world (1.0). The lower the number, the further away a layer feels, because it
slides past more slowly than the walls.

### The same art for every depth

The dive goes **down** as well as sideways, so every layer is one square image that **repeats in both
directions**. That means no image may have a horizon, a sea floor or a sky in it, or the repeats would show.

We use the same three layers for the whole dive. The depth comes from color, not from new art:

- The water goes from blue-green at the surface (y = 0) to almost black at y = −300.
- Each layer is drawn as a darker shade of the water around it, so the whole background darkens with the water.
- Deeper down, the far layer disappears into the water first, then the mid layer, so the deep sea gets emptier.

### The original assets

Three 2048 × 2048 images, grey shapes on white. One image covers 32 units of the world, which is one screen wide.
They are imported as **Texture Type Default** with **Wrap Mode Repeat**.

| Far | Mid | Near-back |
|---|---|---|
| ![Far layer: very faint grey streaks](layer-1-far.png) | ![Mid layer: grey rock arches and spires](layer-2-mid.png) | ![Near-back layer: kelp with roots](layer-3-near-back.png) |

### How to use it

Add **DiveBackground** to the Main Camera. Adding it (or choosing **Reset** from its ⋮ menu) fills in the three
layers and the shader. To tune it:

- **Water Color** and **Deepest Y**: how fast it gets dark.
- **Rock Shade**: how dark the closest rock is compared to the water.
- Each layer's **Fog**: how far away it looks (see problem 1).

---

## 2. Problems from playtesting

### Problem 1: messy, and you couldn't tell what anything was

![First try: every layer is see-through, so the rock, the kelp and the streaks all bleed into each other](try1-see-through.webp)

**What we saw:** the background looked messy, and you couldn't recognise the rock. The far streaks came out
lighter than the water, so they caught the eye, and the kelp was the darkest thing on screen.

**Why:** the first version showed distance with **transparency**: far layers were more see-through, near layers
less. So every layer showed through the ones in front of it, and the shapes blended into one pattern. Rock
shouldn't be see-through.

**Fix:**

- **Solid rock.** The shader now treats every grey darker than a cut-off (just under white) as solid. White is still
  see-through, so the art doesn't need transparency of its own.
- **Distance by color.** Each layer is a darker shade of the water. Its **Fog** sets how much it blends into the
  water: far 0.8 (almost the water), mid 0.55, near-back 0.35 (darkest). Deeper down, a layer doesn't turn
  see-through: its fog goes up until it's the same as the water.
- **Flat shapes.** The shading inside the shapes is off on the far and near-back layers and low on the mid layer.
  Flat silhouettes read more calmly.

![Now: the rock is solid, and the further away a layer is, the closer it is to the water color](try2-solid-rock.webp)

### Problem 2: everything is blue

**What we saw:** the result reads better, but it's all one shade of blue.

**Why:** the placeholder art is only grey, so the shader paints every layer in a shade of the water color.

**Fix (for the final art):** the shader will get a mode that keeps the art's own colors and blends them toward the
water by Fog and depth, so it still gets darker the deeper the sub goes. For that, each final layer should be:

- a **PNG with a transparent background** (not shapes on white), solid inside the shapes, with clean or slightly
  soft edges. Speckled dry-brush edges turn into noise.
- 2048 × 2048 and **repeating in both directions**.
- drawn as if lit near the surface. The shader makes it darker, so no dark versions are needed.
- **low in contrast**, especially the far layer: no pure white or black, no strong colors. Strong color belongs to
  the sub, creatures and salvage.
- different in scale: far small and sparse, mid medium, near-back a few large shapes with big gaps between them.
  Big shapes at the same size in all three layers are a large part of why the screen feels busy.

We also want the dive to **start in open water**: the entrance should show only water, with the far, mid and
near-back layers appearing one after another as the sub goes deeper.
