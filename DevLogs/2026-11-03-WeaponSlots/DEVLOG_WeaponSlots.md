# Dev Log: Two weapon slots, or how every claw shot became a risk

*Waldron Wang · November 3, 2026*

Today the sub got a proper loadout: a **stun slot** and an **extraction slot**, with two weapons in each. Firing the
claw also changed. You hold the button to aim, the camera zooms in, a bracket shows where you're allowed to aim, and
until the claw hooks something, the sub is slow and can't dodge. Every shot now carries risk.

## Why we need it

Before this, the sub had two slots and any weapon could go in either one. The harpoon was just another slot weapon:
one click and the claw was out. That caused two problems.

The first is about the loop. A dive is **stun → hook → pull**, so the sub always needs a way to stun and a way to
extract. With free slots, a player could leave with two stun weapons and no way to extract, or the other way round.
Two slots with a fixed job each make that impossible, and still leave room to choose: which two stun weapons, and
which two claws.

The second is about the claw. A shot that costs nothing gets spammed, and a missed claw meant nothing. Extraction is
our signature mechanic, so firing the claw should be a decision. Holding to aim also means a stray click never fires
it.

The rest of this log goes in the order you'll need it: first how it plays, then how to equip weapons, then the numbers
to tune, and finally the setup and the things that can quietly break it.

---

## 1. How it plays

### The keys

| Key | What it does |
|---|---|
| **1** | Makes the **stun slot** active. |
| **2** | Makes the **extraction slot** active. |
| **Q** | Picks the active slot's **first** weapon. |
| **E** | Picks the active slot's **second** weapon. |
| **Left click** | Fires the active slot's weapon. |

Right click isn't used.

Each slot remembers its own pick, so pressing 1 and 2 to switch back and forth keeps the weapon you chose in each.
The turret always shows the weapon left click would fire. Q and E do nothing for an empty place. The HUD shows both
slots with the active one highlighted, and each weapon with its key in front ("Q Gun", "E Torpedo").

### The stun slot

One click, one shot, the same as before. The two stun weapons share one cooldown, so switching between them can't be
used to fire faster.

### The claw shot

In the extraction slot, left click works differently:

1. **Hold left click.** Nothing happens for half a second, so a quick click never fires the claw.
2. **Aim.** After half a second the camera zooms in, leaning toward where you're pointing, and a white **bracket**
   appears around your aim. It's 45° wide, and from now on the claw can only be aimed inside it. Move the mouse past
   an edge and the aim stops at that edge.
3. **Let go.** The claw fires along your aim and the camera zooms back out.

If the claw is still out, or still cooling down, you can already hold. Aiming starts as soon as the claw is ready.

### The risk

From the moment aiming starts until the claw **latches**, or comes back after a miss, the shot is **committed**:

- the sub only reaches **30%** of its top speed;
- **Space** doesn't dodge.

The moment the claw latches, the sub gets its full controls back, because the tug of war needs them. So a hit is safe,
and a miss leaves you slow and exposed until the claw is back.

These drop a held aim without firing: pressing **1**, pausing, and the dive ending. While aiming, Q and E can't change
the extraction weapon.

---

## 2. Equipping weapons

### A weapon's kind is its slot

Every weapon asset in `Assets/_Depth/Data/Weapons/` has a **Kind**, and the Kind decides which slot it goes in:

| Kind | Slot | Fires |
|---|---|---|
| **Stun** | stun slot (key 1) | its **Projectile Prefab** |
| **Extraction** | extraction slot (key 2) | its **Claw Prefab** |

There's no separate "slot" setting, so a weapon can't say it's one kind and sit in the other slot.

### The starting weapons

On the **Sub prefab**, the Submarine component has **Stun Weapons** and **Extraction Weapons**, two places each.
That's what a new player starts with:

| Slot | Weapon 1 (Q) | Weapon 2 (E) |
|---|---|---|
| Stun | Gun | Torpedo |
| Extraction | Harpoon | empty |

If a weapon is in the wrong list, the sub says so in the Console when the game starts.

### The base

At the base, the loadout shows both slots. Clicking a weapon opens a picker that only lists the weapons that fit that
slot. A weapon has to be in the BaseScreen's **Weapon Choices** to show up there.

The loadout is saved when a dive starts, with the stun weapons first. When it's loaded, each weapon goes back into the
slot its Kind fits, so a save from before the two slots still loads correctly.

---

## 3. Tuning

On the **Sub**, under **Claw shot (extraction slot)**:

| Field | Now | What it does |
|---|---|---|
| **Aim Hold Time** | 0.5 s | How long left click must be held before aiming starts. |
| **Aiming Speed Factor** | 0.3 | The sub's top speed is multiplied by this while the shot is committed. 1 = no slowdown. |
| **Aim Arc Radius** | 2.5 | How far from the turret the bracket is drawn, in units. |
| **Aim Camera Lead** | 2 | How far the zoomed view leans toward the aim, in units. 0 = centered on the sub. |

On each **extraction weapon**:

| Field | Now | What it does |
|---|---|---|
| **Aim Arc** | 45° | How wide the bracket is. A wider arc is a more forgiving claw. |

And the zoom itself:

| Where | Now | What it does |
|---|---|---|
| `AimCamera` → **Lens → Orthographic Size** | 7.5 | How far it zooms in. The DiveCamera uses 9, so smaller = more zoom. |
| `AimBlends` → DiveCamera to AimCamera | 1 s | How long zooming in takes. |
| `AimBlends` → AimCamera to DiveCamera | 1.2 s | How long zooming out takes. |

`AimBlends` is in `Assets/_Depth/Settings/`. It's the **Custom Blends** asset on the Main Camera's CinemachineBrain.
The Brain's Default Blend (2 s) is still used for the launch from the base.

---

## 4. Setup, and what can break it

The sight and the zoom are two children of the Sub:

- **AimArc**: a LineRenderer that draws the bracket, with **Use World Space** off. It has to be a child of the Sub,
  not of the Turret, because the Turret rotates.
- **AimCamera**: a CinemachineCamera with no Tracking Target, no Position or Rotation Control, at Z = -10, Priority
  20, and inactive. It rides along as the Sub's child, and the sub switches it on only while aiming.

> Right now both are on the Sub **in the Game scene**, not on the Sub prefab. A sub in another scene has no zoom and
> logs an error when the game starts.

Three things break the zoom without any error:

1. **Renaming `DiveCamera` or `AimCamera`.** `AimBlends` finds the cameras by name, so the zoom falls back to the slow
   2 s blend.
2. **The AimCamera's Priority at or below the DiveCamera's.** Then aiming never zooms.
3. **The AimCamera's Z at 0 or above.** Then the zoomed view is blank, because the camera is in front of the scene.

To change how many weapons each slot holds, follow **Change the number of weapons per slot** in `ARCHITECTURE.md`.
A third weapon would need its own key next to Q and E.

---

That's the new loadout: **pick a slot → pick a weapon → stun it → hold, aim, let go → hope the claw hits.** A miss now
costs something, which makes every hit feel earned.
