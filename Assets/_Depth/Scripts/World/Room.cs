using System.Collections.Generic;
using Depths.Enemies;
using UnityEngine;

namespace Depths.World
{
    /// <summary>
    /// Which edge of a room a door is on.
    /// </summary>
    public enum DoorSide
    {
        Left,
        Right,
        Bottom,
        Top,
    }

    /// <summary>
    /// A ROOM: one hand-made piece of the level. Every dive, the DiveDirector picks rooms and connects them
    /// door to door (see ARCHITECTURE.md, section 9).
    ///
    /// Owns: the room's shape facts, read from the prefab itself so they're never typed twice:
    ///   - its Size (whole units). The room covers a box whose BOTTOM-LEFT corner is this object's position.
    ///   - its doors: each door is an empty child placed at the CENTER of the opening, on one of the room's
    ///     edges. Room works out which edge (GetDoorSide) and where along it (GetDoorOffset).
    ///     Every door is DoorWidth wide, so any two doors fit together.
    ///   - its enemy spawn spots: each spot is an empty child placed in open water. The order matters: the enemy
    ///     combinations in the room's RoomData give one enemy per spot, entry 0 for spot 0 and so on.
    ///   - its rock cells: the room is a grid of 1 × 1 unit cells, each rock or water, painted in the Scene view.
    ///     The outer LockedBorder cells are locked (rock, except door openings). RoomWallBuilder turns the cells
    ///     into the SpriteShape walls.
    ///   - what's wrong with the room (FindProblems): shown in the Inspector and drawn red in the Scene view.
    ///   - spawning the enemies it's given (SpawnEnemies), one per spawn spot, as its children.
    ///   - its camera bounds (GetCameraBounds): its box as a collider, made from Size while the game runs.
    ///   - its bubble seeps: a few spots on its rock floors where small bubbles stream up (Seep Count), found by
    ///     itself when the game starts, the same spots every time for the same Wall Seed. They only bubble on screen.
    /// Never does: choose its neighbours or its enemies (the DiveDirector does), or build its own walls (the
    /// editor tools do, before the game runs).
    ///
    /// To change...
    ///   - the door width (for every room at once):  DoorWidth below. Rebuild the walls of every room.
    ///   - the smallest allowed room:                MinSize below.
    ///   - how deep the locked edge is:              LockedBorder below. Rebuild the walls of every room.
    ///   - what counts as a broken room:             FindProblems().
    ///   - what counts as a bad spawn spot:          FindSpawnSpotProblem().
    ///   - which enemies spawn on the spots:         the room's RoomData (Enemy Combinations), not here.
    ///   - how many bubble seeps, how much bubble:  Seep Count and Seep Bubbles in the Inspector (per room).
    ///   - how the seep bubbles look:                Effects.Seep.
    ///
    /// Setup: the root of a room prefab (position (0, 0), no rotation, scale 1). Set Size, add an empty child per
    /// door at the center of its opening, and drag the door children into Doors. Add an empty child per enemy
    /// spawn spot and drag them into Spawn Spots. Then paint the rock in the Scene view and press "Build cave
    /// walls" (or "Build greybox walls" for a quick test). The bounds are drawn in cyan in the Scene view, doors
    /// in yellow, spawn spots in magenta with their number, problems in red.
    /// </summary>
    public class Room : MonoBehaviour
    {
        /// <summary>
        /// How wide every door opening is, in units (meters). The same for every room, so any two doors fit.
        /// </summary>
        public const float DoorWidth = 6f;

        /// <summary>
        /// The smallest allowed room: one screen (the camera's Orthographic Size 9 at 16:9 shows about 32 × 18 units).
        /// A smaller room would break the camera confiner, which needs a room at least as big as the view.
        /// </summary>
        public static readonly Vector2Int MinSize = new Vector2Int(32, 18);

        /// <summary>
        /// How many cells deep the locked edge of every room is: rock all round, except the door openings (water).
        /// Nobody paints these cells, so the edges of any two rooms meet cleanly (see RoomWallBuilder).
        /// </summary>
        public const int LockedBorder = 2;

        /// <summary>
        /// The name of the room's child that holds the cave walls built by "Build cave walls" (RoomWallBuilder).
        /// GetRockOutlines reads the walls from it.
        /// </summary>
        public const string WallsChildName = "Walls";

        // How far a door may be from an edge, or from a whole unit, and still count as on it (floating-point slack).
        private const float Tolerance = 0.01f;

        // How big a spawn spot's circle is in the Scene view, in units.
        private const float SpawnSpotGizmoRadius = 1f;

        // Bubble seeps are at least this far apart, in units.
        private const float SeepSpacing = 6f;

        // A seep bubbles while it is this close to the screen, in units (so the stream is already there when it
        // scrolls into view).
        private const float SeepScreenMargin = 4f;

        // A floor counts as a floor when it faces up at least this much (1 = flat, 0 = a vertical wall).
        private const float SeepFloorFlatness = 0.6f;

        [Tooltip("Width and height of the room in whole units (meters). The standard room is 2 × 2 screens = 64 × 36. " +
                 "The room's bottom-left corner is this object's position.")]
        [SerializeField] private Vector2Int size = new Vector2Int(64, 36);

        [Tooltip("One empty child per door, placed at the CENTER of the opening, exactly on one of the room's edges.")]
        [SerializeField] private Transform[] doors = new Transform[0];

        // CHANGE CHECKLIST (see ARCHITECTURE.md, "Change a room's spawn spots"): the enemy combinations in every
        // RoomData using this prefab refer to these spots by number. After changing them, fit those combinations.
        [Tooltip("One empty child per enemy spawn spot, placed in open water inside the room. The order matters: " +
                 "every enemy combination in this room's RoomData has one entry per spot, entry 0 for spot 0 and so on.")]
        [SerializeField] private Transform[] spawnSpots = new Transform[0];

        [Header("Cave walls (press \"Build cave walls\" again after changing these)")]
        [Tooltip("Changes the pattern of bumps on the cave walls. The same seed always gives the same walls.")]
        [SerializeField] private int wallSeed = 1;

        [Tooltip("How round the cave walls are: how many times every corner is cut. 0 = straight diagonals, " +
                 "3 = smooth curves (the default). Keep the default unless the room needs a different feel.")]
        [Range(0, 4)]
        [SerializeField] private int smoothing = 3;

        [Tooltip("How far the bumps push the cave walls in or out, in units. 0 = smooth walls, 0.6 = the default.")]
        [Range(0f, 1.5f)]
        [SerializeField] private float bumpiness = 0.6f;

        [Header("Bubble seeps")]
        [Tooltip("How many spots on the rock floors stream small bubbles. Found by the room itself when the game " +
                 "starts (the same spots for the same Wall Seed). 0 = none. Fewer if the room has few open floors.")]
        [Range(0, 8)]
        [SerializeField] private int seepCount = 3;

        [Tooltip("How many bubbles a second each seep gives.")]
        [SerializeField] private float seepBubbles = 3f;

        // Which 1 × 1 cells are rock, row by row from the bottom-left: index = y * size.x + x.
        // Painted in the Scene view (RoomEditor), so it's hidden in the Inspector. Changing Size clears it.
        [SerializeField, HideInInspector] private bool[] rockCells = new bool[0];

        // The room's box as a collider for the camera confiner; made by GetCameraBounds() when first asked for.
        private BoxCollider2D cameraBounds;

        // The bubble seeps' spots on the rock (world points), found in Start, and each one's part-bubble left over.
        private readonly List<Vector2> seepSpots = new List<Vector2>();
        private float[] seepOwed = new float[0];

        // ---------------------------------------------------------------- Unity events

        private void Start()
        {
            FindSeepSpots();
        }

        // The bubble seeps that are on screen (or nearly) bubble.
        private void Update()
        {
            if (seepSpots.Count == 0)
            {
                return;
            }
            Camera view = Camera.main;
            if (view == null || !view.orthographic)
            {
                return;
            }
            float halfHeight = view.orthographicSize + SeepScreenMargin;
            float halfWidth = view.orthographicSize * view.aspect + SeepScreenMargin;
            Vector2 middle = view.transform.position;
            for (int i = 0; i < seepSpots.Count; i++)
            {
                Vector2 offset = seepSpots[i] - middle;
                if (Mathf.Abs(offset.x) <= halfWidth && Mathf.Abs(offset.y) <= halfHeight)
                {
                    Effects.Seep(seepSpots[i], seepBubbles, ref seepOwed[i]);
                }
            }
        }

        // Picks up to Seep Count spots on the rock floors: water cells with rock just below and open water above,
        // tried in an order from the Wall Seed, at least Seep Spacing apart. The exact spot is where the bumpy wall
        // really is (a ray down onto the walls' colliders), so the bubbles come out of the rock, not the air.
        private void FindSeepSpots()
        {
            seepSpots.Clear();
            int wallsLayer = LayerMask.NameToLayer("Walls");   // the physics layer the walls are on
            if (seepCount <= 0 || wallsLayer < 0)
            {
                seepOwed = new float[0];
                return;
            }
            Physics2D.SyncTransforms();   // the room may have been moved into place this frame

            List<Vector2Int> floorCells = new List<Vector2Int>();
            for (int y = 1; y < size.y - 2; y++)
            {
                for (int x = 0; x < size.x; x++)
                {
                    if (IsRock(x, y - 1) && !IsRock(x, y) && !IsRock(x, y + 1) && !IsRock(x, y + 2))
                    {
                        floorCells.Add(new Vector2Int(x, y));
                    }
                }
            }

            // Shuffle the same way every time for this Wall Seed.
            System.Random random = new System.Random(wallSeed * 7919 + size.x * 31 + size.y);
            for (int i = floorCells.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                Vector2Int swap = floorCells[i];
                floorCells[i] = floorCells[j];
                floorCells[j] = swap;
            }

            int wallsMask = 1 << wallsLayer;
            foreach (Vector2Int cell in floorCells)
            {
                if (seepSpots.Count >= seepCount)
                {
                    break;
                }
                Vector2 above = (Vector2)transform.position + new Vector2(cell.x + 0.5f, cell.y + 0.9f);
                RaycastHit2D hit = Physics2D.Raycast(above, Vector2.down, 2.5f, wallsMask);
                if (hit.collider == null || hit.distance < 0.01f || hit.normal.y < SeepFloorFlatness)
                {
                    continue;
                }
                bool tooClose = false;
                foreach (Vector2 other in seepSpots)
                {
                    tooClose |= Vector2.Distance(other, hit.point) < SeepSpacing;
                }
                if (!tooClose)
                {
                    seepSpots.Add(hit.point);
                }
            }
            seepOwed = new float[seepSpots.Count];
        }

        // Draws the room's box and doors in the Scene view (never in the game): cyan box, yellow doors,
        // red when something is wrong (the Inspector says what).
        private void OnDrawGizmos()
        {
            bool broken = FindProblems().Count > 0;

            Rect bounds = GetBounds();
            Gizmos.color = broken ? Color.red : Color.cyan;
            Gizmos.DrawWireCube(bounds.center, bounds.size);

            for (int i = 0; i < doors.Length; i++)
            {
                if (doors[i] == null)
                {
                    continue;
                }
                DoorSide side;
                bool onEdge = TryFindSide(doors[i].position, out side);
                Gizmos.color = (broken || !onEdge) ? Color.red : Color.yellow;

                Vector3 center = doors[i].position;
                Vector3 along = (side == DoorSide.Left || side == DoorSide.Right) ? Vector3.up : Vector3.right;
                Vector3 halfOpening = along * (DoorWidth / 2f);
                Gizmos.DrawLine(center - halfOpening, center + halfOpening);
                Gizmos.DrawLine(center, center + (Vector3)OutwardDirection(side) * 2f); // points out of the room
            }

            // Spawn spots: a circle and the spot's number, which the RoomData's enemy combinations refer to.
            for (int i = 0; i < spawnSpots.Length; i++)
            {
                if (spawnSpots[i] == null)
                {
                    continue;
                }
                Gizmos.color = (broken || FindSpawnSpotProblem(i) != null) ? Color.red : Color.magenta;
                Gizmos.DrawWireSphere(spawnSpots[i].position, SpawnSpotGizmoRadius);
#if UNITY_EDITOR
                UnityEditor.Handles.Label(spawnSpots[i].position + Vector3.up * SpawnSpotGizmoRadius, "Spot " + i);
#endif
            }
        }

        // ---------------------------------------------------------------- Public API

        /// <summary>
        /// The room's width and height in whole units.
        ///
        /// Example:  Vector2Int size = roomData.prefab.GetSize();
        /// </summary>
        /// <returns>The Size set in the Inspector (e.g. (64, 36) for the standard 2 × 2 screen room).</returns>
        public Vector2Int GetSize()
        {
            return size;
        }

        /// <summary>
        /// The box the room covers in the world. Works on a placed room and on a prefab (there it's the box
        /// relative to the prefab's root, normally starting at (0, 0)).
        ///
        /// Example:  if (room.GetBounds().Contains(sub.transform.position)) { /* the sub is in this room */ }
        /// </summary>
        /// <returns>A Rect whose position is the bottom-left corner and whose size is GetSize().</returns>
        public Rect GetBounds()
        {
            return new Rect(transform.position, (Vector2)size);
        }

        /// <summary>
        /// The outlines of the room's rock, as built by "Build cave walls": one closed outline per rock blob, the
        /// same smooth, bumpy shape as the wall you see and hit (read from each rock's PolygonCollider2D under the
        /// Walls child). An outline may run up to one cell past the room's box, under the next room's rock.
        /// Call it on a spawned room. The MapScreen uses it to draw the map.
        ///
        /// Example:  foreach (Vector2[] outline in room.GetRockOutlines()) { /* draw a line through the points */ }
        /// </summary>
        /// <returns>One array of world points per rock blob, in order around the blob. Empty if the room has no cave
        /// walls (e.g. only greybox walls).</returns>
        public List<Vector2[]> GetRockOutlines()
        {
            List<Vector2[]> outlines = new List<Vector2[]>();
            Transform walls = transform.Find(WallsChildName);
            if (walls == null)
            {
                return outlines;
            }

            foreach (PolygonCollider2D rock in walls.GetComponentsInChildren<PolygonCollider2D>())
            {
                for (int path = 0; path < rock.pathCount; path++)
                {
                    Vector2[] points = rock.GetPath(path);   // in the rock object's own space
                    for (int i = 0; i < points.Length; i++)
                    {
                        points[i] = rock.transform.TransformPoint(points[i] + rock.offset);
                    }
                    outlines.Add(points);
                }
            }
            return outlines;
        }

        /// <summary>
        /// The room's box as a collider, for a CinemachineConfiner2D (keeps a camera inside the room). Made the first
        /// time it's asked for, from Size, so room prefabs need nothing extra. The collider is switched OFF: it
        /// never touches physics (no triggers, no bullets hitting it), but the confiner still reads its shape.
        /// Call it on a spawned room, not on the prefab. The CameraDirector calls it.
        ///
        /// Example:  confiner.BoundingShape2D = room.GetCameraBounds();
        /// </summary>
        /// <returns>A disabled BoxCollider2D on a child named "CameraBounds", covering GetBounds().</returns>
        public Collider2D GetCameraBounds()
        {
            if (cameraBounds == null)
            {
                GameObject child = new GameObject("CameraBounds");
                child.transform.SetParent(transform, false);
                cameraBounds = child.AddComponent<BoxCollider2D>();
                cameraBounds.size = size;
                cameraBounds.offset = (Vector2)size / 2f;   // the room's origin is its bottom-left corner
                cameraBounds.enabled = false;
            }
            return cameraBounds;
        }

        /// <summary>
        /// How many doors the room has (including broken ones: check FindProblems() first).
        ///
        /// Example:  for (int i = 0; i < room.GetDoorCount(); i++) { DoorSide side = room.GetDoorSide(i); }
        /// </summary>
        /// <returns>The number of entries in the Doors list.</returns>
        public int GetDoorCount()
        {
            return doors.Length;
        }

        /// <summary>
        /// Which edge a door is on. Only meaningful for a room without problems (FindProblems() is empty).
        ///
        /// Example:  if (room.GetDoorSide(0) == DoorSide.Bottom) { /* the next room goes below */ }
        /// </summary>
        /// <param name="door">The door's index, 0 to GetDoorCount() - 1.</param>
        /// <returns>The door's edge. For a door that isn't on an edge, logs an error and returns Left.</returns>
        public DoorSide GetDoorSide(int door)
        {
            DoorSide side;
            if (!TryFindSide(doors[door].position, out side))
            {
                Debug.LogError($"Room {name}: door {door} is not on an edge of the room.", this);
            }
            return side;
        }

        /// <summary>
        /// Where a door's center is, measured from the room's bottom-left corner. To line two rooms up, place the
        /// new room's corner at (the old door's world position - the new door's offset).
        ///
        /// Example:  Vector2 corner = oldDoorWorldPosition - newRoomPrefab.GetDoorOffset(newDoor);
        /// </summary>
        /// <param name="door">The door's index, 0 to GetDoorCount() - 1.</param>
        /// <returns>The offset in units, e.g. (32, 0) for a door in the middle of a 64-wide room's bottom edge.</returns>
        public Vector2 GetDoorOffset(int door)
        {
            return (Vector2)(doors[door].position - transform.position);
        }

        /// <summary>
        /// How many enemy spawn spots the room has (including broken ones: check FindProblems() first). Every
        /// enemy combination in the room's RoomData must have exactly this many entries.
        ///
        /// Example:  for (int i = 0; i < room.GetSpawnSpotCount(); i++) { Vector2 at = room.GetSpawnSpotOffset(i); }
        /// </summary>
        /// <returns>The number of entries in the Spawn Spots list.</returns>
        public int GetSpawnSpotCount()
        {
            return spawnSpots.Length;
        }

        /// <summary>
        /// Where a spawn spot is, measured from the room's bottom-left corner. Works on a prefab too, so the
        /// DiveDirector can read it without spawning the room.
        ///
        /// Example:  Vector2 worldPosition = roomCorner + roomData.prefab.GetSpawnSpotOffset(0);
        /// </summary>
        /// <param name="spot">The spot's index, 0 to GetSpawnSpotCount() - 1.</param>
        /// <returns>The offset in units, e.g. (20, 12). For an empty entry, logs an error and returns (0, 0).</returns>
        public Vector2 GetSpawnSpotOffset(int spot)
        {
            if (spawnSpots[spot] == null)
            {
                Debug.LogError($"Room {name}: spawn spot {spot} is empty.", this);
                return Vector2.zero;
            }
            return (Vector2)(spawnSpots[spot].position - transform.position);
        }

        /// <summary>
        /// The name of a spawn spot's child object, for showing in the Inspector (e.g. next to a combination's entries).
        ///
        /// Example:  EditorGUILayout.LabelField("Spot 0", room.GetSpawnSpotName(0));
        /// </summary>
        /// <param name="spot">The spot's index, 0 to GetSpawnSpotCount() - 1.</param>
        /// <returns>The child's name, or "(empty)" for an empty entry.</returns>
        public string GetSpawnSpotName(int spot)
        {
            return spawnSpots[spot] != null ? spawnSpots[spot].name : "(empty)";
        }

        /// <summary>
        /// Spawns an enemy combination: entry 0 at spawn spot 0, entry 1 at spot 1, and so on; empty entries spawn
        /// nothing. The enemies become children of the room. Call it on a spawned room, not on the prefab.
        /// The DiveDirector calls this right after spawning the room.
        ///
        /// Example:  room.SpawnEnemies(roomData.enemyCombinations[0]);
        /// </summary>
        /// <param name="combination">The enemies to spawn. Must have one entry per spawn spot
        /// (RoomData.FindProblems checks this); extra entries are ignored, with an error.</param>
        public void SpawnEnemies(EnemyCombination combination)
        {
            if (combination.enemies.Length != spawnSpots.Length)
            {
                Debug.LogError($"Room {name}: enemy combination {combination.name} has {combination.enemies.Length} " +
                               $"entries for {spawnSpots.Length} spawn spots.", this);
            }

            int count = Mathf.Min(combination.enemies.Length, spawnSpots.Length);
            for (int i = 0; i < count; i++)
            {
                Enemy enemy = combination.enemies[i];
                if (enemy == null || spawnSpots[i] == null)
                {
                    continue;
                }
                Instantiate(enemy, spawnSpots[i].position, spawnSpots[i].rotation, transform);
            }
        }

        /// <summary>
        /// The direction you leave the room through a door on this side, e.g. Bottom → (0, -1).
        ///
        /// Example:  Vector2 outward = Room.OutwardDirection(DoorSide.Right);   // (1, 0)
        /// </summary>
        /// <param name="side">The edge the door is on.</param>
        /// <returns>A unit vector pointing out of the room.</returns>
        public static Vector2 OutwardDirection(DoorSide side)
        {
            switch (side)
            {
                case DoorSide.Left:   return Vector2.left;
                case DoorSide.Right:  return Vector2.right;
                case DoorSide.Bottom: return Vector2.down;
                default:              return Vector2.up;
            }
        }

        /// <summary>
        /// The side a door must be on to connect to a door on this side: Left ↔ Right, Bottom ↔ Top.
        ///
        /// Example:  DoorSide needed = Room.OppositeSide(DoorSide.Bottom);   // Top
        /// </summary>
        /// <param name="side">The side of the door we connect to.</param>
        /// <returns>The opposite side.</returns>
        public static DoorSide OppositeSide(DoorSide side)
        {
            switch (side)
            {
                case DoorSide.Left:   return DoorSide.Right;
                case DoorSide.Right:  return DoorSide.Left;
                case DoorSide.Bottom: return DoorSide.Top;
                default:              return DoorSide.Bottom;
            }
        }

        /// <summary>
        /// Whether a cell of the room is rock. Cell (x, y) covers the square from (x, y) to (x + 1, y + 1), measured
        /// from the room's bottom-left corner. Locked edge cells are always rock, except in door openings.
        ///
        /// Example:  if (room.IsRock(10, 5)) { /* the cell from (10, 5) to (11, 6) is rock */ }
        /// </summary>
        /// <param name="x">Column, 0 to GetSize().x - 1.</param>
        /// <param name="y">Row, 0 to GetSize().y - 1.</param>
        /// <returns>True for rock, false for water (and for cells outside the room).</returns>
        public bool IsRock(int x, int y)
        {
            if (x < 0 || y < 0 || x >= size.x || y >= size.y)
            {
                return false;
            }
            if (IsLocked(x, y))
            {
                return !IsInDoorOpening(x, y);
            }
            if (rockCells.Length != size.x * size.y)
            {
                return false; // never painted, or Size changed
            }
            return rockCells[y * size.x + x];
        }

        /// <summary>
        /// Paints one cell rock or water. Ignores cells outside the room and locked edge cells. Editor tools only:
        /// call Undo.RecordObject(room, ...) first so the change can be undone and is saved.
        ///
        /// Example:  room.SetRock(10, 5, true);
        /// </summary>
        /// <param name="x">Column, 0 to GetSize().x - 1.</param>
        /// <param name="y">Row, 0 to GetSize().y - 1.</param>
        /// <param name="rock">True for rock, false for water.</param>
        public void SetRock(int x, int y, bool rock)
        {
            if (x < 0 || y < 0 || x >= size.x || y >= size.y || IsLocked(x, y))
            {
                return;
            }
            if (rockCells.Length != size.x * size.y)
            {
                rockCells = new bool[size.x * size.y]; // never painted, or Size changed: start over
            }
            rockCells[y * size.x + x] = rock;
        }

        /// <summary>
        /// Whether a cell is in the locked edge of the room (LockedBorder cells deep), which nobody paints.
        ///
        /// Example:  Color color = room.IsLocked(x, y) ? darkGrey : grey;
        /// </summary>
        /// <returns>True for a locked edge cell.</returns>
        public bool IsLocked(int x, int y)
        {
            return x < LockedBorder || y < LockedBorder || x >= size.x - LockedBorder || y >= size.y - LockedBorder;
        }

        /// <summary>
        /// The seed for the bumps on the cave walls: the same seed always gives the same walls.
        ///
        /// Example:  float noise = Mathf.PerlinNoise(x + room.GetWallSeed() * 10f, y);
        /// </summary>
        /// <returns>The Wall Seed set in the Inspector.</returns>
        public int GetWallSeed()
        {
            return wallSeed;
        }

        /// <summary>
        /// How many times RoomWallBuilder cuts every corner of the cave walls (0 = straight diagonals).
        ///
        /// Example:  for (int pass = 0; pass < room.GetSmoothing(); pass++) { outline = Smooth(outline); }
        /// </summary>
        /// <returns>The Smoothing set in the Inspector, 0 to 4.</returns>
        public int GetSmoothing()
        {
            return smoothing;
        }

        /// <summary>
        /// How far the bumps push the cave walls in or out, in units (0 = smooth walls).
        ///
        /// Example:  point += normal * noise * room.GetBumpiness();
        /// </summary>
        /// <returns>The Bumpiness set in the Inspector, 0 to 1.5.</returns>
        public float GetBumpiness()
        {
            return bumpiness;
        }

        /// <summary>
        /// Paints every cell of the room rock or water at once (the locked edge stays as it is). Editor tools
        /// only: call Undo.RecordObject(room, ...) first so the change can be undone and is saved.
        ///
        /// Example:  room.SetAllRock(false);   // start over with an empty room
        /// </summary>
        /// <param name="rock">True to fill the room with rock (then carve the cave with water), false to empty it.</param>
        public void SetAllRock(bool rock)
        {
            rockCells = new bool[size.x * size.y];
            for (int i = 0; i < rockCells.Length; i++)
            {
                rockCells[i] = rock;
            }
        }

        /// <summary>
        /// Everything wrong with the room, in plain words. The Inspector shows this list; the DiveDirector won't
        /// use a room with problems. An empty list means the room is fine.
        ///
        /// Example:  foreach (string problem in room.FindProblems()) Debug.LogWarning(problem);
        /// </summary>
        /// <returns>A list of problem descriptions; empty if there are none.</returns>
        public List<string> FindProblems()
        {
            List<string> problems = new List<string>();

            if (transform.rotation != Quaternion.identity || transform.lossyScale != Vector3.one)
            {
                problems.Add("The room's root must have no rotation and scale 1.");
            }
            if (size.x < MinSize.x || size.y < MinSize.y)
            {
                problems.Add($"Size must be at least {MinSize.x} × {MinSize.y} (one screen), or the camera can't stay inside the room.");
            }
            if (doors.Length == 0)
            {
                problems.Add("The room has no doors.");
            }

            for (int i = 0; i < doors.Length; i++)
            {
                if (doors[i] == null)
                {
                    problems.Add($"Door {i} is empty: drag a door child into it, or remove the entry.");
                    continue;
                }

                DoorSide side;
                if (!TryFindSide(doors[i].position, out side))
                {
                    problems.Add($"Door {i} ({doors[i].name}) is not exactly on an edge of the room.");
                    continue;
                }

                float along = DistanceAlongEdge(i, side);
                float edgeLength = (side == DoorSide.Left || side == DoorSide.Right) ? size.y : size.x;
                if (along - DoorWidth / 2f < 0f || along + DoorWidth / 2f > edgeLength)
                {
                    problems.Add($"Door {i} ({doors[i].name}) is too close to a corner: its {DoorWidth}-wide opening doesn't fit on the edge.");
                }
                if (Mathf.Abs(along - Mathf.Round(along)) > Tolerance)
                {
                    problems.Add($"Door {i} ({doors[i].name}) must sit on a whole unit (it's at {along:0.##} along its edge).");
                }

                // Two openings on the same edge must not overlap.
                for (int other = 0; other < i; other++)
                {
                    DoorSide otherSide;
                    if (doors[other] == null || !TryFindSide(doors[other].position, out otherSide) || otherSide != side)
                    {
                        continue;
                    }
                    if (Mathf.Abs(DistanceAlongEdge(other, side) - along) < DoorWidth)
                    {
                        problems.Add($"Doors {other} and {i} overlap on the same edge.");
                    }
                }
            }

            for (int i = 0; i < spawnSpots.Length; i++)
            {
                string problem = FindSpawnSpotProblem(i);
                if (problem != null)
                {
                    problems.Add(problem);
                }
            }
            return problems;
        }

        // ---------------------------------------------------------------- Helpers

        // What's wrong with one spawn spot, in plain words, or null if it's fine. A spot must be inside the room,
        // away from the locked edge (and so out of the door openings), and in water, not rock.
        private string FindSpawnSpotProblem(int spot)
        {
            if (spawnSpots[spot] == null)
            {
                return $"Spawn spot {spot} is empty: drag a spawn spot child into it, or remove the entry.";
            }

            string label = $"Spawn spot {spot} ({spawnSpots[spot].name})";
            Vector2 local = spawnSpots[spot].position - transform.position;
            int x = Mathf.FloorToInt(local.x);
            int y = Mathf.FloorToInt(local.y);
            if (x < 0 || y < 0 || x >= size.x || y >= size.y)
            {
                return $"{label} is outside the room.";
            }
            if (IsLocked(x, y))
            {
                return $"{label} is in the locked edge of the room: move it further in.";
            }
            if (IsRock(x, y))
            {
                return $"{label} is inside rock: move it into open water.";
            }
            return null;
        }

        // Finds which edge of the room a world point is on. Returns false (and Left) if it's on none of them.
        // A point on a corner counts as on the left/right edge; FindProblems then reports it as too close to a corner.
        private bool TryFindSide(Vector3 worldPoint, out DoorSide side)
        {
            Vector2 local = worldPoint - transform.position;
            bool insideX = local.x > -Tolerance && local.x < size.x + Tolerance;
            bool insideY = local.y > -Tolerance && local.y < size.y + Tolerance;

            if (insideY && Mathf.Abs(local.x) < Tolerance)           { side = DoorSide.Left;   return true; }
            if (insideY && Mathf.Abs(local.x - size.x) < Tolerance)  { side = DoorSide.Right;  return true; }
            if (insideX && Mathf.Abs(local.y) < Tolerance)           { side = DoorSide.Bottom; return true; }
            if (insideX && Mathf.Abs(local.y - size.y) < Tolerance)  { side = DoorSide.Top;    return true; }

            side = DoorSide.Left;
            return false;
        }

        // How far along its edge a door's center is: from the bottom for left/right doors, from the left for
        // bottom/top doors.
        private float DistanceAlongEdge(int door, DoorSide side)
        {
            Vector2 offset = GetDoorOffset(door);
            return (side == DoorSide.Left || side == DoorSide.Right) ? offset.y : offset.x;
        }

        // Whether a locked edge cell is part of a door opening, and so water: inside the opening's width, and
        // within LockedBorder cells of the door's edge.
        private bool IsInDoorOpening(int x, int y)
        {
            Vector2 cellCenter = new Vector2(x + 0.5f, y + 0.5f);
            for (int i = 0; i < doors.Length; i++)
            {
                DoorSide side;
                if (doors[i] == null || !TryFindSide(doors[i].position, out side))
                {
                    continue;
                }

                float along = DistanceAlongEdge(i, side);
                bool vertical = side == DoorSide.Left || side == DoorSide.Right;
                bool inWidth = Mathf.Abs((vertical ? cellCenter.y : cellCenter.x) - along) < DoorWidth / 2f;
                bool inDepth;
                switch (side)
                {
                    case DoorSide.Left:   inDepth = x < LockedBorder; break;
                    case DoorSide.Right:  inDepth = x >= size.x - LockedBorder; break;
                    case DoorSide.Bottom: inDepth = y < LockedBorder; break;
                    default:              inDepth = y >= size.y - LockedBorder; break;
                }
                if (inWidth && inDepth)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
