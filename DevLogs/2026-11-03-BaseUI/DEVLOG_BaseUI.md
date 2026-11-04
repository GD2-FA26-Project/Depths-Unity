# Dev Log: The Base Screen, or how a flat menu found its focus

*Waldron Wang · November 3, 2026*

This week the base screen got a real layout. The shore menu now has one big button you can't miss, and the
loadout shows your weapons as pictures instead of dropdowns. It's built in Unity with placeholder looks, ready
for real art.

## Why we need it

The old base screen was a plain column of buttons and dropdowns on the right. Everything had the same size and
weight, so nothing told you where to look, and the loadout took up a lot of space for very little information.

We don't have UI art yet, so we didn't try to make it pretty. We sketched layouts as quick HTML wireframes:
placeholder font, simple button shapes, hover effects, and nothing that's hard to replace later.

---

## 1. The iterations

### Shore

| Round | What we tried | What we learned |
|---|---|---|
| 0 | A few fully styled directions | Too much, too early. Back to plain wireframes. |
| 1 | Several wireframe layouts | We picked the right column, but it was flat with no focus, and it didn't need a logo. |
| 2 | Different sizes and positions for the buttons | **D** won: one big **Go Diving** (380 × 100) bottom right, with a raised bottom edge. |
| 3 | Other buttons around a fixed Go Diving | **D1** won: Upgrades and Creature Log as two narrower buttons stacked right above it. |

![D1: the salvage counter top right, Upgrades and Creature Log stacked above a big yellow Go Diving button bottom right](shore-d1.png)
*D1, the shore layout we kept. The dashed boxes stand in for the scene the camera shows.*

### Loadout

| Round | What we tried | What we learned |
|---|---|---|
| 1 | Slot grid, slots on the sub, bottom bar, list + card | They all read as lists. The Q / E key labels weren't needed, and "slots on the sub" implied several turrets when the sub has one. |
| 2 | Turret cylinder, magazine, tabs, sockets + pool | Fewer lists, but still more than the screen needs. |
| 3 | Two picture blocks (**P1**) | The keeper: two blocks above Go Diving, **Stun** and **Extraction**, each showing its two weapons as an upright picture and a name. Nothing else. Clicking a weapon opens a pop-up picker (**P2**). |

![Round 1: four loadout layouts, each built from rows with key labels and stats](loadout-round1.png)
*Round 1. Four different layouts, but every one of them is a list.*

![Round 2: a turret cylinder, a magazine, tabs with big cards, and sockets with a weapon pool](loadout-round2.png)
*Round 2. No more lists, but still more than the screen needs.*

![P1: two blocks above Go Diving, Stun and Extraction, each showing two upright weapon pictures with names](loadout-p1.png)
*P1, the loadout we kept: just the pictures and the names.*

![The picker pop-up open over the loadout, offering Harpoon (equipped) and Hook](loadout-picker.png)
*Clicking a weapon opens the picker, which only offers weapons that fit that slot.*

Last pass (done in the Unity build): every stack lines up with Go Diving's right edge, with the same gap above
it, and Go Diving keeps its name and place on both views, so it doesn't jump when the camera moves to the sub.

---

## 2. What's in Unity

| File | What changed |
|---|---|
| `Base.uxml` | D1 on the shore view, P1 on the loadout view, and the weapon picker. Only the buttons and panels: the scene behind them is our own background, seen through the base cameras. |
| `Base.uss` | The wireframe look, sized for our 1920 × 1080 reference resolution. Hover and press effects on every button. |
| `BaseScreen.cs` | Each weapon button shows that weapon's **Turret Sprite** and name. The picker lists only the weapons that fit the clicked slot. A pick goes on the sub right away. The dropdowns are gone. |

No Inspector changes are needed. When real art arrives, most elements in `Base.uss` can simply take a
`background-image`.

---
