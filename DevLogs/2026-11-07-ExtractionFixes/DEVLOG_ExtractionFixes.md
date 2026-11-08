# Dev Log: Extraction fixes: the tug bar, the sub on the rope, the slot keys and the aim

*Waldron Wang · November 7, 2026*

Four fixes today: a tug bar that doesn't punish the right move, a sub that looks like it's pulling, plus two
smaller changes to how you pick a weapon and how the claw aim starts.

## A tug bar that doesn't punish the right move

In playtests of the extraction duel, players held a perfect pull and still watched the tug bar go down. During a
creature's small tugs it felt like pulling a rock: nothing they did made a difference, and the bar kept swinging
back and forth with the creature. The back and forth looks good on the rope, but on the bar it reads as "you're
doing something wrong", and the player isn't.

The cause is in how the duel is built. The creature's speed along the rope is set directly by its rules (the
player's pull plus an offset, and a phase can change that offset), and the rope never pushes back on it. A hard
tug simply makes that speed negative, so the creature moves away whatever the player does. With the default
numbers, a full pull brings the creature in at +0.1 units per second, and a hard tug turns that into −0.9. The
bar followed the core's real movement one to one, so every hard tug cost bar, even during perfect play. The
movement itself was fine. The problem was that the bar copied all of it.

We looked at a few ways out. Making the bar grow by fixed rates instead of movement, or letting each phase scale
how fast the bar grows, would both work, but they pull the bar away from what the player sees and spread bar
rules into every phase. Simply counting movement away as "less" doesn't work either: the tug that comes back in
would then count in full, and the back and forth would earn free progress.

What we built keeps the bar on real movement but only counts new ground. While the player pulls, a core that
slips back costs nothing, and the duel remembers how far it slipped. When the core comes back in, it first makes
up that distance, and only what's beyond it moves the bar. A hard tug out and a soft tug back now leave the bar
where steady pulling would have put it, so small tugs neither punish the player nor pay them. Mistakes still cost:
letting go of the keys loses bar as before, and so does a missed surge. The duel already hears about a missed
surge through the `SurgeHit` moment, so it counts that slip in full until the creature eases off, and the phases
didn't need to change. Walls still count, because the bar still reads where the core really is.

With the bar no longer swinging, we added the pressure back as a clock. A creature's Tug Profile can now give a
Time Limit, and when it runs out the creature breaks free, the same as an empty bar. The HUD shows the seconds
next to the extraction meter and blinks red in the last three. The bar now says how well the player is doing,
and the clock makes sure a passive or sloppy duel still ends. Crab and Worm have no limit yet: the plan is to time
a perfect duel for each and give about one and a half times that.

## A sub that looks like it's pulling

During a duel the sub kept turning around. A player pulling away from the creature would get yanked back by a
surge, and the hull flipped to face the creature, as if the sub had given up and swum toward it. It also never
showed any effort: holding a tight rope looked exactly like cruising.

The flip comes from the normal facing rule. The hull faces the way the sub is actually moving, which is right
for free swimming, so that a reversing sub only turns once it really moves the other way. On the rope the
sub's movement is mostly the rope's doing, not the player's, so following it shows the yank instead of what the
player is trying to do.

So on the rope the sub now faces what the player intends. While the keys point away from the creature, the hull
faces away from it, whatever the rope does to the sub. Once the player lets go of the keys it follows its
movement again, so a sub that's being dragged in turns toward the creature, which is honest about what's
happening. For the effort, the hull and the weapon on the turret shake together while the player pulls, harder
the more the rope pulls back, and not at all on a slack rope. Only the pictures move, never the sub's body or the
turret itself, so aiming, firing and the fight stay exactly the same. The size of the shake is **Pull Shake** on
the Sub.

## Q and E pick the slot

Picking a weapon used to take four keys: **1** and **2** chose the slot, then **Q** and **E** chose the first or
second weapon in it. Getting to the claw meant two presses on two different keys. Now each slot has one key:
**Q** is the stun slot and **E** is the extraction slot.

The first press switches to that slot, with the weapon it used last. Pressing the same key again switches to the
slot's other weapon. So getting to the claw is a single press of E, and switching claws is a second press. The HUD
titles now read "Q  STUN" and "E  EXTRACTION". Keys 1 and 2 are gone.

The old rules still hold: you can't change the claw while aiming or while it's out, and pressing Q while aiming
drops the aim without firing. Because a key simply steps to the next weapon, a slot can hold more than two
weapons later without new keys.

## The aim shows at once, the shot still waits

Holding left click used to do nothing for half a second before the zoom and the bracket appeared. That delay was
there so a stray click never fires the claw, but it made aiming feel slow to react. We split it into two times on
the Sub:

| Setting | Default | What it does |
|---|---|---|
| **Aim Show Time** | 0.05 s | How long left click is held before the camera starts zooming in and the bracket appears. |
| **Fire Hold Time** | 0.25 s | How long left click must be held before letting go fires. Letting go sooner only ends the aim. |

The aim now responds almost the moment you press, and a quick click still can't fire the claw. The zoom starts at
0.05 s, but it takes as long as the zoom-in blend in **AimBlends** (1 s), so that blend may need to be shorter for
the zoom to feel quick too.
