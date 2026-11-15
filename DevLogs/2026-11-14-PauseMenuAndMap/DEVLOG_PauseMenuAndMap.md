# Dev Log: The pause menu, the controls and the map

*Waldron Wang · November 14, 2026*

The placeholder pause menu became a real one, with two new pages behind it: a **controls** page that lists every
key, and a **map** that starts hidden and is revealed around the sub as it swims. This log covers what the player
sees first, then how the map's look went through three tries, then what changed in Unity.

---

## 1. What the player sees

### The pause menu (Escape)

![The pause menu over the frozen dive: RESUME, CONTROLS, MAP and END DIVE, with "Esc to resume" underneath](pause-menu.webp)

Four buttons: **Resume**, **Controls**, **Map** and **End Dive**. End Dive has a red outline so it isn't clicked by
mistake. The world stays frozen behind the menu, as before.

### The controls page

![The controls page: every key in gold on the left, what it does on the right, and a CLOSE button](controls.webp)

It lists every key: move, aim, fire and the claw, the two weapon slots, dodge, map and pause.

- It **opens by itself** the first time the player takes over the sub after the game starts (the game is paused,
  so nothing can attack while they read it). Closing it starts the dive.
- It shows once per game start, not once per dive.
- Players can open it again from the pause menu at any time.

### The map (M, or Map in the pause menu)

The map pauses the game too. The whole level is already drawn when the dive starts, but it's hidden under fog.
The sub reveals it **like a brush** as it swims: everything within about 12 units of the sub shows up, with a soft
edge, and stays revealed. A gold dot marks the sub.

### Closing a page

One rule for Escape, M and every Close button: **closing a page goes back to where you opened it from.**

| Opened from | Close goes to |
|---|---|
| The pause menu (Controls or Map button) | the pause menu |
| The M key | the dive |
| By itself at the first dive (controls) | the dive |

---

## 2. The map: three tries

| Try | What we did | What we learned |
|---|---|---|
| 1 | Room by room: a grey rectangle frame for each room the sub had entered, with gaps for its doors | It worked as a plan, but the first version showed an empty map. It also felt like a list of boxes, not a place. |
| 2 | Like **Dead Cells**: the whole level painted at the start, hidden, then revealed by the sub like a brush. One pixel per 1 × 1 unit cell. | The reveal felt right. But pixel art clashes with our hand-drawn style. |
| 3 | The same reveal, drawn by hand: **light ink on dark water**, along the real cave walls | The keeper. |

![Try 2: the level revealed around the sub's path, drawn as blocky blue pixels with white pixel outlines](map-try2-pixels.webp)
*Try 2. The Dead Cells reveal, but in pixels.*

![Try 3: the same kind of path, drawn as wobbly light ink lines along the cave walls on a dark blue wash, with soft fog edges](map-try3-ink.webp)
*Try 3, the map we kept. The ink follows the actual wall shapes.*

### Why the first map was empty

The map waited for UI Toolkit to measure the map area before drawing anything, and that measurement didn't come
through. Now the map area's size is set in code, so the map can be laid out the moment the level is built.

### Why try 3 matches the walls

When a designer presses **Build cave walls**, each rock shape gets a collider with the same smooth, bumpy outline as
its SpriteShape. Those colliders are still there while the game runs, so the map reads them and inks exactly the
walls the player sees, with no extra art or data.

### How try 3 is drawn

Three layers, back to front:

1. **The drawing**, made once per dive: each room filled with the water colour, each rock shape filled with the
   background colour, then the ink. Like in the game, each room inks only the walls inside its own box, so no lines
   cross the doorways. A second, thinner, fainter line wanders around every ink line, like a pen going over it twice.
   Doors that lead nowhere get an ink line across them.
2. **The fog**: one pixel per 1 × 1 unit cell, in the background colour. It's smoothed when it's scaled up, so its
   edge is soft instead of blocky. It's refilled each time the map opens.
3. **The sub's dot.**

Rooms with only greybox walls have no cave outlines, so the map draws their box instead. All the Zone 1 rooms have
cave walls.

---

## 3. What's in Unity

| File | What changed |
|---|---|
| `GameFlow.cs` | The pause now has pages (menu, controls, map). GameFlow decides which page shows, handles M as well as Escape, applies the "close goes back" rule, and opens the controls page at the first dive. |
| `PauseMenu.cs` + `Pause.uxml` | The new pause menu and the controls page. The keys on the controls page are typed in by hand. |
| `MapScreen.cs` + `Map.uxml` + `Map.uss` | New: the map, as its own screen (like the HUD and the results screen). |
| `Room.cs` | New `GetRockOutlines()`: the room's wall shapes, for the map. |
| `DiveDirector.cs` | The map can find it (`DiveDirector.Current`) and ask for all its rooms (`GetRooms()`). |
| `DepthsControls.inputactions` + `InputReader.cs` | The M key, in the Menu keys, so it also works while paused. |
| `Popup.uss` | The red End Dive button, the small hint lines, and the key list. |

**Setup:** the **MapScreen** prefab (`_Depth/Prefabs/UI/`) must be in every scene with a sub, next to the PauseMenu
prefab.

**Things to tune in the Inspector:**

| Where | Setting | What it does |
|---|---|---|
| MapScreen prefab | **Reveal Radius** (12) | How far from the sub the map is revealed, in units (one screen is about 32 × 18) |
| MapScreen prefab | **Reveal Softness** (4) | How soft the edge of the reveal is |
| MapScreen prefab | **Background / Water / Ink Color** | The map's colours |
| GameFlow | **Show Controls At First Dive** | Untick it in test scenes, so the controls page doesn't open every time you press Play |

**Change checklist:** if you change or add a key in `DepthsControls.inputactions`, also change its row on the
controls page in `Pause.uxml`.
