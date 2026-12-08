# Dev Log: The shore comes alive, and creatures die properly

*Waldron Wang · December 7, 2026*

A round of teammate feedback, worked through one item at a time. Most of it falls into two groups. The shore got
a sky, fog, lights and a scenery view that is now the first thing the player sees. The creatures got a proper
death: they no longer swim away when extracted, they sink and burn to ash, and the worm falls apart first. Around
those: the worm and walls, the camera during a tug, the sub's lamps, the sea surface, and a tutorial room the sub
could get stuck in.

---

## 1. Extracted creatures sink and burn to ash

### What changed

An extracted creature used to flee: it swam off at speed and disappeared. Players read that as the creature
escaping, the opposite of what just happened. Now an extracted creature is simply dead:

- **It sinks** slowly (Sink Speed, 0.6 units per second), easing into it from however it was moving.
- **It burns away** over Fade Time (3 s): in the first half it darkens to a burnt brown-black, then it fades out.
- **It crumbles to ash** the whole time: dark specks drift off its body, with a few glowing embers (about one in
  seven). A bigger creature sheds more ash.
- **Walls stop it.** It sinks onto the rock and rests there while it burns, instead of falling through.
- **Shots go through it.** A dead creature can't be hit, stunned or hooked again.

In code the creature's state is now `Sinking` (it was `Fleeing`). The two numbers are on each creature's data
(`Crab.asset`, `Worm.asset`, …) as **Sink Speed** and **Fade Time**, replacing Flee Duration. The ash is a new
effect, `Effects.Ash`, in the same system as the other particles.

### The worm falls apart first

The worm is a long chain of parts, and sinking it as one stiff line looked wrong. So the dead worm comes apart in
two stages:

1. **Limp** (Limp Time, 0.5 s): it sags as one body. The middle droops the most (Limp Sag), the ends are drawn in
   a little, and each part turns along the sagging curve, so it still looks joined.
2. **Cracked:** every part is on its own. The parts drift apart (Crack Spread), each tumbles at its own speed (up
   to Crack Spin), and each sinks a little faster or slower than the others.

Every part stops on rock by itself, and every part burns and ashes like any other creature. The four settings are
on the Worm prefab under **Worm falling apart (after extraction, only looks)**.

---

## 2. The worm and walls

The worm swims **through** walls. That's a team decision: its loops and cut-offs look good that way, and the same
moves bumping along rock would look silly. But a worm in rock can't be fought: the claw hits the wall before it
reaches the core. So **from the moment it's stunned until it dies, the worm stays out of rock**:

| When | What it does |
|---|---|
| **Stunned, partly in a wall** | it keeps gliding (Stunned Escape Speed), turning toward the sub, who is in open water, until the whole worm is out |
| **Stunned, clear of walls** | the head becomes solid: hits push it around, walls stop it, and the body follows the head's path |
| **On the rope** (new today) | every part checks the rock before it moves: it stops at a wall and slides along it, whether the worm is lined up on the rope or swimming a turn or a charge |
| **Falling apart** | every part stops on rock (see above) |

On the rope the worm's parts can't simply be made solid, because the duel places the worm exactly where it wants
and the sub mustn't be able to shove it. So the worm checks the walls itself each step. A part that is already
inside rock when the tug starts moves freely until it's out, so it can't get trapped.

The tug bar is fine with a pinned worm: since the earlier "pull through a wall" change, the duel counts a pull
toward the sub even when a wall between them stops the creature. A wall *behind* the worm still costs the player
nothing.

---

## 3. The camera during a tug

**What we saw:** pulling a creature up or down, the screen cut off the Surge Shine, the sparkle that tells the
player when to pull. The camera followed the sub, and with its look-ahead it even leaned away from the creature.

**Fix:** during a tug the dive camera follows a point **halfway between the sub and the claw**, so both stay on
screen. When the tug ends it follows the sub again. The camera's normal damping glides it both ways, so there's no
jump. The share is `DuelFocusShare` in `CameraDirector`.

---

## 4. The base: a scenery view, and it comes first

### The scenery view

There's a new camera, **SceneryView**, looking at the shore to the left of the sub: the towers, the greenhouse, the
house. It shows no menus at all, just the scenery and one paper arrow.

- On the **shore view**, a paper arrow in the middle of the left edge, **Back to Shore**, glides the camera there.
- On the **scenery view**, an arrow in the middle of the right edge, **To the Sub**, glides back to the sub and the
  menus.

The arrows are torn paper, in the same style as the other buttons: `Art/UI/paper_arrow.png` and
`paper_arrow_right.png`, with the text in the typewriter font.

### The game starts on the scenery

When the game starts, the first thing the player sees is the scenery, already behind the main menu and the intro.
From there **To the Sub** takes them to the base. After a dive the base opens straight on the shore view, where the
sub just came back, so the player doesn't walk to it every time. A new journal counts as a fresh start and opens on
the scenery again.

BaseScreen tells these apart by how the scene starts. Starting in the main menu or the intro means the game just
started; starting straight at the base means the scene was reloaded after a dive.

### Setup

The camera is a child of BaseScreen. Drag it into BaseScreen's **Scenery View** slot. With the slot empty, the
game starts on the shore view, both arrows are hidden, and BaseScreen prints a warning in the Console.

---

## 5. The shore: sky, fog and light

The shore used to sit on the camera's flat blue, and every painted layer was fully solid, so the picture felt busy
and flat. The layout stays exactly as it was; only the background changed.

### Sky and fog (`BaseAtmosphere`, on the Base object)

- **A sky:** a gradient from a deep blue at the top to a pale grey-blue at the horizon, behind everything.
- **Three fog bands between the painted layers**, each patchy and slowly swaying while playing:

| Band | Sits | Looks like |
|---|---|---|
| **Far haze** | in front of the far mountain | softens the mountain into the distance |
| **Near haze** | in front of the hills | a lighter haze along the land |
| **Water mist** | just in front of the shore picture, along the water | mist hanging low over the sea |

All of it is drawn in code. Nothing is saved in the scene, and it shows in the editor too. Colors, heights and
how see-through each band is are in the component's Inspector.

### Lights (`ShoreLights`, on `surface_spawn`)

- **The tower bulbs:** each of the 12 colored bulbs painted on the light towers now really shines. Each gets a
  colored 2D light that lights the tower, the fog and the sky around it, plus a small glow over the bulb so it
  reads as a light from far away. Each twinkles gently at its own pace.
- **The house:** the picture shows the house from the side, so its door and windows face left and right, out of
  sight. A warm, steady light sits just past each edge of the house. It spills onto the ground, and a tall glow
  drawn *behind* the house peeks out around its edge.

The lights' places are typed in as pixels of `surface_spawn.png`, counted from its top-left corner like an image
editor shows them. **If the artist moves a bulb or the house in the picture, its Pixel must change too.**

### A little darker overall

The scene's **Global Light 2D** is now at **0.7** (it was 1). The whole world is a little darker, so the shore's
lights and the sub's lamps stand out. This darkens the dive by the same amount.

---

## 6. The sub's lamps come on in the deep

The sub has six lights: five spotlights outside (front, two on top, two below) and the warm light in the viewport.

- **The five spotlights are off at the surface.** They start to come on at 40 m and are fully on by 50 m, and dim
  the same way on the way back up.
- **The viewport light is always on.**

On the Sub, under **Lamps**: **Deep Lamps** (the list of spotlights), **Lamps On Depth** and **Lamps Fade
Distance**. A new lamp that should only shine deep down must be added to the list. Anything not in the list
stays on.

---

## 7. The sea surface at the base

![Before: the sub and the seabed in front of the water, as if floating over the sea](sea-surface-before.png)

**What we saw:** the sub and the seabed sat in front of the water, so the sub looked like it was floating over the
sea instead of in it. Moving the water in front didn't work either: the top of the water art is solid blue, so it
hid the bottom half of the sub instead of showing it under water.

**Fix:** two copies of the same water art.

| Copy | Order in Layer | Looks like |
|---|---|---|
| **Water Surface** | −5, solid | the sea behind everything, as before |
| **Water Surface Front** | 30, about 45% see-through | lies over the sub and the rocks |

Whatever is below the waterline now gets a light blue tint, and the foam lines cross over the sub, so it reads as
half in the water. The seabed gets the tint too, so it looks underwater. The art fades out going down, so the
front copy only affects things near the surface. If the water art changes or the tiles move, change both copies.

---

## 8. Tutorial room 1: the sub got stuck

![The first tutorial room: the round boulder near the left wall](tutorial1-sub-stuck.webp)

**What we saw:** in the first tutorial room, the sub could get stuck at the round boulder on the left.

**Why:** the gap between the boulder and the left wall was only 2.1 to 2.6 units at its narrowest, and it narrowed
toward the bottom like a funnel. The sub is about 2.9 × 1.7 units and never turns, so going down that gap it
wedged in.

**Fix:** the boulder (its rock and its ink outline together) moved 1.2 units to the right. The narrowest point is
now 3.2 units, enough for the sub to pass, and the open water on the boulder's right is still about 10 units wide.

**New room rule:** any opening between rocks is either **at least 3.5 units** wide or closed completely. A gap the
sub almost fits is a trap.

---

## 9. Problems along the way

### Problem 1: everything on the base disappeared

**What we saw:** the arrows, the lights and the new sky and fog all vanished at once, and the game started on the
shore view again.

**Why:** the global light change was made by editing `Game.unity` as a file while the scene was open in Unity.
Unity reloaded the scene from disk and threw away everything set up since the last save: the Scenery View slot,
and the BaseAtmosphere and ShoreLights components.

**Fix:** set them up again and save. **Lesson:** never change a scene file from outside Unity while it's open. Make
scene changes in the Inspector.

### Problem 2: the camera glided to the scenery at every start

**What we saw:** every time the game started, the camera glided from the shore view to the scenery view instead
of starting there.

**Why:** Cinemachine picks its first camera very early, as soon as the game starts, and at that moment the shore
camera had the highest priority. BaseScreen switched to the scenery a frame later, and Cinemachine treats any
switch as a reason to glide.

**Fix:** right after BaseScreen picks the starting view, it tells Cinemachine to drop the camera it picked and cut
straight to the new one. Raising the SceneryView camera's priority would have fixed the start, but then every
return from a dive would glide from the scenery to the shore.

---

## Still open

- **The worm's extraction bar** barely moves while pulling: a steady pull brings it in at only about 0.2 units per
  second, so the bar mostly grows when the player answers a special move. That's tuning, not a bug. One option is
  WormTug's Steady Offset from −2.8 to −2.4.
- **The dive is darker too** (Global Light 0.7). If it's too dark down there, the shore can be darkened on its own
  instead.
