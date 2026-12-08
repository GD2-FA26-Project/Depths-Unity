# Dev Log: Particles

*Waldron Wang · December 5, 2026*

The dive used to feel still: the sub, the shots and the creatures moved, but the water itself did nothing. This
update adds particles everywhere, in four steps: marine snow in the water, bubbles and shards from the sub, effects
for hits and stuns, and effects in the world (the launch splash, bubbles seeping from the rock, spores off the
coral). This log covers what each step adds, how it's built, and how to tune it.

---

## 1. How it's built

### No prefabs, no art

Every particle is made in code. The pictures are three small white textures drawn when the game starts, and each
particle is tinted by its own color:

| Picture | Looks like | Used for |
|---|---|---|
| **Dot** | a soft round dot | marine snow, rock dust, sparks, splash droplets, foam, spores |
| **Bubble** | a thin ring with a small highlight | every bubble |
| **Shard** | a small sharp splinter | hull shards, rock chips |

All of them use the normal lit sprite material, so **the sub's lamp lights the particles** like any other sprite.
Later the drawn pictures can be swapped for real art in one place (`Effects.GetMaterial`).

### One line to play an effect

Everything lives in one script, `World/Effects.cs`. Whoever knows something happened asks for the effect in one
line, for example a shot hitting rock:

```csharp
Effects.Play(EffectType.WallHit, transform.position, flyDirection, 1f);
```

The particle systems build themselves the first time an effect plays, on one "Effects" object in the scene.

### How the particles move

- **The water slows everything down.** A particle thrown out fast stops after a short distance, like in water.
- **Bubbles rise** at about 1 unit (1 meter) per second, wobbling a little side to side and growing as they go.
- **Shards and chips sink** slowly and spin.
- **Everything fades out** over the last third of its life, so nothing pops away.
- **No bubble ever shows above the sea surface** (y = 0). A bubble that would rise past it pops just before.

### Draw order

| What | Order in Layer |
|---|---|
| Background layers | −8 to −6 |
| Marine snow behind the walls | −2 |
| Walls | 0 |
| The sub | about 20 |
| Effects (dust 24, spores 23, sparks 26) | 25 |
| Marine snow in front of everything | 30 |

### Keeping it light for WebGL

The game runs in the browser, so the counts are kept low. Each system has a cap on how many particles can be alive
at once (the oldest give way to new ones), and the steady effects (rock seeps, coral spores) only run while they're
on screen.

---

## 2. What's new

### Step 1: Marine snow

Tiny specks drifting slowly down through the water, in three bands:

| Band | Specks | What it does |
|---|---|---|
| **Behind** | 220 small specks | behind the walls, moving a little slower than the world, so they feel far away |
| **In front** | 25 bigger, faint specks | in front of everything, moving faster than the world, so they feel close to the camera |
| **Glowing** | 40 specks | only appear deep down, and don't get darker with depth, so the deep sea has a faint glow |

The snow gets darker with the water as the sub goes deeper (the same amount the background darkens), and nothing
shows above the surface. The snow lives on the Main Camera, in **DiveBackground → Snow Bands**.

### Step 2: The sub's bubbles and shards

| When | What you see |
|---|---|
| **Driving** | bubbles from the propeller at the tail, more the faster the sub goes |
| **Dodging** | a burst of bubbles along the hull, thrown out the opposite way to the dodge |
| **Getting hit** | hull shards and bubbles from the side the hit came from |
| **Hull low** (under 35%) | a leak: a trickle of bubbles from a crack on top of the hull, worse as the hull drops |
| **Destroyed** | a big burst of shards and bubbles all around |

### Step 3: Combat effects

| When | What you see |
|---|---|
| **A shot hits rock** | a puff of rock dust, a few chips thrown back out, a couple of bubbles |
| **A shot hits a creature** | bright sparks, mostly back toward the shooter, and a puff of bubbles |
| **A creature is stunned** | a ring of green-yellow sparks and bubbles bursting out around it |
| **Torpedo in flight** | a wake of bubbles behind it; its impact is twice as big |

The enemies' bullets also make a small rock hit when they hit a wall. The torpedo also got its new projectile art
(`TorpedoProjectile2`).

### Step 4: The world

| What | What you see |
|---|---|
| **Launch splash** | when the sub crosses the sea surface: droplets thrown up that fall back into the sea, foam spreading along the surface, and a cloud of bubbles pulled down under it |
| **Rock seeps** | a few spots on each room's rock floors with a thin stream of small bubbles rising |
| **Coral spores** | faint pink glowing specks drifting up off every coral, until its core is extracted |

Each room finds its own seep spots when the game starts, so no room prefab needed changing. The same Wall Seed
always gives the same spots.

---

## 3. How to tune it

Everything has a default, so nothing needs setting up. To change it:

| What | Where |
|---|---|
| The marine snow (count, size, speed, color, how much shows by depth) | Main Camera → **DiveBackground → Snow Bands** |
| The sub's bubbles and shards (how many, colors, when the leak starts) | Submarine → **Bubbles and shards** |
| A weapon's wake and impact size | the weapon's data (e.g. `Torpedo.asset`) → **Trail Bubbles**, **Impact Size** |
| How many seeps a room has, and how much they bubble | the room prefab → **Bubble seeps** (Seep Count 0 = none) |
| How many spores a coral gives, and their color | the Coral prefab → **Spores (looks only)** |
| How a hit, stun or splash looks (counts, speeds, colors) | `Effects.cs`, that effect's section in `Play` |
| How the pictures look | `Effects.cs`, the Draw methods at the bottom |

---

## 4. Problems along the way

### Problem 1: the destroyed sub's burst in the wrong place

**What we found** (while writing it, before it showed in game): the burst when the sub is destroyed would have
come out of the wrong place.

**Why:** the burst works out where to come from by asking for the size of the hull's picture. The code hid the
picture first and asked second, and a hidden picture has no size.

**Fix:** play the burst first, then hide the hull.

### Problem 2: bubbles in the air

**What we found:** during the launch the sub starts above the water, so its propeller would make bubbles in the
air.

**Fix:** a bubble is never made above the sea surface, and a bubble made near the surface pops before it would
rise past it. This covers every bubble in the game, not just the sub's.

### Problem 3: the build failed

**What we saw:** building the game failed with *"script class layout is incompatible between the editor and the
player"*.

**Why:** the scripts were changed outside Unity, and the build started before the editor had compiled them. So the
build saw new settings on the Room (the seep settings) that the editor didn't know about yet.

**Fix:** nothing in the code. In Unity, press **Ctrl+R** (Assets → Refresh), wait for the compile spinner in the
bottom-right corner to finish, then build again.
