using System.Collections.Generic;
using System.IO;
using Depths.Enemies;
using Depths.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Depths.EditorTools
{
    /// <summary>
    /// MAKES THE TUTORIAL ROOMS (editor only, never in the game): menu Depths > Rooms > Create Tutorial Rooms.
    ///   - builds the 4 tutorial room prefabs from the maps below (cells painted, cave walls built), in
    ///     _Depth/Prefabs/Rooms/Zone 1 Rooms/tutorial rooms, and their RoomData (with their enemies) in
    ///     _Depth/Data/Rooms/Zone 1 Rooms/tutorial rooms;
    ///   - puts them in Zone 1's Tutorial Rooms, top to bottom;
    ///   - moves the open scene's DiveDirector down so the tutorial's sea door stays where the sub dived in before
    ///     (the seabed, the DiveExit and the launch curve then fit without changes). Save the scene afterwards.
    /// Running it again rebuilds the four rooms (it asks first) and moves nothing that's already in place.
    /// After that, the rooms are normal rooms: change them in Prefab Mode like any other room.
    ///
    /// The maps: one string per row, the TOP row first. '#' = rock, '.' = water. The outer 2 cells are the
    /// locked edge (the Room decides those; the map only shows them so the rooms are easy to read).
    ///
    /// To change...
    ///   - a room's shape, doors or enemies before it's built:  its Make...() method below, then run the menu again
    /// </summary>
    public static class TutorialRoomMaker
    {
        private const string PrefabFolder = "Assets/_Depth/Prefabs/Rooms/Zone 1 Rooms/tutorial rooms";
        private const string DataFolder = "Assets/_Depth/Data/Rooms/Zone 1 Rooms/tutorial rooms";
        private const string ZonePath = "Assets/_Depth/Data/Zones/Zone 1.asset";
        private const string FishPath = "Assets/_Depth/Prefabs/Sprites/Fish.prefab";
        private const string CoralPath = "Assets/_Depth/Prefabs/Sprites/Coral.prefab";

        // Like the Zone 1 entrance, so the tutorial's walls look the same as Zone 1's.
        private const int Smoothing = 2;
        private const float Bumpiness = 0.6f;

        // One spawn spot of a room: its name, where it is (units from the room's bottom-left corner), what spawns there.
        private struct Spot
        {
            public string name;
            public Vector2 position;
            public Enemy enemy;
        }

        // ---------------------------------------------------------------- Menu

        [MenuItem("Depths/Rooms/Create Tutorial Rooms")]
        private static void CreateTutorialRooms()
        {
            ZoneData zone = AssetDatabase.LoadAssetAtPath<ZoneData>(ZonePath);
            Enemy fish = LoadEnemy(FishPath);
            Enemy coral = LoadEnemy(CoralPath);
            if (zone == null || fish == null || coral == null)
            {
                Debug.LogError($"Create Tutorial Rooms: couldn't load {ZonePath}, {FishPath} or {CoralPath}.");
                return;
            }
            if (File.Exists(PrefabFolder + "/tutorial 1 move.prefab") &&
                !EditorUtility.DisplayDialog("Create Tutorial Rooms",
                    "The tutorial rooms already exist. Build them again from the maps? Changes you made to the four " +
                    "prefabs and their RoomData are lost.", "Rebuild", "Cancel"))
            {
                return;
            }

            EnsureFolder(PrefabFolder);
            EnsureFolder(DataFolder);

            // Where the sub dives in now, before the tutorial rooms change it (see MoveDiveDirector).
            DiveDirector director = Object.FindAnyObjectByType<DiveDirector>();
            Vector2 seaDoorBefore = director != null ? director.GetSeaDoor() : Vector2.zero;

            List<RoomData> rooms = new List<RoomData>();
            rooms.Add(MakeMoveRoom());
            rooms.Add(MakeFishRoom(fish));
            rooms.Add(MakeCoralRoom(coral));
            rooms.Add(MakeTogetherRoom(fish, coral));
            if (rooms.Contains(null))
            {
                return; // the room's error is in the Console
            }

            Undo.RecordObject(zone, "Create Tutorial Rooms");
            zone.tutorialRooms = rooms;
            EditorUtility.SetDirty(zone);
            AssetDatabase.SaveAssets();

            MoveDiveDirector(director, zone, seaDoorBefore);
            Debug.Log($"Create Tutorial Rooms: 4 rooms in {PrefabFolder}, their RoomData in {DataFolder}, and Zone 1's " +
                      "Tutorial Rooms set.");
        }

        // ---------------------------------------------------------------- The four rooms

        // Room 1: learn to move. A big calm cave (2 × 2 screens, like Zone 1's entrance, so the seabed and the launch
        // fit its top door). The sub lands under the top door, swims round a rock island and out at the bottom right.
        // No enemies.
        private static RoomData MakeMoveRoom()
        {
            string[] map =
            {
                "#############################......#############################",
                "#############################......#############################",
                "########...............................................#########",
                "#######.................................................########",
                "######...................................................#######",
                "#####.....................................................######",
                "####.......................................................#####",
                "####........................................................####",
                "###.........................................................####",
                "###.........................................................####",
                "####.........................................................###",
                "#####........................................................###",
                "######......................................................####",
                "########....................................................####",
                "##########.................................................#####",
                "###########................................................#####",
                "##########..................................................####",
                "########....................######..........................####",
                "######....................##########.......................#####",
                "#####.....................##########.....................#######",
                "####....................##############.................#########",
                "####....................##############...............###########",
                "#####...................##############..............############",
                "######....................##########.................###########",
                "#######...................##########...................#########",
                "#######......................####........................#######",
                "########..................................................######",
                "#########..................................................#####",
                "##########.................................................#####",
                "###########...............................................######",
                "############.............................................#######",
                "##############..........................................########",
                "################.......................................#########",
                "##################...................................###########",
                "#########################################......#################",
                "#########################################......#################",
            };
            return MakeRoom("tutorial 1 move", RoomType.Shaft, map, 32, 44, 11, new Spot[0]);
        }

        // Room 2: shoot, stun, grab, pull. One screen with one fish in open water: it never chases, so the player
        // can learn the whole stun → claw → pull loop in peace. In at the top right, out at the bottom left.
        private static RoomData MakeFishRoom(Enemy fish)
        {
            string[] map =
            {
                "####################......######",
                "####################......######",
                "#####.........................##",
                "#####.........................##",
                "####.........................###",
                "###.........................####",
                "##...........................###",
                "##...........................###",
                "##............................##",
                "##............................##",
                "##............................##",
                "##............................##",
                "##...........................###",
                "###............##............###",
                "###...........####..........####",
                "####..........####.........#####",
                "######......####################",
                "######......####################",
            };
            Spot[] spots = { NewSpot("Spot 0 (fish)", 16.5f, 10f, fish) };
            return MakeRoom("tutorial 2 fish", RoomType.Arena, map, 23, 9, 12, spots);
        }

        // Room 3: getting shot. A narrow shaft (1 × 2 screens) with a coral on a ledge at the right: the way down
        // passes its line of fire on the left, then turns under the ledge to the bottom door.
        private static RoomData MakeCoralRoom(Enemy coral)
        {
            string[] map =
            {
                "######......####################",
                "######......####################",
                "####......................######",
                "####.....................#######",
                "###......................#######",
                "###.......................######",
                "####.......................#####",
                "#####.......................####",
                "####........................####",
                "###.........................####",
                "###........................#####",
                "##........................######",
                "###.....................########",
                "###..................###########",
                "####..............##############",
                "####.............###############",
                "###...............##############",
                "###.................############",
                "##........................######",
                "##..........................####",
                "###..........................###",
                "###..........................###",
                "#####.........................##",
                "#######.......................##",
                "########.....................###",
                "#######......................###",
                "#####.......................####",
                "####........................####",
                "###..........................###",
                "###..........................###",
                "####.........................###",
                "#####.........................##",
                "######........................##",
                "#######......................###",
                "####################......######",
                "####################......######",
            };
            Spot[] spots = { NewSpot("Spot 0 (coral)", 22.5f, 24f, coral) };
            return MakeRoom("tutorial 3 coral", RoomType.Shaft, map, 9, 23, 13, spots);
        }

        // Room 4: both together. One screen: a coral on a bump in the floor, a fish at the left. In at the top right,
        // out at the bottom left, into Zone 1's entrance.
        private static RoomData MakeTogetherRoom(Enemy fish, Enemy coral)
        {
            string[] map =
            {
                "####################......######",
                "####################......######",
                "####......................######",
                "####.......................#####",
                "###........................#####",
                "##..........................####",
                "##..........................####",
                "##...........................###",
                "##............................##",
                "##............................##",
                "##............................##",
                "##............................##",
                "##............................##",
                "###...............##..........##",
                "####.............####........###",
                "#####............####.......####",
                "########......##################",
                "########......##################",
            };
            Spot[] spots =
            {
                NewSpot("Spot 0 (coral)", 19f, 6f, coral),
                NewSpot("Spot 1 (fish)", 9f, 10f, fish),
            };
            return MakeRoom("tutorial 4 fish and coral", RoomType.Arena, map, 23, 11, 14, spots);
        }

        // ---------------------------------------------------------------- Building one room

        // Builds one room in the open scene from its map (top door, bottom door, spawn spots), paints the cells,
        // builds the cave walls, saves it as a prefab (replacing an old one) and removes it from the scene.
        // Then makes or updates its RoomData with one enemy combination (the enemies on the spots, in order).
        // Returns the RoomData, or null if the walls couldn't be built (the reason is in the Console).
        private static RoomData MakeRoom(string roomName, RoomType type, string[] map, int topDoor, int bottomDoor,
                                         int wallSeed, Spot[] spots)
        {
            int width = map[0].Length;
            int height = map.Length;

            GameObject root = new GameObject(roomName);
            Room room = root.AddComponent<Room>();
            Transform top = AddChild(root, "Door Top", new Vector2(topDoor, height));
            Transform bottom = AddChild(root, "Door Bottom", new Vector2(bottomDoor, 0));

            // Room's fields are private (set in the Inspector), so the tool sets them the way the Inspector does.
            SerializedObject fields = new SerializedObject(room);
            fields.FindProperty("size").vector2IntValue = new Vector2Int(width, height);
            SetArray(fields.FindProperty("doors"), new Object[] { top, bottom });
            Object[] spotObjects = new Object[spots.Length];
            for (int i = 0; i < spots.Length; i++)
            {
                spotObjects[i] = AddChild(root, spots[i].name, spots[i].position);
            }
            SetArray(fields.FindProperty("spawnSpots"), spotObjects);
            fields.FindProperty("wallSeed").intValue = wallSeed;
            fields.FindProperty("smoothing").intValue = Smoothing;
            fields.FindProperty("bumpiness").floatValue = Bumpiness;
            fields.ApplyModifiedPropertiesWithoutUndo();

            // Paint the cells: map row 0 is the top row (y = height - 1).
            for (int row = 0; row < height; row++)
            {
                for (int x = 0; x < width; x++)
                {
                    room.SetRock(x, height - 1 - row, map[row][x] == '#');
                }
            }

            foreach (string problem in room.FindProblems())
            {
                Debug.LogError($"Create Tutorial Rooms: {roomName}: {problem}");
            }
            if (!RoomWallBuilder.Build(room))
            {
                Object.DestroyImmediate(root);
                return null;
            }

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabFolder}/{roomName}.prefab");
            Object.DestroyImmediate(root);

            string dataPath = $"{DataFolder}/{roomName}.asset";
            RoomData data = AssetDatabase.LoadAssetAtPath<RoomData>(dataPath);
            if (data == null)
            {
                data = ScriptableObject.CreateInstance<RoomData>();
                AssetDatabase.CreateAsset(data, dataPath);
            }
            data.prefab = prefab.GetComponent<Room>();
            data.type = type;
            data.maxUsesPerDive = 1;
            data.enemyCombinations = new List<EnemyCombination>();
            if (spots.Length > 0)
            {
                EnemyCombination combination = new EnemyCombination();
                combination.name = "tutorial";
                combination.enemies = new Enemy[spots.Length];
                for (int i = 0; i < spots.Length; i++)
                {
                    combination.enemies[i] = spots[i].enemy;
                }
                data.enemyCombinations.Add(combination);
            }
            EditorUtility.SetDirty(data);
            return data;
        }

        // ---------------------------------------------------------------- Scene

        // Moves the DiveDirector so the sea door (where the sub dives in) is where it was before the tutorial rooms
        // were set: the tutorial grows downward, so the seabed, the DiveExit and the launch curve still fit.
        // Does nothing if it's already in place (running the menu again), or if the DiveDirector uses another zone.
        private static void MoveDiveDirector(DiveDirector director, ZoneData zone, Vector2 seaDoorBefore)
        {
            if (director == null)
            {
                Debug.LogWarning("Create Tutorial Rooms: the open scene has no DiveDirector. Open the Game scene and " +
                                 "move its DiveDirector down until the tutorial's top door (yellow line) is where the " +
                                 "sub dives in.");
                return;
            }
            Object directorZone = new SerializedObject(director).FindProperty("zone").objectReferenceValue;
            if (directorZone != zone)
            {
                Debug.LogWarning("Create Tutorial Rooms: the scene's DiveDirector uses another zone, so it wasn't moved.", director);
                return;
            }

            Vector2 shift = seaDoorBefore - director.GetSeaDoor();
            if (shift.sqrMagnitude < 0.0001f)
            {
                return;
            }
            Undo.RecordObject(director.transform, "Create Tutorial Rooms");
            director.transform.position += (Vector3)shift;
            EditorSceneManager.MarkSceneDirty(director.gameObject.scene);
            Debug.Log($"Create Tutorial Rooms: moved the DiveDirector by {shift} to {director.transform.position}, so the " +
                      "tutorial's top door is where the sub dived in before. Save the scene to keep it.", director);
        }

        // ---------------------------------------------------------------- Helpers

        private static Spot NewSpot(string name, float x, float y, Enemy enemy)
        {
            Spot spot = new Spot();
            spot.name = name;
            spot.position = new Vector2(x, y);
            spot.enemy = enemy;
            return spot;
        }

        private static Transform AddChild(GameObject parent, string childName, Vector2 localPosition)
        {
            GameObject child = new GameObject(childName);
            child.transform.SetParent(parent.transform, false);
            child.transform.localPosition = localPosition;
            return child.transform;
        }

        private static void SetArray(SerializedProperty array, Object[] values)
        {
            array.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
            {
                array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            }
        }

        private static Enemy LoadEnemy(string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            return prefab != null ? prefab.GetComponent<Enemy>() : null;
        }

        // Makes a folder (and its parents) inside Assets/ through the AssetDatabase, so Unity knows about it at once.
        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder))
            {
                return;
            }
            string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }
    }
}
