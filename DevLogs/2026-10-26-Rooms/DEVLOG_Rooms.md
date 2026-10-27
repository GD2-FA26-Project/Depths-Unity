# Dev Log: Cave Painter, or how anyone on the team can build a level

*Waldron Wang · October 26, 2026*

This week we finished **Cave Painter**, our room tool. You paint a room's rock on a grid, press one button, and get
smooth, ink-outlined cave walls with their colliders. Together with the `DiveDirector`, which chains painted rooms
into a new level every dive, it's how Depths gets its levels.

## Why we need it

Our walls aren't square tiles. They're smooth cave walls with an ink outline, drawn by Unity's SpriteShape, and
the first plan was that each of us would shape a room by placing the curve's points and nudging them until the
cave looked right. When I tried to picture the whole team doing that, I saw three problems.

The first one is simple: not everyone can draw a good shape. Turning dozens of curve points into a cave that looks
natural takes a trained eye, and I don't want a room to look good or bad depending on who happened to make it.
The obvious person to ask is our artist, but they're busy drawing the creatures, props and backgrounds, and
redrawing the walls of every room on top of that isn't fair. And even with a perfect eye, there's a third
problem: the game pairs rooms differently every dive, so the walls of any two rooms have to meet at a door without
a seam. Wall shapes drawn by hand almost never line up like that.

Cave Painter takes the drawing out of our hands. You only decide where the rock goes, by painting cells on a grid,
a bit like a pixel image. The tool turns those cells into curves: it rounds the corners, roughens them with a
few rocky bumps, and builds the walls and their colliders. Since the tool does the drawing, every room gets the
same roundness and the same ink outline, whoever painted it. The art is kept apart from the shapes, too. The
artist draws one rock texture and one outline for the zone, every wall in every room wears them, and when new art
arrives, all the rooms change at once without anyone repainting a thing. The seams are handled by the tool as
well: the outer edge of every room is locked into the same pattern, so walls and doors always line up with whatever
room comes next, and the Inspector warns you about a broken room while you're still working on it, long before it
can turn up in a dive.

The rest of this log walks you through it in the order you'll use it: first we build and paint a room with Cave
Painter, then we store it as data, and finally we let the `DiveDirector` put it into a dive.

---

## 1. Building and painting a room with Cave Painter

### Step 1: the room box

1. In `Assets/_Depth/Prefabs/Rooms/`, right-click → **Create → Prefab** and give it a name, e.g. `Cave_Arena_01`.
   Double-click it to open it in Prefab Mode.
2. On the root, **Add Component → Room**. Keep the root at **position (0, 0, 0), rotation 0, scale 1**. The root
   is the room's bottom-left corner.
3. Set **Size** in whole units. One screen is 32 × 18, and that's the smallest a room can be.

   | Room | Size |
   |---|---|
   | Arena (the standard room, 2 × 2 screens) | 64 × 36 |
   | Shaft | 32 × 54 |
   | Corridor | 64 × 18 |
   | Rest | 32 × 18 |

The Scene view draws the room's box in cyan.

> Don't make your room by copying one in `Prefabs/Rooms/Test/`. The menu **Depths → Rooms → Create Test Rooms**
> rebuilds that folder. Copying one *out* of it is fine.

### Step 2: the doors

Every door is 6 units wide, so any door fits any other. Doors pair up: a right door connects to a left door, a
bottom door to a top door.

1. Right-click the root → **Create Empty** and name it, e.g. `Door Left`.
2. Type its **Position** in the Inspector. Because the root is at (0, 0), the position is just where the door
   sits on the room's edge:

   | Door on | Position | Example in a 64 × 36 room |
   |---|---|---|
   | Left | (0, *along*) | (0, 18) |
   | Right | (*width*, *along*) | (64, 10) |
   | Bottom | (*along*, 0) | (40, 0) |
   | Top | (*along*, *height*) | (32, 36) |

3. Drag every door child into the Room's **Doors** list (any order).

The Room Inspector checks your doors as you go. It says **"Room OK"**, or lists what's wrong and draws the room in
red. The rules: each door is exactly on an edge, on a whole number, at least 3 units from a corner, and at least 6
apart from another door on the same edge.

Some rules come from how levels are built (section 3), and the Inspector can't know them:

- **Arenas, shafts and corridors** need at least one door that **isn't on top**, so the path can carry on down.
- **The entrance** needs a top door: that's where the sub comes in from the sea.
- **The end room** only needs one door.

### Step 3: painting the rock

In the Room Inspector, under **Cave walls**, press **Paint cells in the Scene view**. You'll see:

- **A dark frame around the room, with gaps at your doors.** These are the locked edge cells: always rock, except
  the door openings. Nobody paints them. They make sure two rooms always meet cleanly, with no seams and no wall
  across a door. If a door has no gap, that door isn't on an edge.
- **A white outline:** a live preview of the walls the tool will build. It updates as you paint.

![Painting Test_Arena_A: the dark locked frame with gaps at the three doors, the painted rock cells in grey, and the white outline preview hugging them](rooms-painting.webp)
*Painting a room. Dark: the locked edge, open at the doors (yellow). Grey: painted rock. White line: the walls the
tool will build. The Inspector on the right has the brushes, Clear / Fill and Build cave walls.*

Then paint:

| Tool | What it does |
|---|---|
| **Rock brush** / **Water brush (eraser)** | Pick one, then click or drag in the Scene view. Hold **Shift** to use the other brush. |
| **Brush size** | 1 to 6 cells. Bigger brushes make rounder, more natural shapes. |
| **Clear all (water)** | Start over with an empty room and paint the rock in. |
| **Fill all (rock)** | Start over with a solid room and carve the cave out with the water brush. Often the faster way! |
| **Ctrl + Z** | Undoes a whole stroke, or a Clear / Fill. |

Tips for good rooms:

- Keep rock features at least **2–3 cells** wide. Single cells become tiny bumps that look noisy.
- If the outline turns **red**, the Inspector says why. There are two possible reasons:
  - **Rock cells touch only at a corner:** fill or clear one of them.
  - **Water is closed in by rock:** a pocket the sub could never reach. Connect it to the cave or fill it.

### Step 4: building the walls

Press **Build cave walls**. The tool makes a `Walls` child with the rock, its ink outline and its colliders, and
removes the old greybox walls if there were any. Fly the sub through it!

![The same room after Build cave walls: smooth white rock shapes where the cells were painted](rooms-built-plain.webp)
*After Build cave walls: the stairs of cells are now smooth, slightly bumpy cave walls (here with a plain white
fill). The Hierarchy shows the new `Walls` child: a Rock and an Ink object per piece of rock.*

Next to **Wall Seed**, three settings change how the walls look:

| Setting | What it does |
|---|---|
| **Wall Seed** | A different pattern of bumps. The same seed always gives the same walls. |
| **Smoothing** (0–4, default 3) | How round the corners are. 0 shows the raw diagonal outline. |
| **Bumpiness** (0–1.5, default 0.6) | How far the bumps push the walls in or out. 0 gives smooth walls. |

Keep Smoothing and Bumpiness at their defaults unless a room really needs a different feel, so all the rooms of a
zone look alike. While painting is on, the preview follows the sliders at once. **The built walls only change when
you press Build cave walls again**, so press it after every change to the cells or these settings.

**One-time setup: the wall look.** The tool skins the walls with two SpriteShape Profiles in
`Assets/_Depth/Art/Environment/`. If they're missing, the Console tells you.

- **`Walls_Fill`:** the rock texture that fills the walls. It has a Fill Texture and no edge sprite.
- **`Walls_Ink`:** the outline. It has one angle range around the whole circle with an edge sprite, and no Fill
  Texture.

Changing a profile restyles every wall in every room at once, with no rebuilding.

![The same room skinned with a rock fill texture and a green placeholder edge](rooms-built-skinned.webp)
*The same walls with placeholder art in the profiles: the rock fill from Unity's SpriteShape samples and a
placeholder edge sprite. Same cells, same walls, new look.*

---

## 2. Storing rooms as data

A room has two halves:

- **The prefab holds its shape:** size, doors, painted rock, walls. You built that in section 1.
- **A `RoomData` asset holds its tuning:** what the room is for and how often it shows up.

The shape is never typed into the data, so the two can never disagree.

### Making a RoomData

In `Assets/_Depth/Data/Rooms/`, right-click → **Create → Depths → Room**, name it like the prefab, and fill it in:

| Field | What it means |
|---|---|
| **Prefab** | Your room prefab. |
| **Type** | What the room is for: Entrance, Arena, Shaft, Corridor, Rest, Treasure, Boss or End. |
| **Weight** | How often it's picked compared to the zone's other rooms. 2 = twice as often as 1, 0 = never. |
| **Max Uses Per Dive** | The most times it may appear in one dive. |

Two RoomData assets may point to the **same prefab**. One painted room can then be used in two ways, for example
a common early version and a rare late one.

### Putting it in a zone

A **zone** (`ZoneData`, in `Assets/_Depth/Data/Zones/`) is the set of rooms one area of the trench is built from.
Open it and drag your RoomData into the right place:

| Field | What goes there |
|---|---|
| **Entrance Room** | The first room of every dive (needs a top door). |
| **End Room** | The last room of the main path. |
| **Rooms** | The pool the path is built from. Most rooms go here. |
| **Min / Max Path Rooms** | How many rooms lie between the entrance and the end. |
| **Door Cap Prefab** | The plug that seals a door no room was connected to. |

---

## 3. Letting the DiveDirector build the level

The `DiveDirector` is one object in the Game scene, placed just below the sea where the sub dives in. Its **Zone**
field says which zone to build from. When a dive starts, it builds a level in two passes.

**First it plans, without spawning anything.** It reads each room's size and doors straight from the prefabs, so a
plan that fails costs nothing:

1. The entrance goes right under the sea, its top door where the `DiveDirector` stands.
2. Then the main path, one room at a time:
   - take a free door of the newest room;
   - pick a room from the pool that has a matching door, by Weight;
   - line the two doors up;
   - keep the room if it doesn't overlap anything.
3. Finally the end room.

**Then it spawns** the planned rooms and seals every door that wasn't connected with the zone's door cap.

The rules every level follows:

- Doors pair right ↔ left and bottom ↔ top, and connected doors always line up exactly.
- Rooms never overlap.
- The path heads down: it never leaves a room through its top door, and no room reaches up into the base.
- If the plan gets stuck (no room fits anywhere), it starts over with a new layout.

### Seeds: replaying a level

Every layout comes from a **seed**, a number, and the same seed always builds the same level. The Console logs
the seed of every dive. Did a dive have a weird layout? Copy its seed into the `DiveDirector`'s **Seed** field and
that exact level comes back every time you press Play. Set it back to **0** for a new level every dive.

Here are two dives built from the same zone of greybox test rooms:

![The level built from seed 498: ten greybox rooms chained from the entrance at the top down to the end room at the bottom](level-seed-498.webp)
*Seed 498: 10 rooms. The entrance is at the top, under the sea, and the path winds down to the end room at the
bottom. The yellow crosses are connected doors; the brown blocks are door caps sealing doors that lead nowhere.*

![The level built from seed 974: nine greybox rooms in a different arrangement](level-seed-974.webp)
*Seed 974: 9 rooms. Same rooms, same rules, a different level. The status bar at the bottom of each screenshot
shows the seed the Console logged.*

### Seeing your room in a dive

1. Add your RoomData to the zone (section 2).
2. To meet it sooner while testing, give it a high **Weight** for a moment.
3. Press Play and dive. When you find it, note the seed so you can go back.

Broken rooms in the pool (anything the Room Inspector flags) are left out with an error in the Console, so a
mistake in one room doesn't break the dive for everyone. A broken entrance or end room does stop the build,
since every dive needs them.

---

That's the whole loop: **paint a room → give it a RoomData → drop it into the zone → dive.** Every room you add
gives the `DiveDirector` more ways to surprise us.
