# Dev Log: The charge phase

*Waldron Wang · November 8, 2026*

The extraction duel has a second kind of move: the charge. This log covers the move itself, a bigger reward for
dodging it, and how the Worm swims it.

## The charge

So far every creature move was answered the same way: pull, and dodge a surge. The charge asks for something else.
The creature stops pulling and glows purple while it aims at the sub, then its aim locks and it rams in a straight
line past that point. The answer is to get out of its line. Swimming is enough, and a dodge makes it easy.

- **Hit:** the sub is shoved and the tug bar loses 15% (Hit Cost).
- **Miss:** the creature is dazed. It barely fights while the player drags it in, and its daze only counts down
  while the rope is tight.

Purple instead of the surge's red tells the player which answer to give. A hit counts only when the creature's
colliders really touch the sub's. Our first version checked a distance and missed hits that clearly landed on
screen.

## A bigger reward for a miss

Dragging a dazed creature in wasn't worth much, because a slack rope drags nothing in. So the creature can come
in only as fast as the sub swims away. A new setting, **Dazed Reward**, adds a share of the bar on top (15% by
default, the same as a hit costs). It fills over the daze while the rope is tight, so a longer daze doesn't earn
more.

## The Worm swims its charge

The Crab charges as it is. The Worm has to turn around first, because its head points away from the sub on the
rope. Spinning the whole worm around the part the claw holds looked wrong, so it now swims a path like a snake:
a short curve from its head that runs smoothly into a straight line at the sub, with the body following the
head's trail. It keeps moving the whole time, so the turn flows into the charge with no pause.

We also fixed the head drifting away from the body at charge speed. The body was placed behind where the head
was before each physics step, not where it ended up. The curve's size and speeds are first guesses, to be tuned
in play.
