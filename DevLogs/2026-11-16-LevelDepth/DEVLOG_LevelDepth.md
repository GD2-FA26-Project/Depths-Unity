# Dev Log: Levels that reach the right depth

*Waldron Wang · November 16, 2026*

It started with a bug report: sometimes the `DiveDirector` built a level with five rooms side by side, a long flat
corridor instead of a dive. Looking into it showed a bigger problem. The generator had no idea how deep a level
went. A Zone 1 dive could end 35 m down or almost 400 m down, and the number of rooms barely changed that. Depth
is what Depths is about, so we changed how levels are planned: the `DiveDirector` now decides the **route** first
and then picks rooms to fit it, and every zone has a **depth range** its levels must reach.

All the numbers in this log come from a simulation of the generator in Python, using the real sizes and door
positions of the 24 Zone 1 rooms, run over thousands of seeds. They haven't been checked in playtests yet.

---

## 1. The problem: rooms in a row

### How the old generator worked

From the newest room, it picked one of its free doors **at random** (never the top one, so the path heads down),
then a room with a matching door, and placed it there. It never looked at where the path had been going.

### Why that makes long rows

Our 24 path rooms have **7 door layouts**. What matters is what a room lets the path do after it comes in. The path
never goes up, so a room is entered from its top or a side, and left through its bottom or a side:

| Doors | Rooms | After coming in from the left, the path can go... |
|---|---|---|
| L R | dome, flappy bird, labyrinth, duck and cover, tight squeeze | **right only** |
| L R T | hurricane, lightning | **right only** (it never leaves through a top door) |
| B L R | big v, triangle | right or down |
| B L R T | eye, large spines, open, rounded walls, lumps | right or down |
| B L T | jellyfish, splatter, intestine | down only |
| B T | boulder, branches, firefight, currents | (can't be entered from the side) |
| B R T | blast, dolphin, crawlway | (can't be entered from the left) |

Once the path goes sideways, about half the rooms that fit can only send it sideways again, and the 50/50 rooms add
more. So each sideways step had about a **70% chance** of being followed by another. In the simulation, **about 1
dive in 5 had 5 or more rooms in a row**.

While checking the rooms we also noticed:

- **The folder names don't always match the doors.** "corridor rooms/lumps" has four doors, and the shafts
  "crawlway" and "intestine" also have a side door.
- **Some doors are off-centre.** Labyrinth's left door is at height 32 and its right door at 4, so passing through
  it to the right drops you 28 m, and to the left *climbs* 28 m. Triangle's side doors are at 28, and tight
  squeeze shifts 7 m.

---

## 2. The real goal: depth

Fixing the rows alone would have been easy: just stop sideways moves after a few rooms. But the simulation showed
what the long rows were a symptom of. **Nothing controlled how deep a level went.**

![How deep the end room lands: before, spread from 35 m to almost 400 m; after, always 180–220 m](end-depth.svg)

Before, the end room landed anywhere from about 35 m to almost 400 m deep, and the room count barely helped: a
typical 5-room dive ended around 150 m and a typical 8-room dive around 200 m, but both spread over most of that
range. This matters for the game:

- **Zones are depth bands of the trench.** Zone 2 should start where Zone 1 ends.
- **Upgrades unlock by depth.** The oxygen unlocks are thresholds in metres, and each must be reachable with the
  air the player has. A zone that is 35 m deep one dive and 400 m the next makes that impossible to tune.

So a zone now has **two separate settings**: the **room count**, which limits how long a player spends in the
zone, and the **depth range**, which says how deep its end room must be.

---

## 3. The fix: plan the route first

### Three options we compared

We tested three ways to hit a target of 180–220 m (with 5–8 rooms, max 3 in a row):

| Option | Hits the range on the first try | 95% of levels found within | Longest row |
|---|---|---|---|
| Old generator + try another seed if the depth is wrong | 19% | 14 seeds | 7 |
| Steer at each step (go down when behind, sideways when deep enough) + retry | 22% | 12 seeds | 3 |
| **Plan the route first + retry** | **40%** | **7 seeds** | **3** |

Trying seeds is nearly free, because a plan spawns nothing; only the finished plan is built. Route first won on
both counts: the fewest retries, and it's the easiest to read and reason about.

### How it works now

The `DiveDirector` plans a level in four steps:

1. **The entrance** goes where the `DiveDirector` object is, as before.
2. **The route.** Before picking any room, it decides the path's moves, for example `↓ ← ↓ ← ↓ → ↓ → ↓ → ↓`:
   one move per path room, plus one into the end room. The first and last moves are always down.
   - **How many moves go down** comes from the depth range: each down move drops about one average room height
     (36 m in Zone 1).
   - **The rest go sideways.** They're dropped at random into the gaps between two down moves, at most
     *Max Rooms In A Row* − 1 per gap, all in the same direction.
3. **Follow the route.** For each move, it picks a room by Weight among those with the door to come in **and** a
   door for the next move, lines it up and keeps it if it fits.
4. **Check the depth.** Room heights vary (corridors 18 m, shafts 54 m), so the end room can still miss the range.
   Then it tries the next seed, up to 200.

![Two simulated Zone 1 levels from the side: before, two rooms down and then seven in a row, ending at 118 m; after, a zigzag of short rows ending at 208 m](example-layouts.svg)

The Console now says what each dive got:

```
Dive built from seed 1234: 12 rooms, end room 208 m deep, route ↓ ← ↓ ← ↓ → ↓ → ↓ → ↓.
```

---

## 4. Which rooms get used

The route made something visible that was true before, too: **the room count and the depth together decide which
rooms get used.**

A room fills a *spot* on the route, and the spot decides which doors it needs. Rooms with all four doors fit every
spot; rooms with only side doors fit only one kind:

| Spot (comes in → leaves) | Rooms that fit | Per dive at 180–220 m, **5–8 rooms** | **8–11 rooms** |
|---|---|---|---|
| down → down | 15 | 3.8 | 2.5 |
| down → side | 13 | 1.2 | 2.9 |
| side → down | 13 | 1.2 | 2.9 |
| side → side | 14 | **0.3** | 1.1 |

With 5–8 rooms, reaching about 200 m means about 70% of the moves go down, which leaves only 0.3 side → side
spots per dive. The five rooms with only side doors can go nowhere else, so they showed up in only 1–3% of dives.
No change in how rooms are picked can fix that; there just aren't enough spots. The fix has to come from the zone's
numbers or its rooms, and we chose the numbers: **Zone 1 now has 8–11 path rooms**, so the same depth leaves room
for more sideways moves.

![Share of dives that contain each room, before and after, grouped by door layout](room-usage.svg)

Dives are longer now, so most rooms appear in more of them. What's left to watch:

- **Rooms with all four doors are used the most** (about 60% of dives), since they fit every spot.
- **Rooms with only a top and bottom door are now the rarest** (4–7%). A zone with more sideways moves has fewer
  down → down spots.
- **If that feels wrong in playtests,** there are two fixes. The simple one: raise those rooms' **Weight** in their
  RoomData. The other, which we tested but didn't build: rooms that fit fewer kinds of spots get picked more
  often. It moved the rarest room from 4% to 7%, but it would change what Weight means for designers.
- **When building rooms for a zone, build for the spots it needs.** A steep zone (lots of depth, few rooms) needs
  down → down rooms; a flat one needs side → side rooms.

---

## 5. Tuning a zone

Everything is on the **ZoneData** asset:

| Setting | What it does | Zone 1 |
|---|---|---|
| **Min / Max Path Rooms** | how many rooms between the entrance and the end room: how long the zone takes | 8–11 |
| **Max Rooms In A Row** | the longest row of rooms side by side (1 = the path only goes down) | 3 |
| **Min / Max End Depth** | how deep the end room must be, in metres from where the sub dives in to the end room's top door | 180–220 m |

- **Keep the depth range at least one room tall** (about 36 m). A narrower range is missed by most plans and
  needs many more retries.
- **The room count has to fit the depth.** 8 rooms can't reach 400 m, and 11 rooms can't stay at 100 m without
  breaking Max Rooms In A Row. The `DiveDirector` checks this at the start and says so in the Console: an error if
  no room count works, a warning naming the ones that don't.
- **The entrance needs a bottom door and the end room a top door**, since the path leaves one and enters the other
  going down. The Console says so if one is missing.
- **New zones start with 0–1000 m**, which means any depth. Set a real range when the zone's rooms are ready.
- **A seed from before this change builds a different level now.**
