using System.Collections.Generic;
using Depths.Combat;
using Depths.Enemies;
using Depths.Player;
using Depths.Progression;
using Depths.UI;
using Depths.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Depths.Core
{
    /// <summary>
    /// DEV CHEATS: a testing panel. F1 opens and closes it; while it is open, the number keys (or a click on a line)
    /// run a cheat. Only in the Unity editor and in Development Builds: in a normal build it switches itself off.
    ///
    ///   1  God mode (hits push, no hull damage)    on/off      7  Stun every creature nearby
    ///   2  Endless air                             on/off      8  Win the tug of war now
    ///   3  No weapon cooldowns                     on/off      9  Teleport to the next room
    ///   4  Refill hull and air                                 0  Teleport to the end room
    ///   5  Air down to a few seconds                           -  Teleport to the exit (ends the dive)
    ///   6  + salvage (diving: carried; at the base: banked)    =  Own every upgrade + depth record, reload
    ///                                                          Delete  Delete the save file, reload
    ///                                                          T  Tutorial beaten on/off (saves), reload
    ///                                                          B  Beat the boss (its core extracted: the ending)
    ///                                                          L  Open every creature log page (saves)
    /// The three switches stay on across dives until Play mode stops.
    ///
    /// Owns: the panel, the cheat keys, and the switches.
    /// Never does: change the sub, a creature or the duel itself: it calls their testing hooks (Submarine.Cheats.cs,
    ///       Claw.WinTugNow) or their normal public methods (AddSalvage, Enemy.Hit, Enemy.Extract, Profile).
    ///
    /// Two exceptions to the usual rules, allowed because this is a testing tool:
    ///   - Keys: read through Unity's old OnGUI events, not the InputReader, so the game's controls stay untouched.
    ///   - Saving and reloading: the Profile cheats save the Profile and reload the scene themselves (GameFlow
    ///     normally decides both). The reload is how the base shows the new salvage and upgrades.
    ///
    /// To change...
    ///   - a number (salvage per press, stun radius, ...):  the Inspector fields
    ///   - add a cheat:  a line in DrawPanel() and a case in RunCheat(), with the same key
    ///
    /// Setup: on the GameFlow prefab, next to GameFlow, with the Profile, UpgradeTree and CreatureLog assets assigned.
    /// </summary>
    public class DevCheats : MonoBehaviour
    {
        [Header("Shared assets (the same ones GameFlow uses)")]
        [Tooltip("The Profile asset (in _Depth/Settings), for the salvage, upgrade and save cheats.")]
        [SerializeField] private Profile profile;

        [Tooltip("The UpgradeTree asset (in _Depth/Data/Upgrades), for \"own every upgrade\".")]
        [SerializeField] private UpgradeTree upgradeTree;

        [Tooltip("The CreatureLog asset (in _Depth/Data/CreatureLog), for \"open every creature log page\".")]
        [SerializeField] private CreatureLog creatureLog;

        [Header("Numbers")]
        [Tooltip("Salvage added to what the sub carries, per press, while diving.")]
        [SerializeField] private int carriedSalvagePerPress = 100;

        [Tooltip("Salvage added to the bank, per press, at the base.")]
        [SerializeField] private int bankedSalvagePerPress = 1000;

        [Tooltip("How far from the sub creatures get stunned, in units.")]
        [SerializeField] private float stunRadius = 30f;

        [Tooltip("Seconds of air left after \"air down\".")]
        [SerializeField] private float lowAirSeconds = 10f;

        [Tooltip("The deepest-depth record set by \"own every upgrade\", in meters, so every depth-locked upgrade opens.")]
        [SerializeField] private float depthRecord = 9999f;

        // How far inside a room's door the sub lands when it teleports there, in units (doors are open water).
        private const float DoorStepIn = 4f;

        // How long a cheat's message stays on the panel, in real seconds.
        private const float MessageSeconds = 3f;

        // The panel's size on a 1080p screen; it scales with the screen height.
        private const float PanelWidth = 430f;
        private const float ReferenceHeight = 1080f;

        // The switches. Static, so they survive the scene reload after each dive (reset when Play mode starts).
        private static bool panelOpen;
        private static bool godMode;
        private static bool infiniteAir;
        private static bool noCooldowns;

        private string message = "";
        private float messageUntil;      // a Time.unscaledTime value
        private GUIStyle lineStyle;
        private GUIStyle textStyle;

        // Static fields survive between Play sessions in the editor (domain reload is off): reset them each time.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetWhenGameStarts()
        {
            panelOpen = false;
            godMode = false;
            infiniteAir = false;
            noCooldowns = false;
        }

        // ---------------------------------------------------------------- Unity events

        // Only in the editor and Development Builds. A disabled component gets no Update and no OnGUI.
        private void Awake()
        {
            if (!Debug.isDebugBuild)
            {
                enabled = false;
            }
        }

        // Hands the switches to the sub every frame, so a new sub (after a reload) gets them too.
        private void Update()
        {
            Submarine sub = Submarine.Current;
            if (sub != null)
            {
                sub.SetCheats(godMode, infiniteAir, noCooldowns);
            }
        }

        // OnGUI runs several times per frame, once per event (a key, a click, drawing).
        private void OnGUI()
        {
            Event e = Event.current;
            if (e.type == EventType.KeyDown && e.keyCode != KeyCode.None)
            {
                if (e.keyCode == KeyCode.F1)
                {
                    panelOpen = !panelOpen;
                    e.Use();
                }
                else if (panelOpen && RunCheat(e.keyCode))
                {
                    e.Use();
                }
            }

            if (panelOpen)
            {
                DrawPanel();
            }
        }

        // ---------------------------------------------------------------- Panel

        private void DrawPanel()
        {
            if (lineStyle == null)
            {
                // Styles can only be made inside OnGUI.
                lineStyle = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleLeft, fontSize = 16 };
                textStyle = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true };
            }

            // Draw as if the screen were 1080 pixels high, so the panel is the same size on every screen.
            float scale = Screen.height / ReferenceHeight;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float screenWidth = Screen.width / scale;

            GUILayout.BeginArea(new Rect(screenWidth - PanelWidth - 16f, 16f, PanelWidth, ReferenceHeight - 32f));
            GUILayout.BeginVertical(GUI.skin.box);

            GUILayout.Label("DEV CHEATS   (F1 closes)   " + DescribeWhere(), textStyle);

            DrawLine(KeyCode.Alpha1, "1", "God mode (no hull damage)", godMode);
            DrawLine(KeyCode.Alpha2, "2", "Endless air", infiniteAir);
            DrawLine(KeyCode.Alpha3, "3", "No weapon cooldowns", noCooldowns);
            DrawLine(KeyCode.Alpha4, "4", "Refill hull and air");
            DrawLine(KeyCode.Alpha5, "5", "Air down to " + lowAirSeconds + " s");
            DrawLine(KeyCode.Alpha6, "6", "+" + carriedSalvagePerPress + " salvage (base: +" + bankedSalvagePerPress + " banked)");
            DrawLine(KeyCode.Alpha7, "7", "Stun every creature nearby");
            DrawLine(KeyCode.Alpha8, "8", "Win the tug of war now");
            DrawLine(KeyCode.Alpha9, "9", "Teleport to the next room");
            DrawLine(KeyCode.Alpha0, "0", "Teleport to the end room");
            DrawLine(KeyCode.Minus, "-", "Teleport to the exit (ends the dive)");
            DrawLine(KeyCode.Equals, "=", "Own every upgrade + depth record (reloads)");
            DrawLine(KeyCode.Delete, "Del", "Delete the save file (reloads)");
            DrawLine(KeyCode.T, "T", "Tutorial beaten (reloads)", profile != null && profile.TutorialDone);
            DrawLine(KeyCode.B, "B", "Beat the boss (plays the ending)");
            DrawLine(KeyCode.L, "L", "Open every creature log page");

            if (Time.unscaledTime < messageUntil)
            {
                GUILayout.Label(message, textStyle);
            }

            GUILayout.EndVertical();
            GUILayout.EndArea();
            GUI.matrix = Matrix4x4.identity;
        }

        // One clickable line of the panel. (A click while diving also fires the sub's weapon: prefer the keys.)
        private void DrawLine(KeyCode key, string keyName, string label)
        {
            if (GUILayout.Button(keyName + "    " + label, lineStyle))
            {
                RunCheat(key);
            }
        }

        // A line for a switch: shows whether it is on.
        private void DrawLine(KeyCode key, string keyName, string label, bool on)
        {
            string state = on ? "   [ON]" : "   [off]";
            DrawLine(key, keyName, label + state);
        }

        // The phase, and which room the sub is in, for the panel's title line.
        private string DescribeWhere()
        {
            if (GameFlow.Current == null)
            {
                return "";
            }
            string where = GameFlow.Current.GetPhase().ToString();

            Submarine sub = Submarine.Current;
            DiveDirector director = DiveDirector.Current;
            if (sub != null && director != null && director.GetRooms().Count > 0)
            {
                List<Room> rooms = director.GetRooms();
                int index = rooms.IndexOf(director.FindRoomAt(sub.transform.position));
                if (index >= 0)
                {
                    where += ", room " + (index + 1) + " / " + rooms.Count;
                }
            }
            return where;
        }

        private void Say(string text)
        {
            message = text;
            messageUntil = Time.unscaledTime + MessageSeconds;
            Debug.Log("DevCheats: " + text);
        }

        // ---------------------------------------------------------------- Cheats

        // Runs the cheat on this key. Returns false if no cheat uses the key (so the key isn't swallowed).
        private bool RunCheat(KeyCode key)
        {
            switch (key)
            {
                case KeyCode.Alpha1:
                    godMode = !godMode;
                    Say("God mode " + (godMode ? "on" : "off"));
                    return true;
                case KeyCode.Alpha2:
                    infiniteAir = !infiniteAir;
                    Say("Endless air " + (infiniteAir ? "on" : "off"));
                    return true;
                case KeyCode.Alpha3:
                    noCooldowns = !noCooldowns;
                    Say("No weapon cooldowns " + (noCooldowns ? "on" : "off"));
                    return true;
                case KeyCode.Alpha4:
                    if (CanUseSub())
                    {
                        Submarine.Current.CheatRefill();
                        Say("Hull and air refilled");
                    }
                    return true;
                case KeyCode.Alpha5:
                    if (CanUseSub())
                    {
                        Submarine.Current.CheatSetOxygen(lowAirSeconds);
                        Say("Air set to " + lowAirSeconds + " s");
                    }
                    return true;
                case KeyCode.Alpha6:
                    AddSalvage();
                    return true;
                case KeyCode.Alpha7:
                    if (CanUseSub())
                    {
                        StunNearby();
                    }
                    return true;
                case KeyCode.Alpha8:
                    if (CanUseSub())
                    {
                        bool won = Submarine.Current.CheatWinTug();
                        Say(won ? "Tug of war won" : "No claw is latched onto a creature");
                    }
                    return true;
                case KeyCode.Alpha9:
                    if (CanUseSub())
                    {
                        TeleportToNextRoom();
                    }
                    return true;
                case KeyCode.Alpha0:
                    if (CanUseSub())
                    {
                        TeleportToEndRoom();
                    }
                    return true;
                case KeyCode.Minus:
                    if (CanUseSub())
                    {
                        TeleportToExit();
                    }
                    return true;
                case KeyCode.Equals:
                    OwnEveryUpgrade();
                    return true;
                case KeyCode.Delete:
                    DeleteSave();
                    return true;
                case KeyCode.T:
                    ToggleTutorialDone();
                    return true;
                case KeyCode.L:
                    UnlockEveryCreature();
                    return true;
                case KeyCode.B:
                    if (CanUseSub())
                    {
                        BeatTheBoss();
                    }
                    return true;
            }
            return false;
        }

        // The sub cheats only make sense while the player steers it (not at the base, the launch or the results).
        private bool CanUseSub()
        {
            if (Submarine.Current == null || GameFlow.Current == null || GameFlow.Current.GetPhase() != GamePhase.Diving)
            {
                Say("Only while diving");
                return false;
            }
            return true;
        }

        // Diving: salvage the sub carries (banked when the dive ends, like real salvage).
        // At the base: straight into the bank, saved, and the scene reloads so the base shows it.
        private void AddSalvage()
        {
            if (GameFlow.Current == null)
            {
                return;
            }

            GamePhase phase = GameFlow.Current.GetPhase();
            if (phase == GamePhase.Diving && Submarine.Current != null)
            {
                Submarine.Current.AddSalvage(carriedSalvagePerPress);
                Say("+" + carriedSalvagePerPress + " salvage carried");
            }
            else if (phase == GamePhase.AtBase)
            {
                if (!HasProfile())
                {
                    return;
                }
                profile.BankSalvage(bankedSalvagePerPress);
                profile.Save();
                Say("+" + bankedSalvagePerPress + " salvage banked");
                ReloadScene();
            }
            else
            {
                Say("Only while diving or at the base");
            }
        }

        // Extracts the boss's core wherever the sub is, as if the claw had won the tug of war: the boss sinks, its
        // salvage goes to the sub, and GameFlow sees it and ends the dive into the story's ending.
        private void BeatTheBoss()
        {
            BossEnemy boss = FindAnyObjectByType<BossEnemy>();
            if (boss == null)
            {
                Say("No boss in this dive");
                return;
            }
            Submarine.Current.RecordExtractedCreature(boss.GetCreatureLogId());
            int salvage = boss.Extract();
            Submarine.Current.AddSalvage(salvage);
            Say("Boss beaten (+" + salvage + " salvage): the ending follows");
        }

        // Fills the stun meter of every creature near the sub, through the same Hit any weapon uses.
        private void StunNearby()
        {
            Vector2 subPosition = Submarine.Current.transform.position;

            // Every creature with a collider inside the circle, once each (a worm has many parts).
            List<Enemy> found = new List<Enemy>();
            foreach (Collider2D part in Physics2D.OverlapCircleAll(subPosition, stunRadius))
            {
                Enemy enemy = part.GetComponentInParent<Enemy>();
                if (enemy != null && !found.Contains(enemy))
                {
                    found.Add(enemy);
                }
            }

            int stunned = 0;
            foreach (Enemy enemy in found)
            {
                enemy.Hit(new HitInfo { Stun = 1000000f });
                if (enemy.IsStunned())
                {
                    stunned++;
                }
            }
            Say(stunned + " creature(s) stunned");
        }

        private void TeleportToNextRoom()
        {
            DiveDirector director = DiveDirector.Current;
            if (director == null || director.GetRooms().Count == 0)
            {
                Say("This scene has no built level");
                return;
            }

            // GetRooms lists the entrance, the main path up to the end room, then the tutorial rooms (top to bottom,
            // above the entrance). So "next" goes: sea -> entrance (skips the tutorial), tutorial room -> the one
            // below it -> entrance, then along the main path to the end room.
            List<Room> rooms = director.GetRooms();
            int end = rooms.IndexOf(director.GetEndRoom());
            int here = rooms.IndexOf(director.FindRoomAt(Submarine.Current.transform.position));  // -1 = in the sea
            if (here == end)
            {
                Say("Already in the end room");
                return;
            }

            int next;
            if (here == -1)
            {
                next = 0;                                      // from the sea: the entrance
            }
            else if (here > end)
            {
                next = here + 1 < rooms.Count ? here + 1 : 0;  // in the tutorial: the one below, then the entrance
            }
            else
            {
                next = here + 1;                               // on the main path
            }
            TeleportIntoRoom(rooms[next], next + 1, rooms.Count);
        }

        // The end room is the last room of the main path (not the last of GetRooms: the tutorial rooms come after it).
        private void TeleportToEndRoom()
        {
            DiveDirector director = DiveDirector.Current;
            Room endRoom = director != null ? director.GetEndRoom() : null;
            if (endRoom == null)
            {
                Say("This scene has no built level");
                return;
            }

            List<Room> rooms = director.GetRooms();
            TeleportIntoRoom(endRoom, rooms.IndexOf(endRoom) + 1, rooms.Count);
        }

        // Puts the sub just inside the door the main path enters the room through (doors are always open water).
        private void TeleportIntoRoom(Room room, int number, int count)
        {
            foreach (DoorLink link in DiveDirector.Current.GetDoorLinks())
            {
                Vector2 point;
                if (link.roomB == room)
                {
                    // Coming from roomA: carry on through the door, into roomB.
                    point = link.position + Room.OutwardDirection(link.side) * DoorStepIn;
                }
                else if (link.roomA == room && link.roomB == null)
                {
                    // The entrance's door to the sea: step back inside the entrance.
                    point = link.position - Room.OutwardDirection(link.side) * DoorStepIn;
                }
                else
                {
                    continue;
                }

                Submarine.Current.CheatTeleport(point);
                Say("Teleported to room " + number + " / " + count);
                return;
            }
            Say("Couldn't find a door into that room");
        }

        // GameFlow notices the sub inside the exit and ends the dive as "reached the exit".
        private void TeleportToExit()
        {
            if (!DiveExit.AnyInScene())
            {
                Say("This scene has no DiveExit");
                return;
            }
            Submarine.Current.CheatTeleport(DiveExit.GetFirstCenter());
            Say("Teleported to the exit");
        }

        // Owns every upgrade in the tree and sets the depth record, then reloads so the base and the next dive use them.
        private void OwnEveryUpgrade()
        {
            if (!HasProfile())
            {
                return;
            }
            if (upgradeTree == null)
            {
                Say("Assign the UpgradeTree asset on DevCheats (GameFlow prefab)");
                return;
            }

            foreach (Upgrade upgrade in upgradeTree.upgrades)
            {
                profile.AddUpgrade(upgrade.id);
            }
            profile.RecordDepth(depthRecord);
            profile.Save();
            Say("Every upgrade owned");
            ReloadScene();
        }

        // Unlocks every creature of the CreatureLog asset and saves. No reload: the base's Creature Log page reads the
        // Profile each time it opens.
        private void UnlockEveryCreature()
        {
            if (!HasProfile())
            {
                return;
            }
            if (creatureLog == null)
            {
                Say("Assign the CreatureLog asset on DevCheats (GameFlow prefab)");
                return;
            }

            foreach (Creature creature in creatureLog.creatures)
            {
                profile.UnlockCreature(creature.id);
            }
            profile.Save();
            Say("Every creature log page open");
        }

        private void DeleteSave()
        {
            if (!HasProfile())
            {
                return;
            }
            profile.DeleteSaveFile();
            Say("Save file deleted");
            ReloadScene();
        }

        // Skips the tutorial (dives start at Zone 1's entrance) or forgets it was beaten (the next dive plays it,
        // cards and all), then reloads so the next dive uses it.
        private void ToggleTutorialDone()
        {
            if (!HasProfile())
            {
                return;
            }
            if (profile.TutorialDone)
            {
                profile.ClearTutorialDone();
                Say("Tutorial not beaten: the next dive plays it");
            }
            else
            {
                profile.MarkTutorialDone();
                Say("Tutorial beaten: dives start at Zone 1");
            }
            profile.Save();
            ReloadScene();
        }

        private bool HasProfile()
        {
            if (profile == null)
            {
                Say("Assign the Profile asset on DevCheats (GameFlow prefab)");
                return false;
            }
            return true;
        }

        // Back to the base with the saved progress read fresh (GameFlow loads the Profile in Awake).
        private void ReloadScene()
        {
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }
    }
}
