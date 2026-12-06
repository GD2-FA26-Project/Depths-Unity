# Dev Log: Tutorials you watch, not read

*Waldron Wang · December 5, 2026*

The old pause menu had a **Controls** page: a list of keys
([the pause menu dev log](../2026-11-14-PauseMenuAndMap/DEVLOG_PauseMenuAndMap.md)). It told players which key
does what, but not what to do with it: when to dash, which claw a crab needs, what a purple glow means. This week
it became a **Tutorial** page with 13 short animations, one for each thing a player needs to know.

---

## 1. The idea: small animations, few words

Players don't read long text, so each tutorial teaches **one thing** with a looping animation and a short caption:

- **The tutorial's name**, small, at the top.
- **One or two big lines.** The rust part is the thing to remember: "Fire **LET GO**", "It sparkles **SPACE**".
- **One quiet sentence** underneath, for the detail that's easy to miss.

The animations are made from **the game's real art**: the sub, the fish and crab, the claws, the stun meter, the
HUD's paper tags. They aren't videos. If the art changes, the tutorials change with it, and there's nothing to
re-record.

![The tutorial page: the list on the left, the playing animation and its caption on the right](tutorial-page.webp)

## 2. The page

The page is part of the pause menu, so the world stays frozen while the player watches. It can be opened in the
middle of a fight. The list is in four groups:

| Group | Tutorials |
|---|---|
| Basics | Move, Shoot, Stun, Change weapon, Dash, Pause |
| Extraction | Fire the claw, Pull, Which claw |
| Duel | Lunge, Surge |
| Dive | Air & hull, Map |

Some tutorials are **locked** until the player owns the upgrade they need: Dash needs Dash, and the duel moves need
the Hook (only crabs and worms, the Hook's creatures, fight on the rope). A locked tutorial stays in the list in
faded pencil with a lock, like a locked upgrade card. Picking it shows the animation's first frame under a lock and
"Unlock HOOK". **Which claw** is always open, because it explains why the Harpoon bounces off a crab before the
player owns the Hook.

![A locked Duel tutorial: the list entry in faded pencil and the frozen first frame under a lock](tutorial-locked.webp)

Stat upgrades (Rapid fire, Long line, Thrusters...) get no tutorial: the upgrade page already says what they do.

---

## 3. The 13 animations

### Basics

| Tutorial | Caption | What the animation shows |
|---|---|---|
| Move | Move **W A S D** | The sub swims around and turns to face where it goes, while the keys light up. |
| Shoot | Aim **MOUSE**, Fire **LEFT CLICK** | The crosshair finds a fish and four shots land on it. |
| Stun | Fill the meter **STUNNED** | Each hit fills the stun meter a quarter. Full, it turns rust, the stars spin and the fish sinks, then the meter drains and the fish wakes up. |
| Change weapon | Stun weapons **Q**, Extract weapons **E** | The HUD's two weapon slots (see below). |
| Dash | Dash **SPACE** | A burst across the screen and back, leaving fading copies of the hull behind. |
| Pause | Pause **ESC** | The fish and the sub stop dead, the pause menu drops in, and everything carries on after the second ESC. |

![The Dash tutorial: the sub mid-burst with three fading copies behind it](tutorial-dash.webp)

**The Dash tutorial changed the real dash.** The fading copies were only drawn for the tutorial, but they looked
good enough that the real dash now leaves them too: 3 copies of the hull, tinted blue, fading out in under half a
second.

### Change weapon: the HUD's weapon slots

The first version of Change weapon showed a paper tag with the weapon's name on it. That told the player *which*
weapon they had, but not *how the two slots work*. So the animation now shows the HUD's own weapon slots, **Q above
E**, and goes through every rule:

1. **Q** again: the Gun card slides out to the left, then the Torpedo comes forward and the Gun tucks behind it.
   It's the same swap as in the dive.
2. **Q** again: back to the Gun.
3. **E**: the extraction slot lights up (rust badge, rust outline) **with the claw it used last**, and the Q slot
   fades.
4. **E** again: Harpoon swaps to Hook.
5. **Q**: back to the stun slot, still on the Gun.

| Swapping inside a slot | Switching slots |
|---|---|
| ![The Gun card pulled out to the left with the Torpedo card behind it](change-weapon-swap.webp) | ![The E slot active with a rust badge, the Q slot faded](change-weapon-slots.webp) |

### Extraction

| Tutorial | Caption | What the animation shows |
|---|---|---|
| Fire the claw | Aim **HOLD LEFT CLICK**, Fire **LET GO** | The aim gauge appears when the button goes down, the pointer settles on the glowing core, and the claw flies out and bites. |
| Pull | Drag it in **SWIM AWAY** | The sub swims away and drags the fish while the extraction bar fills, then the core tears out and the fish flees. |
| Which claw | Harpoon **FISH, CORAL**, Hook **CRAB, WORM** | The Harpoon grabs a fish's core, then bounces off a crab's. After E, the Hook holds the crab. |

**Which claw** also shows the HUD's extraction slot, on its own. The player sees that while a claw is out, its card
shows the turret without the claw and **"on the line"**, and that E swaps Harpoon and Hook.

![Which claw: the Hook on the crab's core, and the E slot showing the Hook "on the line"](which-claw.webp)

### Duel

Both duel tutorials use the Hook on a crab, with the chain moving between them: it sags when the rope is slack and
pulls straight when it's tight.

| Tutorial | Caption | What the animation shows |
|---|---|---|
| Lunge | Glows purple **GET OUT OF ITS LINE** | The crab stops, swells and glows purple while it aims. Then it rams in a straight line through where the sub was. The sub swims up out of its line and the crab shoots past underneath. Dazed, it lies tilted and grey while the sub drags it in easily and the bar jumps. |
| Surge | It sparkles **SPACE** | Two surges. The first time, SPACE comes just after the sparkle: the sub dashes and the crab is yanked in. The second time, SPACE comes too early: the dash pulls nothing, the sparkle plays, and the surge drags the sub back and the bar drops. |

The Surge timing comes from the crab's real numbers: the sparkle plays 0.15 s after the red glow starts, a dash
counts from 0.3 s to 0.8 s, and the surge hits at 0.8 s.

| Lunge | Surge |
|---|---|
| ![The purple crab charging under the sub, which has swum out of its line](lunge.webp) | ![The red crab with its sparkle, the sub dashing away with fading copies behind it](surge.webp) |

### Dive

| Tutorial | Caption | What the animation shows |
|---|---|---|
| Air & hull | Air at 0 **DIVE OVER**, Hull at 0 **DIVE OVER** | Two short scenes with the HUD's oxygen and hull tags. The air drains to 0% and the card says **OUT OF OXYGEN**. Then a fish rams the sub three times until the hull reads 0% and the card says **HULL DESTROYED**. Both cards still show the salvage. |
| Map | Map **M** | The sub swims through a cave and opens the map: only the stretch it has swum is drawn, with the rust dot where it is. It swims further and opens the map again, and more is drawn. The side passages it never entered stay blank. |

| Air & hull | Map |
|---|---|
| ![The results card "HULL DESTROYED" over the dimmed scene, with the hull tag at 0%](air-and-hull.webp) | ![The taped map: the explored tunnel drawn, the rest blank paper](map.webp) |

---

## 4. One rule for later

Some animations redraw parts of the HUD with sprites: the weapon slots (Change weapon, Which claw), the hull and
oxygen tags (Air & hull) and the extraction bar (Pull, Lunge, Surge). **If the HUD's look changes, those
tutorials need the same change.** This is written as a change checklist in `ARCHITECTURE.md`.

---

## 5. What's in Unity

| File | What changed |
|---|---|
| `Data/Tutorials/Tutorials.asset` | The 13 tutorials: groups, captions, the upgrade each one needs, and its animation. |
| `Prefabs/Tutorials/` | One prefab, animation clip and controller per tutorial, plus the shared `Keycap` prefab. |
| `PauseMenu.cs`, `Pause.uxml`, `Popup.uss` | The tutorial page: the list, the locked look, the picture box and the caption. |
| `TutorialStage.cs` | On each animation's root: the frame size and water colour, and it plays the animation while the game is paused. |
| `Art/UI` | The mouse, the cave and the two map drawings for the Map tutorial, and the round key badge. |
| `Submarine.Visuals.cs`, `Sub.prefab` | The real dash's fading copies (**Dash (Space)** header on the Sub: count, spacing, fade time, colour). |

**To add a tutorial:** make a prefab in `Prefabs/Tutorials` with a **Tutorial Stage** on its root, animate it in
the Animation window, and drag it into the tutorial's **Stage** field in `Tutorials.asset`. A tutorial with no
animation yet shows "Animation coming soon".
