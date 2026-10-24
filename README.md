# Depths

A 2D side-scrolling sub shooter with roguelike dives: stun the creatures of an alien trench,
latch onto their weak points and extract salvage to upgrade your sub.

## Getting started

1. Install **Unity 6000.6.6f1** (Unity Hub) and **[Git LFS](https://git-lfs.com)**.
   Art and audio are stored with Git LFS; without it you get placeholder text files instead of images.
2. Clone into a **short path**, e.g. `C:\Dev\depths-unity`.
   Long Windows paths (over ~260 characters) make Unity's package cache lose files.
3. In Unity Hub: **Add > Add project from disk**, pick the cloned folder. The first open takes a few
   minutes while Unity rebuilds the `Library` folder.
4. Open `Assets/_Depth/Scenes/SampleScene` and press Play.

## Controls

| Input | Action |
|---|---|
| WASD | Move |
| Mouse | Aim |
| Left click | Fire the selected weapon |
| 1 / 2 | Select weapon slot |

## Where things are

- `Assets/_Depth/`: all game content (Art, Prefabs, Scripts, Data, UI, Settings).
- `ARCHITECTURE.md`: what every script does and why each design decision was made. Read this first.
