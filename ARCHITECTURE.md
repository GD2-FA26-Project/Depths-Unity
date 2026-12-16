# Depths – Architecture

How the game's code is built and why: the principles, who owns what, how the pieces talk, and the design
decisions behind them. Anything marked **(planned)** is designed but not built yet.

**New here, or forgot the code?** Read section 3 (who owns what) first. To change something, look it up
in section 5 (change checklists) or in the "To change…" lines of the class's header comment.

## 1. Guiding principles

What we value most, in order:
1. **Readable, low cognitive load.** Reading a class's header comment and its public methods' comments
   tells you what it does and where your change goes, without reading its code.
2. **Clear responsibilities.** Every class owns one job and says so. Big classes are fine; jobs leaking
   between classes are not.
3. **No hidden multi-place changes.** A change should touch one place. When it truly can't, the places
   are listed in section 5 and marked in the code with `CHANGE CHECKLIST`.

The rules that follow from that:

1. **Right-sized classes, chosen to keep cognitive load low.** A class is one concept a developer
   can name and hold in their head, with a small public API that hides its details.
   - Too small: to understand one object you have to open several files and follow the wiring
     between them.
   - Too big: a class contains parts that never interact with each other, or does another class's job.
2. **One main script per kind of object, by default.** Each prefab type gets one main script
   (the Sub → `Submarine`, an enemy → `Enemy`, a room → `Room`), and that object's behaviors live inside it.
   A separate class is justified by a new *kind of object*, a new *system*, a new *kind of data*,
   or a part that clearly changes for different reasons than the rest.
3. **Knowledge points one way: screens → systems → gameplay objects → data.** A screen may read a
   system and ask it to do things; a system may control gameplay objects; gameplay objects write data.
   Never backwards: a gameplay object never calls a system (the `Submarine` doesn't know `GameFlow`
   exists), a system never calls a screen. When a system needs to know something about a gameplay
   object, it **polls** a read-only method (`sub.IsDestroyed()`).
4. **One source of truth per fact.** Each fact lives in exactly one place, and everyone else asks
   that place: the phase lives only in `GameFlow`, the rule for when the sub dies only in `Submarine`,
   fade timing only in `GameFlow`, the number of weapons per slot only in `Submarine.WeaponsPerSlot`.
5. **Minimal Inspector wiring.** Inspector references are only allowed **inside a prefab or one object's
   children** (set once when building it) or **to assets** (the `InputReader`, data assets).
   Never wire objects together across a scene; use `Submarine.Current` / `GameFlow.Current` instead.
6. **Clear state ownership.**
   - `Profile` = saved progress (survives quitting the game).
   - `RunState` = the current dive (reset when a dive starts).
   - Gameplay objects own only their own moment-to-moment state (velocity, cooldowns, AI state).
7. **Data lives in ScriptableObject assets**, not in code: weapon stats, enemy stats, upgrades, rooms, zones.
8. **Simple communication.** In order of preference:
   1. Call a method on a system: `GameFlow.Current.StartDive()`.
   2. Physics contacts + the shared `IHittable` interface (weapons never need to know what they hit).
   3. Direct calls to an owner given at spawn time (an enemy reports to the room that spawned it).
   4. **Polling**: screens read the values they show every frame (`run.Hull`, `GetPhase()`), and systems
      read gameplay objects' state (`sub.IsDestroyed()`). No events until we actually need them
      (exception: UI Toolkit buttons, `button.clicked += Method`, since a click can't be polled).

## 2. The map: every script in the game

About 20 scripts for the whole game.

```
Scripts/
├── Core/                     SYSTEMS: one of each per scene
│   ├── Input/InputReader.cs  [asset] keyboard/mouse → game intentions; dragged into prefabs that need input
│   ├── GameFlow.cs           [scene object] WHAT HAPPENS WHEN: the phase (at base, launching, diving,
│   │                         end of dive, results), who controls the sub, what ends a dive,
│   │                         fade + reload, pause + world freeze, the popups that open by themselves
│   ├── TutorialGuide.cs      [on the GameFlow prefab] the tutorial dive's steps: which tutorial cards pop up when
│   ├── DevCheats.cs          [on the GameFlow prefab] TESTING ONLY: the cheat panel (F1), editor and Development
│   │                         Builds only
│   └── GameDatabase.cs       (planned) [data] lists every data asset; the one asset loaded from Resources/
│
├── Progression/              WHAT THE PLAYER HAS
│   ├── Profile.cs            [asset] saved progress in a JSON save file: banked salvage, loadout,
│   │                         owned upgrade ids, deepest depth record, tutorial done, upgrade tutorial cards seen,
│   │                         unlocked creature log pages
│   ├── RunState.cs           [asset] this dive's numbers: hull, oxygen, salvage, depth, deepest depth, weapons,
│   │                         extraction progress, the creatures whose core was extracted
│   └── UpgradeTree.cs        [data] every upgrade in one asset (skill tree + hull/oxygen levels): cost, depth
│                             needed, prerequisite, the values it sets; and the buying rules (Data/Upgrades)
│
├── Player/
│   └── Submarine.cs          THE SUB: movement, facing, aiming, the stun and extraction slots + firing,
│                             taking damage, oxygen,
│                             being controlled from outside (planned: picking things up).
│                             ONE class in partial files: Submarine.cs (every field, Unity events, control by
│                             GameFlow), .Movement.cs, .Weapons.cs (aiming + slots + firing),
│                             .Health.cs (hull + oxygen), .Visuals.cs (facing, pull shake, damage blink, hurt hull art, bubbles and hull shards, deep lamps, HUD-only values),
│                             .Cheats.cs (testing hooks for DevCheats only)
│
├── Combat/
│   ├── Hit.cs                IHittable interface + HitInfo (damage, stun, push): the shared contract
│   ├── Projectile.cs         anything fired that flies: torpedo, gun (planned: net, mine, pulse)
│   ├── Claw.cs               the extraction tool: fly, latch onto a stunned Core, run the tug of war, reel back
│   ├── Claw.Rope.cs          how the rope looks: drifts when slack, straight and thin when tight (no game rules)
│   ├── Claw.Effects.cs       the kicks at a duel's big moments: rattle, screen shake, flashes, sparks (no game rules)
│   ├── TugDuel.cs            the rules of one tug of war: creature speed, rope force, tug bar, which phase plays
│   ├── TugProfile.cs         [data] how one creature fights: steady pull, its phases, distance to win, time limit
│   ├── TugPhase.cs           base for tug phases: the asset (numbers) and the run (one phase while it plays)
│   ├── DrummerPhase.cs       [data] a tug phase: small tugs and surges with their own rhythm, ending in Tired
│   ├── ChargePhase.cs        [data] a tug phase: winds up, locks its aim and rams straight at the sub; dazed if it misses
│   └── WeaponData.cs         [data] one weapon: its kind (= its slot: Stun or Extraction), turret sprite,
│                             claw looks (empty turret, claw, chain), projectile or claw prefab, cooldown,
│                             speed, stun, push, rope
│
├── Enemies/
│   ├── Crawler.cs            subclass: walks the outline of the rock, stalks the sub from the wall, leaps across the
│   │                         room at it and lands on another wall; the sub swims through it (touch check in code)
│   ├── Enemy.cs              base enemy: AI (Idle/Chase/Stunned/Tugged), stun meter, contact damage, extraction + sinking
│   ├── EnemyData.cs          [data] one species: speed, senses, stun threshold/duration, salvage, tug profile,
│   │                         the creature log page it unlocks
│   ├── StunMeterBar.cs       the bar under a creature (Prefabs/Sprites/Stun Meter): its stun meter, then the stun time left
│   └── Worm.cs               subclass: random maneuvers, train-like body (segments follow the head's exact path), swings on the rope
│                             (more subclasses ONLY when a species moves in a truly different way)
│
├── World/                    THE LEVEL (rooms and zones: section 9)
│   ├── DiveExit.cs           the level's entrance: a zone where coming back ends the dive (no physics; GameFlow asks it)
│   ├── DiveDirector.cs       [scene object] builds the dive from a seed: picks rooms, connects them, caps unused doors,
│   │                         picks each room's enemy combination; stacks the tutorial rooms above the entrance;
│   │                         answers which rooms there are, which doors link them, which room a point is in, where
│   │                         the sea door is (planned: side branches)
│   ├── DiveBackground.cs     [on the Main Camera] the water, the parallax background layers and the marine snow, darker with depth
│   ├── BaseAtmosphere.cs     [on the Base object] the base's sky (a gradient) and fog bands between the painted layers, drawn in code
│   ├── ShoreLights.cs        [on surface_spawn] a coloured 2D light and a glow on each bulb painted on the shore's towers (twinkling), and warm light past the house's edges
│   │                         (draws with _Depth/Shaders/BackgroundLayer.shader)
│   ├── Effects.cs            [static, no object] every particle: the pictures (dot, bubble, shard, drawn in code), one
│   │                         shared lit material per picture, particle systems scripts Emit into (MakeSystem,
│   │                         MakeBubbleSystem, MakeShardSystem), and the one-off effects anything plays in one line:
│   │                         Effects.Play(WallHit / EnemyHit / Stunned / Splash / Bubbles, point, direction, size), Effects.Trail
│   │                         (a wake); the steady ones called every frame: Effects.Seep (rock bubbles), Effects.Spores, Effects.Ash.
│   │                         No bubble above the sea surface (Effects.SurfaceY = 0). Used by Projectile, the enemy
│   │                         bullets, Enemy (stunned), Coral (spores), Room (seeps), Submarine (its bubbles, the launch
│   │                         splash) and DiveBackground
│   ├── CameraDirector.cs     [on the DiveDirector's object] what the camera shows between rooms: room view / door view,
│   │                         the switching buffer; makes the DoorCamera at start
│   ├── Room.cs               one room prefab: size, doors and enemy spawn spots (read from its children), its painted
│   │                         rock cells, what's wrong with it; spawns the enemies it's given; its camera bounds;
│   │                         its bubble seeps (a few floor spots it finds at start, bubbling while on screen)
│   │                         (planned: spawning them when the sub enters, locking its doors)
│   ├── RoomData.cs           [data] one room's tuning: prefab, type, weight, max uses, enemy combinations
│   │                         (EnemyCombination lives here too) (planned: tier, depth window)
│   ├── Pickup.cs             (planned) things the sub collects: oxygen, repair (salvage comes back on the claw)
│   └── ZoneData.cs           [data] one zone: entrance, end room, room pool, path length, depth range, rooms in a
│                             row, door cap, tutorial rooms
│                             (planned: enemies, art kit, difficulty curve, pacing rules)
│
├── Editor/                   EDITOR TOOLS: only in the Unity editor, never in the game
│   ├── RoomEditor.cs         the Room Inspector (problems, "Build greybox walls", painting cells in the Scene view,
│   │                         "Build cave walls"); menu Depths > Rooms > Create Test Rooms
│   │                         (greybox test rooms, their RoomData, a test zone, a door cap)
│   ├── RoomWallBuilder.cs    turns a room's painted cells into smooth SpriteShape walls and their colliders;
│   │                         menu Depths > Build Seabed (the rock between the base and the sea door)
│   └── TutorialRoomMaker.cs  menu Depths > Rooms > Create Tutorial Rooms: builds the 4 tutorial rooms from maps,
│                             puts them in Zone 1, moves the DiveDirector down so the sea door stays put
│
└── UI/                       SCREENS: show things, ask systems to act; never decide
    ├── MainMenu.cs           the main menu at game start: a researcher's journal page sinking through the deep
    │                         sea (CONTINUE, NEW JOURNAL, SETTINGS, QUIT) (UI Toolkit: _Depth/UI/MainMenu.uxml + .uss)
    ├── Hud.cs                the dive HUD (UI Toolkit: _Depth/UI/Hud.uxml + Hud.uss); also sets the crosshair
    │                         mouse pointer for the whole game (Art/UI/cursor.png); the new creature log page tag
    ├── BaseScreen.cs         the base: menu, camera views, weapon picks, saved loadout, upgrade page, creature log
    │                         page (UI Toolkit: _Depth/UI/Base.uxml + Base.uss). ONE class in two partial files:
    │                         BaseScreen.cs (every field, everything else), .CreatureLog.cs (the creature log page:
    │                         the list, the locks, the animations flipped in the UI, the shots they fire)
    ├── CreatureDrawing.cs    [helper] draws a creature of the CreatureLog in a 16:9 UI window from its animation
    │                         pictures (the creature log page and cards, the HUD's new page tag)
    ├── CreatureLog.cs        [data] every creature of the creature log page: id, name, notes, its EnemyData (for
    │                         its stats), picture size, its animations (each a list of drawn parts with their
    │                         pictures, and what it fires, if anything) (Data/CreatureLog)
    ├── ResultsScreen.cs      the popup after a dive: why it ended, salvage, deepest depth, RETURN TO BASE
    │                         (UI Toolkit: _Depth/UI/Results.uxml + Popup.uss)
    ├── PauseMenu.cs          the popup while paused: RESUME, TUTORIAL, MAP, END DIVE; the tutorial page (the list,
    │                         the locks, the camera that films the picked tutorial's animation); tutorial cards
    │                         (the same page, BACK / GOT IT / NEXT); the intro popup
    │                         (UI Toolkit: _Depth/UI/Pause.uxml + Popup.uss)
    ├── TutorialList.cs       [data] every tutorial of the tutorial page: name, group, the upgrade that unlocks it,
    │                         its big lines and sentence, its animation (Data/Tutorials)
    ├── TutorialStage.cs      the root of one tutorial's animation prefab: the frame the camera films, the water
    │                         colour, playing in real time while paused (Prefabs/Tutorials)
    ├── UiClickSound.cs       the click sound of every button on every screen (each screen calls Watch(root));
    │                         the sound is _Depth/Audio/Resources/UI_Click_Sound.mp3, loaded by name
    └── MapScreen.cs          the map popup (M, or MAP in the pause menu): the whole level drawn in ink at the start
                              of the dive, hidden under fog, revealed around the sub like a brush as it swims; the
                              sub's dot
                              (UI Toolkit: _Depth/UI/Map.uxml + Map.uss + Popup.uss)
```

UI files: `_Depth/UI/` holds `MainMenu.uxml/.uss`, `Hud.uxml/.uss`, `Base.uxml/.uss`, `Results.uxml`, `Pause.uxml` (two pause pages,
the menu and the tutorials, and the intro popup), `Map.uxml/.uss`, `Popup.uss`
(the look shared by both popups) and `Fade.uxml/.uss` (GameFlow's screen fade).
The screen prefabs (MainMenu, BaseScreen, HUD, ResultScreen, PauseMenu, MapScreen) are in `_Depth/Prefabs/UI/`.
Data assets (the files made from the `[data]` classes) live in `Assets/_Depth/Data/`.

## 3. Who owns what, and how the pieces talk

### Ownership
Every class header repeats its line here as **Owns / Never does / To change…**.

| Class | Owns (the one place for these facts) | Never does |
|---|---|---|
| **GameFlow** | the phase ((OpeningCredits →) (StoryIntro →) (MainMenu →) (Intro →) AtBase → Launching → Diving → DiveEnding → Results → ReturningToBase → reload) and every move between phases; who controls the sub; when the run starts; the tutorial (launching into it or fading past it, beating it); what ends a dive and why (`DiveEndReason`); pausing (Escape, only while Diving) and freezing the world (`Time.timeScale`: while paused and behind the results); which pause page shows (`PausePage`: Menu, Tutorial, Map) and going back between them (M opens the map); the popups that open by themselves once per game start (opening credits, story intro, main menu), and going back from the base to the main menu (`ReturnToMainMenu()`); when the Profile is loaded and saved; starting a new journal (deleting the save) and quitting; the screen fade; the scene reload. Inspector: InputReader, RunState, Profile, launch keys/time, pause before the results, fade time, Skip Base, Show Main Menu At Game Start, Show Intro At Game Start | menus and popups, how the sub moves/fights/dies, HUD values |
| **MainMenu** | the main menu page (contents, the researcher's last entry, the player's notes from the Profile), its motion (sway, bubbles), changing what the page says (settings, credits, the "Tear out every page?" check: the old text washes out, the new soaks in), its leaving animation and sinking back in (after BACK on the base). Shown during MainMenu. Also the opening credits: the credits page's names copied onto a black screen, shown during OpeningCredits (names fade in, stay, fade out, a click skips; then it *asks* `FinishOpeningCredits()` and the black fades away). The names are written once, in `MainMenu.uxml` (`credits-list`). Inspector: Profile, sway, bubbles, wash and leave times | deciding phases, deleting the save or quitting (it only *asks* `ContinueFromMainMenu()`, `StartNewJournal()`, `QuitGame()`) |
| **BaseScreen** | the base menus, the ShoreView / LoadoutView / SceneryView cameras, the weapon picks (put on the sub; when the base opens, the saved loadout first), the upgrade page (cards and details from the `UpgradeTree`; Priority upgrades marked), the creature log page (one card per creature of the `CreatureLog`; locked = ??? and a black shape until the Profile has it; the picked creature's animations, flipped in the UI, with the shots they fire, and its stats, read from its `EnemyData`; NEW stamps on the CREATURE LOG button and on pages not looked at yet), BACK to the main menu on the shore view. Shown only AtBase (hidden during MainMenu and Intro, the starting view's camera on); picks the starting view (scenery at game start, shore after a dive); closes itself (cameras off) when the phase moves past the base | deciding phases, controlling the sub (it only *asks* `GameFlow.StartDive()`, `GameFlow.BuyUpgrade()`, `GameFlow.MarkCreaturePageSeen()` and `GameFlow.ReturnToMainMenu()`), deciding what can be bought (the `UpgradeTree`), saving, unlocking creature log pages (GameFlow, from the RunState) |
| **Hud** | showing the RunState's values; the mouse pointer (the crosshair replaces the system's arrow for the whole game, menus too, set once at start); the low air warning (from 20 s left the OXYGEN tag shows seconds, turns stamp colour, flashes and beeps; faster from 10 s; only while diving); the new creature log page tag (slides in under the salvage tag the first time ever a creature's core is extracted: it watches the RunState's extracted creatures and asks `GameFlow.HasCreaturePage`). Hidden during MainMenu, Intro and AtBase (the crosshair stays). Inspector: RunState, Crosshair, cooldown ring colours, CreatureLog and New Page Seconds, low air warning times and beep volume | changing anything, unlocking creature log pages |
| **ResultsScreen** | the popup after a dive: why it ended (from GameFlow), salvage and deepest depth (from the RunState). Shown during Results and ReturningToBase | deciding anything (RETURN TO BASE only *asks* `GameFlow.ReturnToBase()`) |
| **PauseMenu** | the pause menu page (RESUME, TUTORIAL, MAP, END DIVE), the tutorial page (which tutorial is picked, which are locked: their upgrade not owned in the Profile; the camera that films the picked tutorial's stage), the tutorial cards (the same page without the list: which card is showing, BACK / GOT IT / NEXT; the cards come from `GetTutorialCards()`), the intro. Pages shown while `GetPausePage()` is Menu / Tutorial / TutorialCard; the intro while the phase is Intro. Inspector: Tutorials, Profile, UpgradeTree | pausing, resuming, switching pages or ending anything (the keys are GameFlow's; the buttons only *ask* `Resume()`, `OpenPausePage()`, `ClosePausePage()`, `EndDiveEarly()`, `CloseIntro()`), changing the Profile, deciding which cards show when |
| **TutorialGuide** | the tutorial dive's step list (which cards pop up when: entering a tutorial room, the first stun, the claw latching, reaching Zone 1) and the once-ever upgrade cards (buying Dash or the Hook, the Hook's first crab or worm), which tutorial steps have shown this dive, and waiting for the camera to settle plus a short beat before asking. The tutorial steps run only on a dive that starts with the tutorial not beaten. Inspector: Show Delay | pausing or drawing anything (it *asks* `GameFlow.ShowTutorialCards()`), saving (it *asks* `GameFlow.MarkTutorialStepSeen()`), what a card says (the `Tutorials` asset) |
| **MapScreen** | the map popup; the map's ink drawing of the level and how much of it the sub has revealed this dive. Shows the tutorial rooms in full once the tutorial is beaten. Inspector: reveal radius and softness, background, water and ink colors. Shown while `GetPausePage()` is Map | opening or closing itself (its X only *asks* `ClosePausePage()`), knowing how the level is built (asks the DiveDirector and each Room's `GetRockOutlines`) or whether the tutorial is beaten (asks `GameFlow.IsTutorialDone`) |
| **Submarine** | how the sub moves, aims, fires, takes damage, uses air and gets destroyed (and whether the air or the hull gave out); writing the RunState | knowing that GameFlow, the base or phases exist |
| **DiveExit** | where the level's exit is (a box, no physics) | ending the dive, knowing about the sub (GameFlow asks `IsInsideAny`) |
| **RunState** | the current dive's numbers | any logic |
| **Profile** | the saved progress (banked salvage, loadout as weapon ids, owned upgrade ids, deepest depth record, whether the tutorial is beaten, unlocked creature log ids and which of them are still new) and the save file: reading and writing it | deciding when to load or save (GameFlow), turning ids back into weapons (BaseScreen), what anything costs |
| **Enemy / Worm** | how a species moves, attacks, gets stunned and extracted | — |
| **StunMeterBar** | how the bar under a creature looks and stays level under its body | deciding when it shows or what it shows (Enemy calls `Show` / `Hide` every frame) |
| **Claw** | the claw's journey (flying, latched, reeling), whether it has latched (the sub polls `HasLatched()`), starting and ending the duel, how the rope looks, the kicks | the rules of the duel, slowing the sub |
| **TugDuel** | how fast the creature moves on the rope, how hard the rope pulls the sub, the tug bar, the time limit, which phase plays | tuning numbers, knowing what a phase does, deciding what happens when the duel ends (the Claw does), drawing |
| **TugPhase / DrummerPhase / ChargePhase** | how the creature moves while that phase plays, its warning color, and when the phase ends | the rope; the bar, except through `TugDuel.LoseBar` and `TugDuel.GainBar` |
| **DiveDirector** | the dive's layout: which rooms, where, how they connect, capping unused doors; the seed; each room's enemies (one of its `RoomData`'s combinations, by weight); answering questions about the built level (`GetRooms`, `GetDoorLinks`, `FindRoomAt`). Planned: telling a room the sub entered | running a room's fight, knowing about phases, screens or the sub, moving the camera |
| **CameraDirector** | which view the dive camera shows (room view or door view) and when it switches (the enter and leave boxes: Enter / Leave Distance per door type, Enter / Leave Margin); the two DoorCameras (copies of the DiveCamera, made at start, taking turns); giving the DiveCamera and the Sub's AimCamera their room bounds; zooming the room view in to fit a room narrower than the screen (`FitViewToBox`); answering whether the camera has settled (`IsSettledOn`, `IsBlending`, for the TutorialGuide) | building rooms or finding doors (asks the DiveDirector), moving the sub |
| **Room** | its shape facts (size, doors, enemy spawn spots), read from its children; what's wrong with it (`FindProblems`); the door width (`Room.DoorWidth`); spawning the enemies it was given (`SpawnEnemies`); its camera bounds (`GetCameraBounds`, made from Size while the game runs); its cave walls' outlines (`GetRockOutlines`, read from the rock colliders under its `Walls` child, for the map). Planned: its own fight (spawning them when the sub enters, locking its doors until they're beaten) | choosing its enemies or its neighbours |
| **RoomData** | a room's tuning: which prefab, type, weight, max uses, which enemy combinations it can get; what's wrong with it (`FindProblems`, including its prefab's problems) | the room's shape (read from the prefab) |
| **InputReader** | everything the Input System does | game rules |
| **DevCheats** | the testing panel: F1 opens it, number keys run a cheat (god mode, endless air, no cooldowns, refill, salvage, stun nearby, win the tug, teleport to a room or the exit, own every upgrade, delete the save, tutorial beaten on/off, open every creature log page); the cheat switches (static, reset when Play mode starts). Switched off in normal builds. Inspector: Profile, UpgradeTree, CreatureLog, the cheats' numbers | changing the sub, creatures or the duel directly (it calls `Submarine.Cheats.cs`, `Claw.WinTugNow`, or normal public methods); game code never calls it or the `Cheat…` hooks |

### Direction of knowledge
```
 SCREENS         BaseScreen, MainMenu ResultsScreen          PauseMenu, MapScreen       Hud
 (show, ask)       │ asks StartDive()   │ asks ReturnToBase()  │ ask Resume(), Open/     │
                   │                    │                      │   ClosePausePage(),     │
                   │                    │                      │   EndDiveEarly()        │
                   │                    │                      │   CloseIntro()          │
                   │ reads phase        │ reads phase, reason  │ read GetPausePage()     │ reads phase
                   ▼                    ▼                      ▼                         │
 SYSTEMS         ┌───────────────────────────────────────────────────────┐               │
 (decide when)   │  GameFlow  (the phase, the pause; what happens when)  │◄──────────────┘
                 └──┬─────────────────────────────────────────────────┬──┘
                    │ controls: SetPlayerControl,                     │ asks: IsInsideAny(sub position)
                    │   SetAutoSteering, SetAutoPath, StartRun        ▼
                    │ polls: IsDestroyed(),                         DiveExit (where the level's exit is)
                    │   RanOutOfOxygen()
 GAMEPLAY           ▼
 (do things)      Submarine ──fires──► Projectile / Claw ── IHittable.Hit() ──► Enemy
                    │  ▲                                                          │
                    │  └──────────── Submarine.Current (whom to chase) ───────────┘
 DATA        writes ▼
 (numbers)        RunState ◄──reads── Hud, ResultsScreen      InputReader ◄──reads── Submarine (Sub map), GameFlow (Menu map)
                  Profile  ◄──loads, saves loadout + salvage── GameFlow;  ◄──reads── BaseScreen   (save file: profile.json)
```
Not drawn: the MapScreen also reads the DiveDirector (`GetRooms`, `GetDoorLinks`, `GetTutorialRooms`), GameFlow
(`IsTutorialDone`), each Room's wall outlines
(`GetRockOutlines`) and the sub's position (`Submarine.Current`). The PauseMenu also reads the Profile (owned
upgrades, for the tutorial locks) and the UpgradeTree (the name of the upgrade a locked tutorial needs).
Nothing points upward: the Submarine and DiveExit never call GameFlow, GameFlow never calls a screen.
Planned: `Enemy ──(died)──► Room` (the room that spawned it); `DiveDirector ──polls IsBeaten()──► Room`;
`Pickup ──(touched by Submarine)──► run`.

### Rules
- **Input always goes through the `InputReader` asset.** Nothing else touches the Input System.
  (Exception: DevCheats reads its keys from OnGUI events, so testing keys never touch the game's controls.)
  Two action maps, switched separately: **Sub** (steer, aim, fire, slot and weapon keys; on only while the player controls
  the sub, via `Submarine.SetPlayerControl`) and **Menu** (Escape, M; on for the whole scene, via GameFlow).
- **Only GameFlow sets `Time.timeScale`** (`FreezeWorldWhenNeeded`). Nothing else freezes or speeds up time.
- **Systems and the live sub are reached through `.Current`** (`GameFlow.Current`, `DiveDirector.Current`, `Submarine.Current`),
  set in their `OnEnable`, cleared in `OnDisable`. Shared data lives in assets (`InputReader`, `RunState`)
  dragged into an Inspector field. There is no `Game` class. Exception: a scene may have several `DiveExit`s,
  so they register in a static list instead and are asked through `DiveExit.IsInsideAny(point)`.
- **Every screen decides its own visibility from `GameFlow.Current.GetPhase()`** (the pause pages from
  `GetPausePage()`). The list of which screen shows when is in GameFlow's header comment. Screens never change
  the phase or the page directly; they call a GameFlow request method (`StartDive()`, `ReturnToBase()`,
  `Resume()`, `OpenPausePage()`, `ClosePausePage()`, `EndDiveEarly()`), which ignores requests that don't fit.
- **Gameplay objects never search the scene** (`FindObjectOfType`, `GameObject.Find`).
  They get what they need from assets, `.Current`, physics contacts, or whoever spawned them.
- **The Submarine is the only player-side Rigidbody**, so it receives all trigger contacts
  (pickups) and handles them itself. Doors need no trigger: the `DiveDirector` checks which room's bounds
  the sub is inside.
- **Weak points need no script.** A weak point is a child collider on the `Core` layer;
  the Claw finds its owner with `GetComponentInParent<Enemy>()`.

## 4. Game lifecycle

```
Scene starts (Game scene: the base on the surface, the dive below it)
  every object's Awake + OnEnable   → GameFlow.Awake loads the Profile from the save file;
                                      Submarine.Current, GameFlow.Current are set; each DiveExit registers
  every object's Start              → GameFlow.Start: time scale back to 1, Menu keys on, fade in from black;
                                      Skip Base ? start diving : (first time since the game started ? EnterMainMenu
                                      : (intro not shown yet ? EnterIntro : EnterBase))
                                      MainMenu / BaseScreen / Hud / ResultsScreen .Start: build their UI (they only READ the phase);
                                      BaseScreen puts the saved loadout on the sub, then shows it in the weapon slots

  OpeningCredits (once per game start) the team's names on black (MainMenu); the Sub waits
     │  names faded out (or a click) ───MainMenu asks──► GameFlow.FinishOpeningCredits(): story intro (new journal) or MainMenu
  MainMenu    (once per game start, or BACK at the base) the sinking journal page covers the screen; base menus hidden; the Sub waits
     │  NEW JOURNAL → "Tear them out" ───MainMenu asks──► GameFlow.StartNewJournal(): save deleted, scene reloads
     │                                    (the intro shows again; the main menu doesn't)
     │  QUIT ───MainMenu asks──► GameFlow.QuitGame() (stops Play mode in the editor)
     │  CONTINUE ───MainMenu asks──► GameFlow.ContinueFromMainMenu(); the page floats up and fades out over the next phase
  Intro       (once per game start) the intro popup (PauseMenu) over the shore view; base menus hidden; the Sub waits
     │  START ───PauseMenu asks──► GameFlow.CloseIntro()
  AtBase      the Sub waits at the surface (no player control, no air used); BaseScreen open;
     │        camera on ShoreView / LoadoutView
     │  BACK (shore view) ───BaseScreen asks──► GameFlow.ReturnToMainMenu(): back to MainMenu; the page sinks back in
     │                                    (CONTINUE then returns here; the intro doesn't show again)
     │  GO DIVING ───BaseScreen asks──► GameFlow.StartDive(): sub.StartRun(owned upgrade changes) (full hull/air, picked weapons);
     │                                    the picked weapons are saved as the loadout
  Launching   the Sub glides along GameFlow's launch path (sub.SetAutoPath): a curve down into the zone's
     │        entrance, then straight down through it to a stop at the landing point;
     │        BaseScreen sees the phase, closes itself and switches its cameras off → blend to DiveCamera (zoom out)
     │  sub landed (or launch took too long) ──► sub.SetPlayerControl(true)
  Diving      the player controls the Sub; Hud shows the RunState; (planned: the DiveDirector's rooms below, section 9)
     │        Escape ⇄ paused: the world freezes, the player loses control, PauseMenu shows; the phase stays Diving
     │          RESUME (or Escape) → back to the dive;  END DIVE → EndDiveEarly() → straight to Results (EndedEarly)
     │          TUTORIAL / MAP → that page; its X / CLOSE (or Escape) → back to the menu
     │        M ⇄ paused on the map (MapScreen); M, Escape or its X → back to the dive
     │  GameFlow ends the dive when:  the sub is back inside a DiveExit (after having left it) → ReachedExit
     │                                sub.IsDestroyed() → RanOutOfOxygen() ? OutOfOxygen : HullDestroyed
  DiveEnding  the player loses control, the sub coasts to a stop; a short pause (endDelay) to see what happened
  Results     the dive's salvage is banked in the Profile and saved (the world is frozen now, so it's final);
     │        ResultsScreen pops up: why it ended, salvage, deepest depth; Hud still shown behind it;
     │        the world is frozen behind it
     │  RETURN TO BASE ──ResultsScreen asks──► GameFlow.ReturnToBase()
  ReturningToBase   fade to black in real time (the popup stays until the fade covers it); still frozen
     │
  scene reloads ──► everything starts fresh ──► AtBase
```

A scene with a sub needs a **GameFlow** (there is a prefab). Test scenes without a base tick **Skip Base**:
the dive starts at once. Without a GameFlow the sub never gets player control, and the screens log an error.
Without a **DiveExit** a dive can only end by losing the sub (GameFlow warns, unless Skip Base is ticked).

## 5. Change checklists

Changes that must touch more than one place. Each place is also marked `CHANGE CHECKLIST` in the code
or has a comment pointing here. If you add such a coupling, add it here.

### Change the number of weapons per slot
The sub has two slots (stun and extraction), each holding `Submarine.WeaponsPerSlot` weapons.
1. `Submarine.WeaponsPerSlot` (the one constant; `Hud`, `BaseScreen` and `GameFlow.SaveLoadout` read it).
2. Sub prefab → **Stun Weapons** and **Extraction Weapons** array sizes (the sub logs an error if they don't match).
3. `Hud.uxml`: one `stun-card-N` and one `extraction-card-N` card (with its picture and name) per weapon.
   The card stacks in `Hud.uss` show one card in front and the rest behind it at the same spot, so for more than
   two weapons give `.weapon-card--back` cards their own offsets.
4. `Base.uxml`: one `stun-N-slot` and one `extraction-N-slot` button (with its picture and name) per weapon.
   The weapon blocks in `Base.uss` are sized for two weapons each: widen `.weapon-blocks` / `.weapon-block` for more.
No key changes: pressing a slot's key again steps to its next weapon, however many there are.

### Add a game phase
1. `GamePhase` (in `GameFlow.cs`), with a comment saying what the phase means.
2. `GameFlow`: an `Update…` method for it (called from `Update`) and a method in "Phase changes" that starts it.
3. Check **every screen's visibility rule**: `MainMenu.Update` (shown during MainMenu, then leaves),
   `BaseScreen.Update` (open only AtBase, hidden during MainMenu and Intro),
   `Hud.ShowOnlyDuringDive` (hidden during MainMenu, Intro and AtBase), `ResultsScreen.Update` (shown during Results and ReturningToBase), `PauseMenu.Update` and
   `MapScreen.Update` (shown while paused, by `GetPausePage()`; PauseMenu's intro page by the phase).
   Update the list in GameFlow's header comment.
4. If the phase must draw the fade, check `GameFlow.ShowFade` (it fades out only during ReturningToBase).
5. Check `GameFlow.FreezeWorldWhenNeeded` (should the world be frozen in it?) and `GameFlow.Pause`
   (can it be paused? Only Diving can now). A timer that must run while frozen uses `Time.unscaledTime`.
6. Update the lifecycle diagram in section 4.

### Keep the pause working
1. **Project Settings > Input System Package > Update Mode** must stay **Process Events In Dynamic Update**
   (the default). In "Fixed Update" mode no input is read while the world is frozen, so Escape could never
   unpause.
2. New gameplay code freezes by itself only if it follows the time rule in section 7. Code in `Update` that
   acts without time (e.g. spawning on a key press) keeps running while paused: read input only through the
   Sub map (it is off while paused), or check `GameFlow.Current.IsPaused()`.

### Change or add a key
1. The action and its binding in `DepthsControls.inputactions` (Unity rewrites `DepthsControls.cs` when you save it).
2. A new action also needs a method in `InputReader` (like `MapPressedThisFrame()`), and whoever reads it.
3. The tutorials in `_Depth/Data/Tutorials/Tutorials.asset`: their big lines name the keys by hand ("Fire  LEFT
   CLICK"), so a tutorial shows the old key until you change its line. If its animation shows the keycap, change the
   art in its stage prefab too.

### Add a way for a dive to end
1. A value in `DiveEndReason` (in `GameFlow.cs`, marked `CHANGE CHECKLIST`).
2. Its check in `GameFlow.UpdateDiving()`, calling `EndDive(reason)`. If the fact belongs to the sub,
   add a read-only query on `Submarine` (like `RanOutOfOxygen()`); GameFlow never re-implements the rule.
   If the player asks for it from a screen, it's a request method instead (like `EndDiveEarly()`).
3. Its title in `ResultsScreen.ShowWhyItEnded()` (otherwise the popup says "DIVE OVER").

### Add a screen (UI)
1. A UXML/USS pair in `_Depth/UI/` and a script in `Scripts/UI/` with a header comment (Owns / Never does /
   visibility rule).
2. Its visibility comes from `GameFlow.Current.GetPhase()` (or `GetPausePage()`). If it needs to change what
   happens, add a request method to `GameFlow` (like `StartDive()`); the screen never changes the phase itself.
   A popup reuses `Popup.uss` (classes `popup-screen`, `popup-panel`, `popup-title`, `popup-line`, `popup-button`).
3. Add it to the "How the others relate to it" list in GameFlow's header comment.
4. UIDocument **Sort Order** below GameFlow's (the fade must cover every screen). Now: Hud and BaseScreen 0,
   ResultsScreen, PauseMenu and MapScreen 5 (popups above the HUD; never shown together), MainMenu 6 (fades out
   over the intro popup), GameFlow 10.
   A new page of the pause (like the map) is a screen like this one that shows itself while `GetPausePage()` is
   its page: add a `PausePage` value too, and a way to open it (a pause-menu button or a key in GameFlow).
5. If it has buttons, call `UiClickSound.Watch(root)` in its `Start` so they click like every other screen's.
6. Make it a prefab in `_Depth/Prefabs/UI/` and put it in every scene that needs it.

### Rename or add a UI element that code uses
The UXML `name` and the constant at the top of the screen's script must match (`Hud.cs`, `BaseScreen.cs`,
`ResultsScreen.cs`, `PauseMenu.cs`, `MapScreen.cs`, `GameFlow.cs` for `Fade.uxml`). Same for USS classes set from code (`slot--active` and the `weapon-card--…` classes in `Hud.cs`, the `map-…` classes of `Map.uss` in `MapScreen.cs`).

### Change the shape of the tutorial picture
The tutorial animations are filmed 16:9 and shown in a 16:9 box. Change all three together, or the picture stretches:
1. `TutorialStage.Aspect` (the frame drawn in the Scene view).
2. `StagePictureWidth` / `StagePictureHeight` in `PauseMenu.cs` (the filmed picture).
3. `.tutorial-stage` width and height in `Popup.uss` (the box on the page).

### Change the shape of the creature log windows
The creature log's window, each card's small window and the window on the HUD's new page tag are 16:9, and the
creature's parts are placed as a share of that shape. Change them together, or the pictures stretch:
1. `WindowAspect` in `CreatureDrawing.cs`.
2. `.creature-stage` and `.creature-thumb` width and height in `Base.uss`.
3. `.new-page-thumb` width and height in `Hud.uss`.

### Add a creature to the creature log
1. An entry in `_Depth/Data/CreatureLog/CreatureLog.asset`: its **Id**, name, notes, picture size, animations.
2. The same id in the **Creature Log Id** of every `EnemyData` that should unlock it (e.g. Crab, CrabV2, CrabV3
   all unlock `crab`). Extracting one of them unlocks the page when the dive's results are saved.
3. The ids are saved in the Profile: **changing an id locks that page again in every save.**
4. Six cards fill the list exactly: a 7th needs a lower `.creature-item` height in `Base.uss`.

### Add a scene with a sub (e.g. a test arena)
1. The GameFlow prefab (tick **Skip Base** if the scene has no base), the Sub, a DiveCamera, the HUD,
   the ResultScreen prefab (or the dive can end but nothing offers RETURN TO BASE), the PauseMenu prefab
   (or Escape freezes the game with no menu; Escape still resumes), the MapScreen prefab (or M and MAP freeze
   the game with nothing shown; Escape still resumes). The main menu and the intro never open with Skip Base.
2. A **DiveExit** at the zone's entrance, where the DiveDirector is (optional in test scenes: without one, only losing the sub ends a dive).
3. Add the scene to **File > Build Profiles > Scene List**: the return-to-base reload uses the build index.

### Base cameras
`BaseScreen.ShownPriority` / `HiddenPriority` must stay **above** the DiveCamera's Priority (unchecked = 0).
If you give the DiveCamera a priority, raise those two.

### Aim camera
1. The Sub's `AimCamera` Priority must stay **above** the DiveCamera's, or aiming never zooms.
2. The Brain's Custom Blends (`AimBlends`) find the cameras **by their GameObject names** (`DiveCamera`, `AimCamera`,
   `LoadoutView`, `DoorCamera`). Renaming any of them silently falls back to the 2 s Default Blend. `DoorCamera`
   is named in code (`CameraDirector.DoorCameraName`).

### Camera between rooms
1. A scene with a DiveDirector needs a **CameraDirector** on the same object, with the DiveCamera dragged into
   **Dive Camera**. Without it the camera follows the sub past the walls, as before.
2. Settings on the DiveCamera (lens, damping, screen shake) also apply to the DoorCameras: they are copied from
   the DiveCamera when the game starts. Don't build a DoorCamera in the scene.
3. The switch blend times are the `DiveCamera ↔ DoorCamera`, `DoorCamera → DoorCamera` (door to door) and
   `AimCamera ↔ DoorCamera` entries in `AimBlends`.
4. During a tug of war the DiveCamera follows a **Duel Camera Focus** (made by the CameraDirector at start), halfway
   between the sub and the claw, so a creature pulled up or down stays on screen with its Surge Shine (team
   decision; `DuelFocusShare` in `CameraDirector`). Afterwards it follows the scene's Tracking Target (the Sub)
   again; the DiveCamera's damping glides both ways. The sub tells it where the creature is (`TryGetTugPoint`).

### Change what's saved (the Profile)
1. A field in `Profile.SaveData` (that is exactly what goes into the save file) and a way to read or change it
   in `Profile` (like `BankedSalvage` / `BankSalvage`). Marked `CHANGE CHECKLIST` in `Profile.cs`.
2. Decide **when** it is saved in `GameFlow`'s "Saved progress" section (next to `SaveLoadout` and
   `SaveDiveResults`), never in a screen.
3. **Renaming or removing a `SaveData` field loses that value from every existing save file.** Adding one is
   safe: an old file doesn't have it, so it starts at its default. If old files need converting, raise
   `Profile.CurrentVersion` and convert in `Load()`.
4. To test from a clean start: Profile asset ⋮ menu > **Delete Save File**.
5. Saved weapons are saved by `WeaponData.id`: **changing a weapon's Id makes every saved loadout forget it**
   (that place falls back to the Sub prefab's weapon).

### Add a weapon
1. A `WeaponData` asset in `_Depth/Data/Weapons` (Create > Depths > Weapon) with its own **Id** (e.g. `torpedo`;
   never reused, never changed once players have saves). `BaseScreen` logs an error for an empty or repeated Id.
   Its **Kind** decides its slot: Stun (Q slot, fires its Projectile Prefab) or Extraction (E slot, launches its
   Claw Prefab). An Extraction weapon can share `Claw.prefab`: its looks come from the asset (**Turret Empty
   Sprite**, **Claw Sprite**, **Chain Sprite**, all drawn pointing down on the turret's canvas; each optional).
   An Extraction weapon's **Claw Kind** decides which creatures it can hold (they need the same **Extracted By**
   on their `EnemyData`).
2. Add it to the BaseScreen prefab's **Weapon Choices**: the weapon picker lists it for its slot, and the saved loadout
   is looked up in that list (a saved weapon missing from it is forgotten). Planned: `GameDatabase` replaces this list.
3. Optional: put it in the Sub prefab's **Stun Weapons** or **Extraction Weapons** (the one matching its Kind), to be
   a new player's starting weapon.
4. Optional: to make it an unlock, add an entry to the `UpgradeTree` asset with **Unlocks Weapon** set to it
   (planned, see "Add an upgrade").

### Add an upgrade
1. An entry in the `UpgradeTree` asset (`_Depth/Data/Upgrades`): its own **Id** (saved, so never changed once
   players have saves), name, a one-line description in words (no numbers: they come from the Changes), its
   **Column** (Stun / Extraction / Dodge for the tree, Hull / Oxygen for the menu; shown in list order),
   **Cost**, **Depth Needed**, **Requires** (the Id of an entry higher up in the list, or empty), and
   **Unlocks Weapon** and/or a list of **Changes** (stat, weapon if it's a Weapon... stat, value).
   Tick **Priority** for an upgrade players should get early (Torpedo, Hook, Dash): the upgrade page writes its
   name in stamp colour until it is owned (`upgrade-card--priority` in `Base.uss`). Only a look, no rule.
2. A change **sets** a value, it doesn't add to it. For levels (Hull Lv 1–3), keep the entries in order in the list:
   later entries are applied last, so the highest owned level wins.
3. If the stat is new: add it to the `UpgradeStat` enum, one `case` in `Submarine.ApplyUpgradeChange` and one in
   `Submarine.GetStartingValue` (next to each other: the only places that know which field each stat is), and one in
   `UpgradeTree.GetStatName` (its words on the upgrade page, next to the enum), plus one in `UpgradeTree.FormatValue`
   if it has a unit ("s"). Whatever reads that field needs nothing new.
   A new **column**: add it to `UpgradeColumn` and an empty `column-<name in lower case>` element in `Base.uxml`.
4. Asset ⋮ menu > **Check For Problems** lists mistakes (repeated Id, missing weapon, a Requires that isn't above).
5. Test from a clean start: Profile asset ⋮ menu > **Delete Save File**.

### Add a kind of tug phase
1. A class extending `TugPhase`, with a `CreateAssetMenu` line and its numbers as fields. `Begin` returns a new run.
2. A class extending `TugPhaseRun` (a private class inside the first one is fine): it decides the creature's wanted
   speed and when the phase is finished, and holds everything the phase has to remember. Never store that on the
   asset: creatures share assets.
3. Optional overrides: `OnDodge`, `GetWarning` (the glow), `GetWarningColor` (a new kind of move needs its own color,
   so the player knows which answer to give), `IsResting` (looks tired), `GetAcceleration`, and `IsMovingFreely` +
   `GetFreeVelocity` for a straight move that ignores the rope, and `HasAim` + `GetAimPoint` to ask the creature to
   aim at a point (each species decides what that means for its body; see `ChargePhase`).
   A big moment gets a kick with `duel.ReportMoment`; a new kind of moment also needs a kick in `Claw.PlayMoment`.
   Report `TugMoment.SurgeHit` when the player failed a move: it is the only way the creature's pull costs bar while
   the player pulls. A failed move that doesn't move the core (a ram) takes bar directly with `duel.LoseBar`;
   a reward for a correct answer (dazed after a missed charge) adds bar directly with `duel.GainBar`.
4. A phase that asks for a dodge must wait until the dodge will be ready (`duel.GetDodgeCooldownLeft()`), so a correct
   dodge is never blocked. See `DrummerPhase`. A phase whose answer is plain swimming (`ChargePhase`) must give the
   sub enough time to swim it, even at its slowest (up or down).
5. An asset of it in `_Depth/Data/Extraction`, dragged into the **Phases** list of a `TugProfile`. `TugDuel` doesn't change.
6. A move that needs a new kind of answer: a tutorial for it in `Tutorials.asset` (group Duel, locked by the
   upgrade of the claw that meets it), with a stage prefab that shows the warning and the answer.

### Tune a creature's duel
1. Each creature's numbers are in a pair of assets in `_Depth/Data/Extraction` (e.g. `CrabTug` + `CrabDrummer`).
   A new creature: duplicate a pair, put the new drummer in the new tug's **Phases** list, and drag the new tug into
   the **Tug Profile** of its `EnemyData`.
2. **How many dodged surges win:** Distance To Win against Dodge Pull Speed × Dodge Pull Time. Steady Offset stays just
   above minus the claw's Pull Speed, so holding alone gains very little.
3. **How fast letting go loses:** raise Let Go Speed together with Distance To Win (Crab 8 and 0, Worm 15 and 2 give about 3 s).
   **How long the player has:** Time Limit. Time a perfect duel first and give about 1.5 times that, or the clock
   punishes good play. 0 = no limit.
4. **Personality:** Tug Size, Tug Time, Creature Acceleration, and the Tugs Before Surge range
   (equal numbers = a rhythm to learn, far apart = hard to predict).
   **Surge timing:** Dodge Window at least 0.45 (0.5 recommended), or slow reactions to the shine miss it. Warning Time
   minus Dodge Window is how long the red glow builds before the window; keep it at 0.15 or more so the shine
   comes after the glow starts. Raise both together to keep the glow the same.
5. **Looks:** the Looks numbers in the `TugProfile`. They only move the art, never the fight. A body that needs its own
   moves overrides `PoseTugArt` in its species script, like the worm's swing (its numbers are on the Worm prefab,
   under **Worm on the rope**); its Looks numbers then do nothing.

### Change a room's spawn spots
A room's enemy combinations refer to its spawn spots **by number**: entry 0 of every combination spawns at spot 0.
The combinations live in the `RoomData` assets, the spots in the prefab, so changing the spots touches both.
1. The room prefab → **Spawn Spots** list (marked `CHANGE CHECKLIST` in `Room.cs`). Adding a spot at the end is the
   safe change; removing or reordering spots moves every later entry to a different spot.
2. **Every** `RoomData` that uses that prefab (an easy and a hard version may share one) → press **Fit every
   combination to the spawn spots**, then fill in the new entries, or check the entries that moved. Until then the
   RoomData's Inspector shows the problem and the `DiveDirector` leaves the room out of dives, with an error.

### Known coupling: the RunState's weapon arrays are the sub's own arrays
After `Submarine.StartRun()`, `RunState.StunWeapons` and `RunState.ExtractionWeapons` are the same array objects as
the sub's slots (not copies), so `Submarine.SetWeapon` also changes what the HUD shows. If you make `StartRun` copy
the arrays, `SetWeapon` must also write them into the RunState. (`StartRun` does swap the weapons *inside* the arrays
for runtime copies, for upgrades: see "How upgrades reach the game". The arrays themselves stay shared.)

### Where single-place changes go (no checklist needed)
| To change… | Go to |
|---|---|
| launch landing drop / bend / speed, pause before the results, fade time | GameFlow Inspector (where the launch goes in: the DiveDirector's `GetSeaDoor`) |
| what happens when a phase begins | `GameFlow`, "Phase changes" section |
| when an existing way of ending a dive counts (e.g. the exit rule) | `GameFlow.UpdateDiving()` |
| a new way for a dive to end | checklist "Add a way for a dive to end" above |
| where the exit is, its size | the `DiveExit` object in the scene (position, **Size**) |
| when the sub dies, how air drains | `Submarine` (`Hit`, `UpdateOxygen`, `DestroySub`) |
| when the low air warning starts, how fast it beeps, the beep sound | the HUD prefab's **Hud** (Low air warning fields); the sound is `Audio/Resources/Low_Air_Beep.wav` (replace the file to change it); its look is `.oxygen-panel--low` / `--flash` in `Hud.uss` |
| when the game can be paused | `GameFlow.OpenPausePage()` |
| which tutorial cards pop up when, in the tutorial dive | `TutorialGuide`, the `steps` list |
| what Escape and M do, where closing a page goes | `GameFlow.UpdatePauseKeys()`, `GameFlow.ClosePausePage()` |
| when the popups open by themselves (main menu, intro), switching them off | `GameFlow.Start()` (+ the tick boxes under "Popups that open by themselves") |
| when the world is frozen | `GameFlow.FreezeWorldWhenNeeded()` |
| the pause and map keys | the **Menu** map in `DepthsControls.inputactions` (then the tutorials: checklist "Change or add a key") |
| when the HUD / base menu / results popup is visible | that screen's visibility rule |
| the mouse pointer's picture | `Art/UI/cursor.png` (the HUD prefab's **Crosshair**; the import settings it needs are on the field's tooltip). The cooldown ring goes around it: keep `.cooldown-ring` in `Hud.uss` about 20 px bigger. The Shoot tutorial uses the same picture |
| the base menus, weapon choices | `BaseScreen` + `Base.uxml` |
| the results popup's text | `ResultsScreen` + `Results.uxml` |
| when progress is saved | `GameFlow`, "Saved progress" section (`SaveLoadout` when the dive starts, `SaveDiveResults` when the results open) |
| the save file's name, where it is, how it's read | `Profile` |
| the pause menu's buttons and text, the tutorial page's layout, the intro text | `PauseMenu` + `Pause.uxml` |
| a creature log page: its name, notes, picture size, animations (and their pictures, speed, where each part sits) | `_Depth/Data/CreatureLog/CreatureLog.asset` (its stats come from the `EnemyData` its **Stats** field points to; which stats show and their names: `BaseScreen.ShowCreatureStats`); the page's layout `Base.uxml` (`creature-log-page`), its look `Base.uss` (Creature log page) |
| a tutorial: its text, group, lock, animation; add one or change the order | `_Depth/Data/Tutorials/Tutorials.asset`; its animation is a prefab with a `TutorialStage` (how to make one: `TutorialStage.cs` header) |
| the map's brush (how far it reveals, how soft), its background, water and ink colors | the MapScreen prefab's Inspector (the key's swatches in `Map.uss` copy the colors) |
| how thick and wobbly the map's ink is | `MapScreen` constants (`InkWidth`, `SketchWidth`, `SketchWobble`, `SketchAlpha`) |
| what the map shows, how it reveals | `MapScreen` (`BuildDrawing`, `DrawLevel`, `RevealAroundSub`) |
| how the map looks (taped sheet, key, sub's dot) | `Map.uss`; the page frame: `.journal-…` in `Popup.uss` |
| how the popups look (both at once) | `Popup.uss` |
| which enemies a room can get, and how often | that room's `RoomData` → **Enemy Combinations** |
| how a room's enemy combination is picked | `DiveDirector.PickEnemies()` |
| how deep a zone goes, how long its path is, its longest row of rooms | the `ZoneData` asset → **Depth**, **Main path** |
| how a dive's route is planned (how many moves go down or sideways) | `DiveDirector.PlanRoute()`, `GetDownMoveRange()` |
| which room may fill a move of the route | `DiveDirector.AttachRoom()`, `Fits()` |

## 6. Size and organization of large classes

- A class may grow to a few hundred lines. Inside, it is split into clearly commented sections
  (e.g. `// ---------- Movement ----------`) with private helper methods per section.
- If a class passes roughly 600 lines, split it into **partial class files**
  (`Submarine.Movement.cs`, `Submarine.Weapons.cs`). It stays one class and one component.
  `Submarine` is split this way. The rules for a split:
  - The main file keeps the class's own name (`Submarine.cs`): Unity finds a component by its file name, and
    prefabs point to that file's `.meta`. Never rename it or delete its `.meta`.
  - The main file holds **every field** (Inspector and private), the Unity events, and a header that lists
    the other files. Across files, C# doesn't guarantee the order of fields, and the Inspector shows them
    in that order. The other files hold only methods, one area each, with a short comment pointing to the main file.
  - The attributes and the base class / interfaces (`[RequireComponent]`, `: MonoBehaviour, IHittable`) are
    written once, in the main file. The other parts are just `public partial class Submarine`.
- A class becomes two only when it would otherwise own two *different kinds of objects*
  (that is why `Projectile` and `Claw` are separate from `Submarine`: they fly around on their own),
  or two different jobs (that is why `BaseScreen` and `GameFlow` are separate: showing vs. deciding).

## 7. Conventions

- Namespaces follow the script folder: `Depths.Core`, `Depths.Player`, `Depths.Combat`, `Depths.Enemies`, …
- **Every main class's header comment** says: what it is, **Owns**, **Never does**, and where relevant its
  visibility rule (screens), **To change…** pointers and **Setup**.
- Public methods get `///` comments: what they return, where to call them, a one-line example.
- Places that must change together are marked `CHANGE CHECKLIST` and listed in section 5.
- Gameplay objects keep physics and logic on the root object and the art on a child named `Visuals`.
- Statics (`GameFlow.Current`, `Submarine.Current`) are set in `OnEnable` and cleared in `OnDisable`
  (which also runs when Play mode exits), because domain reload is disabled.
- **Time rule** (so everything freezes with the pause): movement and physics go in `FixedUpdate`, anything
  gradual is multiplied by `Time.deltaTime` / `Time.fixedDeltaTime`, and timers are `Time.time` timestamps.
  Only screen effects that must keep playing while frozen (the fade) use `Time.unscaledTime`.

## 8. Design decisions

### Movement steers velocity toward a target
`Submarine` sets `Rigidbody2D.linearVelocity`, moving each axis a limited step per physics tick toward
`input × maxSpeed` (`Mathf.MoveTowards`). Horizontal (propeller) and vertical (ballast) each have their
own `maxSpeed`, `acceleration`, `deceleration`, so the sub can cruise sideways but rise and sink
more slowly and heavily. The WASD composite is in **Digital** mode (W + D = (1, 1)) so each axis
reaches its own top speed independently. Chosen over `AddForce` + drag because there top speed and
drift distance depend on each other and are hard to tune. Knockback still works: it gets eased
back toward the target.

### Camera: Cinemachine, no script
- A `CinemachineCamera` with a **Position Composer** follows the Sub; the Main Camera only has a
  `CinemachineBrain`. The view size is set on the Cinemachine camera's **Lens** (Orthographic Size 9),
  not on the Main Camera, because Cinemachine overrides it.
- Damping gives a slight delay; **Lookahead** shifts the view toward where the sub is heading.
- Screen shake is **Cinemachine Impulse**: a **Cinemachine Impulse Listener** extension on the `DiveCamera` (and the
  Sub's `AimCamera`), and code sends the shakes (`Claw.Effects.cs`). A camera without a Listener ignores them.
- Between rooms, a `CameraDirector` keeps the camera inside the sub's room and switches to a door view at doors
  (section 9, "Camera between rooms"). It adds the `CinemachineConfiner2D` and the DoorCamera itself at start.

### Hull faces movement, one turret aims (team decision, may change)
- The hull faces the direction the sub is actually moving sideways (velocity, not input): when
  reversing, it turns once the sub has slowed and starts moving the other way. A small speed
  threshold (`facingSpeedThreshold`) prevents flickering near standstill. Knockback can flip the
  hull, which is accepted. Only the hull sprite flips; collider and turret are untouched.
  Everything under the hull art (the lights) is built for facing right and mirrored in code when it flips: x
  position and angle. A 2D spot light reads only its rotation, so a negative scale can't turn its cone around.
- **Exception, on the rope:** while the player pulls (keys pointing at least a little away from the creature), the
  hull faces away from the creature, so a yank back doesn't turn the sub around. Without keys it follows its
  movement again, also when it's dragged toward the creature. While pulling, the hull and weapon art also shake
  together, harder the more the rope pulls back (`pullShake`). Only the art moves, not the body or the turret
  itself, so aiming, firing and the fight don't change.
- One turret shows the weapon left click would fire (the active slot's selected weapon); the weapon art is not
  mirrored when aiming left.
- Weapon sprites point down with the mount at the canvas center: turret at hull center, art angle -90°.

### Weapon slots: stun and extraction (team decision, may change)
- The sub has **two slots**, stun and extraction, each with `Submarine.WeaponsPerSlot` (2) weapons.
  - **Q** is the stun slot's key, **E** the extraction slot's. The first press makes that slot active, with the
    weapon it used last. Pressing the same key again switches to the slot's other weapon.
    Each slot remembers its own pick.
  - **Left click** fires the active slot's selected weapon: a click fires a projectile (stun); the claw
    (extraction) is held and aimed, see below. Right click is reserved.
- A weapon's slot is its `WeaponData.kind` (`Stun` or `Extraction`): one fact, so a weapon can't say it is one kind
  and sit in the other slot. The sub logs an error for a weapon in the wrong slot on its prefab, and the base's
  weapon picker only offers weapons that fit.
- `Submarine` holds one array per slot (`stunWeapons`, `extractionWeapons`), the selected index of each and the
  active slot, and writes all three into the `RunState` for the HUD.
- Switching weapons skips an empty place. The extraction weapon can't be changed while aiming or while its claw is
  out (switching to the stun slot is still allowed).
- The two stun weapons share one cooldown, so switching can't be used to fire faster. The claw has its own
  cooldown, and only one claw can be out at a time.
- **Firing the claw is a commitment.** With the extraction slot active, hold left click. Two times decide what happens:
  - After `aimShowTime` (0.05 s) the camera zooms in and the arc appears: a curved paper gauge around the aim
    (`WeaponData.aimArc` wide, 45°; `aimArcRadius` from the turret). Tiny on purpose, so aiming feels instant.
  - Moving the mouse aims inside the arc only, and the cursor itself can't leave the arc's cone (every point
    between its two edge directions, at any distance): pushed past an edge, it is moved back onto it, just as far
    from the turret (`InputReader.MoveAimCursor`). Letting go fires, but only once the click was held for
    `fireHoldTime` (0.25 s). Letting go sooner just ends the aim, so a stray click never fires the claw.
  - Holding while the claw is still out starts the aim as soon as it is back.
- **The shot is "committed"** (`Submarine.IsClawShotCommitted()`) from the start of aiming until the claw latches,
  or comes back empty: the sub only reaches `aimingSpeedFactor` (0.3) of its top speed and can't dodge. Normal
  controls come back the moment it latches (`Claw.HasLatched()`), because the tug of war needs them.
  Losing control (pause, end of dive) or switching to the stun slot drops a held aim without firing.
- The arc is a `LineRenderer` on a child of the Sub (not of the Turret, which rotates), with Use World Space off, so
  it moves with the sub without being redrawn; it is drawn once when aiming starts.
- **Look:** a strip of paper with ink tick marks, in the style of the HUD's paper tags (`Art/UI/aim_strip.png`
  through the `AimGauge` material, Sprite-Unlit so it stays readable in the dark). The LineRenderer stretches the
  picture from end to end, so a wider `aimArc` only spreads the ticks out. The strip is bent a little in and out
  (`AimArcWobble`) so it isn't a perfect curve. A rust pointer (`AimPointer`, `aim_pointer.png`) slides along the
  outside to show the aim. Both draw above the creatures (Order in Layer 20 and 21).
- **While aiming, the camera zooms in.** The Sub prefab has an `AimCamera` child: a `CinemachineCamera` with no
  target and no Position/Rotation Control, so it simply rides along as the sub's child. It has a smaller Lens and a
  Priority above the DiveCamera, and the sub only switches it on while aiming, shifted `aimCameraLead` toward the aim.
  Cinemachine blends in and out; the blend times are in the Brain's **Custom Blends** asset (`AimBlends`), not the
  Default Blend (2 s, kept for switching views at the base). The sub never touches the DiveCamera.

### Weapons stun, they never kill (team decision)
- Enemies have a **stun meter**. Each hit fills it by `WeaponData.stun`; when full, the enemy is
  stunned for a while. Tougher enemies need more hits. Weapons deal no damage to enemies.
- What the player sees: a **Stun Meter** bar under the body (the `StunMeterBar` prefab, a child of the enemy's
  root) fills as hits add up. It is drawn like a HUD bar on its paper tag, with the same art and sizes
  (`paper_card.png` 9-sliced, an ink box, ink hatching from `pencil_hatch.png`), so a look change to the HUD's
  tags or bars means one here too. While stunned the
  hatching turns the stamp colour and drains as the stun wears off,
  so it also says how long is left to latch the claw on, and a switched-off child named **Stun Effect**
  (`stun_effect_0000` prefab, looping) plays on the creature, placed by hand like the Surge Shine. On the rope or
  sinking neither shows: the stun no longer counts there. Both are optional per prefab.
- **Creature animation (frame by frame, in code, no Animator):** the `Enemy` component's **Art Parts** list has one
  entry per drawn part (one for a crab, five for a worm): its SpriteRenderer, **Idle Frames** (looped all the time,
  also on the rope and sinking), **Attack Frames** (played once when the species calls `PlayAttackAnimation`: the
  coral when it shoots), a **Stunned Sprite** (while stunned) and an **Extracted Sprite** (for good once the core is
  out, while it sinks: for the part that carried the core). Extracted beats stunned, stunned beats attack, attack
  beats idle; anything left empty keeps the prefab's picture.
  **Being hit is a tint, not a picture (team decision):** a weapon hit tints every part `hurtColor` (the same red as
  the sub's hit blink), fading back over `hurtTime`, while the animation keeps playing. A hurt picture would have
  stopped the animation for that moment, so the artist's `*_hurt.png` files are not used.
  **The tint must fade between gun shots:** `hurtTime` (0.2 s) stays shorter than the Gun's `fireCooldown` (0.4 s,
  0.3 s with Rapid fire), or a creature under fire stays red the whole time. That is why the Gun was slowed from
  0.2 s (team decision); its `stun` stayed 8, so stunning with the Gun takes twice as long as before (a crab about
  2.4 s of hits, a fish about 1.2 s).
  **Frames Per Second** sets the speed. Each creature starts its loop at a random point, so a room of crabs doesn't
  move in step. The art is drawn on 600×600 canvases that line up frame to frame; import: Sprite (Single), 100 pixels
  per unit, High Quality compression; the coral's pivot is (0.53, 0.23), at its root on the rock.
  - Crab: idle = its 3-frame claw loop (it always looks ready to attack). Fish: idle = its 3-frame swim. Coral: idle
    = one picture, attack = 3 frames. Worm: the head, the core segment (body2) and the tail loop 3 frames. The two
    plain segments (body1 and body3) both use the `worm_body1` pictures (normal, stunned). `worm_body3.png` is
    the core segment after extraction (an empty socket): body2's Extracted Sprite.
  - **Attack frames that follow a move:** a species whose attack must match its own movement picks the frame itself
    with `ShowAttackFrame` (stunned and extracted pictures still win). Crawler: idle = `crawler_sprite` 3 frames;
    attack = `crawler_attack_0000-0007`: the first Wind Up Frames (3) spread over the wind-up and hold during the aim
    lock, the last (landed) shows during Land Pause, the ones between spread over the flight, however long.
  - **Motion drawn into frames is cancelled (team decision):** the artist draws a whole move inside the canvas (the
    crawler's leap rises up the picture and ends upside down on a ceiling). Where the code already moves and turns
    the body, the drawn motion must go, or the art slides off its collider and lands on its back: each such frame
    gets a custom **Pivot** in its import settings, on the creature (its drawn area's centre lined up with the idle
    frame's), and frames drawn upside down are shown turned over in code (flipX + flipY; the crawler's Upside Down
    From Frame, 5). Check every new creature's attack frames for this before wiring them in.
- `HitInfo` carries `Damage` (used when enemies hit the sub), `Stun` (used by the sub's weapons)
  and `Push` (knockback). Every hittable object implements `IHittable.Hit(HitInfo)` and decides
  what the hit means for itself.

### Run state and HUD
- `RunState` is a ScriptableObject asset (same pattern as `InputReader`): one shared asset holding the
  current dive's hull, oxygen, salvage, depth, equipped weapons, selected slot, extraction progress, and what
  the HUD needs to show reloading (each slot's cooldown as 0 to 1, whether a claw is out, the mouse position).
  Its values are not serialized (they exist only while playing). `StartRun()` resets them when a dive
  starts: `GameFlow` → `Submarine.StartRun()` (the sub holds the starting hull, air and weapons) → `RunState`.
  Until then they hold the previous dive's values, so nothing reads them at the base.
- The `Submarine` is the only writer of `RunState`; the `Hud` only reads it, every frame (polling).
- Oxygen (team decision): drains 1 per second from `maxOxygen` (seconds of air), only while the player
  controls the sub. At 0 the sub is destroyed. Depth is display only: meters below y = 0.
- UI uses **UI Toolkit** (team decision): layout in UXML, looks in USS, values set from C#.
  Screens find elements by the names in their UXML, kept as constants at the top of the script.
  This is the one accepted place for name lookups (UI Toolkit works that way).

### Extraction: stunned core → tug of war → creature sinks and crumbles (team design)
- The harpoon/claw is the extraction slot's weapon (`WeaponData.kind = Extraction`), fired with left click while
  that slot is active (E).
  Only one claw can be out at a time.
- Looks come from the weapon, so every extraction weapon shares `Claw.prefab`: the claw shows the weapon's
  `clawSprite`, the turret its `turretEmptySprite` while the claw is out, and a `chainSprite` replaces the plain
  line with chain pieces laid along the rope (one every `chainSpacing`, from `chainClawGap` behind the claw's grip).
  Once the claw stops flying it turns (at a limited speed) to hang along the end of the rope, but never more than
  90° from pointing straight away from the sub; the drawn rope always ends at the claw's back. All only looks.
  A weapon without chain art can use a slice of its own tip as the rope (the Harpoon's shaft).
- The rope is tied to the mouth of the empty barrel (`ropeStart` along the aim) and never drawn further in; the
  chain ends exactly there (whole pieces from the claw, one last piece fitted to the mouth). The claw reels back to
  where the loaded weapon draws it (`muzzleDistance`).
  So while a claw is out the rope limits the turret (`Claw.LimitAim`): straight at the claw while the rope is tight
  (always while flying and reeling), only as far as the slack allows otherwise. Q / E do nothing until it's back.
  The duel still measures the rope from the sub's center; the drawn rope leaves out the piece inside the turret.
- Drawing order, back to front: hull 0, rope 1, claw 2, carried core 3, weapon on the turret 4, sparks 5.
- The flying claw passes **through** enemy bodies and reacts only to a **Core** (weak point: a child
  collider on the `Core` layer, no script). Stunned enemy's core = latch, but only if this claw can hold it
  (see "Claw kinds" below). Awake enemy's core, a core this claw can't hold, a wall, or `clawRange` reached =
  miss, reel back empty.
- **Claw kinds (team decision):** each extraction weapon has a `WeaponData.clawKind` (`ClawKind` enum, next to
  `WeaponData`), each species an `EnemyData.extractedBy`; the claw latches only when they match
  (`Claw.OnTriggerEnter2D`, `Enemy.GetExtractedBy`). Harpoon = most creatures (fish, coral); Hook = crabs and worms
  (Crab, CrabV2, CrabV3, Worm). A new claw that holds another group: a new `ClawKind` value, set on the weapon and
  on those species. There is no "wrong claw" cue yet: the claw bounces off like it does off an awake core.
- Latching starts a `TugDuel` and puts the enemy in the `Tugged` state: its own AI stops, its stun no longer
  counts, and only the duel decides how it ends. The experience we want (team design): a short boss fight, won by
  reading the creature and not by overpowering it. With correct inputs the player always stays in control.
- **The sub keeps its normal controls.** The rope has a fixed length, the distance at the moment of latching
  (at least `minRopeLength`). Past that length it pulls the sub back like a spring, and it can't stretch past
  `maxStretch`. While the player pulls away, the sub recovers faster (`recoveryBoost`).
- **Creature speed along the rope = the player's pull + an offset.** The pull comes from the keys, not the sub's real
  speed, so pulling can change the rope's length. By default the offset is `steadyOffset`. `letGoSpeed` is taken off
  while the player isn't pulling, so letting go loses within about 3 seconds.
- **The tug bar follows real movement, but only new ground:** how far the core moved along the rope while the rope is
  tight. It starts half full. Full = core torn out, empty = the creature breaks free (`distanceToWin` each way).
  **A wall can't stall it (team decision, after playtest feedback):** the rope is a straight line, so it can drag a
  creature into a wall between it and the sub, where it stops while the time limit runs out. So toward the sub the
  bar counts the larger of the real movement and what the duel asked for (the creature's speed along the rope); the
  creature stays pinned against the wall but loses ground as in open water. Not during a charge (it moves freely) or
  while the coral still holds on to its rock (`Enemy.IsHoldingOn`). Away from the sub only real movement counts, so a
  wall behind the creature still costs the player nothing. While the player pulls, the core slipping back costs nothing (the duel remembers how far it slipped), and
  coming back to that old ground gains nothing. So the player is never punished for doing the right thing, and the
  back and forth never earns free progress. Slipping back costs bar only while the player isn't pulling, or during a
  missed surge (from `TugMoment.SurgeHit` until the creature eases off).
- **Time limit:** a creature's `TugProfile` can give the player `timeLimit` seconds (0 = no limit). The clock never
  pauses, and when it runs out the creature breaks free, the same as an empty bar. So the bar says how well the
  player is doing, and the clock keeps the pressure on: a passive or sloppy duel runs out of time.
- **Phases:** a creature's `TugProfile` lists its phases, played in order with `steadyTime` of steady pull between
  them. A phase decides how the creature moves until it ends, so adding one never changes `TugDuel`.
- **Drummer phase:** small tugs bring the back and forth, and need no key. Then a surge: the creature glows red, a dodge
  in the last moment (`dodgeWindow`, any direction) pulls it in, and a miss or an early dodge lets the surge hit.
  The cue to dodge is a shine on the creature (`TugMoment.SurgeShine`, played by `Enemy.PlayTugShine` on a
  switched-off child named **Surge Shine**, placed and sized by hand on each prefab because each species' art differs). It is timed
  from the window, not from the glow: it plays 0.15 s before the window opens (`ShineBeforeWindow`), because nobody
  presses sooner than about 0.2 s after seeing it, and a new player can take up to about 0.6 s. So a player who reacts
  to the shine always lands in the window, as long as `dodgeWindow` is at least 0.45.
  Dodged surges are how the player wins (a Crab takes 2, a Worm 4), because holding alone gains very little. Tired
  ends the phase, only if the last surge was dodged. A surge waits until the dodge will be ready for its window.
- **Charge phase:** the creature stops and glows purple while it aims at the sub, then its aim locks and it rams in a
  straight line past that point, ignoring the rope (a free move: the only time the creature may swim toward the sub on a
  slack rope). The answer is to get out of its line, not to pull: swimming is enough, a dodge makes it easy. A hit
  shoves the sub and takes `hitCost` of the bar directly. A miss leaves it dazed: it barely fights while dragged in,
  the bar fills by `dazedReward` on top, and its time only runs while the rope is tight. Both answers' kicks reuse
  the dodge and surge kicks. A hit is real contact between the creature's colliders and the sub's. From the wind-up
  on, the phase asks the creature to aim at its target (`HasAim`, `GetAimPoint`): the worm swims around like a snake and charges head first, the crab doesn't turn.
- The dodge (Space) is a burst of speed on a cooldown, with no immunity. It only pulls the creature when it answers a
  surge: a free pull would let mashing win. Dodging away from the creature pulls it furthest, because the rope stays tight.
  It leaves afterimages (only looks, `Submarine.Visuals.cs`): `dashAfterimageCount` tinted copies of the hull, left
  `dashAfterimageInterval` apart along the dash, each fading over `dashAfterimageFadeTime`. The copies are scene
  objects of their own (not under the sub) so they stay behind, and are reused dash after dash. It also throws
  `dodgeBubbles` bubbles out behind the sub.
- The rope is only looks (`Claw.Rope.cs`): it follows the real distance and never pulls anything. It doesn't collide
  with walls.
- On success `Enemy.Extract()` returns `EnemyData.salvageAmount`. The creature doesn't flee (team decision): the
  lifeless body sinks slowly (`EnemyData.sinkSpeed`) and crumbles to dust over `EnemyData.fadeTime` seconds, then
  is destroyed. It darkens to a burnt colour in the first half and fades out over the whole time, while ash specks
  and a few embers drift up off it (`Effects.Ash`). Walls still stop the sinking body; nothing else touches it
  (every collider's `excludeLayers` = all but Walls), so the sub swims and shoots through it, and hits are ignored.
  The coral comes off the rock for good. **The worm falls apart first** (team decision, `Worm.SinkMovement`): for
  `limpTime` (0.5 s) it sags as one body (middle droops `limpSag`, ends drawn in, parts turned along the curve),
  then it cracks: every part drifts apart (`crackSpread`, slowing in the water), tumbles (up to `crackSpin`) and sinks
  at its own speed (Sink Speed ±30%). Each part stops on rock by itself; `fadeTime` counts from the extraction, limp
  included. Ash comes off each drawn part, not the box around the whole creature. The claw reels the salvage back
  and calls `Submarine.AddSalvage()` on arrival. On the way back the claw holds the core's art
  (`Claw` → Core Sprite, `Art/Projectiles/core`) at its tip: a child of the claw, only looks, gone with the claw.
- Salvage is a single number in `RunState` (salvage types per zone come later); the HUD shows it top right as
  the same core art plus the number (the image is set in `Hud.uss`, `.core-icon`), and
  the extraction meter while latched, with the seconds left when the creature has a time limit
  (blinking red in the last 3).

### Enemy species extend `Enemy` by overriding movement only
- `Enemy` holds everything shared: AI states, stun meter, attacking, colors. Species override
  `IdleMovement`, `ChaseMovement`, `StunnedMovement`, `TugMovement`, `SinkMovement`, `RecoilAfterAttack` (and may extend
  `Awake`/`FixedUpdate`/`Update`), and `PoseTugArt` for their own looks on the rope. The defaults are what the crab uses.
  For their own attacks they may call `ShowAttackWarning` (tint toward a warning colour, off the rope) and
  `ShowAttackFrame` (hold one attack frame instead of playing them by time).
- `Enemy` finds its moving body with `GetComponentInChildren<Rigidbody2D>()` (itself for the crab,
  the first child for the worm) and colors all child SpriteRenderers, so multi-part enemies work.
- **Worm** (team design): it does not chase. Once it notices the sub it runs random maneuvers with
  instant turns: Straight, SnapTurn, Loop, Encircle (circles around the sub), CutOff (crosses the
  sub's predicted path), Leave (may go off-screen). If it is beyond `returnDistance` when picking,
  it always picks CutOff, so it keeps coming back.
- Worm body: the root has no Rigidbody. Every part is Kinematic (the head is made Dynamic only while stunned, see
  below); the parts behind the head are placed along the recorded path of the head (`trail`), `segmentSpacing` apart,
  like train cars. Any part's collider routes hits to the `Worm` through `GetComponentInParent`.
  Parts only rotate to face along the path; they are never flipped (team decision).
- **The worm swims through walls** (team decision: its maneuvers look good that way, and the same maneuvers bumping
  along rock would look stupid). A Kinematic head ignores walls, so swimming stays Kinematic.
  From the moment it is **stunned until it dies**, the worm stays out of rock (team decision): a core inside a wall
  can't be extracted (the claw hits the wall first), and a worm dragged through rock on the rope looks wrong.
  Stunned, `Worm.StunnedMovement` handles it:
  - any part in a wall (`IsAnyPartInWall`, Walls layer): it keeps gliding at `stunnedEscapeSpeed`, still Kinematic,
    turning toward the sub (who is in open water), until the whole worm is out;
  - clear of walls: the head is Dynamic, so hits push it around but walls stop it, and the body follows the head's
    path, so the parts and the core stay out too.
  On the rope every part stays Kinematic and placed exactly (walls and the sub mustn't shove it), so each step it
  checks the walls itself (`LimitMoveByWalls`, a cast of the part's collider): a part stops at rock and the rest of
  its move slides along the wall, lined up (the hooked part first, the rest behind where it really got to) or
  swimming (the head, and the body on its trail). The bar still counts a pull into a wall between the worm and the
  sub (`TugDuel`). A part already inside rock when the tug starts moves freely until it is out.
  Every other movement hook sets the head back to Kinematic (`SetHeadPassesWalls`). After extraction the dead
  worm stays out of rock too: each falling part checks the walls itself (`MovePartUnlessWall`).
- Worm on the rope is lined up: the trail is not used. The duel moves back and forth along one line, so the trail
  would fold back on itself and the core would move against the duel. Instead the hooked part moves exactly as the
  duel wants, and the other parts line up behind it with the head away from the sub. Its art swims like a snake
  (`PoseTugArt`), and the rope's end swings along (`GetHookArtOffset`, drawn by the Claw through
  `Enemy.GetHookPosition`); the duel still uses the real core.
- Worm on the rope is swimming while the phase aims at a point (a charge) and for a big turn (over 90°): the head
  swims a path, a short curve of fixed radius that runs without a corner into a straight line at the target, and the
  body follows its trail, so it never spins around its middle. The path is planned again each step from the head, so
  it follows a moving target (the sub during the wind-up) and keeps its shape for a still one. It swims the curve at a
  fixed bend speed; on the line it takes the duel's speed when that points ahead (the charge) and creeps while it
  still aims, so turn and charge flow as one move. Its speed always changes smoothly, and it can't swim backward. It
  lines up again once it no longer aims and faces away from the sub. The turn moves the real core along the trail,
  so it tugs the rope a little. The trail restarts from where the parts are when the duel ends.
- Worm drawing order is set in code: the head keeps its Order in Layer, each following part is one
  lower. A Sorting Group on the root keeps all parts together relative to other objects.
- **Crawler** (team design): it always walks on the rock and attacks by leaping across the room.
  - **The rail:** it walks along the outline of the rock it stands on: the points of the rock's collider (a cave
    wall's `PolygonCollider2D` path, or a greybox `BoxCollider2D`'s corners). Walls are generated, bumpy polygons, so
    walking with physics or ray-feeling would snag on bumps and fall off corners; on the outline it can't. Its body is
    Kinematic and placed every step at Foot Height off the rock, feet toward the rock; the feet's direction is
    measured over a short stretch of the outline, so it turns smoothly around corners. Which side is water is
    decided by a vote of test points along the outline. Parts of the outline buried under another rock (where two
    rooms' walls overlap by a cell) are closed: it turns around there. At the start it snaps onto the nearest wall.
  - **Idle:** patrols (walk a while, stop, sometimes turn around). **Noticed:** it stalks, like the worm it never
    goes straight at the sub: it picks a spot on its wall at a random distance from the sub (Perch Distance), walks
    there, stops facing the sub, picks again; it picks again on the way if the sub moved so much the spot is no good.
  - **The leap:** standing at its spot, cooldown over, with a clear shot (sub within Leap Range, no rock between,
    the line beyond the sub hits walkable, unburied rock within Leap Range, so never out through a door): a
    wind-up (orange, aiming as the sub moves), an aim lock (red: the sub's position now is where it flies), then a
    straight flight through that point **until the line hits rock: that is the landing, so it always lands on a
    wall**. Its feet turn toward the landing wall on the way; that wall's outline becomes its new rail. If the shot
    is gone at the lock, the leap is called off. The telegraph and the locked aim keep it answerable by moving or
    dodging.
  - **It never bumps the sub (team decision, after playtest: a solid leaping crawler carried the sub along):** its
    colliders ignore the Player layer, and every physics step it checks the overlap with the sub's collider itself
    (`ColliderDistance2D`) and calls the shared `TryAttack` (damage, push away from its centre, cooldown, not while
    stunned). On the wall and in the air alike; a hit doesn't stop a leap. Weapon shots are triggers and still hit it.
  - **Stunned (team decision):** on the wall it clings where it is. Shot out of the air it goes limp there (the body
    turns Dynamic: it drifts a little, walls stop it, hits push it). Awake again in open water it flies straight to
    the nearest wall (the leap's flight, no wind-up, not an attack).
  - **Animation:** the leap picks the attack frame (`Enemy.ShowAttackFrame`), see "Creature animation" in section 8.
    The art faces where it walks by flipping the picture, and **what sits on the art goes with it**: the cores
    (children on the Core layer) and everything under Visuals (Stun Effect, Surge Shine) have their x mirrored, so
    the claw latches where the gem is drawn. Not for the upside-down jump frames: they last a moment in the air,
    and moving a core then would jolt the rope in a duel.
  - **Extraction (team design), the Hook either way:**
    - Stunned in the air (floating): a free pull, like the fish and coral. `Enemy.GetTugProfile` is virtual and
      the crawler returns its **Air Tug Profile** (e.g. `CoralTug`) while it isn't on a wall.
    - Stunned on the wall: its data's Tug Profile, and it walks its rail during the duel. The duel's speed along
      the rope becomes a walk along the wall that changes its distance to the sub the same way: getting away it
      walks fast enough to match (up to about 3× along a wall that runs across the rope); dragged in it only
      takes the part along the wall, so it settles at the spot closest to the sub, where the duel's wall rule
      still counts the player's pull. It keeps facing the way it did when caught: turning round would swing the
      hooked core to its other side (see the next point), which the duel would count as the core moving.
    - **Its charge is its leap:** through the charge's wind-up (the duel's purple glow and effects) it crouches;
      when the charge starts (`Enemy.IsTugMovingFreely`, passed in by `MoveInTug`) it leaps along
      the charge's line to the first rock and flies on to that wall whatever the duel says meanwhile. While it
      flies it counts as holding on (`IsHoldingOn`), so the bar only counts where it really goes. A leap past the
      rope's length yanks the sub along (team decision: the rope's normal max-stretch rule). A ram is judged by
      `Enemy.IsTouching`, which also counts an overlap, since the crawler never makes contact with the sub.
    - Extracted, it lets go (Dynamic) and sinks, walls stopping it.
  - **Every jump** (attack, the charge on the rope, flying back to a wall) plays the same take-off: the splat
    (`Audio/Crawler_Jump_Sound`, from an AudioSource on the prefab), a puff of bubbles kicked back against the jump
    (`Effects.Play(Bubbles)`) and a wake of bubbles along the flight (`Effects.Trail`). One place: `TakeOff`.

### Hull and destruction
- `Submarine` implements `IHittable`: `Hit()` subtracts `Damage` from the hull, adds `Push` to the
  velocity, then the sub is invulnerable for `invulnerableTime` (the hull blinks, tinted red by `hitBlinkColor`
  right after the hit and fading back to normal by the end, like the hits in the Air & hull tutorial).
- Low hull shows on the sub itself (only looks, `Submarine.Visuals.cs`): below `leakBelowHull` (35%) the hull art
  changes to **Hurt Hull Sprite** (`Art/Submarine/hurt_submarine_sprite.png`, same size and pivot as the normal
  art) and air leaks out of a crack. One threshold for both, so the sub looks damaged all at once; a refilled hull
  shows the normal art again.
- **Deep lamps** (only looks, `Submarine.Visuals.cs`): the sub's five spotlights (`deepLamps`) are off at the
  surface and brighten as it goes deeper: from `lampsOnDepth` (40 m) to fully on `lampsFadeDistance` (10 m) lower,
  dimming the same way on the way up. Each lamp's full brightness is its own Intensity on the prefab. The warm
  light in the viewport is not in the list, so it is always on. A new lamp that should only shine deep down must
  be added to `deepLamps`.
- Contact damage is detected by the **Submarine** (`OnCollisionEnter2D` + `OnCollisionStay2D`), which calls
  `enemy.TryAttack(sub, contactPoint)`. The enemy decides: not while stunned, once per `attackCooldown`,
  pushes the sub away from the contact point, then `RecoilAfterAttack` (crab bounces back, worm doesn't).
  Why the sub and not the enemy: Unity sends collision messages to the object owning the Rigidbody2D,
  which for multi-part enemies is a part, not the enemy's main script. The sub always receives them.
- The hull value lives in `RunState` and is shown by the `Hud`.
- Destruction (hull 0 or air 0) is decided only in `Submarine`. `GameFlow` notices it by polling
  `sub.IsDestroyed()` and ends the dive; `sub.RanOutOfOxygen()` tells it which of the two it was.

### The live sub is reached through `Submarine.Current`
- The Submarine sets the static `Submarine.Current` in `OnEnable` and clears it in `OnDisable`
  (which also runs when Play mode exits, so it never points to an old sub with domain reload off).
- Enemies read it to know whom to chase; `GameFlow` reads it to control the sub; `BaseScreen` reads it
  for the weapon picks. Kept: there is no `Game` class to move it to.
- `Enemy` finds its own SpriteRenderer with `GetComponentInChildren` (art on the `Visuals` child),
  so an enemy prefab only needs its `EnemyData` assigned.

### Input
- `DepthsControls.inputactions` defines only Depths' actions (map `Sub`: Move, Aim, PrimaryFire,
  SecondaryFire, Dodge, StunSlot = Q, ExtractionSlot = E; map `Menu`: Pause = Escape, Map = M); Unity
  generates the type-safe `DepthsControls` class.
- `InputReader` (a ScriptableObject asset in `_Depth/Settings`) is the only class that touches the
  Input System. Scripts that need input get it through an Inspector field, set once in their prefab.
- Methods mirror the old `Input` class: `GetMove()`, `GetAimScreenPosition()`,
  `PrimaryFirePressedThisFrame()`, `SecondaryFirePressedThisFrame()`.
- Input is switched on and off explicitly with `EnableGameplayInput()` / `DisableGameplayInput()`.
  The asset does not enable itself: the Input System disables all actions when Play mode exits, and
  with domain reload disabled the asset's `OnEnable` never runs again. The `Submarine` switches input
  on only in `SetPlayerControl(true)` and off in `SetPlayerControl(false)`, `OnDisable` and when destroyed.
  Pausing takes control away through `GameFlow` (`SetPlayerControl(false)`).
- The `Menu` map (Escape, M) is separate so it stays on while the `Sub` map is off. `GameFlow` switches it on
  in `Start` (`EnableMenuInput`) and off in `OnDisable`, and polls `PausePressedThisFrame()` and `MapPressedThisFrame()`.

### Base and dive share one scene (team decision)
- The base is the surface of the world (water surface at y = 0): land, shore, the big sub, and the
  player's real Sub prefab sitting at the surface. The dive happens below. Nothing loads between base
  and dive, so the player never leaves the place: the launch is one seamless move.
- **The sea surface at the base is two copies of the same water art** (team decision): `Water Surface` (Order -5,
  opaque) is the water behind everything; `Water Surface Front` (Order 30, about 45% see-through) lies over the sub
  and the rocks, so whatever is below the waterline looks under water and the foam lines cross the sub. Neither
  alone works: behind, the sub floats in front of the sea; in front and opaque, it hides the sub. Change the art or
  the tiles' positions in both copies.
- **Sky and fog at the base** (`BaseAtmosphere`, on the Base object): a gradient sky instead of the camera's flat
  colour, and soft fog bands between the painted layers, so the far ones fade back and the menus and the sub stand
  out (team decision: the layout stays, only the background changes). Each fog band sits between two layers by its
  Sorting Order (far mountain -15, land strip -10, pier -6, sea surface -5): Far haze -12, Near haze -8, Water mist
  -4. Drawn in code (no pictures), rebuilt from the Inspector settings and shown in the editor too; nothing is
  saved in the scene. The fog sways slowly while playing.
- **Shore lights** (`ShoreLights`, on the shore picture `surface_spawn`): each coloured bulb painted on the towers
  gets a coloured 2D point light (it lights the tower, the fog and the sky) and a soft glow, twinkling gently. The
  bulbs' places are typed in as pixels of `surface_spawn.png` (from its top-left): **if the artist moves a bulb in
  the picture, change its Pixel too.** Made in code like the fog, shown in the editor, never saved in the scene.
  The same component gives the house **warm, steady lights from its door and windows**: the picture shows the house
  from the side, so they face left and right, out of sight. Each house light sits just past one edge of the house
  (pixels again): a warm 2D light that spills onto the ground and a tall glow drawn **behind** the picture, so it
  peeks out around the edge.
- Camera: four `CinemachineCamera`s. `ShoreView`, `LoadoutView` and `SceneryView` stand still (no target) and are
  children of the `BaseScreen` object; `DiveCamera` follows the Sub. `SceneryView` shows the shore to the left of
  the sub (home) with no menus. It is **the first view when the game starts** (also behind the main menu and the
  intro, and after a new journal); a paper arrow in the middle of its right edge (`paper_arrow_right.png`, "To the
  Sub") glides to the shore view. A scene reloaded after a dive starts on the shore view instead, where the
  sub came back (BaseScreen tells them apart by GameFlow's first phase: MainMenu or Intro = the game just started).
  The shore view's arrow in the middle of its left edge (`paper_arrow.png`, "Back to Shore") goes back to the
  scenery. It is optional: without it assigned, the game starts on the shore view and its arrow is hidden. Switching view = raising one camera's
  **Priority**; the `CinemachineBrain` blends position and zoom (Default Blend: Ease In Out). No camera script.
  The launch's blend (LoadoutView → DiveCamera, 5 s, about as long as the launch) is in the Custom Blends
  asset (`AimBlends`), so the camera eases onto the sub while it glides down instead of snapping to it.
- Launch: GameFlow builds a path and the sub glides along it (`SetAutoPath`), speeding up and slowing down
  no faster than its own acceleration allows. The path is a curve (a Bezier curve, `Launch Bend` sets how round)
  from the sub's spot at the base to the sea door (the DiveDirector's `GetSeaDoor`: the top tutorial room's top door,
  or the entrance's top door without a tutorial), arriving straight down so the sub passes the door without touching
  its walls, then straight down `Launch Landing Drop` units to the landing.
  The player takes over once the sub has stopped there. Selecting GameFlow draws the path in the Scene view.
- Returning to the base (the results popup's button) fades out and reloads the scene. That resets everything
  and starts at the shore view.
- Chosen over two scenes (Base + Dive): hiding a scene load seamlessly needs the sub and camera matched
  across the load, additive loading with objects moved between scenes, or a fade (not seamless).
  Cost: base and dive live in one scene, which grows over time; fine for a 2D prototype.
- Weapon picks: the weapon picker lists `BaseScreen.weaponChoices` (assets; planned: replaced by `GameDatabase` + unlocks).
  A pick goes straight into the sub with `Submarine.SetWeapon(slot, weapon)` and shows on its turret.
  The loadout is remembered between visits (see the Profile decision): the scene reload resets the sub to
  its prefab, so `BaseScreen` puts the saved weapons back on it before showing the slots.
  The loadout view shows one slot button per weapon of each slot (the weapon's turret sprite and name);
  clicking one opens a pop-up picker listing only the weapons whose kind fits that slot.
  A weapon is never on the sub twice: in the picker, the weapon already in that place is "Equipped" and can't be
  clicked, and one in the slot's other place swaps places with it ("Swap places", or "Move here" if this place is
  empty).
- Buttons use `button.clicked += Method` (the first event in the project): a button has no value that
  can be polled. The slot and picker buttons use a lambda (`() => OpenPicker(slot)`) so each knows its slot or weapon.

### GameFlow owns the flow; screens and the sub don't (revised)
- `GameFlow` is a normal **scene object** (one per scene with a sub; there is a prefab), reached through
  `GameFlow.Current`. It owns the phase and every move between phases, who controls the sub, when the
  run starts, the screen fade and the reload. Its Inspector holds the launch and fade settings and
  **Skip Base** (for test scenes without a base).
- The `Submarine` doesn't know GameFlow exists. It offers small "how" hooks (`SetPlayerControl`,
  `SetAutoSteering`, `StartRun`) and a read-only `IsDestroyed()`, which GameFlow polls. It starts **without**
  player control, so it never acts on its own.
- Screens only read the phase and ask: `BaseScreen` is open only AtBase and asks `StartDive()`; when the
  phase changes it closes itself and switches its cameras off (that is what starts the camera blend). The
  `Hud` hides itself during MainMenu, Intro and AtBase. GameFlow draws the fade itself (`Fade.uxml`), so fade timing and drawing
  can't drift apart.
- Startup needs no tricks: Unity runs every `OnEnable` before any `Start`, so in `GameFlow.Start` the sub
  is already registered. Every scene load fades in from black.
- **Why revised:** the first version made GameFlow create itself (`[RuntimeInitializeOnLoadMethod]`,
  `DontDestroyOnLoad`) so it would work in any scene. That forced a hidden Awake/Start handshake
  (`EnterBase` in `BaseScreen.Awake`, `SubSpawned` in `Submarine.Start`), a default phase that secretly
  meant "no base", and calls in both directions (the sub called `GameFlow.EndDive()`). The flow was spread
  over four files and hard to change. Before that, the sub itself had Player/Parked/Autopilot modes and the
  launch timer. Both versions broke the "one job per class" and "knowledge points one way" rules.
- **Cost:** every scene with a sub needs the GameFlow prefab (Skip Base ticked if there is no base).

### End of dive: results popup, then back to the base
- A dive ends in one of four ways (`DiveEndReason`): the sub comes back to the level's entrance
  (`ReachedExit`), the hull breaks (`HullDestroyed`), the air runs out (`OutOfOxygen`), or the player
  chooses END DIVE in the pause menu (`EndedEarly`). `GameFlow` decides it and remembers the reason; the
  screens read it with `GetDiveEndReason()`.
- After the dive ends (`DiveEnding`), the player loses control (no steering, firing or air use) and there is
  a short pause (`endDelay`). Then the results popup opens (`Results`) and the game waits: nothing fades or
  reloads until the player clicks RETURN TO BASE. Only then the screen fades to black and the scene reloads.
- The popup shows why the dive ended, the salvage carried and the deepest point reached
  (`RunState.DeepestDepth`, written by the sub like the other numbers).
- **Salvage is kept however the dive ended** (team decision, for now; may become a loss on death later).
  It is banked in the `Profile` when the results open (see the Profile decision below).
- **The exit (team design):** returning to the zone's entrance ends the dive, so a `DiveExit` sits at the
  entrance (where the DiveDirector is). Exits are only checked while the player has the sub, so the launch drives
  through it without ending the dive. Because the sub may still be inside it when the dive begins, an exit only
  counts once the sub has been outside every exit.
- `DiveExit` is a box (`Size`, drawn as a gizmo), not a trigger collider: a trigger would also be touched by
  projectiles and the claw (their `OnTriggerEnter2D`) and would send trigger messages to the sub. A box that
  GameFlow asks about has no side effects.
- The world is frozen behind the popup (see the pause decision below), so nothing can hit the sub while
  the player reads the results.

### Pause: freeze time, take control away
- **Team decisions:** pausing is only possible **during the dive** (not at the base, during the launch or
  after the dive). The world is also **frozen behind the results popup**. The pause menu has RESUME and
  END DIVE. END DIVE ends the dive with `DiveEndReason.EndedEarly` and opens the results popup **at once**
  (no `DiveEnding` pause: there's nothing to watch, and the world stays frozen the whole time). Salvage is kept.
- Both popups share `Popup.uss`, so the pause menu and the results always look the same.
- **Pages of the pause (menu, tutorial, map):** the tutorial and the map are pages of the pause, not new phases:
  they freeze the world like the menu, so the player can read them safely mid-fight. `GameFlow` keeps which page
  shows (`PausePage`; `IsPaused()` = the page isn't None) and the page the pause **started on**. Closing a page goes
  back to that start page, and closing the start page resumes. So TUTORIAL / MAP from the menu come back to the
  menu, while the map opened with M goes straight back to the dive. One rule
  covers Escape, M and every CLOSE button.
- **Popups that open by themselves:** the main menu and the intro, each **once per game start**, not per dive: a
  static flag each survives the scene reload after each dive, and is reset when Play mode starts (domain reload is
  off). Each has a tick box on GameFlow (header "Popups that open by themselves"), so developers can switch them off.
  The player can still go back to the main menu on purpose: BACK on the base's shore view asks
  `GameFlow.ReturnToMainMenu()`, the same MainMenu phase without a scene reload (the sub and the base stay as they
  are), and the page sinks back in from above. Only from the base: mid-dive, END DIVE comes first.
  - **Intro** (the goal: dive deep; stun creatures, extract their resources): before the base, as its own phase
    (`GamePhase.Intro`), because pausing only exists during the dive. The base menus wait hidden behind it, with the
    shore camera already on; START opens the base. Not shown with Skip Base. It lives in `Pause.uxml` / `PauseMenu`
    with the other popups (no extra screen to set up per scene).
- **Tutorials: small animations, few words (team decision).** Players don't read, so each tutorial teaches one thing
  with a looping animation made of the game's real art, and a caption in the upgrade page's style: one or two big
  lines whose stamp-coloured part is what to remember ("Fire  LEFT CLICK", "It sparkles  SPACE"), the tutorial's
  name small above, one quiet sentence below. They are a page of the pause (TUTORIAL), which replaced the old
  controls page; the old controls and extraction tips popups are gone. Opening a tutorial by itself at the right
  moment (the first dive, the first stun) is not built yet.
  - **The list:** in the `TutorialList` asset (`_Depth/Data/Tutorials/Tutorials.asset`), in four groups: Basics
    (Move, Shoot, Stun, Change weapon, Dash, Pause), Extraction (Fire the claw, Pull, Which claw), Duel (Lunge, Surge), Dive
    (Air & hull, Map). Stat upgrades (Rapid fire, Long line, Thrusters...) get no tutorial: the upgrade page says
    what they do.
  - **Locked tutorials:** a tutorial can need an upgrade (`needsUpgrade`, an `UpgradeTree` id): Dash needs Dash, and
    the duel moves need the Hook, because only crabs and worms (the Hook's creatures) fight on the rope. A locked one
    stays in the list in faded pencil with a lock and the upgrade's name, like a locked upgrade card; picking it
    shows its first frame under a lock and "Unlock HOOK". Which claw is always open: it explains why the Harpoon
    bounces off a crab before the player owns the Hook.
  - **How the animation reaches the page:** each tutorial's animation is a prefab with a `TutorialStage` on its
    root, animated in the Animation window (sprites only, no gameplay scripts; picture-only prefabs like the Stun
    Meter and the stun effect are fine). They live in `_Depth/Prefabs/Tutorials`, one prefab + clip + controller each;
    a key is a copy of the shared `Keycap` prefab there, the mouse is `Art/UI/mouse_*.png`. Some stages redraw HUD
    pieces with sprites: the weapon slots (Change weapon, and the extraction slot alone in Which claw, with
    `Art/UI/round_badge.png` for the key badges), the hull
    and oxygen tags (Air & hull) and the extraction meter (Pull, Lunge, Surge). CHANGE CHECKLIST: a look change to
    those in `Hud.uss` means the same change in those stages. They are edited by hand
    in the prefab and the Animation window (no builder menu). The `PauseMenu` makes the picked one
    far above the level (y = 3000, where no other camera looks), films it with its own camera into a 16:9
    RenderTexture, and shows that as the background of the page's picture box. The game is paused, so the stage
    switches its Animators to Unscaled Time. Why not a video file: the stage uses the real sprites, so when the art
    changes the tutorials change with it, and there's no video to re-record.
- **The map: drawn at the start, revealed by a brush** (team decision, like Dead Cells). Not room by room: when
  the level is built, the `MapScreen` draws the whole level, then hides it under fog. The sub reveals it as it swims.
- **The map is hand-drawn, not pixel art** (team decision: it must match the game's hand-drawn, inked look):
  a chart taped into the journal: ink on paper, with a darker paper wash for the open water, on a journal page
  (the same heading and X tag as the tutorial page, `.journal-…` in `Popup.uss`) next to a small key note. It's
  drawn with UI Toolkit's vector painter (`Painter2D`), once per dive, in three steps:
  each room's box washed in the water color, each rock blob filled with the background color, then ink along the
  walls. The rock outlines are **the real wall shapes** (`Room.GetRockOutlines`: the same points as each rock's
  collider, so the map matches what the player sees). As in the game, each room inks only the part of its walls
  inside its own box. A second, thinner, fainter line wanders around every ink line, like a pen going over it twice.
  A capped door gets an ink line across its opening. Rooms with only greybox walls have no outlines and draw their
  box instead.
- **The fog:** every 1 × 1 unit cell of the level has a "revealed" amount (0 to 1). Every frame, also while the map is
  closed, the sub raises it within **Reveal Radius**, with a soft edge (**Reveal Softness**); nothing is hidden
  again. The fog is a small texture over the drawing, one pixel per cell in the background color (blank paper), as
  see-through as the cell is revealed. It's smoothed when scaled up, so its edge is soft, not blocky. A rust dot with
  an ink outline marks the sub.
  - Why the drawing and the fog are separate: the drawing never changes during a dive, so it's painted once; only
    the fog (a few hundred × a few hundred pixels) is refilled, each time the map opens.
  - The whole level is fitted into the map area from the start, so revealed parts appear where they belong and the
    map never rescales. The map area's size is set in `MapScreen` (not in `Map.uss`), so it can be placed the moment
    the level is built instead of waiting for UI Toolkit to measure the area.
  - The reveal lives in the `MapScreen` (one dive long: the scene reloads after it), because only the map uses it;
    if another screen needs it (e.g. a minimap), move it to one shared place.
- **How the freeze works:** `Time.timeScale = 0`. Unity then stops calling `FixedUpdate` (all movement and
  physics), `Time.deltaTime` is 0 (no air is used) and `Time.time` stands still, so every timestamp timer
  (cooldowns, invulnerability, stun) continues with the same time left. The Cinemachine camera holds still
  (Ignore Time Scale is off). UI Toolkit keeps working, so menus can be clicked.
- **What the freeze doesn't stop:** `Update` keeps running. That's why pausing also calls
  `sub.SetPlayerControl(false)`: otherwise the turret follows the mouse and a click on a menu button fires.
  It's also why Escape lives in its own **Menu** action map, which stays on.
- **Real-time fade:** the fade and the reload timer use `Time.unscaledTime`, so they still play behind the
  frozen results. `Time.timeScale` survives scene loads, so `GameFlow.Start` sets it back to 1.
- **Pause is a flag, not a phase:** the game stays in `Diving` while paused (`IsPaused()`). Resuming then
  needs no memory of "where were we", and no screen's visibility rule had to change. The phase updates are
  skipped while paused (nothing in the world can change anyway).
- **One place decides the freeze:** `FreezeWorldWhenNeeded()` runs every frame and sets the time scale from
  the state (paused, or Results / ReturningToBase), like `ShowFade`. The game can't get stuck frozen because
  someone forgot to set it back.

### Profile: saved progress in a JSON file
- **Three lifetimes:** a gameplay object's own fields live until the scene reloads; `RunState` lives for one
  dive; `Profile` lives for the whole save (it survives reloads and quitting the game).
- `Profile` is a ScriptableObject asset like `RunState` (dragged into Inspector fields), and its values are not
  kept in the asset. **The save file is the truth:** `Profile.Load()` reads `profile.json` in
  `Application.persistentDataPath` fresh every time a scene starts. That also avoids a trap with domain reload
  off: an asset's values survive between Play sessions, so deleting the save file wouldn't take effect otherwise.
- **GameFlow decides when:** it loads in `Awake` (every `Awake` runs before any `Start`, so screens can read the
  Profile in their `Start`), saves the loadout when a dive starts, and banks the salvage, records the deepest depth
  and unlocks the creature log pages of the creatures extracted this dive (`RunState.ExtractedCreatures`, written by
  the sub when the claw wins a tug of war) when the results open (both in its "Saved progress" section). Screens only read it (`BaseScreen` shows the banked salvage and
  puts the saved loadout on the sub). The `Submarine` never knows the Profile exists.
- **The loadout is saved when a dive starts,** not on every weapon pick: starting a dive is when the player
  has settled on it, and saving stays in GameFlow, not in a screen. Changing weapons at the base and then quitting
  without diving forgets that change (fine for now).
- **Weapons are saved by an explicit `WeaponData.id`** (e.g. `"torpedo"`), not by the asset: a save file holds
  only text and numbers. Not the asset's file name either, which would silently break saves when renamed.
  `BaseScreen` turns an id back into the asset by looking it up in its Weapon Choices; an unknown id, or a slot
  with nothing saved, keeps the Sub prefab's weapon. In JSON the loadout is a list, the stun weapons first:
  `"loadout": ["gun", "torpedo", "harpoon", ""]`. `BaseScreen` puts each saved weapon into the next place of the slot
  its kind fits, so only the order within a slot matters, and a save from before the two slots still loads.
- **Bank when the results open, not when the dive ends:** during `DiveEnding` the world still runs, so a claw
  reeling in could still add salvage. From `Results` on the world is frozen, so the amount is final.
- Quitting the game mid-dive loses the salvage being carried (only the results bank it).
- One save slot (team decision, for now). `JsonUtility` writes the public fields of the `[Serializable]`
  `SaveData` class; a `version` number is stored for converting old files later.

### Upgrades: a small skill tree + a hull and oxygen menu (team decision, planned)
Upgrades are bought at the base with banked salvage. There are two places to buy them: a **skill tree** for
weapons and the dash, and a separate **hull and oxygen menu** for plain stat levels.

**Dash, not dodge (team decision):** players see the Space move as **Dash** everywhere (HUD, tutorials,
upgrade page): "dodge" made players think it only worked in combat. The code still says "dodge" (`dodgeSpeed`,
`UpdateDodge`, `DrummerPhase.dodgeWindow`, the `Dodge` input action); the upgrade code, written after the rename,
says "dash".

**Shared rules**
- **Salvage is the only currency.** Every node and level costs salvage.
- **No refunds.** A purchase is permanent.
- **Depth unlocks, salvage buys.** Some purchases also need a *deepest depth ever reached* record (in metres, the
  HUD's depth, saved however the dive ended). The record opens the purchase; salvage pays for it. This is how
  diving deeper is rewarded over fighting in the first rooms every dive.

**Extraction weapons have targets**
- The **Harpoon** extracts every creature except crabs and worms. The **Hook** extracts only crabs and worms
  (see "Claw kinds" in the extraction section).
- The player starts with **Gun + Harpoon** (the Sub prefab's weapons). The Torpedo and the Hook are bought in the
  skill tree. Until then, that slot holds one weapon, and the base's weapon picker shows the locked weapon greyed out
  ("Unlock it in Upgrades"). **Buying it puts it on the sub** (team decision): each slot has only two weapons, so
  the empty place can only take that one, and the player shouldn't have to add it by hand. `BaseScreen` fills every
  empty place with an unlocked weapon of that kind the sub doesn't carry, right after the purchase and whenever the
  base opens. When the base opens, a locked weapon on the sub (from an old save file, or put on the
  Sub prefab) is taken off and its place left empty.

**Skill tree: three branches, three rows**
- Each row opens at a depth record: **0 m, 100 m, 180 m** below Zone 1's entrance (+90 m in the asset, the
  tutorial's height: see "The tutorial level"). Every node is a **single purchase** (no levels).
- Only real dependencies lock a node: Heavy shot needs the Torpedo, Winch needs the Hook, and every Dash node
  needs Dash. Nothing else needs an earlier node.
- **The dash is not there from the start:** the first Dash node unlocks it (`UpgradeStat.HasDash`; the Sub prefab's
  **Has Dash** is off). Until then Space does nothing and the HUD hides the dash bar.
- **Every branch has exactly three nodes, one per row** (team decision). Burst (dash speed 6 → 7.5) was cut to keep
  it that way; `UpgradeStat.DashSpeed` stays available for a later upgrade.
- **The Hook doesn't need Dash** (team decision): a player may buy the Hook first and duel crabs and worms without
  being able to answer their surges with a dash. The two stay separate choices.

| Row   | Stun | Extraction | Dash |
|-------|------|------------|------|
| 0 m   | **Rapid fire** (10): Gun `fireCooldown` 0.4 → 0.3 s | **Hook** (12): unlocks the Hook | **Dash** (5): unlocks the dash |
| 100 m | **Torpedo** (30): unlocks the Torpedo | **Long line** (25): `clawRange` 9 → 11, both weapons | **Thrusters** (25): `dodgeCooldown` 1.2 → 0.95 s |
| 180 m | **Heavy shot** (80): Torpedo `stun` 35 → 45 | **Winch** (80): Hook `recoveryBoost` 3 → 4.5 | **Reflex** (80): dodge window +0.1 s for every creature |

(cost in salvage in brackets)

- **The Hook is in the first row** so the first purchase is a real choice: the Hook (crab and worm duels, more
  salvage) or Oxygen Lv 1 (deeper dives).
- **Winch raises recovery, not pull speed.** The duel's rule is that holding the key alone gains very little. A
  Hook `pullSpeed` of 3.4 against the Crab's `steadyOffset` (-2.9) would let holding alone beat a crab in about
  16 s. A higher `recoveryBoost` only pulls the rope tight faster after a yank, which rewards good play.
- **Heavy shot stays below the Crab's stun threshold** (50): a crab still needs two torpedoes, a worm three.
- **Reflex** is the one node that is not a single existing field: the dodge window lives in each creature's
  drummer phase, so the sub's bonus has to be added there.
- The dash upgrades keep the duel rule "the gap between moves is never shorter than the dodge cooldown":
  a shorter cooldown only makes it easier.

**Hull and oxygen menu: three levels each**

|        | Start | Lv 1 | Lv 2 | Lv 3 |
|--------|-------|------|------|------|
| Hull   | 100   | 125 (10) | 150 (30) | 175 (80) |
| Oxygen | 90 s  | 150 s (8, needs 60 m) | 250 s (25, needs 120 m) | 450 s (80, needs 180 m) |

- Levels are bought in order. Hull levels need only salvage.
- **Oxygen levels also need a depth record.** Each record can be reached with the air of the level before,
  swimming past enemies, with margin (90 s reaches about 105 m, 150 s about 175 m).
- **Oxygen is the backbone of progress:** 90 s can't reach 100 m and 150 s can't reach 180 m, so each new tree row
  opens only after an oxygen level.
- Lv 3 (175 hull, 450 s) matches the values from the 2026-11-17 playtest.

**Salvage changes that go with this**
- `EnemyData.salvageAmount`: **Crab 3 → 6, Worm 8 → 12, Coral 4**. At 3, a crab paid the same as a coral but its
  duel takes about twice as long, so the Hook barely raised income.

**Where the numbers come from:** a simulation of Zone 1 built from its real room assets (per room about 1.25
coral, 0.66 crab, 0.41 worm; Zone 1 has no fish), with a player who buys whatever is affordable after each dive.
It gives **about 15 dives (14–17) to buy everything**, roughly an hour: Oxygen Lv 1 after dive 1, the Hook by dive
3, row 3 around dive 8. Fight times and duel win rates are guesses, and hull damage is not simulated, so the
numbers need a playtest. Cores paying more with depth (planned) would speed this up.

**Cheaper first two rows (team decision, after playtest feedback):** teammates found early upgrades too expensive.
An early dive (90 s of air, Harpoon only, so coral only) brings in roughly 10–20 salvage, and row 2 cost 40–45 while
income was still about that low. Rows 1 and 2 and hull/oxygen levels 1 and 2 were lowered (to the prices in the
tables above); row 3 and level 3 stay at 80, since by then the Hook and longer dives raise income. Buying everything
now costs 580 salvage instead of 690. The dive count above was simulated with the old prices and was not re-run.

### How upgrades reach the game: values set when a dive starts (team decision)
- **No modifier system.** Owned upgrades set plain values once, when a dive starts. Every script that reads a stat
  today (`Projectile`, `Claw`, `TugDuel`, the sub's movement) keeps reading the same field and needs no change.
  A modifier system (base + bonuses, worked out on every read) would touch every one of those readers, for nothing
  we need: each stat is changed by one upgrade (or one chain of levels), and there are no temporary effects.
  Revisit if upgrades ever stack or wear off.
- **One asset holds every upgrade:** `UpgradeTree` (ScriptableObject) with a list of entries, both the skill tree and
  the hull/oxygen levels, like a `RoomData` holds its enemy combinations. The whole design table can be read and
  tuned in one Inspector. An entry says what it costs, what opens it (depth, prerequisite) and what it does:
  - **Changes:** a list of (stat, weapon, value). A change **sets** the value, so the asset shows the same numbers
    as the design table (Gun fire cooldown = 0.3), and applying twice can't stack by mistake. Long line is two
    changes (Harpoon and Hook claw range).
  - **Unlocks Weapon:** a weapon the picker keeps locked until this entry is owned.
  - **Priority:** a hint, not a rule. The core upgrades a new player should aim for first (the Torpedo, the Hook and
    the Dash: each opens a new way to play, where the others tune one) get their name in stamp colour until owned.
    Kept quiet on purpose: a hint the player notices, not a label telling them what to do. A tick box on the entry,
    so the design table says which ones, not the screen.
- **The Profile saves only facts:** the owned upgrade ids and the deepest depth record (saved with the salvage when
  the results open). What an id does is always read from the asset, so retuning a value changes it for old saves too.
- **The dive start, in order** (`GameFlow.StartDive`):
  1. GameFlow asks the tree for the owned changes: `upgradeTree.GetOwnedChanges(profile)`, in list order.
  2. GameFlow passes them to `sub.StartRun(changes)`. Inside, the sub:
     - swaps each equipped weapon for a **runtime copy** (`Instantiate`), so upgrades never change the `WeaponData`
       assets on disk (in the Editor, a changed asset would keep the change after Play);
     - applies each change with `ApplyUpgradeChange`: one `switch` over `UpgradeStat` that sets its own fields
       (`maxHull`, `maxOxygen`, `hasDash`, `dodgeCooldown`, `dodgeSpeed`, `dashWindowBonus`) or the matching weapon copy's
       field (found by `WeaponData.id`);
     - then fills the `RunState` as today.
  Without an Upgrade Tree on the GameFlow (a test scene may leave it empty) the dive starts without upgrades, with a
  warning.
- **The Submarine still doesn't know the Profile or the tree exist.** It only receives "set this stat to this
  value". The sub's own fields need no resetting: the scene reloads after every dive, so each dive starts from the
  Sub prefab's values (hull 100, oxygen 90 s) and only owned upgrades change them.
- **Reflex** is the one stat with a new reader: `DrummerPhase` asks `TugDuel.GetDashWindowBonus()` (the sub's
  bonus) when it starts and adds it to **both** its `warningTime` and its `dodgeWindow`. So the glow and the shine
  come at the same moments, and only the surge hits later: a late dash still counts. The wait before the window
  doesn't change, so the rule "a surge waits until the dash will be ready for its window" is untouched.
- **Buying:** the upgrade page only asks. `GameFlow.BuyUpgrade(entry)` checks `upgradeTree.CanBuy(entry, profile)`
  (not owned, prerequisite owned, deepest depth reached, enough salvage), spends the salvage, adds the id and saves.
  This follows the rule that only GameFlow decides when the Profile is saved.
- **The upgrade page** (BaseScreen, opened by UPGRADES on the shore view; placeholder look): two tabs, the skill tree
  (three columns) and the hull and oxygen levels (two rows). `Base.uxml` has one empty element per `UpgradeColumn`
  (`column-stun` ... `column-oxygen`); `BaseScreen` fills each with one card per upgrade, in the asset's order. A card
  shows coin + price, lock + what stops it ("Reach 100 m", "Needs Torpedo") or an "Owned" stamp, all from
  `UpgradeTree.GetBlockReason`. The details note puts what it changes first, as the biggest text: one row per
  change, "Hull 125 -> 150". The new value is its Change; the old one is the last upgrade higher up in the list that
  sets the same stat (`UpgradeTree.GetValueBefore`), or the starting value without upgrades
  (`Submarine.GetStartingValue`: the Sub prefab's field or the weapon asset's). The name is a small label above it,
  the description quiet text below. So the page never repeats a number by hand. Bought upgrades apply from the next
  dive.
- **Weapon picker:** a weapon is locked when some entry unlocks it and that entry isn't owned
  (`UpgradeTree.IsWeaponLocked`). The picker checks it each time it opens, so a weapon bought on the upgrade page
  can be picked at once. The Sub prefab starts with Gun + Harpoon.
- **Harpoon and Hook targets** are not an upgrade: which creatures a claw may latch onto belongs to the weapon and
  enemy data (`clawKind` / `extractedBy`, see "Claw kinds").

### Open questions (decide when we reach them)
- Rooms and zones have their own open questions at the end of section 9.

## 9. Rooms and zones (planned)

How a dive's level is built. Mostly not built yet (built parts say so); items marked *proposed* still need the
team's OK.

### The idea (team decision)
- **Hand-made rooms, connected differently every dive.** Each room is a prefab built by a designer. When a dive
  starts, the `DiveDirector` picks rooms from the zone's pool and connects them, door to door, below the base.
- **One continuous world.** The rooms are spawned into the Game scene (base and dive already share one scene,
  section 8), so the sub flies from room to room with no loading. The camera never shows outside the walls; at a
  door it switches to a view of both rooms (see "Camera between rooms" below).
- **One zone for now, built to be reused.** The game will have several zones, but we have one artist. Every art
  and data choice below asks: can a later zone reuse this as it is, or with small changes?

### Room size
- **Standard room: 2×2 screens = 64 × 36 units** (team decision). One screen is about 32 × 18 units (camera
  Orthographic Size 9, 16:9). The sub crosses it in about 11 s sideways (6 u/s) and 10 s vertically (3.5 u/s):
  room to stun, extract and dodge, and the camera still moves inside the room.
- *Proposed:* a few other room types, since sizes don't have to match (see Doors below):

  | Type | Size (screens) | Used for |
  |---|---|---|
  | Arena | 2×2 | most fights |
  | Shaft | 1×2 or 1×3 | vertical drops |
  | Corridor | 2×1 | connectors, a short breather, light enemies |
  | Rest | 1×1 | oxygen or repair pickups, no enemies |
  | Big | 3×3 | boss or special rooms |

- **Hard limits:** a room is never smaller than one screen in either direction (the camera confiner needs a room
  at least as big as the view). Room sizes and door positions are whole units, so rooms always line up exactly.
- **No gap the sub almost fits:** any opening between rocks is either at least **3.5 units** wide or closed
  completely. The sub is about 2.9 × 1.7 units and can't turn, so a gap in between is a funnel it wedges into
  (it happened between the boulder and the left wall of `tutorial 1 move`).

### Doors: same width, free positions (team decision)
1. **Every door has the same width** (about 6 units to start; tune it in a test room). So any two doors fit.
2. **A door sits on the room's boundary**, on its left, right, top or bottom edge, so the neighbouring room lies
   fully outside it. A right door connects to a left door, a bottom door to a top door.
3. **A door can be anywhere along its edge.** The next room is placed wherever its door lines up with this one.
4. **Clean edges at a door:** for the last metre or so, the walls meet the boundary straight on, so the rock of
   two rooms meets without a visible seam.
- **Why not a grid** (rooms in whole cells, doors at fixed spots): a grid makes overlap checks trivial and allows
  loops, but forces every door into a few fixed places. A dive heads downward, so the layout is a chain or a tree
  without loops, and free positions give designers more freedom. If we ever want loops, switch to a grid.

### What a room knows: `RoomData` + the room prefab (team decision)
Same split as enemies (`EnemyData` holds the numbers, the prefab holds the shape): what we **tune** lives in a
`RoomData` asset in `_Depth/Data/Rooms/`; the **shape** lives in the prefab in `_Depth/Prefabs/Rooms/`.

- **`RoomData` (typed in):**
  - room type: Entrance, Arena, Shaft, Corridor, Rest, Treasure, Boss, End (the end of the main path until bosses exist)
  - difficulty tier (1–5): how hard the room's *shape* is (tight spaces, hazards), separate from its enemies
  - depth window: the earliest and latest point of a dive where it may appear (progress 0 → 1)
  - weight: how often it's picked; max uses per dive
  - enemy combinations: the groups of enemies the room can get, each with a weight (see "A room's enemies" below)
  - the room prefab
- **The prefab (placed, never typed):** a `Room` component on the root; its bounds; child markers for doors,
  enemy spawn spots and (planned) pickup points. `Room` works out each door's side and position from where its
  marker sits. These facts are never copied into `RoomData`, so they can't drift apart.
- **The asset points to the prefab** (like `WeaponData` → its projectile prefab). The `DiveDirector` picks a
  `RoomData`, reads the doors and bounds from its prefab **without spawning it**, plans the whole dive, then
  spawns the rooms and hands each its enemies (an owner given at spawn time).
- **Variants for free:** two `RoomData` assets may point to the same prefab, e.g. `CaveArena_Easy` (tier 1, early,
  one worm) and `CaveArena_Hard` (tier 4, late, a full set of enemies). This is why the enemy combinations live in
  `RoomData` and not in the prefab: the same room shape can get different enemies.
- **Editor checks** on every room catch mistakes while building it, not mid-dive: doors on the boundary and the
  right width, whole-unit sizes, open space just inside each door, every `RoomData` has a prefab.
- **How the prefab describes itself (built):**
  - The room covers a box of `Size` (a `Vector2Int`, so whole units by construction) whose **bottom-left corner
    is the root's position**. Placing a room is then simple: new corner = old door's world position − new door's
    offset (`GetDoorOffset`). The root must have no rotation and scale 1.
  - **A door is an empty child at the center of its opening**, dragged into the `Doors` list. No door script:
    like weak points, a marker is enough. `Room` works out the side from which edge the marker sits on, so the
    side can't disagree with the position.
  - `Room.DoorWidth` (6 units) is the one constant every door uses; `Room.MinSize` (32 × 18) is one screen.
  - `FindProblems()` returns every rule a room breaks, in plain words. The Room Inspector shows the list and the
    Scene view draws a broken room in red; the `DiveDirector` will refuse such rooms. Not checked yet: open space
    inside each door (needs physics), `RoomData` without a prefab (comes with `RoomData`).
- **Greybox test rooms:** until the SpriteShape art exists, rooms are tested with greybox walls: grey boxes on the
  `Walls` layer along each edge, 2 units thick, with gaps at the doors (Room Inspector → "Build greybox walls").
  Menu **Depths > Rooms > Create Test Rooms** makes a set of them in `_Depth/Prefabs/Rooms/Test/`.

### A room's enemies: spawn spots + weighted combinations (decision)
Enemies are **placed by hand**, room by room: designers decide exactly which enemies can meet the player where.
Variety comes from each room having several combinations, not from the game filling rooms on its own.
- **Spawn spots (the prefab):** an empty child per spot, placed in open water and dragged into the room's
  **Spawn Spots** list, exactly like doors. The Scene view draws them in magenta with their number ("Spot 0", …).
  `Room.FindProblems` reports a spot that is empty, outside the room, in the locked edge (so never in a doorway)
  or inside rock.
- **Enemy combinations (the `RoomData`):** a list of `EnemyCombination`s, each with a name (only for reading the
  list), a **weight** (2 = twice as often as 1; 0 = never) and **one entry per spawn spot**: entry 0 spawns at
  spot 0, and so on. An empty entry means no enemy at that spot, so a combination can use only some of the spots.
  Entries are `Enemy` prefabs (a prefab points to its `EnemyData`, not the other way round). No combinations = no
  enemies (rest rooms, corridors).
- **Checks:** `RoomData.FindProblems` reports a combination whose number of entries isn't the prefab's number of
  spots, and a list where every weight is 0. The RoomData Inspector lists the prefab's spots by number and has a
  **Fit every combination to the spawn spots** button. Changing spots touches both assets: see the change
  checklist "Change a room's spawn spots" (section 5).
- **Picking (the `DiveDirector`):** after a layout plan works, it picks one combination per room by weight, with
  the plan's seeded random numbers. So a seed replays the same enemies, and picking after the plan means editing
  combinations never changes which layout a seed builds. The spawned room's name in the Hierarchy says which
  combination it got (e.g. `CaveArena (two worms)`).
- **Spawning (the `Room`):** `Room.SpawnEnemies` puts each entry at its spot, as children of the room. For now
  this happens when the level is built; enemies stay idle until the sub comes within their detection range.
  Planned: spawning when the sub enters the room.
- **Why not a budget** (the earlier proposal: the zone's difficulty curve gives each room an enemy budget and the
  game fills its spots): hand-made combinations are easier to test and tune, and a set piece is just a room with
  one combination. Difficulty across a dive comes from which `RoomData` versions are picked (tier, depth window),
  not from the number of enemies.

### What a room looks like
- *Proposed (to confirm with a test room):* **walls are SpriteShape** (Unity's spline terrain). The art is
  hand-drawn with ink outlines, not pixel art, so square tilemap blocks would clash with it. A sub swims instead
  of walking, so it doesn't need flat floors, and smooth walls don't snag it. The zone's textures skin the walls.
- **Designers paint cells; a tool draws the curves.** Not everyone on the team can drag spline points into a good
  shape, and the artist is busy with the zone kit. So a room's shape is a grid of 1 × 1 unit cells, each rock or
  water, painted in the Scene view (Room Inspector → "Paint cells"). The **Build cave walls** button turns the
  cells into SpriteShape walls (`RoomWallBuilder`):
  1. **Trace:** follow the borders between rock and water cells into closed outlines, one per rock blob, through
     the middle of each cell edge (so stairs become diagonals).
  2. **Smooth:** cut every corner a few times (Chaikin's method), so diagonals become curves. Straight runs stay
     straight.
  3. **Bumps:** push each point in or out a little with seeded noise, so walls look like rock, not plastic. The
     room's **Wall Seed** picks the pattern; the same seed always gives the same walls.
  4. **Simplify:** drop points closer than half a unit, so SpriteShape gets a sensible number.
  5. **Build:** each outline becomes a rock fill (a closed SpriteShape with a `PolygonCollider2D` from the same
     points, so what you see is what you hit) plus ink lines (open SpriteShapes) along the parts inside the room.
  - The walls are built once in the editor and saved in the prefab: nothing is generated during a dive.
  - Each room has **Smoothing** (corner cuts, default 3) and **Bumpiness** (units, default 0.6) next to its Wall
    Seed. Keep the defaults unless a room needs a different feel, so the rooms of a zone look alike. How long
    the bumps are is one setting for every room (`RoomWallBuilder.BumpScale`).
  - **Why cells of 1 unit:** door positions and `DoorWidth` are whole units, so only 1-unit cells line up with
    every door.
  - **Why rock is drawn and water isn't:** each rock blob is one simple shape. Water is the background behind it.
    Water closed in by rock, with no way to a door, would be a hole in a shape, so the tool refuses it (and it's
    unreachable anyway). Rock cells touching only at a corner have no clear outline, so the tool refuses those
    too. Both show in the Room Inspector.
- **Clean room joins (doors rule 4):** the outer 2 cells of every room are **locked**: rock all round, except the
  door openings, which are water. Nobody paints them. Then:
  - each wall runs 1 cell past the room's edge, under the neighbour's locked rock, so the rock of two rooms meets
    with no gap;
  - the ink line stops at the room's edge (one point past it, to overlap the neighbour's line), so there's no
    ink line across a join;
  - door sides stay straight and unbumped near the edge (bumps fade out over the last 3 units), so they line up
    with the neighbour's door sides.
- **Two wall profiles** (SpriteShape Profile assets): `Walls_Fill` (the rock fill texture, no edge) and
  `Walls_Ink` (the ink edge sprite, no fill), in `_Depth/Art/Environment/`. One pair for now; per zone later
  (from `ZoneData`, see "Wall skins come from the zone" below).
- **Layers, front to back:**
  1. Foreground silhouettes (used sparingly): dark kelp or rock in front of the action, slight parallax.
  2. Gameplay: SpriteShape walls, solid props with colliders, enemies, the sub.
  3. Decoration: coral, bones, plants, glowing growths; no collider; in front of or behind the walls.
  4. Back wall: the same rock, darker, no collision, so the cave feels like a space and not a cut-out.
  5. Background: 2–3 parallax layers of distant shapes fading into fog (`DiveBackground`). Each layer is grey shapes
     on a transparent background that **repeat in both directions** (the dive goes down as well as sideways), so
     no tile may have a horizon, floor or sky. In the shader every solid part of the art becomes **solid** rock,
     shaded by the art's greys, and the transparent parts show what is behind. Each layer has its own
     **tint** so the player can tell what it is (blue-grey rock, green kelp, a pale blue far haze). Distance is
     shown by how much a layer's tint blends into the water color (its fog), never by transparency, so layers
     don't show through each other. The same layers serve every depth: `DiveBackground` darkens the water and
     the tints with depth, and the far layers vanish into the water first. The water and the layers are lit by the 2D lights like the walls
     (the shader's Universal2D pass), scaled by `waterLight` and each layer's `lightAmount` (far layers low), so the
     sub's lamps light what is close. At Global Light intensity 1 the colors are exactly as set; the game scene's
     Global Light 2D is at **0.7** (team decision: the whole world a little darker, so the shore's lights and the
     sub's lamps stand out), which darkens every lit colour by the same amount.
  6. Atmosphere (no art): darkness that grows with depth, the sub's headlight, glowing props (2D lights),
     marine-snow particles (`DiveBackground`'s Snow Bands: fine specks behind the walls, a few big soft ones in
     front of everything, glowing specks deeper down; lit, so they shine in the sub's lamp).
- **Readability rule: only things the sub can hit have the black ink outline.** Decoration and background have
  none and are darker and foggier. Players learn "outline = solid" once, and it holds in every zone.

### Art: one kit per zone, not art per room
The artist never draws rooms; they draw a **zone kit**, and designers build rooms from it.

- **Zone 1 kit:**
  - walls: 1–2 edge textures (tile sideways, ink outline on top, e.g. 512×128), 1 fill texture (tiles, e.g.
    512×512), optional corner pieces
  - back wall: the wall fill darkened with a colour tint (no new art)
  - props: about 5 large (wreck, giant skeleton, vent), 10 medium, 10 small scatter pieces
  - background: 3 parallax layers that tile in both directions (2048 × 2048 PNG with transparency; Texture Type Default, Wrap Mode Repeat, Alpha Is Transparency on)
  - a door gate (shown while a room's doors are locked) and a door cap (seals a door the generator didn't
    connect), both matching the standard door width
  - particles: marine snow, bubbles (generic, reused everywhere)
- **Built for reuse:**
  - *Proposed:* **paint in greyscale, colour with a gradient map.** A simple shader maps the grey values through a
    colour ramp chosen per zone; the ink lines stay black. The same coral becomes red in a volcanic zone and pale
    blue in an ice zone. This only works if the artist paints this way from the start.
  - **Modular props:** e.g. a coral trunk plus three kinds of branches recombine into many shapes.
  - **Cheap zone identity:** global light colour, fog colour and density, particle type and the colour ramp. None
    of these needs new drawings.
  - **Wall skins come from the zone,** so a room built for zone 1 can appear in zone 2 in zone 2's look. That
    reuses level design as well as art.
  - **Smallest "new" zone:** new wall edge + fill, a new colour ramp, about 5 new large props, 1 new background
    layer. Everything else is reused with the new colours.

### Connecting rooms
**Rules the generator must never break:**
1. Doors pair by side (right ↔ left, bottom ↔ top); all doors have the same width.
2. No overlap: a new room's box never overlaps a placed room. Rooms may share an edge: each room's walls are
   inside its own box.
3. Every door is connected or capped.
4. There is always a path from the entrance to the end (a tree guarantees it).
5. The main path heads downward: it never leaves a room through its top door, and no room reaches above the
   entrance's top, so it can't run into the base. (A room may be *entered* through its top door.) It leaves the
   entrance and enters the end room going down. The only rooms above the entrance are the tutorial rooms, stacked
   on its top door (see "The tutorial level" below).
6. Every dive has a **seed**, so a broken layout can be reproduced ("seed 4821").
7. **The end room lands inside the zone's depth range**, and the main path never has more than the zone's
   **Max Rooms In A Row** side by side.
8. When a room doesn't fit, try another room or another door. If the plan still gets stuck, or misses the depth
   range, start over with the next seed (up to 200 seeds: planning spawns nothing, so it's cheap).

**Order:** build the **main path** (entrance → end or boss), add short **side branches** (ending in a treasure or
rest room), then cap every leftover door.

**How the `DiveDirector` builds a level (built: main path, caps; planned: side branches):**
- It builds in `Start`, so the level is ready below the base before the sub dives. Each dive reloads the scene,
  so each dive gets a new level. The Console logs the seed, the depth and the route (e.g. `seed 4821: 10 rooms,
  end room 196 m deep, route ↓ → → ↓ ↓ ← ↓ ...`); typing the seed into **Seed** replays that layout.
- **Route first, rooms after (decision).** The main path's moves are decided before any room is picked:
  1. **Route:** one move per path room plus one into the end room, each ↓, ← or →. The first and last are ↓. The
     zone's depth range decides how many moves go down (each about one average room height); the room count
     decides how many go sideways. Sideways moves are dropped at random between two down moves, at most
     Max Rooms In A Row − 1 together, all the same way.
  2. **Follow it:** for each move, a room is picked by Weight among those with the door to come in **and** a door
     for the next move, lined up, and kept if it fits.
  3. **Check the depth:** room heights vary (corridors 18 m, shafts 54 m), so the end room can still miss the
     range; then the next seed is tried. In Zone 1 about a third of seeds hit on the first try.
  - **Why:** the old way (pick a free door at random each step, no plan) made depth pure chance: Zone 1 dives
    ended anywhere from about 20 m to 380 m deep, whatever the room count, and about 1 dive in 5 had 5 or more
    rooms in a row (a room with only side doors forces the path on sideways). Depth is what the game is about
    (zones are depth bands; upgrades unlock by depth), so it must be a setting, not luck.
  - **Room count and depth together decide which rooms get used.** A room fills a *spot* on the route, and the
    spot decides which doors it needs: down → down, down → side, side → down or side → side. A steep zone
    (much depth, few rooms) has almost no side → side spots, so rooms with only side doors become rare; a flat
    one starves rooms with only top and bottom doors. Rooms with all four doors fit every spot and are picked the
    most. When tuning a zone, check the spread of rooms it gets, and build rooms for the spots it needs.
- **Plan first, spawn after.** The plan works only with the prefabs' shapes (`GetSize`, `GetDoorOffset`), so a
  failed attempt costs nothing. Only a finished plan is spawned (rooms as children of the `DiveDirector`).
- Between planning and spawning, it picks each room's enemy combination (see "A room's enemies" above); after
  spawning a room, it hands the combination to `Room.SpawnEnemies`.
- The plan uses its own `System.Random` made from the seed, not `UnityEngine.Random`, so nothing else in the game
  can change a layout or its enemies.
- The entrance's top door goes where the `DiveDirector` object is (drawn as a yellow line in the Scene view).
- **Door caps** come from `ZoneData.doorCapPrefab`, drawn for a bottom door (pivot at the opening's center, wall
  above it) and turned for the other edges. One cap prefab per zone, part of the zone's art kit.
- Broken rooms in the pool are left out with an error; a broken entrance or end room stops the build.
- Not handled yet: the space outside the rooms is open water, so the sub could leave through the entrance's top
  door and swim around the level. The sea floor around the entrance must be solid (level art in the Game scene).

**The learning curve (tuned in `ZoneData`, in the Inspector):**
- **Path length:** minimum and maximum rooms on the main path. This limits how long a player spends in the zone.
- **Depth range:** how deep the end room must be, in metres below the entrance's top door. With the path length,
  it sets how steep the zone is (see "Route first" above). The `DiveDirector` warns in the Console when some
  path lengths can't reach the range.
- **Max Rooms In A Row:** the longest row of rooms side by side.
- **Difficulty curve:** an `AnimationCurve` from progress (0 → 1) to how hard the rooms should be. The main knob:
  designers drag the curve. It steers which `RoomData` versions are picked (see "Room fit"); the enemies in each
  room come from its hand-made combinations.
- **Pacing rules:** at most N fights in a row, a rest room at least every M rooms, never two high-tier rooms
  back to back.
- **Room fit:** a room is only picked where the dive's progress is inside its depth window and its tier is close
  to what the curve asks for.
- **Enemy introduction (introduce → test → combine):** each enemy in the zone has a progress from which it can
  appear. The first time a species shows up in a dive, it comes alone in an easy room; only after that is it
  mixed with others.
- **Variety:** a room isn't reused within K rooms and respects its max uses.
- **Branches:** how many, how long, and what's at their ends.
- Not for now: scaling the curve by the player's experience (e.g. the Profile's deepest depth).

### Camera between rooms (team decision)
The camera never shows what's outside a room's walls, and the sub is always on screen.
- **Room view:** the `DiveCamera` follows the sub, held inside the room the sub is in by a `CinemachineConfiner2D`
  set to the room's box (`Room.GetCameraBounds()`). In the sea above the entrance it follows freely.
  The confiner's **Oversize Window** is on: in a room exactly one screen wide or tall (a 32-wide shaft, an 18-tall
  corridor) the camera has no room to move that way, and without it the confiner parks the camera in the middle of
  the room, losing the sub. With it, the camera slides along the room's middle line.
- **Zoom to fit (wide screens):** the view is 18 units tall, so its width depends on the screen: 32 at 16:9, about
  37 at 2:1, 42 at 21:9. A one-screen-wide room (32) on a wider screen would show past its walls, so the room view
  zooms in just enough for the room to fill the width (`CameraDirector.FitViewToBox`, every frame, so resizing the
  window works too). The view gets a little shorter and scrolls up and down instead. 16:9 screens see no change.
  The door view and the `AimCamera` fit the same way.
- **Door view:** a still `DoorCamera` centred on the door, showing half of each room. There are two DoorCameras
  (copies of the DiveCamera, both named `DoorCamera`) that take turns, so a blend never starts from a camera that
  was just moved to another door. If centring would show outside the walls (a door near a corner), it slides along
  the wall until it fits; if the wall both rooms share is shorter than the view, it zooms in until it fits. Room prefabs need no changes for this. The entrance's top door has a
  door view too (the sea side counts as open).
- **The buffer:** each door view has two boxes inside it. Entering the **enter box** switches room view → door
  view; leaving the bigger **leave box** switches to the room view of whichever room the sub is in. The gap between
  them stops the camera switching back and forth. Every switch is a Cinemachine blend (2 s).
  - *Across the door* (the way the sub passes), each box reaches a set distance from the door line, separately for
    left/right doors and top/bottom doors (the view is 32 wide but only 18 tall). The leave distance stays well
    inside the screen: the sub keeps moving while the blend to the room view plays, so leaving near the screen edge
    would let it slip off screen before the camera catches up.
  - *Along the wall*, each box is the door view shrunk by a margin, which keeps the sub on screen.
  - Leaving a leave box while already inside another door's enter box (two doors close together) goes straight to
    that door view.
- **Aiming:** the Sub's `AimCamera` is held inside the room the sub is in, too, and zooms in a bit more if the room
  is narrower than its view (it fits when the aim starts).
- **Fallback:** a sub that reaches another room without entering a door view (only possible at a door very near a
  corner) switches straight to that room's view, which can jump.
- **Who:** the `DiveDirector` knows the rooms and their door links (`GetDoorLinks`, `FindRoomAt`); the
  `CameraDirector` decides the views, during Launching and Diving. The launch passes down through the entrance's top
  door, so it blends through that door view into the entrance room like any other door, and the launch landing sits
  below that door view's leave box, so the camera has settled in the room view when the player takes over.
- *Proposed next, if the switches feel wrong in play:* tune the margins and blend times first.

### The tutorial level (team decision)
A new player's first dive goes through 4 small tutorial rooms before Zone 1. Built: the rooms (menu Depths > Rooms >
Create Tutorial Rooms), the stack above the entrance, both launches, beating the tutorial, the exit rule, the map
showing the tutorial in full once beaten, the upgrade depths raised by 90 m, and the tutorial cards.

- **Where it is:** the tutorial rooms are stacked **above Zone 1's entrance**, in the order of `ZoneData.tutorialRooms`
  (top to bottom). Each has a door on its top edge and one on its bottom edge; each room's bottom door sits on the
  top door of the room below it, and the lowest one's bottom door on the entrance's top door. So the tutorial's end
  *is* Zone 1's entrance. The `DiveDirector` sits at Zone 1's entrance (its top door), as before; it draws the
  tutorial rooms in the Scene view (cyan boxes), so the seabed and the exits can be built around them.
- **Always built, the same every dive:** the `DiveDirector` stacks them every dive and never needs to know whether
  the tutorial was beaten (it stays free of the Profile). They are planned after the main path and pick no random
  numbers for their layout, so a seed still replays the same Zone 1. They stay on the map every dive; once the
  tutorial is beaten (`GameFlow.IsTutorialDone`) the `MapScreen` shows them in full (`RevealTutorial`, asking
  `DiveDirector.GetTutorialRooms`): at once when it's beaten mid-dive, and from the start of every later dive. So
  the player sees they came from there.
- **Built like any room:** a Room prefab (painted cells, "Build cave walls") and a `RoomData`, but small: one screen
  (32 × 18) or a narrow shaft (32 × 36). Only fish and coral (the Harpoon, the starting claw, catches both).
  The top one is one screen too, with its top door in the middle, so the sea door's view shows exactly its width under
  the seabed. The seabed doesn't reach down beside it: that rock is never on screen (the camera is kept inside the
  room once the sub is through the door), so only the door has to join up. The tutorial is 90 units tall; the sea
  door stayed where the sub always dived in (the seabed and the first `DiveExit` stayed put) and the `DiveDirector`
  moved to (26, −100), under it.
- **The launch (`GameFlow`):** the sub always launches from the base. `GameFlow` asks the `DiveDirector` where the
  sea door is (`GetSeaDoor`: the top tutorial room's top door), so nothing has to be typed in twice.
  - Tutorial not beaten: the sub curves down into the top tutorial room, as the launch always did.
  - Tutorial beaten: the sub curves off the base toward the sea door, the screen fades to black before the camera
    reaches the door's view, the sub is put at Zone 1's landing (`Launch Landing Drop` below the entrance's top door)
    and the screen fades back in with the player in control. Quick every dive; tutorial rooms can be any shape.
    The camera cuts to the sub by itself: the `CameraDirector` treats any move of more than 10 units in one frame as
    a jump and cuts instead of blending (the teleport cheats get this too).
- **Beating the tutorial:** reaching Zone 1's entrance room (`GameFlow.BeatTutorial`). Then, at once: `Profile.tutorialDone` is
  saved, air and hull are refilled (so the first Zone 1 run is like every later one), and the exit rule starts over
  (see below). Losing the sub inside the tutorial means the next dive plays it again.
- **Exits:** one `DiveExit` at the tutorial's top (only reachable during the tutorial dive) and one at
  Zone 1's entrance (a scene object, placed by hand where the `DiveDirector` is). `GameFlow` counts an exit once the sub has left every exit, so on the tutorial dive the sub
  would end its dive the moment it reached Zone 1's entrance. So beating the tutorial resets that "has left" flag:
  from then on the dive works like any other.
- **Depth is the real depth** (surface = 0), so Zone 1 starts about 100 m down for everyone. The upgrades'
  `depthNeeded` values are raised by the depth of Zone 1's entrance: **+90 m** in `UpgradeTree.asset` (tree rows
  0 / 190 / 270 m, oxygen levels 150 / 210 / 270 m). The skill tree tables in section 8 give the depths measured
  from Zone 1's entrance. A zone's depth range (`ZoneData`) is still measured from its own entrance, so it doesn't
  change.
- **Doors never lock** in the tutorial. A skipped step waits: its cards show when its condition happens later.
- **Tutorial cards:** each step pauses the game and shows one or two cards from the `Tutorials` asset (the
  picture and caption of the pause menu's tutorial page, without the list), "1 / 3" in the heading. Three button
  slots that never move: BACK on the left (not on the first card), NEXT on the right (not on the last), and GOT IT
  in the middle only on the last card, which resumes the dive. So a misclick can be undone with BACK, and clicking
  NEXT twice can't close the last card unread. Escape resumes at once. A pause page in `GameFlow` (`PausePage.TutorialCard`, asked for with
  `ShowTutorialCards`), drawn by the `PauseMenu`. Which cards show when is one list in the `TutorialGuide`:

  | When | Cards |
  |------|-------|
  | in tutorial room 1 (the launch has landed) | Move, Pause, Map |
  | in tutorial room 2 (fish) | Shoot, Stun |
  | a creature is stunned | Change weapon, Fire the claw |
  | the claw latches (the tug of war starts) | Pull |
  | in tutorial room 3 (coral) | Which claw |
  | in Zone 1's entrance (the tutorial is beaten) | Air & hull |

  **Timing, so a card never comes as a jolt:** a step waits until the camera has settled (`CameraDirector.IsSettledOn`
  its room for room steps: room view, no blend; `IsBlending` false for the others), then `Show Delay` (0.6 s,
  TutorialGuide Inspector) with its condition still true. Then GameFlow slows the world to a stop over
  `Card Slow Down Seconds` (0.4 s real time, GameFlow Inspector; the one pause that isn't instant) while the
  PauseMenu fades the cards in (`CardFadeSeconds`). The player loses control at the start of the slow-down.

  Each step shows once per dive; the guide only runs on a dive that starts with the tutorial not beaten, and keeps
  running after it's beaten in that dive (for the last step). Shown cards aren't saved: losing the sub in the
  tutorial replays it, cards and all.
- **Upgrade cards (once ever):** the cards for things that need an upgrade are the TutorialGuide's second list,
  the *lasting steps*. They can show on any dive or **at the base** (the one pause page that can: the card popup
  covers the base's menus; there is no sub to take control from). Each has an id, saved in the Profile
  (`seenTutorialSteps`, through `GameFlow.MarkTutorialStepSeen`) once its cards have shown, so they never show again.

  | Id (saved) | When | Cards |
  |------------|------|-------|
  | dash | the Dash upgrade is owned (right after buying it at the base) | Dash |
  | hook | the Hook is owned (right after buying it) | Which claw |
  | hook duel | the Hook latches onto a stunned crab or worm (its first tug of war) | Lunge, Surge |

  A save that already owns Dash or the Hook gets the card once, the next time the base opens.
  For testing, the DevCheats panel's T switches "tutorial beaten" on and off (saves and reloads).

### Open questions
- Other room sizes besides 2×2 (the table above): yes, or 2×2 only?
- Will the artist paint in greyscale for the gradient map? Must be decided before they start drawing.
- Does every fight lock the doors until it's beaten, or only some rooms? Affects pacing and whether players
  can sneak past enemies.
