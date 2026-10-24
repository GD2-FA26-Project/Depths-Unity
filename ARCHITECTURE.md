# Depths – Architecture

Status: **proposed, waiting for team review.** ✅ = built, 🔨 = partly built, everything else is planned.

## 1. Guiding principles

1. **Right-sized classes, chosen to keep cognitive load low.** A class is one concept a developer
   can name and hold in their head, with a small public API that hides its details.
   - Too small: to understand one object you have to open several files and follow the wiring
     between them.
   - Too big: a class contains parts that never interact with each other.
2. **One main script per kind of object, by default.** Each prefab type gets one main script
   (the Sub → `Submarine`, an enemy → `Enemy`, a room → `Room`), and that object's behaviors live inside it.
   A separate class is justified by a new *kind of object*, a new *system*, a new *kind of data*,
   or a part that clearly changes for different reasons than the rest.
3. **Minimal Inspector wiring.** Inspector references are only allowed **inside a prefab**
   (set once when building the prefab) or **to assets** (the `InputReader`, data assets).
   Never wire objects together across a scene.
4. **Clear state ownership.**
   - `Profile` = saved progress (survives quitting the game).
   - `RunState` = the current dive (thrown away when the dive ends).
   - Gameplay objects own only their own moment-to-moment state (velocity, cooldowns, AI state).
5. **Data lives in ScriptableObject assets**, not in code: weapon stats, enemy stats, upgrades, zones.
6. **Simple communication.** In order of preference:
   1. Call a method on a system: `Game.Flow.EndDive()`.
   2. Physics contacts + the shared `IHittable` interface (weapons never need to know what they hit).
   3. Direct calls to an owner given at spawn time (an enemy reports to the room that spawned it).
   4. UI **polls** the values it shows every frame (`Game.Run.Hull`). No events until we actually need them.

## 2. The map: every script in the game

About 20 scripts for the whole game.

```
Scripts/
├── Core/                     GAME SYSTEMS: one of each, live for the whole game
│   ├── Input/InputReader.cs  ✅ [asset] keyboard/mouse → game intentions; dragged into prefabs that need input
│   ├── Game.cs               (maybe not needed: shared state now lives in assets like InputReader/RunState; decide in M5)
│   ├── GameFlow.cs           Base ↔ Dive scene changes, pause, starting and ending dives, input on/off
│   └── GameDatabase.cs       [data] lists every data asset; the one asset loaded from Resources/
│
├── Progression/              WHAT THE PLAYER HAS
│   ├── Profile.cs            saved progress: banked salvage, unlocked upgrades, loadout, enemy notes; save/load JSON
│   ├── RunState.cs           ✅ [asset] this dive: hull, oxygen, salvage, depth, weapons, extraction progress
│   └── UpgradeData.cs        [data] one upgrade: cost, requirement, effect
│
├── Player/
│   └── Submarine.cs          🔨 THE SUB: movement ✅, facing ✅, aiming ✅, weapon slots + firing ✅,
│                             taking damage ✅, oxygen drain, picking things up, entering doors
│
├── Combat/
│   ├── Hit.cs                ✅ IHittable interface + HitInfo (damage, stun, push): the shared contract
│   ├── Projectile.cs         ✅ anything fired that flies: torpedo, gun (net, mine, pulse later)
│   ├── Claw.cs               ✅ the extraction tool: fly, latch onto a stunned Core, tug of war, reel back
│   └── WeaponData.cs         ✅ [data] one weapon: turret sprite, projectile prefab, cooldown, speed, stun, push
│
├── Enemies/
│   ├── Enemy.cs              🔨 base enemy: AI (Idle/Chase/Stunned) ✅, stun meter ✅, contact damage ✅, extraction + fleeing ✅
│   ├── EnemyData.cs          ✅ [data] one species: speed, senses, stun threshold/duration (salvage dropped in M3)
│   └── Worm.cs               ✅ subclass: random maneuvers, train-like body (segments follow the head's exact path)
│                             (more subclasses ONLY when a species moves in a truly different way)
│
├── World/
│   ├── DiveDirector.cs       the Dive scene's boss: builds the zone's rooms, places the sub, room transitions, camera bounds
│   ├── Room.cs               one room: bounds, doors, spawn points, spawns enemies, locks doors until cleared
│   ├── Pickup.cs             things the sub collects: oxygen, repair (salvage comes back on the claw)
│   └── ZoneData.cs           [data] one zone: room pool, enemies, salvage types, boss, depth range
│
└── UI/
    ├── Hud.cs                ✅ the whole dive HUD (UI Toolkit: _Depth/UI/Hud.uxml + Hud.uss)
    ├── BaseScreen.cs         the base hub: upgrade tree, loadout, enemy notes, "Start Dive"
    └── PauseMenu.cs          pause / resume / quit dive
```

Data assets (the files made from the `[data]` classes) live in `Assets/_Depth/Data/`.

## 3. How the pieces talk

```
  InputReader      ┌─────────────── Game (static) ───────────────┐
   (asset)         │   Flow    Run (RunState)    Profile    Data  │
      ▲            └────▲────────▲─────────────────▲─────────▲────┘
      │                 │        │                 │         │
  reads input           │        │                 │         │
      │                 │        │                 │         │
   Submarine ──────── EndDive()  writes Hull,     reads      reads
       │  fires                  │       Oxygen, Salvage    upgrades   WeaponData
       ▼                         │
   Projectile / Claw ── IHittable.Hit() ──► Enemy ──(died)──► Room ──(cleared)──► DiveDirector
                                                 │
                                                 └─ drops ─► Pickup ──(touched by Submarine)──► Run.AddSalvage
   Hud ──────────── polls Game.Run every frame
   BaseScreen ───── polls Game.Profile, calls Profile.BuyUpgrade(), Flow.StartDive()
```

Rules:
- **Input always goes through the `InputReader` asset.** Nothing else touches the Input System.
- **Anyone may use `Game.*` systems.** Systems never reach into gameplay objects,
  with one deliberate exception: `Game.Run.Sub` (the live sub) so enemies know whom to chase.
- **Gameplay objects never search the scene** (`FindObjectOfType`, `GameObject.Find`).
  They get what they need from `Game`, from physics contacts, or from whoever spawned them.
- **The Submarine is the only player-side Rigidbody**, so it receives all trigger contacts
  (pickups, doors) and handles them itself. Pickups and doors need no logic of their own beyond `Pickup`.
- **Weak points need no script.** A weak point is a child collider on the `Core` layer;
  the Claw finds its owner with `GetComponentInParent<Enemy>()`.

## 4. Game lifecycle

```
Press Play (any scene)
  └─ Game.Boot() runs automatically before the scene loads
       ├─ loads GameDatabase from Resources/
       ├─ creates GameFlow, Profile (loads save file)
       └─ resets everything left over from the previous Play session (domain reload is off)
  (until GameFlow exists, the Submarine switches gameplay input on while it exists)

Base scene ──Flow.StartDive()──► creates RunState from Profile ──► loads Dive scene
Dive scene: DiveDirector builds rooms, spawns Submarine, Hud shows Game.Run
Sub dies or surfaces ──Flow.EndDive()──► salvage → Profile, save ──► RunState discarded ──► Base scene
```

Because `Game` boots itself, you can press Play in **any** scene (a test scene, the Dive scene)
and everything works. No Boot scene is needed.

## 5. Size and organization of large classes

- A class may grow to a few hundred lines. Inside, it is split into clearly commented sections
  (e.g. `// ---------- Movement ----------`) with private helper methods per section.
- If a class passes roughly 600 lines, split it into **partial class files**
  (`Submarine.Movement.cs`, `Submarine.Weapons.cs`). It stays one class and one component.
- A class becomes two only when it would otherwise own two *different kinds of objects*
  (that is why `Projectile` and `Claw` are separate from `Submarine`: they fly around on their own).

## 6. Conventions

- Namespaces follow the script folder: `Depths.Core`, `Depths.Player`, `Depths.Combat`, `Depths.Enemies`, …
- Public methods get `///` comments: what they return, where to call them, a one-line example.
- Gameplay objects keep physics and logic on the root object and the art on a child named `Visuals`.
- Statics in `Game` are reset in `Game.Boot()`, because domain reload is disabled.

## 7. Build order (milestones → scripts)

| Milestone | Scripts created or extended |
|---|---|
| **M1 The sub** | `InputReader` ✅, `Submarine` (movement, facing, aiming), camera (Cinemachine, no script) |
| **M2 Stun combat** | `Hit`, `Projectile`, `WeaponData`, `Enemy`, `EnemyData`; `Submarine` gets weapons + damage |
| **M3 Extraction** | `Claw` ✅; `Enemy` gets weak-point extraction + fleeing ✅ (`Pickup` moved to later) |
| **M4 HUD** | `RunState` ✅, `Hud` ✅; `Submarine` writes hull/oxygen/salvage into `RunState` ✅ |
| **M5 Game flow** | `Game`, `GameFlow`, `Profile` (save/load), `PauseMenu`; Base and Dive scenes |
| **M6 Data & upgrades** | `GameDatabase`, `UpgradeData`, `BaseScreen` |
| **M7 Rooms & zones** | `DiveDirector`, `Room`, `ZoneData` |

## 8. Design decisions

### Movement steers velocity toward a target ✅
`Submarine` sets `Rigidbody2D.linearVelocity`, moving each axis a limited step per physics tick toward
`input × maxSpeed` (`Mathf.MoveTowards`). Horizontal (propeller) and vertical (ballast) each have their
own `maxSpeed`, `acceleration`, `deceleration`, so the sub can cruise sideways but rise and sink
more slowly and heavily. The WASD composite is in **Digital** mode (W + D = (1, 1)) so each axis
reaches its own top speed independently. Chosen over `AddForce` + drag because there top speed and
drift distance depend on each other and are hard to tune. Knockback still works: it gets eased
back toward the target.

### Camera: Cinemachine, no script ✅
- A `CinemachineCamera` with a **Position Composer** follows the Sub; the Main Camera only has a
  `CinemachineBrain`. The view size is set on the Cinemachine camera's **Lens** (Orthographic Size 9),
  not on the Main Camera, because Cinemachine overrides it.
- Damping gives a slight delay; **Lookahead** shifts the view toward where the sub is heading.
- Later: `CinemachineConfiner2D` keeps the camera inside the current room (M7, set by `DiveDirector`).

### Hull faces movement, one turret aims (team decision, may change) ✅
- The hull faces the direction the sub is actually moving sideways (velocity, not input): when
  reversing, it turns once the sub has slowed and starts moving the other way. A small speed
  threshold (`facingSpeedThreshold`) prevents flickering near standstill. Knockback can flip the
  hull, which is accepted. Only the hull sprite flips; collider and turret are untouched.
- One turret shows the active weapon; the weapon art is not mirrored when aiming left.
  Two weapons equipped for now; more weapon types exist.
- Weapon sprites point down with the mount at the canvas center: turret at hull center, art angle -90°.

### Weapon slots (team decision, may change) ✅
- The sub has weapon slots (2 for now). Keys **1/2** select the active slot, **left click** fires it,
  and the turret shows the selected weapon's sprite. Right click is reserved, unused for now.
- Each weapon is a `WeaponData` asset; `Submarine` holds an array of them (`weaponSlots`).
  The extraction tool (harpoon/claw, M3) will also be a slot weapon.
- One shared cooldown across slots, so switching weapons can't be used to fire faster.

### Weapons stun, they never kill (team decision) 
- Enemies have a **stun meter**. Each hit fills it by `WeaponData.stun`; when full, the enemy is
  stunned for a while. Tougher enemies need more hits. Weapons deal no damage to enemies.
- `HitInfo` carries `Damage` (used when enemies hit the sub), `Stun` (used by the sub's weapons)
  and `Push` (knockback). Every hittable object implements `IHittable.Hit(HitInfo)` and decides
  what the hit means for itself.

### Run state and HUD (M4) ✅
- `RunState` is a ScriptableObject asset (same pattern as `InputReader`): one shared asset holding the
  current dive's hull, oxygen, salvage, depth, equipped weapons, selected slot and extraction progress.
  Its values are not serialized (they exist only while playing); `StartRun()` resets them at the start
  of every dive (TEMPORARY: called by `Submarine.Awake`; later by game flow).
- The `Submarine` writes into `RunState`; the `Hud` only reads it, every frame (polling). Neither knows
  the other exists.
- Oxygen (team decision): drains 1 per second from `maxOxygen` (seconds of air). At 0 the dive is
  over (TEMPORARY: same as destruction until M5). Depth is display only: meters below y = 0.
- UI uses **UI Toolkit** (team decision): layout in UXML, looks in USS, values set from C#.
  `Hud` finds elements by the names in `Hud.uxml`, kept as constants at the top of `Hud.cs`.
  This is the one accepted place for name lookups (UI Toolkit works that way).

### Extraction: stunned core → tug of war → creature flees (team design) ✅
- The harpoon/claw is a slot weapon (`WeaponData.kind = Claw`). Only one claw can be out at a time.
- The flying claw passes **through** enemy bodies and reacts only to a **Core** (weak point: a child
  collider on the `Core` layer, no script). Stunned enemy's core = latch. Awake enemy's core, a wall,
  or `clawRange` reached = miss, reel back empty.
- While latched, `Claw` runs the tug of war: the creature pulls the sub toward itself
  (`tugStrength`, kept below the sub's slowest acceleration so the player can win). When the player
  pulls away and stretches the line, the line pulls on both ends: the sub is held back and the limp
  (stunned) creature is dragged toward the sub. The winch shortens the line if they come closer.
  Steering away from the creature fills the extraction meter over `extractTime` seconds; easing off
  drains it at half speed.
- Latching extends the stun to at least `extractTime` + 1.5 s. If the enemy still wakes up first
  (the player dawdled), it breaks free (fail). Stunned enemies drift with a low fixed drag so pushes
  and the line can move them.
- On success `Enemy.Extract()` returns `EnemyData.salvageAmount`; the enemy flees for
  `fleeDuration` seconds (no attacks, no stun) and is destroyed. The claw reels the salvage back
  and calls `Submarine.AddSalvage()` on arrival.
- Salvage is a single number in `RunState` (salvage types per zone come later); the HUD shows
  the extraction meter while latched.

### Enemy species extend `Enemy` by overriding movement only
- `Enemy` holds everything shared: AI states, stun meter, attacking, colors. Species override
  `IdleMovement`, `ChaseMovement`, `RecoilAfterAttack` (and may extend `Awake`/`FixedUpdate`).
- `Enemy` finds its moving body with `GetComponentInChildren<Rigidbody2D>()` (itself for the crab,
  the first child for the worm) and colors all child SpriteRenderers, so multi-part enemies work.
- **Worm** (team design): it does not chase. Once it notices the sub it runs random maneuvers with
  instant turns: Straight, SnapTurn, Loop, Encircle (circles around the sub), CutOff (crosses the
  sub's predicted path), Leave (may go off-screen). If it is beyond `returnDistance` when picking,
  it always picks CutOff, so it keeps coming back.
- Worm body: the root has no Rigidbody. The head (first child) is Dynamic; the other parts are
  Kinematic and are placed along the recorded path of the head (`trail`), `segmentSpacing` apart,
  like train cars. Any part's collider routes hits to the `Worm` through `GetComponentInParent`.
  Parts only rotate to face along the path; they are never flipped (team decision).
- Worm drawing order is set in code: the head keeps its Order in Layer, each following part is one
  lower. A Sorting Group on the root keeps all parts together relative to other objects.

### Hull and destruction (temporary parts marked)
- `Submarine` implements `IHittable`: `Hit()` subtracts `Damage` from the hull, adds `Push` to the
  velocity, then the sub is invulnerable for `invulnerableTime` (the hull blinks).
- Contact damage is detected by the **Submarine** (`OnCollisionEnter2D` + `OnCollisionStay2D`), which calls
  `enemy.TryAttack(sub, contactPoint)`. The enemy decides: not while stunned, once per `attackCooldown`,
  pushes the sub away from the contact point, then `RecoilAfterAttack` (crab bounces back, worm doesn't).
  Why the sub and not the enemy: Unity sends collision messages to the object owning the Rigidbody2D,
  which for multi-part enemies is a part, not the enemy's main script. The sub always receives them.
- The hull value lives in `RunState` and is shown by the `Hud`.
- TEMPORARY until M5: destruction (hull 0 or oxygen 0) restarts the scene (replaced by `GameFlow.EndDive`).

### Enemies find the sub through `Submarine.Current` (temporary)
- The Submarine sets the static `Submarine.Current` in `OnEnable` and clears it in `OnDisable`
  (which also runs when Play mode exits, so it never points to an old sub with domain reload off).
- Enemies read it to know whom to chase. Replaced by `Game.Run.Sub` once the Game systems exist (M4/M5).
- `Enemy` finds its own SpriteRenderer with `GetComponentInChildren` (art on the `Visuals` child),
  so an enemy prefab only needs its `EnemyData` assigned.

### Input
- `DepthsControls.inputactions` defines only Depths' actions (map `Sub`: Move, Aim, PrimaryFire,
  SecondaryFire); Unity generates the type-safe `DepthsControls` class. ✅
- `InputReader` (a ScriptableObject asset in `_Depth/Settings`) is the only class that touches the
  Input System. Scripts that need input get it through an Inspector field, set once in their prefab. ✅
- Methods mirror the old `Input` class: `GetMove()`, `GetAimScreenPosition()`,
  `PrimaryFirePressedThisFrame()`, `SecondaryFirePressedThisFrame()`. ✅
- Input is switched on and off explicitly with `EnableGameplayInput()` / `DisableGameplayInput()`. ✅
  The asset does not enable itself: the Input System disables all actions when Play mode exits, and
  with domain reload disabled the asset's `OnEnable` never runs again. Until `GameFlow` exists (M5),
  the `Submarine` enables input while it exists; then `GameFlow` takes over (pause, menus, death).

### Open questions (decide when we reach them)
- How upgrades change stats: flat bonuses read by `Submarine` at spawn, or a modifier system (M6).
- Rooms as prefabs inside one Dive scene (current plan) vs. separate scenes (M7).
