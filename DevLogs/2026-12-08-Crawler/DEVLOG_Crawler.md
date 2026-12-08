# Dev Log: The Crawler, a creature that lives on the rock

*Waldron Wang · December 8, 2026*

A new enemy for Zone 1. The Crawler never swims: it walks along the walls, keeps an eye on the sub from a distance,
and attacks by leaping out of the rock in a straight line, always landing on another wall. It was built in steps,
each one played before the next: walking on the wall, stalking, the leap, passing through the sub, being stunned,
and extraction. After that came its animations, a jump sound with bubbles, and it took over every room slot the
CrabV2 placeholder used to fill.

---

## 1. Walking on the wall

### The rail

The Crawler walks along the **outline of the wall it stands on**, the points of the rock's collider. We call that
outline its rail. Because it follows the outline itself and not physics, it can't fall off a corner or catch on a
bump.

- **Feet on the rock, back to the water.** It works out which side of the outline is open water and keeps its back
  that way, on floors, walls and ceilings alike.
- **Corners are rounded.** Its body turns smoothly around a corner instead of snapping to the next side.
- **Buried parts are closed.** Where two rooms' walls overlap, part of one wall's outline lies inside the other's
  rock. The Crawler can't walk there; it turns around instead.

At the start it grabs the **nearest wall within Grab Range (10 units)**. So in a room it should be placed in open
water near a wall, not in the middle of a big open space.

### Idle: patrolling

Until it notices the sub, it patrols: walks for a while (1.5–4 s), stops a moment (0.4–1.2 s), and sometimes
turns around (40% of the time). It patrols at 40% of its full speed.

---

## 2. Stalking the sub

Once the sub is in range (Detection Range, 10 units), the Crawler doesn't walk straight at it. Like the worm, it
has its own way of keeping track of the sub:

1. It picks a spot on its wall that keeps a **distance from the sub**, a new random distance each time (Perch
   Distance, 4–8 units). It looks up to 12 units along its wall for one.
2. It walks there at full speed.
3. It stops a moment (0.2–0.8 s) facing the sub, then picks again.

If the sub moves so much that the spot is no good any more, it picks a new one on the way. If the sub is far from
its wall, it goes to the spot closest to the sub. It loses interest past 20 units.

---

## 3. The leap

Standing at its spot, with its cooldown over and a clear shot, it leaps at the sub:

| Stage | Time | What the player sees |
|---|---|---|
| **Wind-up** | 0.6 s | it turns **orange** and crouches, turning to follow the sub |
| **Aim lock** | 0.2 s | it turns **red**. Where the sub is now is where it flies: the last moment to move away |
| **Flight** | until it lands | a straight line through that point, at 14 units per second, on until the line hits rock |
| **Landing** | 0.5 s pause | that wall is its new rail. After a short pause it stalks again |

So it **always lands on a wall**. The flight carries on past the sub, and its feet turn toward the landing wall on
the way.

**A clear shot** means: the sub is within Leap Range (16 units), there's no rock between them, and the line hits
rock within Leap Range at a spot it can stand on (not through a door, not on a buried part). If the shot is gone
when the aim locks, it calls the leap off. It waits **2.5 s** (Leap Cooldown) after noticing the sub and between
leaps.

---

## 4. It never pushes the sub

**What we saw:** in a playtest, a solid leaping Crawler hit the sub and carried it along through the water.

**Team decision:** the Crawler **never bumps the sub**, on the wall or in the air. The sub swims right through it.
But touching it still hurts: every physics step it checks whether it overlaps the sub, and if so it attacks like
any other enemy.

| Contact | |
|---|---|
| **Damage** | 15 |
| **Push** | 6, away from the Crawler |
| **Cooldown** | 1 s between hits |

A hit doesn't stop the leap; it flies on to its wall. It never hurts while stunned. Weapon shots still hit it
as usual.

---

## 5. Stunned

| Stunned... | What it does |
|---|---|
| **On the wall** | it clings where it is, limp |
| **In the air** | it goes limp right there: the flight stops, it drifts on a little and floats. Walls stop it and hits push it |

When the stun wears off in open water, it flies straight back to the nearest wall: the leap's flight, without a
wind-up, since it isn't an attack (touching it still hurts). Then it carries on as normal.

Stun Threshold is 50 and the stun lasts 10 s. Hits only tint it, like every other creature.

---

## 6. Extraction

The Crawler is extracted with the **Hook**, both on the wall and in the air.

### Stunned in the air: a free pull

Floating limp in open water, it's a free pull, just like the coral and the fish. The duel uses **Air Tug
Profile** (CoralTug) for it.

### Stunned on the wall: it fights from the rock

On the wall it fights with the Tug Profile in its data (CrabTug for now), and it **walks its rail** while it
does:

- When it **wins ground** it walks along the wall away from the sub. A surge is a dash along the wall.
- When the **player wins ground**, it's dragged back along the wall.
- It **keeps facing the way it was when caught**, even while walking backwards, so the hooked core never swings to
  its other end mid-duel.

Both special moves stay. **Its charge is its leap:**

1. Through the charge's wind-up it **crouches**, with the duel's usual purple glow and effects.
2. When the charge starts it **leaps along the charge's line** and flies on until it lands on the next wall,
   whatever the duel says meanwhile.
3. If the leap is longer than the rope, **the rope yanks the sub along** (team decision).
4. If it flies into the sub, it's a ram as usual (it overlaps the sub), but it keeps flying.

### Extracted

It sinks and burns to ash like any creature. Walls stop it, so it falls off the wall it was on.

---

## 7. Animation

The Crawler has 3 idle frames, 8 attack frames and a stunned picture.

- **Idle** frames loop all the time, at 8 frames per second.
- **The attack frames follow the leap, not the clock:**

| Frames | Shown during |
|---|---|
| first 3 (crouching) | spread over the wind-up, held during the aim lock and the extraction charge's crouch |
| the middle ones | spread over the flight |
| the last one (landed) | the landing pause |

### The artist's frames move by themselves

The artist drew the jump **moving up the picture and ending upside down on a ceiling**. But the code already moves
the Crawler and turns its body toward the landing wall. Played as drawn, it would jump twice as far and land
upside down on a floor.

**Fix:** no changes to the pictures. In the import settings:

- Each jump frame's **Pivot** sits on the body (frames 3–7), not on the picture's centre. So the body stays where
  the code puts it, and the picture moves around it instead of the other way round.
- Frames from **Upside Down From Frame** (5) on are drawn **flipped both ways**, so they come out the right way up.
  The body's own turn then puts its feet on the landing wall.

> **For the artist:** if a jump frame is redrawn, its Pivot in the import settings must be set on the body again.

### The cores follow the art

The Crawler has two cores, one at each end. When it turns around, the art mirrors, so the cores and the effects
on the art (Stun Effect, Surge Shine) now mirror with it. Otherwise the player would hook a core that sits on
empty water.

---

## 8. Sound and bubbles

Every leap, whether an attack, a return to the wall or the extraction charge:

- **A splat** (`Audio/Crawler_Jump_Sound.mp3`) at take-off. Volume is **Jump Volume** on the prefab (0.2 for now).
- **A puff of bubbles** at take-off, thrown back against the jump, like a crawler kicking off the rock. This is a
  new effect, `Bubbles`, in the same `Effects` system as the other particles.
- **A thin trail of bubbles** along the flight (**Flight Bubbles**).

The sound needs an **AudioSource** on the Crawler prefab. The Audio Source slot can stay empty; the Crawler finds
the one on its own object.

---

## 9. In the rooms

Every room used the **CrabV2** prefab as a placeholder enemy. All 7 of those slots, in 5 Zone 1 rooms, now hold the
Crawler, and the CrabV2 prefab is deleted:

| Room | Crawlers |
|---|---|
| labyrinth | 1 |
| branches | 1 |
| big v | 2 |
| triangle | 1 |
| rounded walls | 2 |

---

## 10. Tuning

Everything is on the **Crawler prefab**:

| Group | Fields |
|---|---|
| **Wall and patrol** | Foot Height, Grab Range, Patrol Speed Factor, Walk Time, Pause Time, Turn Around Chance |
| **Stalk** | Perch Distance, Perch Search, Stalk Pause |
| **Leap** | Wind Up Time, Aim Lock Time, Leap Speed, Leap Range, Leap Cooldown, Land Pause, Wind Up Color, Aimed Color |
| **Sound and bubbles** | Audio Source, Jump Sound, Jump Volume, Flight Bubbles |
| **Extraction** | Air Tug Profile |
| **Animation** | Wind Up Frames, Upside Down From Frame |

Speed, damage, stun and the wall duel's Tug Profile are in `Data/Enemies/Crawler.asset`, like every creature.

To check the Crawler while playing, select it: the Scene view shows its rail (green = it can walk there, red =
buried), a yellow line to the spot it's walking to, and a red line to where a locked leap will land.

---

## 11. Problems along the way

### Problem 1: the leap carried the sub away

See section 4. A solid Crawler and a solid sub push each other, and a fast leap pushed the sub right along with it.
Now the Crawler's colliders ignore the Player layer, and touch damage is checked by overlap instead of by bumping.

### Problem 2: the purple charge didn't jump

At first, the charge on the wall was only a fast slide along the rail. It didn't read as a charge at all. Now the
charge is the Crawler's own leap (section 6), so it looks like the creature's real attack.

### Problem 3: the cores stayed put when it turned

The cores and the effects on the art didn't mirror when the art did, so after turning around a core sat on empty
water. During a duel the Crawler also turned to face the sub, which swung the hooked core to its other end. Both are
fixed (sections 6 and 7).

---

## Still open

- **Its own tug profile.** The wall duel borrows **CrabTug**. It works, but the Crawler should get its own numbers
  once it has been played more.
- **Not played yet:** the charge as a leap, the sound and bubbles, and the cores mirroring.
- **Two test scenes** (SampleScene, Clovis Testing Scene) each had one CrabV2 placed by hand. It now shows as a
  missing prefab there and needs deleting or replacing with a Crawler.
- `Data/Enemies/CrabV2.asset`, the old crab's data, is no longer used by any room. It can be deleted once those
  two scenes are cleaned up.
