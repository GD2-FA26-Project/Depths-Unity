# Dev Log: The Extraction Duel, or how pulling out a core became a fight

*Waldron Wang · November 2, 2026*

This week extraction became a real fight. You stun a creature, hook its core, and then you're in a **tug of war**: a
short boss fight on a rope that you win by reading the creature. Each creature's duel is built from a couple of
data assets, so anyone on the team can give a creature its own personality without touching code.

## Why we need it

Extraction is our signature mechanic, and it didn't feel like one. Once the claw latched, you held a key away from
the creature until a meter filled, and if the stun wore off first, you lost. There was nothing to read and nothing to
react to.

The first versions of the duel had the opposite problem. The creature did exciting things, but they simply happened
to you, and the fight felt totally under the enemy's control. So we set one rule that every part of the duel now
follows: **correct inputs always keep the player in control.** A creature can be strong and fast, but it always
telegraphs its big move, and the right answer always works.

The other thing we wanted was room to grow. A Crab and a Worm shouldn't fight the same way, and later creatures will
do things we haven't thought of yet. So the duel itself only knows about a steady pull, and everything else lives in
**phases**, which are assets of their own.

The rest of this log goes in the order you'll need it: first how a duel plays, then how to give a creature its duel,
then the effects at its big moments, and finally how to add a new kind of phase.

---

## 1. How a duel plays

### The controls don't change

The sub keeps its normal controls for the whole duel. Latching gives you a rope as long as the distance at that
moment (at least 4 units). Past that length the rope pulls the sub back like a spring. To pull, you simply hold a
movement key away from the creature.

### The moves

The creature's speed along the rope is **your pull plus an offset**, and the pull comes from your keys. The
offset is what the creature changes from moment to moment:

| Move | What the creature does | What you do |
|---|---|---|
| **Steady pull** | Fights back just below your pull, so holding alone gains very little. | Keep holding. |
| **Small tugs** | Pulls harder, then eases off. This is the back and forth. | Nothing special: keep holding. |
| **Warning** | Glows red and swells up. | Wait for the last moment. |
| **Surge** | Drags you away, however hard you pull. | Dodge just before it hits. |
| **Dodge pull** | Your dodge landed: it gets dragged toward you. | Enjoy it. |
| **Tired** | Dims, sags and barely fights. | Pull! |

The dodge is **Space**, in any direction, though dodging away from the creature pulls it furthest because the rope
stays tight. Only the end of the warning counts (the **Dodge Window**). A dodge pressed too early counts as a miss.

Dodges only pull when they answer a surge. In our browser demo a free pull let mashing Space win all 200 test duels, against 13 of 200 without it.

A surge also waits until your dodge will be ready for its window. The cooldown can never be the reason you get hit.

### The drummer phase

All of those moves except the steady pull come from the first phase we built, the **drummer phase**. It plays like
a drummer, with its own rhythm:

```
tug tug tug  SURGE  tug tug  SURGE  tug tug tug  SURGE  TIRED
```

Tired has to be earned: it only comes if you dodged the last surge. Miss that one and the phase just ends. A duel
plays its phases in a loop, with a short steady pull in between.

### Winning and losing

The tug bar starts half full and follows **real movement**: how far the core actually moved along the rope while the
rope was tight. Fill it and the core tears out. Empty it and the creature breaks free. The same distance decides
both, **Distance To Win** each way.

Most wins land during Tired, right after the last dodge. That's the finish we want: you read the creature, it
collapses, and you pull the core out.

---

## 2. Giving a creature its duel

Each creature's duel is a pair of assets in `Assets/_Depth/Data/Extraction/`: a **Tug Profile** and a **Drummer
Phase**, for example `CrabTug` and `CrabDrummer`.

### Step 1: the assets

1. Duplicate a pair, for example `CrabTug` and `CrabDrummer`, and rename both for your creature.
2. Open the new Tug Profile and put the new Drummer Phase into its **Phases** list.
3. Open the creature's `EnemyData` and drag the new Tug Profile into its **Tug Profile** field.

To start from nothing, right-click in the Project window → **Create → Depths → Tug Profile** or
**Create → Depths → Drummer Phase**. Two species may share the same assets.

An empty Phases list is allowed too: the creature then just pulls steadily for the whole duel.

### Step 2: the fight

These are the numbers that decide how long and how hard a duel is:

| You want to change | Change this | Good to know |
|---|---|---|
| **How many dodged surges win** | **Distance To Win** against **Dodge Pull Speed** × **Dodge Pull Time** | A general creature falls after 2, harder ones after 3 or 4. Set **Min / Max Surges** to match. |
| **How much holding alone gains** | **Steady Offset** | Keep it just above minus the claw's Pull Speed (3): the Crab uses -2.9. Stronger than that, and the player can never gain. |
| **How fast letting go loses** | **Let Go Speed**, together with Distance To Win | Our target is about 3 seconds. |
| **How hard a miss hurts** | **Surge Speed** × **Surge Time** | |
| **How easy a surge is to read** | **Warning Time** and **Dodge Window** | |
| **How big the reward is** | **Tired Time** and **Tired Offset** | 0 = it stops fighting completely. |

### Step 3: the personality

Two creatures can win in the same number of dodges and still feel completely different:

| Field | What it does |
|---|---|
| **Tug Size** | How hard the small tugs are. It changes the feel more than the difficulty. |
| **Min / Max Tug Time** | Short = a quick, nervous creature. Long = a slow, heavy one. |
| **Min / Max Tugs Before Surge** | The same number twice = a rhythm the player can learn. Far apart = hard to predict. |
| **Creature Acceleration** | Lower = heavier. |
| **Steady Time** | How long the creature pulls steadily between phases. |

Here are our two creatures so far:

| | Crab | Worm |
|---|---|---|
| Distance To Win | 8 | 15 |
| Let Go Speed | 0 | 2 |
| Surges to win | 2 | 4 |
| Tug Size | 1 | 2 |
| Tug Time | 0.4–0.7 s | 1–1.5 s |
| Tugs Before Surge | 1–3 | always 2 |
| Warning Time | 0.7 s | 0.9 s |
| Surge | 6 for 0.45 s | 7 for 0.6 s |
| Dodge Pull | 5 for 0.5 s | 5 for 0.35 s |
| Tired Time | 1.5 s | 2.5 s |
| Creature Acceleration | 18 | 10 |

And this is how those numbers play out, on a rope of 8 units, from a scripted copy of the rules rather than from
Unity, so treat them as a guide:

| Player | Crab | Worm |
|---|---|---|
| Plays perfectly | wins in 7 s | wins in 17 s |
| Misses 1 surge in 4 | wins 96% of the time | wins 95% of the time |
| Misses every other surge | wins 59% of the time | wins 33% of the time |
| Never dodges, only holds | loses in 8.5 s | loses in 14.5 s |
| Mashes Space | loses in 12 s | loses in 25 s |
| Lets go of the keys | loses in 3 s | loses in 3 s |

### Step 4: the looks

The **Looks** numbers at the bottom of a Tug Profile only move the art. They can't change the fight.

| Field | What it does |
|---|---|
| **Strain Shake** | How far the art shakes under full rope load. |
| **Warning Shake** | How far it shakes just before a surge. |
| **Warning Swell** | How much it grows just before a surge. 0.3 = 30% bigger. |
| **Tired Sag** | How much smaller it gets while tired. |
| **Kick Shake** | How far it rattles at the biggest moment. |

> A creature made of several moving parts doesn't use these. One shake doesn't fit parts that each rotate, so the
> Worm has its own swing instead, tuned on the Worm prefab under **Worm on the rope**.

---

## 3. The effects at the big moments

The biggest moments of a duel get a **kick**: the creature rattles and the whole picture is thrown in the
direction of the pull. Stronger moments kick harder, and each one has its own effect on top:

| Moment | Kick | The picture is thrown | On top of that |
|---|---|---|---|
| **Claw latches on** | 0.2 | toward the creature | |
| **Surge dodged** | 0.5 | toward the sub | The creature flashes green, green sparks at the claw |
| **Surge hits** | 0.8 | toward the creature | The sub's hull flashes orange |
| **Core comes out** | 1 | toward the sub | The creature flashes gold, gold sparks at the claw |
| **Creature breaks free** | 0.5 | toward the creature | The rope snaps into a whip as it reels in |

A hit is meant to kick harder than a dodge: you should feel a miss. Nothing kicks during a warning, so the screen stays
readable exactly when the player needs to time a dodge.

The rope reacts as well. It sags and drifts in the water while slack, pulls straight as it gets tight, and goes thin
and hums under load. It's only looks: it never pulls anything, and it doesn't collide with walls yet, so a duel next to
rock draws the rope straight through it.

Everything here is on the **Claw prefab**, in `Assets/_Depth/Prefabs/Projectiles/`:

| Header | What it does |
|---|---|
| **Rope looks** | How the rope sinks, drifts, thins and hums. |
| **Kicks** | How strong each moment is. **Screen Shake** scales all the screen shake at once. |
| **Sparks** | How many sparks a kick of 1 throws, how fast they fly, how big they are. A moment's kick also sets how many it throws. |

> The screen shake needs a **Cinemachine Impulse Listener** on the `DiveCamera`. Without one everything else still
> works, there's just no shake.

> The sparks are plain squares for now, because we don't have particle art yet.

---

## 4. Adding a new kind of phase

The drummer is only the first phase. A new kind of phase never changes the duel itself, so it stays in one new script:

1. Make a class extending `TugPhase`, with its numbers as fields and a `CreateAssetMenu` line. `Begin` returns a new run.
2. Make a class extending `TugPhaseRun`. It decides the creature's wanted speed and when the phase is finished, and
   it holds everything the phase has to remember.
3. Make an asset of it in `Assets/_Depth/Data/Extraction/` and drag it into the **Phases** list of a Tug Profile.

Two rules keep this safe:

- **Never store a duel's state on the asset.** Creatures share assets, so that belongs on the run.
- **A phase that asks for a dodge must wait until the dodge is ready.** That's our rule from the start: correct inputs
  always keep the player in control. `DrummerPhase` shows how.

The full checklists are in `ARCHITECTURE.md`, under **Add a kind of tug phase** and **Tune a creature's duel**.

---

That's the whole duel: **stun it → hook the core → read the creature → dodge the surge → pull it out.** Every creature
we tune gives players a new fight to learn.
