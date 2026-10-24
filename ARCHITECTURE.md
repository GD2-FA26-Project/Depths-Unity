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
   1. Call a method on a system: `GameFlow.Current.EndDive()`.
   2. Physics contacts + the shared `IHittable` interface (weapons never need to know what they hit).
   3. Direct calls to an owner given at spawn time (an enemy reports to the room that spawned it).
   4. UI **polls** the values it shows every frame (`run.Hull`). No events until we actually need them
      (exception: UI Toolkit buttons, `button.clicked += Method`, since a click can't be polled).

## 2. The map: every script in the game

About 20 scripts for the whole game.

```
Scripts/
├── Core/                     GAME SYSTEMS: one of each, live for the whole game
│   ├── Input/InputReader.cs  ✅ [asset] keyboard/mouse → game intentions; dragged into prefabs that need input
│   ├── (Game.cs)             NOT NEEDED (decided M5): shared state lives in assets; GameFlow boots itself
│   ├── GameFlow.cs           🔨 the game's phase (at base ✅, diving ✅, dive over ✅), end-of-dive fade + reload ✅,
│                             pause (later)
│   └── GameDatabase.cs       [data] lists every data asset; the one asset loaded from Resources/
│
├── Progression/              WHAT THE PLAYER HAS
│   ├── Profile.cs            saved progress: banked salvage, unlocked upgrades, loadout, enemy notes; save/load JSON
│   ├── RunState.cs           ✅ [asset] this dive: hull, oxygen, salvage, depth, weapons, extraction progress
│   └── UpgradeData.cs        [data] one upgrade: cost, requirement, effect
│
├── Player/
│   └── Submarine.cs          🔨 THE SUB: movement ✅, facing ✅, aiming ✅, weapon slots + firing ✅,
│                             taking damage ✅, oxygen drain, picking things up, entering doors,
│                             controls off + autopilot ✅ (sits at the base, drives itself into the sea at launch)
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
│   ├── DiveDirector.cs       the dive's boss: builds the zone's rooms below the base, room transitions, camera bounds
│   ├── Room.cs               one room: bounds, doors, spawn points, spawns enemies, locks doors until cleared
│   ├── Pickup.cs             things the sub collects: oxygen, repair (salvage comes back on the claw)
│   └── ZoneData.cs           [data] one zone: room pool, enemies, salvage types, boss, depth range
│
└── UI/
    ├── Hud.cs                ✅ the whole dive HUD (UI Toolkit: _Depth/UI/Hud.uxml + Hud.uss)
    ├── BaseScreen.cs         🔨 the base hub: menu ✅, camera views ✅, loadout ✅, "Start Diving" launch ✅ (M5);
    │                         upgrade tree, enemy notes (M6) (UI Toolkit: _Depth/UI/Base.uxml + Base.uss)
    └── PauseMenu.cs          pause / resume / quit dive
```

Data assets (the files made from the `[data]` classes) live in `Assets/_Depth/Data/`.

## 3. How the pieces talk

```
  SHARED (no scene wiring):  InputReader [asset]   RunState [asset]   Profile   Data   GameFlow.Current
      ▲                            ▲                   ▲              ▲       ▲          ▲
  reads input                writes Hull,          reads          reads   reads    EndDive()
      │                      Oxygen, Salvage       upgrades       WeaponData       │
   Submarine ────────────────────┴────────────────────────────────────────────────────┘
       │  fires
       ▼
   Projectile / Claw ── IHittable.Hit() ──► Enemy ──(died)──► Room ──(cleared)──► DiveDirector
                                                 │
                                                 └─ drops ─► Pickup ──(touched by Submarine)──► run.Salvage
   Hud ──────────── polls RunState and GameFlow (phase, fade) every frame
   BaseScreen ───── parks the sub, GameFlow.Current.EnterBase() / StartDive(); later Profile.BuyUpgrade()
```

Rules:
- **Input always goes through the `InputReader` asset.** Nothing else touches the Input System.
- **Shared state lives in assets** (`InputReader`, `RunState`, dragged in through an Inspector field) and
  the one system object, `GameFlow`, is reached through `GameFlow.Current`. There is no `Game` class.
  Systems never reach into gameplay objects, with one deliberate exception: `Submarine.Current`
  (the live sub) so enemies know whom to chase, and the base can park and launch it.
- **Gameplay objects never search the scene** (`FindObjectOfType`, `GameObject.Find`).
  They get what they need from assets, `GameFlow.Current`, physics contacts, or whoever spawned them.
- **The Submarine is the only player-side Rigidbody**, so it receives all trigger contacts
  (pickups, doors) and handles them itself. Pickups and doors need no logic of their own beyond `Pickup`.
- **Weak points need no script.** A weak point is a child collider on the `Core` layer;
  the Claw finds its owner with `GetComponentInParent<Enemy>()`.

## 4. Game lifecycle

```
Press Play (any scene)
  └─ GameFlow.Boot() runs automatically before the scene loads ✅
       ├─ creates the GameFlow object (DontDestroyOnLoad) and sets GameFlow.Current
       │  (this also replaces anything left over from the previous Play session: domain reload is off)
       └─ later: loads GameDatabase from Resources/, Profile (loads save file)
  The Submarine switches gameplay input on and off with its control mode.

Game scene (ONE scene: the base on the surface, the dive below it)
  AtBase      the Sub sits at the surface, controls off; BaseScreen menu + loadout;
     │        camera on ShoreView / LoadoutView
     │  "Start Diving" ──Flow.StartDive()──► creates RunState from the Profile's loadout
  Launching   autopilot drives the Sub right + down into the sea; camera blends to the follow camera (zooms out)
     │  autopilot done
  Diving      the player controls the Sub; DiveDirector's rooms below; Hud shows the RunState
     │  Sub dies or surfaces ──Flow.EndDive()──► salvage → Profile, save ──► fade out
  scene reloads (RunState discarded) ──► AtBase
```

Because `GameFlow` boots itself, you can press Play in **any** scene and everything works. No Boot scene
is needed. `SampleScene` stays as a dive-only test arena: with no base in it, the Sub is playable at once.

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
- Statics are reset at the start of every Play session, because domain reload is disabled
  (`GameFlow.Current` in `GameFlow.Boot()`; `Submarine.Current` in the sub's `OnEnable`/`OnDisable`).

## 7. Build order (milestones → scripts)

| Milestone | Scripts created or extended |
|---|---|
| **M1 The sub** | `InputReader` ✅, `Submarine` (movement, facing, aiming), camera (Cinemachine, no script) |
| **M2 Stun combat** | `Hit`, `Projectile`, `WeaponData`, `Enemy`, `EnemyData`; `Submarine` gets weapons + damage |
| **M3 Extraction** | `Claw` ✅; `Enemy` gets weak-point extraction + fleeing ✅ (`Pickup` moved to later) |
| **M4 HUD** | `RunState` ✅, `Hud` ✅; `Submarine` writes hull/oxygen/salvage into `RunState` ✅ |
| **M5 Game flow** | `GameFlow` ✅ (no `Game` class), `Profile` (save/load), `PauseMenu`; the Game scene (base on the surface + dive); `BaseScreen` (menu, camera views, loadout); `Submarine` gets controls off + autopilot |
| **M6 Data & upgrades** | `GameDatabase`, `UpgradeData`; `BaseScreen` gets the upgrade tree and enemy notes |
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
- ✅ Destruction (hull 0 or oxygen 0) calls `GameFlow.Current.EndDive()`: fade out, reload, back at the base.

### Enemies find the sub through `Submarine.Current` (temporary)
- The Submarine sets the static `Submarine.Current` in `OnEnable` and clears it in `OnDisable`
  (which also runs when Play mode exits, so it never points to an old sub with domain reload off).
- Enemies read it to know whom to chase; the `BaseScreen` reads it to park and launch the sub.
  Kept (decided M5): there is no `Game` class to move it to.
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
  with domain reload disabled the asset's `OnEnable` never runs again. The `Submarine` switches input
  on and off with its control mode (on only in Player mode; off when parked, on autopilot, destroyed).
  The pause menu (later) will park the sub or disable input through the same methods.

### Base and dive share one scene (team decision, M5)
- The base is the surface of the world (water surface at y = 0): land, shore, the big sub, and the
  player's real Sub prefab sitting at the surface. The dive happens below. Nothing loads between base
  and dive, so the player never leaves the place: the launch is one seamless move.
- Camera: three `CinemachineCamera`s. `ShoreView` and `LoadoutView` stand still (no target);
  `DiveCamera` follows the Sub. Switching view = raising one camera's **Priority**; the
  `CinemachineBrain` blends position and zoom (Default Blend: Ease In Out). Still no camera script.
- Launch: the `Submarine` gets an autopilot (a fake move input, right + down, for about 2 s) that runs
  through its normal movement code, so its speed carries straight over when the player takes control.
- ✅ The `Submarine` has three control modes (`SubControl`): **Player** (normal), **Parked** (at the base:
  no input, coasts to a stop, no aiming/firing, no oxygen used) and **Autopilot** (steers itself, then
  hands over to Player). Public: `Park()`, `StartAutopilot(steering, seconds)`, `GiveControlToPlayer()`,
  `GetControl()`. All steering goes through one private `GetSteering()`, so movement code doesn't care
  who steers. The sub starts in Player mode; at the base the `BaseScreen` parks it, so in test scenes
  (no base) the sub is playable at once. Gameplay input is on only in Player mode.
- ✅ `BaseScreen` (one object with the UIDocument; `ShoreView` and `LoadoutView` are its children, so
  its camera references stay inside one object). Shown base camera = Priority 10, hidden = 5, both above
  `DiveCamera` (0). **Start Diving** hides the UI, switches both base cameras off (Cinemachine blends to
  `DiveCamera`, the only one left) and calls `sub.StartAutopilot(...)`. Launch direction and time are
  `BaseScreen` Inspector fields. It finds the sub through `Submarine.Current`.
- Buttons use `button.clicked += Method` (the first event in the project): a button has no value that
  can be polled. The weapon dropdowns are polled every frame, like the HUD.
- The weapon dropdowns list `BaseScreen.weaponChoices` (assets; replaced by `GameDatabase` + unlocks in
  M6). A pick goes straight into the sub with `Submarine.SetWeapon(slot, weapon)` and shows on its turret.
  TEMPORARY until `Profile` exists: the loadout lives only in the sub, so it isn't remembered.
  Any weapon may go in any slot, duplicates allowed (team to decide whether the harpoon is required).
- Ending a dive fades out and reloads the scene. That resets everything and starts at the shore view.
- Chosen over two scenes (Base + Dive): hiding a scene load seamlessly needs the sub and camera matched
  across the load, additive loading with objects moved between scenes, or a fade (not seamless).
  Cost: base and dive live in one scene, which grows over time; fine for a 2D prototype.

### GameFlow: one self-made object, no `Game` class (M5) ✅
- `GameFlow` is a MonoBehaviour that creates itself when Play starts (`[RuntimeInitializeOnLoadMethod]`,
  `DontDestroyOnLoad`) and is reached through `GameFlow.Current`, the same pattern as `Submarine.Current`.
  No scene setup, works in every scene. A static `Game` class was dropped: shared state already lives in
  assets (`InputReader`, `RunState`), and `GameFlow` is the only system object.
- Phases (`GamePhase`): **AtBase** (set by `BaseScreen` when it opens), **Diving** (set at the launch;
  also the default, so test scenes without a base just play), **DiveOver** (set by `EndDive()`).
- `EndDive()`: wait 1 s, fade to black over 1 s, reload the scene, fade back in over 1 s. `GameFlow`
  survives the reload, so it can run the fade across it. It only computes the fade amount; the `Hud`
  draws it (a black full-screen element in `Hud.uxml`, after everything else).
- The `Hud` hides its contents while AtBase. The HUD's UIDocument has a higher Sort Order than the
  base's, so the fade also covers the base menu.

### Open questions (decide when we reach them)
- How upgrades change stats: flat bonuses read by `Submarine` at spawn, or a modifier system (M6).
- Rooms as prefabs inside one Dive scene (current plan) vs. separate scenes (M7).
