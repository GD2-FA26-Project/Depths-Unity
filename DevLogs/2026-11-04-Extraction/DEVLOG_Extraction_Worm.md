# Dev Log: Teaching the Worm to fight on a rope

*Waldron Wang · November 4, 2026*

Last time we built the **extraction duel**: hook a stunned creature's core and win a short tug of war by reading
it. The Crab felt right, but the Worm didn't. Today the Worm got a body that works on the rope: it lines up with
its head away from the sub and swims like a snake while you fight it. On the way we found and fixed a bug that
was quietly breaking its whole fight.

## Why we needed it

The Worm looked strange in a duel. Most of its body stayed still, and only the head moved back and forth. It
should look like a long creature thrashing to get away, not a head sliding on a stick.

When I looked into why, I found a bigger problem. A Worm's body follows the exact path its head took, like train
cars on a track. That's great for swimming, but in a duel the head only moves back and forth along the rope, so
the path folds back on itself. In a simulation, pulling the head 2 units toward the sub moved the core 1.9 units
**away** from it. The tug bar follows the core, so for the Worm the bar was moving the wrong way.

So there were two jobs: make the core move the way the duel says, and give the body moves that suit a worm.

The rest of this log goes in this order: what changed for the Worm, how to tune it, how it fits into the
code, and how to give another creature its own moves on the rope.

---

## 1. What changed for the Worm

### It lines up away from the sub

On the rope, the Worm no longer follows its head's path:

- The part the claw holds moves exactly as the duel says, just like the Crab's core. For our Worm that's
  `body2`, the middle part.
- The other parts line up behind it in a straight line, with the **head pointing away from the sub**.
- When it's hooked, it straightens out from whatever shape it was in, over about a third of a second.
- As the sub moves around, the Worm turns to keep facing away.
- When the duel ends, it goes back to following its head's path from wherever the parts are, so nothing jumps.

### It swims like a snake

A wave runs down the body from head to tail. The head stays fairly calm and the tail swings widest. The wave
changes with what the creature is doing:

| Move | What the Worm does |
|---|---|
| **Steady pull and small tugs** | Swims steadily. The harder the rope pulls, the wider it swings. |
| **Warning** | Thrashes wider and faster, on top of turning red. |
| **Surge, dodge, core out** | The body whips at the kick, then settles. |
| **Tired** | The wave slows down and the body goes limp. |

### The rope swings with it

The claw is drawn on the hooked part's art, so the end of the rope swings along with the body. Only the drawing
moves: the duel still uses the real core, so the swing never changes the tug bar.

The Crab is unchanged. Its rope stays on its core while it shakes, the same as before.

---

## 2. Tuning the Worm's swing

Everything about the swing is on the **Worm prefab**, under **Worm on the rope**:

| Field | What it does |
|---|---|
| **Swing Size** | How far the tail swings to the sides under full rope load, in units. The head swings less. |
| **Swing Speed** | How many swings per second while it fights. |
| **Warning Thrash** | How much harder it thrashes just before a move. 1 = twice as wide and twice as fast. |
| **Kick Whip** | How far the body whips at the biggest kick, in units. Smaller moments whip less. |

A few finer numbers are constants at the top of `Worm.cs`: how fast it turns away from the sub, how fast it
straightens out, how calm the head is compared to the tail, and how limp it gets when tired.

> The Worm's **Looks** numbers in `WormTug` no longer do anything. The swing replaces them.

> The Worm's fight numbers (`WormTug`, `WormDrummer`) were tuned in a scripted copy of the rules, before this fix.
> Now that its core moves correctly, the fight may feel different, so it's worth playing a few Worm duels before
> changing anything.

---

## 3. How it fits into the code

We could change the Worm without touching the Crab because of how the duel is split up.

### The duel only decides one number

The duel never moves a creature's body itself. Every physics step it works out **one number**, how fast the
creature moves along the rope, and hands it to the creature. What the body does with it is up to each species.

```
TugDuel (rules, the same for every creature)
  works out the creature's speed along the rope, from its TugProfile and phases
  │
  ├─ how the body MOVES:   TugMovement(velocity)
  │     Enemy default (Crab): the body takes that velocity
  │     Worm: the hooked part takes it, the rest lines up behind, head away from the sub
  │
  └─ how the body LOOKS:   PoseTugArt(warning, strain, tiredness, kick)
        Enemy default (Crab): shake and swell, by the Looks numbers in the TugProfile
        Worm: the snake swim
```

### Each change has one home

| Layer | Where | What it decides | Who it affects |
|---|---|---|---|
| **Numbers** | The creature's own assets, e.g. `CrabTug` + `CrabDrummer` | How hard, how long, what rhythm | Only the creatures that use those assets |
| **Rules** | `TugDuel`, `DrummerPhase` | How fast the creature moves along the rope at each moment | Every creature |
| **Body** | `Enemy.cs`, or a species script like `Worm.cs` | How the body carries out that speed, and how it looks | `Enemy.cs` = every creature without its own version. `Worm.cs` = only worms |

This works through plain C# `virtual` / `override`. `Enemy` has methods a species may replace, and `Worm` extends
`Enemy` and replaces some of them. The Crab has no script of its own, so it always runs the defaults. Anything
written in `Worm.cs` only ever runs on worms.

When you're not sure where a change goes, ask whether it changes **what the player does** or only **what the
player sees**:
- **What the player does** (a new move to answer, a different rhythm) is a phase, or the rules.
- **What the player sees** (how a body moves) is the species script.

The Worm's swim is only something the player sees, so it lives in `Worm.cs`.

---

## 4. Giving another creature its own moves on the rope

A creature only needs this if the default shake and swell don't suit its body. Most single-sprite creatures are
fine with the Looks numbers in their Tug Profile.

1. Give the species its own script that extends `Enemy`, like `Worm.cs`.
2. **How its body moves on the rope (optional):** override `TugMovement`. The part that holds the core must move
   exactly by the velocity it's given, or the fight changes.
3. **How it looks on the rope:** override `PoseTugArt`. It's called every frame during the duel and while a kick
   fades, then once more to put the art back.
4. **If the rope's end should move with the art (optional):** override `GetHookArtOffset` and return how far the
   art has moved the hooked spot.

One rule keeps this safe: **only move the art (the Visuals objects), never the body, the core or the rope.** The
duel measures the real core, so anything that moves it changes the fight. If you only move the art, the fight stays
the same however wild the looks get.

> Walls are still an open problem. The rope doesn't collide with them, and on the rope the Worm's middle and tail
> no longer follow its head, so they can pass into rock if the Worm is dragged into a wall.

---

That's the Worm's duel: **hook it → it turns away and swims → read the thrash → dodge the surge → pull it out.**
Every creature with a body of its own can get the same treatment without touching anyone else's fight.
