# Dev Log: The camera between rooms

*Waldron Wang · November 11, 2026*

The camera now stays inside the room the sub is in, and when the sub reaches a door it moves smoothly to a view of
both rooms, then on to the next room. This log covers the design first, then the problems we found while
playtesting and how we fixed each one.

---

## 1. The design

### Rooms and doors

A dive is hand-made rooms that the `DiveDirector` connects door to door in one continuous world. Most rooms are
64 × 36 (2 × 2 screens), but there are also shafts (32 × 54) and corridors (64 × 18). Every door is 6 units wide
and can be anywhere along any edge. Doors on the left or right walls are **vertical doors** (the sub passes them
sideways); doors on the top or bottom walls are **horizontal doors** (the sub passes them going up or down).

Two rules for the camera:

- It never shows what's outside a room's walls.
- The sub is always on screen.

### Two views

- **Room view:** the camera follows the sub, held inside the room it's in. The room's box is made from the room's
  Size while the game runs, so no room prefab needed changes.
- **Door view:** a still camera centred on the door, showing half of each room. If the door is near a corner, the
  view slides along the wall until it fits inside both rooms, and zooms in only if sliding isn't enough.

Every door view has two boxes inside it, which act as the buffer:

```
Room A view ──sub enters the ENTER box──► Door view ──sub leaves the LEAVE box──► Room B view (or back to Room A)
```

The leave box is bigger than the enter box, so a sub hovering at a door doesn't make the camera switch back and
forth. Every switch is a Cinemachine blend.

![The level from above with the door views drawn: white = the door view, green = the enter box, yellow = the leave box](door-views-overview.webp)

### How many cameras

| Camera | How many | Where it comes from |
|---|---|---|
| **DiveCamera** (room view) | 1 | already in the scene |
| **DoorCamera** (door view) | 2, taking turns (see problem 3) | copied from the DiveCamera when the game starts, so the lens and screen shake always match |
| **AimCamera** (aim zoom) | 1 | already on the Sub; now also held inside the room |

The `DiveDirector` knows the rooms and which doors link them; a new `CameraDirector` decides which view to show.
To use it in a scene, add **CameraDirector** to the DiveDirector's object and drag the DiveCamera into it.

---

## 2. Problems from playtesting

![The shaft: its top door view and its left door view sit close together and overlap](shaft-door-views.png)

### Problem 1: the camera stuck in the middle of the shaft

**What we saw:** entering the shaft, the camera stopped in the middle of the room and the sub was off screen.

**Why:** the shaft is 32 units wide, exactly as wide as the screen, so the camera has no room to move sideways.
Cinemachine's confiner gives up in that case and parks the camera in the centre of the room. The 18-tall corridors
have the same problem going up and down.

**Fix:** we turned on the confiner's **Oversize Window**. Now, when a room is exactly one screen wide, the camera
stays centred sideways and still follows the sub up and down. The AimCamera uses the same setting.

### Problem 2: the transition was too fast

**What we saw:** the switch between room view and door view snapped across in 0.6 s. It should feel like the camera
is moving along with the sub.

**Fix:** the blends are now **2 s**. At a vertical door the camera pans about 16 units, and the sub moves about 6
units per second sideways, so 2 s keeps the camera close to the sub's speed. To tune it, change the `DiveCamera ↔
DoorCamera` times in the Brain's Custom Blends asset (`AimBlends`).

### Problem 3: a jump between two door views

**What we saw:** in the shaft the top door view and the left door view overlap (screenshot above). Moving from one
to the other, the blend stopped and the camera jumped.

**Why:** there was only one DoorCamera. Going to the second door moved that camera while Cinemachine was still
blending away from it, so the blend's starting point teleported.

**Fix:**

- **Two DoorCameras that take turns.** Each new door view uses the one that wasn't used last, so a camera that's
  still part of a blend is never moved.
- **Door to door directly.** If the sub leaves one leave box while already inside another door's enter box, the
  camera goes straight to that door view, with its own 2 s blend (`DoorCamera → DoorCamera`).

### Problem 4: the sub slipped off screen at vertical doors

**What we saw:** passing a vertical door sideways, the camera only started moving back to the room view when the sub
was right at the edge of the screen, so for a moment the sub couldn't be seen. Horizontal doors were fine.

**Why:** the screen is 32 wide but only 18 tall, and the boxes were the whole door view shrunk by the same margin on
every side. Passing sideways, the sub left the box just 1.5 units before the screen edge. The slow 2 s blend then
starts gently while the sub keeps moving, so it slipped off screen before the camera caught up.

**Fix:** the boxes are now shorter in the direction the sub passes through, with separate settings for each door
type on the CameraDirector:

| Door type | Door view starts | Door view ends | Half the screen |
|---|---|---|---|
| Vertical doors (left/right walls) | 7 units before the door line | 9 units past it | 16 |
| Horizontal doors (top/bottom walls) | 5 units before | 7 units past | 9 |

Along the wall, the boxes keep using Enter Margin and Leave Margin. If the sub still gets close to the edge, lower
**Side Door Leave Distance**; if the camera switches back and forth at a door, widen the gap between the Enter and
Leave distances.
