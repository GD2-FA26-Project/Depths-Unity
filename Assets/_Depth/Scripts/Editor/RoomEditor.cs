using System.Collections.Generic;
using System.IO;
using Depths.World;
using UnityEditor;
using UnityEngine;

// The namespace isn't "Depths.Editor": inside it, the word "Editor" would mean the namespace instead of Unity's
// Editor class that RoomEditor extends.
namespace Depths.EditorTools
{
    /// <summary>
    /// EDITOR TOOLS FOR ROOMS (editor only, never in the game):
    ///   - the Room Inspector: shows the room's problems (Room.FindProblems) or "Room OK", and a
    ///     "Build greybox walls" button
    ///   - greybox walls: plain grey boxes along the room's edges with gaps at the doors, on the Walls layer.
    ///     For testing the generator before the real art (SpriteShape walls) exists.
    ///   - painting cells: with "Paint cells" on, click or drag in the Scene view with the rock or water brush
    ///     (Shift swaps them). "Clear all" / "Fill all" start the room over, empty or solid.
    ///     The painted cells and the finished wall outlines (white, red if they can't be built) are drawn on top.
    ///   - the "Build cave walls" button: RoomWallBuilder turns the painted cells into SpriteShape walls.
    ///   - the RoomData Inspector (RoomDataEditor, at the end of this file): lists the prefab's spawn spots by
    ///     number, shows the RoomData's problems (RoomData.FindProblems), and a "Fit every combination to the
    ///     spawn spots" button.
    ///   - the menu Depths > Rooms > Create Test Rooms: makes a set of greybox test room prefabs and a door cap
    ///     in _Depth/Prefabs/Rooms/Test, their RoomData assets in _Depth/Data/Rooms/Test, and a test zone
    ///     (_Depth/Data/Zones/Test_Zone) that uses them. Running it again rebuilds them.
    ///
    /// To change...
    ///   - the test rooms (sizes, doors):        CreateTestRooms()
    ///   - how greybox walls look (thickness):   the constants below
    ///   - how painted cells look:               RockCellColor, LockedCellColor
    ///   - how the cave walls are made:          RoomWallBuilder
    /// </summary>
    [CustomEditor(typeof(Room))]
    public class RoomEditor : Editor
    {
        private const string GreyboxChildName = "Greybox";
        private const float WallThickness = 2f;
        private static readonly Color WallColor = new Color(0.25f, 0.3f, 0.35f);
        private static readonly Color CapColor = new Color(0.45f, 0.3f, 0.25f); // brown, to tell caps from walls
        private static readonly Color RockCellColor = new Color(0.45f, 0.5f, 0.55f, 0.6f);
        private static readonly Color LockedCellColor = new Color(0.15f, 0.17f, 0.2f, 0.8f);

        // Painting state, shared by every Room Inspector while the editor is open.
        private static bool painting;
        private static bool erasing; // the brush paints water instead of rock
        private static int brushSize = 2;
        private static int strokeUndoGroup; // one mouse stroke = one Undo step

        // A plain white square, 1 × 1 unit, made once by this tool.
        private const string SquareSpritePath = "Assets/_Depth/Art/Environment/Greybox_Square.png";
        private const string TestRoomFolder = "Assets/_Depth/Prefabs/Rooms/Test";
        private const string TestRoomDataFolder = "Assets/_Depth/Data/Rooms/Test";
        private const string TestZonePath = "Assets/_Depth/Data/Zones/Test_Zone.asset";

        // Names of Room's private Inspector fields. If you rename a field in Room.cs, rename it here too.
        private const string SizeField = "size";
        private const string DoorsField = "doors";

        // ---------------------------------------------------------------- Inspector

        public override void OnInspectorGUI()
        {
            EditorGUI.BeginChangeCheck();
            DrawDefaultInspector();
            if (EditorGUI.EndChangeCheck())
            {
                SceneView.RepaintAll(); // e.g. Smoothing changed: redraw the outline preview
            }
            Room room = (Room)target;

            EditorGUILayout.Space();
            List<string> problems = room.FindProblems();
            if (problems.Count == 0)
            {
                EditorGUILayout.HelpBox("Room OK.", MessageType.Info);
            }
            else
            {
                EditorGUILayout.HelpBox(string.Join("\n", problems), MessageType.Error);
            }

            if (GUILayout.Button("Build greybox walls (replaces the old ones)"))
            {
                BuildGreyboxWalls(room);
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Cave walls", EditorStyles.boldLabel);
            bool wasPainting = painting;
            painting = GUILayout.Toggle(painting, painting ? "Stop painting" : "Paint cells in the Scene view", "Button");
            if (painting != wasPainting)
            {
                SceneView.RepaintAll();
            }
            if (painting)
            {
                EditorGUILayout.HelpBox("Click or drag to paint. Hold Shift for the other brush. The dark edge cells are locked.",
                                        MessageType.None);
            }
            erasing = GUILayout.Toolbar(erasing ? 1 : 0, new[] { "Rock brush", "Water brush (eraser)" }) == 1;
            brushSize = EditorGUILayout.IntSlider("Brush size", brushSize, 1, 6);

            // Start over: an empty room to paint rock into, or a solid one to carve the cave out of.
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Clear all (water)"))
            {
                Undo.RecordObject(room, "Clear room cells");
                room.SetAllRock(false);
                SceneView.RepaintAll();
            }
            if (GUILayout.Button("Fill all (rock)"))
            {
                Undo.RecordObject(room, "Fill room cells");
                room.SetAllRock(true);
                SceneView.RepaintAll();
            }
            EditorGUILayout.EndHorizontal();

            List<string> wallProblems = new List<string>();
            RoomWallBuilder.MakeOutlines(room, wallProblems);
            if (wallProblems.Count > 0)
            {
                EditorGUILayout.HelpBox(string.Join("\n", wallProblems), MessageType.Warning);
            }
            if (GUILayout.Button("Build cave walls (replaces the old ones and the greybox walls)"))
            {
                if (RoomWallBuilder.Build(room))
                {
                    Transform greybox = room.transform.Find(GreyboxChildName);
                    if (greybox != null)
                    {
                        Undo.DestroyObjectImmediate(greybox.gameObject); // both have colliders on the room's edge
                    }
                }
            }
        }

        // ---------------------------------------------------------------- Painting cells

        // Unity calls this for the selected room every time the Scene view handles an event (mouse, repaint...).
        private void OnSceneGUI()
        {
            if (!painting)
            {
                return;
            }
            Room room = (Room)target;
            Event e = Event.current;

            // While painting, left clicks paint instead of selecting other objects.
            HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));

            if (e.type == EventType.MouseDown && e.button == 0)
            {
                strokeUndoGroup = Undo.GetCurrentGroup();
            }
            if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && e.button == 0)
            {
                Vector2 mouse = HandleUtility.GUIPointToWorldRay(e.mousePosition).origin;
                Vector2 local = mouse - (Vector2)room.transform.position;
                int left = Mathf.FloorToInt(local.x - (brushSize - 1) / 2f);
                int bottom = Mathf.FloorToInt(local.y - (brushSize - 1) / 2f);

                bool rock = erasing ? e.shift : !e.shift; // Shift swaps the brush
                Undo.RecordObject(room, "Paint room cells");
                for (int y = bottom; y < bottom + brushSize; y++)
                {
                    for (int x = left; x < left + brushSize; x++)
                    {
                        room.SetRock(x, y, rock); // Room ignores cells outside the room and locked cells
                    }
                }
                e.Use();
                Repaint(); // the Inspector's problem list
                SceneView.RepaintAll();
            }
            if (e.type == EventType.MouseUp && e.button == 0)
            {
                Undo.CollapseUndoOperations(strokeUndoGroup);
            }

            if (e.type == EventType.Repaint)
            {
                DrawCells(room);
                DrawOutlinePreview(room);
            }
        }

        // Draws every rock cell as a square: grey for painted cells, dark for the locked edge.
        private static void DrawCells(Room room)
        {
            Vector2 origin = room.transform.position;
            Vector2Int size = room.GetSize();
            for (int y = 0; y < size.y; y++)
            {
                for (int x = 0; x < size.x; x++)
                {
                    if (room.IsRock(x, y))
                    {
                        Color face = room.IsLocked(x, y) ? LockedCellColor : RockCellColor;
                        Handles.DrawSolidRectangleWithOutline(new Rect(origin.x + x, origin.y + y, 1f, 1f), face, Color.clear);
                    }
                }
            }
        }

        // Draws the finished wall outlines over the painted cells: white when they can be built, red when not
        // (the Inspector says why).
        private static void DrawOutlinePreview(Room room)
        {
            List<string> problems = new List<string>();
            List<List<Vector2>> outlines = RoomWallBuilder.MakeOutlines(room, problems);
            Handles.color = problems.Count == 0 ? Color.white : Color.red;
            Vector3 origin = room.transform.position;
            foreach (List<Vector2> outline in outlines)
            {
                Vector3[] points = new Vector3[outline.Count + 1];
                for (int i = 0; i < outline.Count; i++)
                {
                    points[i] = origin + (Vector3)outline[i];
                }
                points[outline.Count] = points[0]; // close the loop
                Handles.DrawAAPolyLine(3f, points);
            }
        }

        // ---------------------------------------------------------------- Greybox walls

        // Replaces the room's "Greybox" child with wall boxes along all four edges, leaving a gap at every door.
        // Left and right walls run the full height; bottom and top walls the full width (they overlap at the corners).
        private static void BuildGreyboxWalls(Room room)
        {
            Transform old = room.transform.Find(GreyboxChildName);
            if (old != null)
            {
                Undo.DestroyObjectImmediate(old.gameObject);
            }

            GameObject greybox = new GameObject(GreyboxChildName);
            greybox.transform.SetParent(room.transform, false);
            Undo.RegisterCreatedObjectUndo(greybox, "Build greybox walls");

            Sprite square = GetSquareSprite();
            int wallLayer = LayerMask.NameToLayer("Walls");
            if (wallLayer < 0)
            {
                Debug.LogWarning("There is no Walls layer; the greybox walls go on Default.");
                wallLayer = 0;
            }
            Vector2Int size = room.GetSize();

            foreach (DoorSide side in new[] { DoorSide.Left, DoorSide.Right, DoorSide.Bottom, DoorSide.Top })
            {
                bool vertical = side == DoorSide.Left || side == DoorSide.Right;
                float edgeLength = vertical ? size.y : size.x;

                // Where the openings on this edge are, measured along the edge.
                List<float> openings = new List<float>();
                for (int i = 0; i < room.GetDoorCount(); i++)
                {
                    if (room.GetDoorSide(i) == side)
                    {
                        Vector2 offset = room.GetDoorOffset(i);
                        openings.Add(vertical ? offset.y : offset.x);
                    }
                }
                openings.Sort();

                // Walk along the edge: a wall piece from the last opening (or the start) to the next opening.
                float from = 0f;
                foreach (float opening in openings)
                {
                    AddWallPiece(greybox.transform, side, size, from, opening - Room.DoorWidth / 2f, square, wallLayer);
                    from = opening + Room.DoorWidth / 2f;
                }
                AddWallPiece(greybox.transform, side, size, from, edgeLength, square, wallLayer);
            }
        }

        // Adds one wall box on an edge, from 'start' to 'end' measured along that edge, WallThickness thick, inside the room.
        private static void AddWallPiece(Transform parent, DoorSide side, Vector2Int roomSize, float start, float end,
                                         Sprite square, int layer)
        {
            float length = end - start;
            if (length <= 0f)
            {
                return;
            }

            Vector2 center;
            Vector2 scale;
            switch (side)
            {
                case DoorSide.Left:
                    center = new Vector2(WallThickness / 2f, start + length / 2f);
                    scale = new Vector2(WallThickness, length);
                    break;
                case DoorSide.Right:
                    center = new Vector2(roomSize.x - WallThickness / 2f, start + length / 2f);
                    scale = new Vector2(WallThickness, length);
                    break;
                case DoorSide.Bottom:
                    center = new Vector2(start + length / 2f, WallThickness / 2f);
                    scale = new Vector2(length, WallThickness);
                    break;
                default:
                    center = new Vector2(start + length / 2f, roomSize.y - WallThickness / 2f);
                    scale = new Vector2(length, WallThickness);
                    break;
            }

            GameObject wall = new GameObject("Wall " + side);
            wall.layer = layer;
            wall.transform.SetParent(parent, false);
            wall.transform.localPosition = center;
            wall.transform.localScale = new Vector3(scale.x, scale.y, 1f);

            SpriteRenderer sprite = wall.AddComponent<SpriteRenderer>();
            sprite.sprite = square;
            sprite.color = WallColor;
            wall.AddComponent<BoxCollider2D>(); // size 1 × 1, stretched by the scale like the sprite
        }

        // The 1 × 1 unit white square the greybox walls are drawn with. Made the first time it's needed.
        private static Sprite GetSquareSprite()
        {
            Sprite square = AssetDatabase.LoadAssetAtPath<Sprite>(SquareSpritePath);
            if (square != null)
            {
                return square;
            }

            Texture2D texture = new Texture2D(4, 4);
            Color[] white = new Color[16];
            for (int i = 0; i < white.Length; i++)
            {
                white[i] = Color.white;
            }
            texture.SetPixels(white);
            EnsureFolder(Path.GetDirectoryName(SquareSpritePath).Replace('\\', '/'));
            File.WriteAllBytes(SquareSpritePath, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(SquareSpritePath);

            TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(SquareSpritePath);
            importer.textureType = TextureImporterType.Sprite;
            importer.spritePixelsPerUnit = 4f; // 4 pixels = 1 unit
            importer.filterMode = FilterMode.Point;
            importer.SaveAndReimport();

            return AssetDatabase.LoadAssetAtPath<Sprite>(SquareSpritePath);
        }

        // ---------------------------------------------------------------- Test rooms

        // Each test door is Door(side, distance along its edge): from the bottom for left/right doors, from the left
        // for bottom/top doors.
        [MenuItem("Depths/Rooms/Create Test Rooms")]
        private static void CreateTestRooms()
        {
            EnsureFolder(TestRoomFolder);
            EnsureFolder(TestRoomDataFolder);
            EnsureFolder(Path.GetDirectoryName(TestZonePath).Replace('\\', '/'));

            // Entrance: the sea above (top door), ways on down and to the side.
            Room entrance = CreateTestRoom("Test_Entrance", 64, 36, Door(DoorSide.Top, 32), Door(DoorSide.Bottom, 40), Door(DoorSide.Right, 18));
            // Standard arenas, 2 × 2 screens, with different door layouts.
            Room arenaA = CreateTestRoom("Test_Arena_A", 64, 36, Door(DoorSide.Top, 20), Door(DoorSide.Bottom, 44), Door(DoorSide.Right, 18));
            Room arenaB = CreateTestRoom("Test_Arena_B", 64, 36, Door(DoorSide.Left, 10), Door(DoorSide.Bottom, 32), Door(DoorSide.Right, 26));
            Room arenaC = CreateTestRoom("Test_Arena_C", 64, 36, Door(DoorSide.Top, 50), Door(DoorSide.Left, 24), Door(DoorSide.Bottom, 12));
            // A vertical shaft, 1 × 3 screens.
            Room shaft = CreateTestRoom("Test_Shaft", 32, 54, Door(DoorSide.Top, 16), Door(DoorSide.Bottom, 16), Door(DoorSide.Left, 40));
            // A corridor, 2 × 1 screens.
            Room corridor = CreateTestRoom("Test_Corridor", 64, 18, Door(DoorSide.Left, 9), Door(DoorSide.Right, 9), Door(DoorSide.Top, 48), Door(DoorSide.Bottom, 16));
            // A rest room, 1 × 1 screen, a dead end.
            Room rest = CreateTestRoom("Test_Rest", 32, 18, Door(DoorSide.Top, 16), Door(DoorSide.Left, 9));
            // The end of the main path: one way in.
            Room end = CreateTestRoom("Test_End", 64, 36, Door(DoorSide.Top, 32));

            // The RoomData assets and the test zone that uses them. Values you changed in an existing asset
            // (Weight, Max Uses) are kept; only the prefab and type are set again.
            ZoneData zone = AssetDatabase.LoadAssetAtPath<ZoneData>(TestZonePath);
            if (zone == null)
            {
                zone = ScriptableObject.CreateInstance<ZoneData>();
                zone.displayName = "Test Zone";
                AssetDatabase.CreateAsset(zone, TestZonePath);
            }
            zone.entranceRoom = CreateTestRoomData(entrance, RoomType.Entrance);
            zone.endRoom = CreateTestRoomData(end, RoomType.End);
            zone.rooms = new List<RoomData>();
            zone.rooms.Add(CreateTestRoomData(arenaA, RoomType.Arena));
            zone.rooms.Add(CreateTestRoomData(arenaB, RoomType.Arena));
            zone.rooms.Add(CreateTestRoomData(arenaC, RoomType.Arena));
            zone.rooms.Add(CreateTestRoomData(shaft, RoomType.Shaft));
            zone.rooms.Add(CreateTestRoomData(corridor, RoomType.Corridor));
            zone.rooms.Add(CreateTestRoomData(rest, RoomType.Rest));
            zone.doorCapPrefab = CreateTestDoorCap();
            EditorUtility.SetDirty(zone);

            AssetDatabase.SaveAssets();
            Debug.Log($"Test rooms created in {TestRoomFolder}, their RoomData in {TestRoomDataFolder}, the zone at {TestZonePath}.");
        }

        // Makes (or updates) the RoomData asset for a test room prefab. Returns the asset.
        private static RoomData CreateTestRoomData(Room prefab, RoomType type)
        {
            string path = $"{TestRoomDataFolder}/{prefab.name}.asset";
            RoomData data = AssetDatabase.LoadAssetAtPath<RoomData>(path);
            if (data == null)
            {
                data = ScriptableObject.CreateInstance<RoomData>();
                AssetDatabase.CreateAsset(data, path);
            }
            data.prefab = prefab;
            data.type = type;
            EditorUtility.SetDirty(data);
            return data;
        }

        // Makes the greybox door cap prefab: a DoorWidth-wide wall block above its pivot (drawn for a bottom door,
        // the DiveDirector turns it for the other edges). Returns the prefab.
        private static GameObject CreateTestDoorCap()
        {
            GameObject root = new GameObject("Test_DoorCap");
            GameObject block = new GameObject("Wall");
            block.transform.SetParent(root.transform, false);
            block.transform.localPosition = new Vector2(0f, WallThickness / 2f);
            block.transform.localScale = new Vector3(Room.DoorWidth, WallThickness, 1f);
            int wallLayer = LayerMask.NameToLayer("Walls");
            block.layer = wallLayer < 0 ? 0 : wallLayer;

            SpriteRenderer sprite = block.AddComponent<SpriteRenderer>();
            sprite.sprite = GetSquareSprite();
            sprite.color = CapColor;
            block.AddComponent<BoxCollider2D>();

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{TestRoomFolder}/Test_DoorCap.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        // Builds one greybox room in the open scene, saves it as a prefab (replacing an old one) and removes it from the scene.
        // Returns the saved prefab's Room.
        private static Room CreateTestRoom(string roomName, int width, int height, params TestDoor[] doorList)
        {
            GameObject root = new GameObject(roomName);
            Room room = root.AddComponent<Room>();

            Transform[] doors = new Transform[doorList.Length];
            for (int i = 0; i < doorList.Length; i++)
            {
                DoorSide side = doorList[i].side;
                int along = doorList[i].along;
                Vector2 position;
                switch (side)
                {
                    case DoorSide.Left:   position = new Vector2(0, along); break;
                    case DoorSide.Right:  position = new Vector2(width, along); break;
                    case DoorSide.Bottom: position = new Vector2(along, 0); break;
                    default:              position = new Vector2(along, height); break;
                }

                GameObject door = new GameObject("Door " + side);
                door.transform.SetParent(root.transform, false);
                door.transform.localPosition = position;
                doors[i] = door.transform;
            }

            // Room's fields are private (set in the Inspector), so the tool sets them the way the Inspector does.
            SerializedObject fields = new SerializedObject(room);
            fields.FindProperty(SizeField).vector2IntValue = new Vector2Int(width, height);
            SerializedProperty doorsProperty = fields.FindProperty(DoorsField);
            doorsProperty.arraySize = doors.Length;
            for (int i = 0; i < doors.Length; i++)
            {
                doorsProperty.GetArrayElementAtIndex(i).objectReferenceValue = doors[i];
            }
            fields.ApplyModifiedPropertiesWithoutUndo();

            foreach (string problem in room.FindProblems())
            {
                Debug.LogError($"Test room {roomName}: {problem}");
            }

            BuildGreyboxWalls(room);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{TestRoomFolder}/{roomName}.prefab");
            Object.DestroyImmediate(root);
            return prefab.GetComponent<Room>();
        }

        // One door of a test room: its edge and how far along that edge its center is.
        private struct TestDoor
        {
            public DoorSide side;
            public int along;
        }

        private static TestDoor Door(DoorSide side, int along)
        {
            TestDoor door = new TestDoor();
            door.side = side;
            door.along = along;
            return door;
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

    /// <summary>
    /// The RoomData Inspector: the usual fields, then the prefab's spawn spots by number (so you can tell which
    /// combination entry goes where), the RoomData's problems or "Room data OK", and a button that gives every
    /// enemy combination one entry per spawn spot.
    /// </summary>
    [CustomEditor(typeof(RoomData))]
    public class RoomDataEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            RoomData data = (RoomData)target;
            EditorGUILayout.Space();

            if (data.prefab != null)
            {
                EditorGUILayout.LabelField("Spawn spots in the prefab", EditorStyles.boldLabel);
                int spotCount = data.prefab.GetSpawnSpotCount();
                if (spotCount == 0)
                {
                    EditorGUILayout.LabelField("None: add spawn spots to the prefab to give this room enemies.");
                }
                for (int i = 0; i < spotCount; i++)
                {
                    EditorGUILayout.LabelField("Spot " + i, data.prefab.GetSpawnSpotName(i));
                }
                if (GUILayout.Button("Fit every combination to the spawn spots (adds or cuts entries at the end)"))
                {
                    Undo.RecordObject(data, "Fit enemy combinations");
                    data.FitCombinationsToSpawnSpots();
                    EditorUtility.SetDirty(data);
                }
                EditorGUILayout.Space();
            }

            List<string> problems = data.FindProblems();
            if (problems.Count == 0)
            {
                EditorGUILayout.HelpBox("Room data OK.", MessageType.Info);
            }
            else
            {
                EditorGUILayout.HelpBox(string.Join("\n", problems), MessageType.Error);
            }
        }
    }
}
