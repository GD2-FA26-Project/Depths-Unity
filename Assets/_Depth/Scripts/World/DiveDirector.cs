using System.Collections.Generic;
using UnityEngine;

namespace Depths.World
{
    /// <summary>
    /// One connected door of the dive's level: two rooms (or a room and the sea) joined at one opening.
    /// The DiveDirector makes these while building the level; anyone may read them with GetDoorLinks().
    /// </summary>
    public class DoorLink
    {
        /// <summary>The room on the entrance side of the door (the one the main path came from).</summary>
        public Room roomA;

        /// <summary>The room on the other side. null = the sea (only for the entrance's top door).</summary>
        public Room roomB;

        /// <summary>The center of the opening, in the world.</summary>
        public Vector2 position;

        /// <summary>Which edge of roomA the door is on (roomB's door is on the opposite edge).</summary>
        public DoorSide side;
    }

    /// <summary>
    /// DIVE DIRECTOR: builds the dive's level from the zone's rooms (see ARCHITECTURE.md, section 9).
    ///
    /// Owns:
    ///   - the layout: which rooms, where, and which doors connect. Every layout comes from a SEED, so the same
    ///     seed always builds the same level (the Console says which seed each dive used).
    ///   - the rules every layout follows: doors pair Left ↔ Right and Bottom ↔ Top; rooms never overlap; no room
    ///     reaches above the entrance; the main path never leaves a room through its top door; it leaves the entrance
    ///     and enters the end room going down; the end room's depth is inside the zone's depth range; at most the
    ///     zone's Max Rooms In A Row side by side; every door that isn't connected gets the zone's door cap.
    ///   - the tutorial rooms (the zone's Tutorial Rooms): stacked above the entrance, the same way every dive
    ///     (see ARCHITECTURE.md, "The tutorial level"). They are the only rooms above the entrance.
    ///   - each room's enemies: one of the Enemy Combinations in its RoomData, picked by Weight. They come from
    ///     the same seed, so replaying a seed gives the same enemies too.
    ///   - answering questions about the built level: which rooms it has (GetRooms), which doors connect them
    ///     (GetDoorLinks), which room a point is in (FindRoomAt) and where the sub dives in from the sea
    ///     (GetSeaDoor). The CameraDirector, the MapScreen and GameFlow's launch use them.
    /// Never does: decide anything about a room's inside (Room), know about the phases, the sub or whether the
    ///   tutorial was beaten (GameFlow), or move the camera (CameraDirector).
    ///
    /// How a level is built (in Start, so it's ready before the sub dives):
    ///   1. PLAN (nothing spawned yet; the shapes are read from the room prefabs):
    ///      a. the entrance goes where this object is (its top door here).
    ///      b. ROUTE: decide the main path's moves before picking any room, e.g. ↓ → → ↓ ↓ ← ↓ ↓ (one move per path
    ///         room, plus one into the end room). The depth range decides how many moves go down; the room count
    ///         decides how many go sideways.
    ///      c. FOLLOW the route: for each move, leave the newest room through a door on that side, pick a room
    ///         (by Weight) that has the door to come in AND a door for the next move, line the two doors up, keep
    ///         it if it fits. The last move goes into the end room.
    ///      d. CHECK DEPTH: room heights vary, so the end room can still miss the depth range. Then, or if the
    ///         plan got stuck, try again with the next seed.
    ///      e. TUTORIAL: stack the tutorial rooms on the entrance's top door (AddTutorialRooms). Their sea door
    ///         becomes the level's sea door. No random numbers, so a seed builds the same Zone 1 with or without them.
    ///   2. PICK ENEMIES for every planned room (only once a plan worked, so the layout of a seed never changes).
    ///   3. SPAWN the planned rooms (as children of this object), cap their unconnected doors, and hand each room
    ///      its enemies (Room.SpawnEnemies). A room's name in the Hierarchy says which combination it got.
    ///
    /// To change...
    ///   - which rooms, path length, depth range, rows:  the ZoneData asset
    ///   - which enemies a room can get, and how often:  the room's RoomData (Enemy Combinations)
    ///   - how the route is planned:                     PlanRoute(), GetDownMoveRange()
    ///   - which room may go where:                      AttachRoom(), Fits()
    ///   - how enemies are picked:                       PickEnemies()
    ///   - the tutorial rooms, or their order:           the ZoneData asset (Tutorial Rooms)
    ///   - how the tutorial rooms are stacked:           GetTutorialCorners(), AddTutorialRooms()
    ///   - replay a dive's layout:                       copy its seed from the Console into Seed
    ///
    /// Setup: ONE per scene with a dive. Place it where the entrance room's top door should be (a yellow line in the
    /// Scene view). Without tutorial rooms that is just below the sea, where the sub dives in. With them, it is deeper:
    /// the Scene view draws the tutorial rooms above it (cyan boxes) and the sea door at their top (a second yellow
    /// line), so the seabed and the exits can be built around them. No rotation, scale 1 (the rooms are spawned as
    /// its children). Assign the Zone.
    /// </summary>
    public class DiveDirector : MonoBehaviour
    {
        [Tooltip("The zone this dive goes through: its rooms and its path length.")]
        [SerializeField] private ZoneData zone;

        [Header("Testing")]
        [Tooltip("0 = a new layout every dive. Any other number always builds the same layout: " +
                 "copy a seed from the Console to replay that dive.")]
        [SerializeField] private int seed;

        // How many seeds in a row to try before giving up. A plan can get stuck when no room fits, or miss the
        // depth range; planning is cheap (nothing is spawned), so trying many seeds costs almost nothing.
        private const int MaxAttempts = 200;

        /// <summary>
        /// The scene's DiveDirector, or null if the scene has none (e.g. a test room without a dive).
        ///
        /// Example:  if (DiveDirector.Current != null) { Room here = DiveDirector.Current.FindRoomAt(point); }
        /// </summary>
        public static DiveDirector Current { get; private set; }

        // One room of the layout being planned. Nothing is spawned while planning; the shape comes from data.prefab.
        private class PlannedRoom
        {
            public RoomData data;
            public Vector2 corner;          // where its bottom-left corner goes, in the world
            public bool[] doorConnected;    // per door: true = leads to another room (or the sea), so no cap
            public EnemyCombination enemies; // picked after planning (PickEnemies); null = no enemies
        }

        // One connected door of the layout being planned, by index into 'layout'.
        private class PlannedLink
        {
            public int fromRoom;    // the room the path came from
            public int door;        // which of fromRoom's doors
            public int toRoom;      // the room attached there; -1 = the sea
        }

        // The layout being planned, in the order the rooms were added (the entrance first).
        private readonly List<PlannedRoom> layout = new List<PlannedRoom>();

        // The connected doors of the layout being planned.
        private readonly List<PlannedLink> plannedLinks = new List<PlannedLink>();

        // Where the end room is in layout (and so in rooms): the last room of the main path, before the tutorial
        // rooms are added. -1 until a plan works.
        private int endRoomIndex = -1;

        // The route of the layout being planned (PlanRoute): for each room of the main path, the entrance first,
        // which side the path leaves it through (Bottom, Left or Right, never Top). The last move goes into the end room.
        private readonly List<DoorSide> route = new List<DoorSide>();

        // How deep the planned end room is: metres from the entrance's top door down to the end room's top door.
        private float endDepth;

        // The spawned rooms (same order as 'layout') and their connected doors. Filled by SpawnLayout().
        private readonly List<Room> rooms = new List<Room>();
        private readonly List<DoorLink> doorLinks = new List<DoorLink>();

        // How many times each room was used in the layout being planned (for RoomData.maxUsesPerDive).
        private readonly Dictionary<RoomData, int> timesUsed = new Dictionary<RoomData, int>();

        // The zone's rooms that are usable (broken ones are left out, with an error).
        private readonly List<RoomData> usableRooms = new List<RoomData>();

        // The plan's random numbers. Its own generator (not UnityEngine.Random), so only the seed decides the layout.
        private System.Random random;

        // No room may reach above this height: the top of the entrance room.
        private float ceilingY;

        // ---------------------------------------------------------------- Unity events

        private void OnEnable()
        {
            Current = this;
        }

        // Also runs when you exit Play mode, so Current never points to an old DiveDirector (domain reload is off).
        private void OnDisable()
        {
            if (Current == this)
            {
                Current = null;
            }
        }

        private void Start()
        {
            if (!CheckZone())
            {
                return;
            }

            int firstSeed = seed != 0 ? seed : Random.Range(1, int.MaxValue - MaxAttempts);
            for (int attempt = 0; attempt < MaxAttempts; attempt++)
            {
                int trySeed = firstSeed + attempt;
                if (PlanLayout(trySeed))
                {
                    endRoomIndex = layout.Count - 1;   // the route's last room; the tutorial rooms come after it
                    AddTutorialRooms();
                    PickEnemies();
                    SpawnLayout();
                    Debug.Log($"Dive built from seed {trySeed}: {layout.Count - zone.tutorialRooms.Count} rooms " +
                              $"(+ {zone.tutorialRooms.Count} tutorial rooms above), end room {endDepth:0} m below the " +
                              $"entrance, route {GetRouteText()}.", this);
                    return;
                }
            }
            Debug.LogError($"DiveDirector: no layout found with seeds {firstSeed} to {firstSeed + MaxAttempts - 1}. " +
                           "The zone may need more rooms, rooms with more doors, or a wider depth range.", this);
        }

        // Draws where the entrance's top door goes (yellow line), in the Scene view only. With tutorial rooms, also
        // their boxes (cyan) and the sea door at their top (a second yellow line), so the seabed and the exits can
        // be built around them before pressing Play.
        private void OnDrawGizmos()
        {
            DrawDoorGizmo(transform.position);

            Vector2[] corners = GetTutorialCorners();
            if (corners == null)
            {
                return;
            }
            Gizmos.color = Color.cyan;
            for (int i = 0; i < corners.Length; i++)
            {
                Vector2 size = zone.tutorialRooms[i].prefab.GetSize();
                Gizmos.DrawWireCube(corners[i] + size / 2f, size);
            }
            if (corners.Length > 0)
            {
                DrawDoorGizmo(GetSeaDoor());
            }
        }

        // A door as a yellow line, with a short tick pointing down (the way the sub goes through it).
        private static void DrawDoorGizmo(Vector2 door)
        {
            Gizmos.color = Color.yellow;
            Vector3 halfOpening = Vector3.right * (Room.DoorWidth / 2f);
            Gizmos.DrawLine((Vector3)door - halfOpening, (Vector3)door + halfOpening);
            Gizmos.DrawLine(door, door + Vector2.down * 2f);
        }

        // ---------------------------------------------------------------- Public API

        /// <summary>
        /// Where the sub dives in from the sea: the center of the top tutorial room's top door, or of the entrance's
        /// top door if the zone has no tutorial rooms. Worked out from the zone's room prefabs, so it can be asked
        /// before the level is built (even in the editor, for gizmos). GameFlow's launch goes through it.
        ///
        /// Example:  Vector2 seaDoor = DiveDirector.Current.GetSeaDoor();
        /// </summary>
        /// <returns>A point in the world. If the tutorial rooms are broken (CheckZone logs why), the entrance's top door.</returns>
        public Vector2 GetSeaDoor()
        {
            Vector2[] corners = GetTutorialCorners();
            if (corners == null || corners.Length == 0)
            {
                return transform.position;
            }
            Room top = zone.tutorialRooms[0].prefab;
            return corners[0] + top.GetDoorOffset(FindDoor(top, DoorSide.Top));
        }

        /// <summary>
        /// Where the zone's entrance room's top door is (where this object is): the end of the tutorial, and where
        /// the launch goes in once the tutorial is beaten. Can be asked before the level is built.
        ///
        /// Example:  Vector2 landing = DiveDirector.Current.GetEntranceDoor() + Vector2.down * 10f;
        /// </summary>
        /// <returns>A point in the world.</returns>
        public Vector2 GetEntranceDoor()
        {
            return transform.position;
        }

        /// <summary>
        /// Whether the level has tutorial rooms above the entrance (the zone's Tutorial Rooms, all usable).
        /// Can be asked before the level is built.
        ///
        /// Example:  bool launchIntoTutorial = DiveDirector.Current.HasTutorial() &amp;&amp; !profile.TutorialDone;
        /// </summary>
        /// <returns>true if the zone has tutorial rooms that stack; false without any (or if they're broken).</returns>
        public bool HasTutorial()
        {
            Vector2[] corners = GetTutorialCorners();
            return corners != null && corners.Length > 0;
        }

        /// <summary>
        /// The zone's entrance room in the built level (the first room of Zone 1, under the tutorial).
        ///
        /// Example:  bool inZone1 = diveDirector.FindRoomAt(sub.transform.position) == diveDirector.GetEntranceRoom();
        /// </summary>
        /// <returns>The spawned entrance room, or null before the level is built.</returns>
        public Room GetEntranceRoom()
        {
            return rooms.Count > 0 ? rooms[0] : null;
        }

        /// <summary>
        /// The zone's end room in the built level (the last room of the main path, e.g. the boss room).
        /// Not simply the last room of GetRooms(): the tutorial rooms are listed after it.
        ///
        /// Example:  Room boss = DiveDirector.Current.GetEndRoom();
        /// </summary>
        /// <returns>The spawned end room, or null before the level is built.</returns>
        public Room GetEndRoom()
        {
            return endRoomIndex >= 0 && endRoomIndex < rooms.Count ? rooms[endRoomIndex] : null;
        }

        /// <summary>
        /// The tutorial rooms of the built level, top to bottom (the last rooms of GetRooms()).
        ///
        /// Example:  foreach (Room room in DiveDirector.Current.GetTutorialRooms()) { Rect box = room.GetBounds(); }
        /// </summary>
        /// <returns>A new list; empty before the level is built, or if the zone has no tutorial rooms.</returns>
        public List<Room> GetTutorialRooms()
        {
            int count = zone != null ? zone.tutorialRooms.Count : 0;
            if (count == 0 || rooms.Count <= count)
            {
                return new List<Room>();
            }
            return rooms.GetRange(rooms.Count - count, count);
        }

        /// <summary>
        /// Every room of the built level: the entrance first, then the main path's rooms in the order they were
        /// added, then the tutorial rooms, top to bottom. Empty until the level is built (in Start). Read it, don't
        /// change it.
        ///
        /// Example:  foreach (Room room in DiveDirector.Current.GetRooms()) { Rect box = room.GetBounds(); }
        /// </summary>
        /// <returns>The DiveDirector's own list of spawned rooms.</returns>
        public List<Room> GetRooms()
        {
            return rooms;
        }

        /// <summary>
        /// Every connected door of the built level, including the sea door (roomB = null). roomA is always the room
        /// above or before on the way down (the tutorial rooms link top to bottom, the last one to the entrance).
        /// Empty until the level is built (in Start). Read it, don't change it.
        ///
        /// Example:  foreach (DoorLink link in diveDirector.GetDoorLinks()) { if (link.roomA == room) { ... } }
        /// </summary>
        /// <returns>The DiveDirector's own list of links, in the order the rooms were added.</returns>
        public List<DoorLink> GetDoorLinks()
        {
            return doorLinks;
        }

        /// <summary>
        /// Which room of the built level a point is inside (by the room's box, walls included).
        ///
        /// Example:  Room here = diveDirector.FindRoomAt(sub.transform.position);
        /// </summary>
        /// <param name="point">A point in the world.</param>
        /// <returns>The room whose box holds the point, or null if it's in none (in the sea, or before the level
        /// is built). On the line where two rooms touch, the one added first.</returns>
        public Room FindRoomAt(Vector2 point)
        {
            foreach (Room room in rooms)
            {
                if (room.GetBounds().Contains(point))
                {
                    return room;
                }
            }
            return null;
        }

        // ---------------------------------------------------------------- Plan

        // Plans a whole layout with this seed (nothing is spawned).
        // Returns false if it got stuck, or if the end room missed the zone's depth range.
        private bool PlanLayout(int planSeed)
        {
            random = new System.Random(planSeed);
            layout.Clear();
            plannedLinks.Clear();
            timesUsed.Clear();

            // a. The entrance: its top door where this object is.
            Room entrancePrefab = zone.entranceRoom.prefab;
            int seaDoor = FindDoor(entrancePrefab, DoorSide.Top);
            PlannedRoom entrance = NewPlannedRoom(zone.entranceRoom, (Vector2)transform.position - entrancePrefab.GetDoorOffset(seaDoor));
            entrance.doorConnected[seaDoor] = true;
            layout.Add(entrance);
            AddPlannedLink(0, seaDoor, -1);
            ceilingY = entrance.corner.y + entrancePrefab.GetSize().y;

            // b. The route.
            int pathRooms = random.Next(zone.minPathRooms, zone.maxPathRooms + 1);
            if (!PlanRoute(pathRooms))
            {
                return false;
            }

            // c. Follow it: one room per move, each attached to the one before. The last move goes into the end room.
            List<RoomData> endOnly = new List<RoomData>();
            endOnly.Add(zone.endRoom);
            PlannedRoom newest = entrance;
            for (int move = 0; move < route.Count; move++)
            {
                bool isLastMove = move == route.Count - 1;
                newest = AttachRoom(newest, move, isLastMove ? endOnly : usableRooms);
                if (newest == null)
                {
                    return false;
                }
            }

            // d. Check the depth: from the entrance's top door (this object) to the end room's top edge.
            endDepth = transform.position.y - (newest.corner.y + newest.data.prefab.GetSize().y);
            return endDepth >= zone.minEndDepth && endDepth <= zone.maxEndDepth;
        }

        // Plans the main path's route ('route'): one move per path room, plus one into the end room.
        //   - The first move (out of the entrance) and the last (into the end room) go down.
        //   - How many moves go down comes from the depth range (GetDownMoveRange); the rest go sideways.
        //   - The sideways moves are dropped at random into the gaps between two down moves, at most
        //     Max Rooms In A Row - 1 per gap. All the moves in one gap go the same way (left or right), since a
        //     room can't be left through the side it was entered.
        // Example with 8 path rooms (9 moves), 5 of them down:  ↓ → → ↓ ↓ ← ↓ ← ↓
        // Returns false if this many rooms can't reach the depth range (with the zone's limit on rooms in a row).
        private bool PlanRoute(int pathRooms)
        {
            route.Clear();
            int moves = pathRooms + 1;
            int fewestDowns;
            int mostDowns;
            GetDownMoveRange(moves, out fewestDowns, out mostDowns);
            if (fewestDowns > mostDowns)
            {
                return false;
            }

            int downs = random.Next(fewestDowns, mostDowns + 1);
            int sideways = moves - downs;
            int gaps = downs - 1;
            int mostPerGap = zone.maxRoomsInARow - 1;

            // Drop each sideways move into a random gap that still has space.
            int[] sidewaysInGap = new int[gaps];
            for (int i = 0; i < sideways; i++)
            {
                List<int> openGaps = new List<int>();
                for (int gap = 0; gap < gaps; gap++)
                {
                    if (sidewaysInGap[gap] < mostPerGap)
                    {
                        openGaps.Add(gap);
                    }
                }
                sidewaysInGap[openGaps[random.Next(openGaps.Count)]]++;
            }

            // Write the moves: down, then each gap's sideways moves followed by a down.
            route.Add(DoorSide.Bottom);
            for (int gap = 0; gap < gaps; gap++)
            {
                DoorSide direction = random.Next(2) == 0 ? DoorSide.Left : DoorSide.Right;
                for (int i = 0; i < sidewaysInGap[gap]; i++)
                {
                    route.Add(direction);
                }
                route.Add(DoorSide.Bottom);
            }
            return true;
        }

        // How many of a route's moves may go down, for a route with this many moves.
        //   - Depth: each down move drops about one average room height (of the zone's rooms), so the range is
        //     roughly Min End Depth / height to Max End Depth / height. Rough on purpose: the depth check after
        //     planning (PlanLayout, step d) catches the misses.
        //   - At least 2 (out of the entrance, into the end room) and at most every move.
        //   - Enough downs that the sideways moves fit between them (Max Rooms In A Row).
        // fewest > most means a route with this many moves can't work.
        private void GetDownMoveRange(int moves, out int fewest, out int most)
        {
            float height = GetAverageRoomHeight();
            int mostPerGap = zone.maxRoomsInARow - 1;
            int fewestForRows = Mathf.CeilToInt((moves + mostPerGap) / (float)(mostPerGap + 1));

            fewest = Mathf.Max(2, Mathf.FloorToInt(zone.minEndDepth / height));
            fewest = Mathf.Max(fewest, fewestForRows);
            most = Mathf.Min(moves, Mathf.CeilToInt(zone.maxEndDepth / height));
        }

        // The average height of the zone's usable rooms, in units (metres).
        private float GetAverageRoomHeight()
        {
            float total = 0f;
            foreach (RoomData room in usableRooms)
            {
                total += room.prefab.GetSize().y;
            }
            return total / usableRooms.Count;
        }

        // Follows move 'move' of the route: leaves 'from' through a free door on that move's side and attaches one
        // of the candidates there, then adds it to the layout. Unless it's the last move (into the end room), the
        // new room also needs a door on the NEXT move's side, so the route can go on.
        // Returns the new room, or null if no candidate fits at any door on that side.
        private PlannedRoom AttachRoom(PlannedRoom from, int move, List<RoomData> candidates)
        {
            DoorSide exitSide = route[move];
            bool hasNextMove = move + 1 < route.Count;

            List<int> exits = new List<int>();
            for (int door = 0; door < from.doorConnected.Length; door++)
            {
                if (!from.doorConnected[door] && from.data.prefab.GetDoorSide(door) == exitSide)
                {
                    exits.Add(door);
                }
            }
            Shuffle(exits);

            foreach (int exit in exits)
            {
                Vector2 doorPosition = from.corner + from.data.prefab.GetDoorOffset(exit);
                DoorSide neededSide = Room.OppositeSide(exitSide);

                // Try the candidates in a weighted-random order until one fits. Weight 0 = never.
                List<RoomData> options = new List<RoomData>();
                foreach (RoomData candidate in candidates)
                {
                    if (candidate.weight > 0f)
                    {
                        options.Add(candidate);
                    }
                }
                while (options.Count > 0)
                {
                    RoomData pick = PickByWeight(options);
                    options.Remove(pick);
                    if (GetTimesUsed(pick) >= pick.maxUsesPerDive)
                    {
                        continue;
                    }
                    if (hasNextMove && FindDoors(pick.prefab, route[move + 1]).Count == 0)
                    {
                        continue; // no door for the next move
                    }

                    List<int> entries = FindDoors(pick.prefab, neededSide);
                    Shuffle(entries);
                    foreach (int entry in entries)
                    {
                        Vector2 corner = doorPosition - pick.prefab.GetDoorOffset(entry);
                        if (!Fits(corner, pick.prefab.GetSize()))
                        {
                            continue;
                        }

                        PlannedRoom placed = NewPlannedRoom(pick, corner);
                        placed.doorConnected[entry] = true;
                        from.doorConnected[exit] = true;
                        layout.Add(placed);
                        AddPlannedLink(layout.IndexOf(from), exit, layout.Count - 1);
                        timesUsed[pick] = GetTimesUsed(pick) + 1;
                        return placed;
                    }
                }
            }
            return null;
        }

        // Whether a room with this corner and size stays below the entrance's top and overlaps no planned room.
        // Rooms may touch (share an edge): each room's walls are inside its own box.
        private bool Fits(Vector2 corner, Vector2Int size)
        {
            Rect box = new Rect(corner, (Vector2)size);
            if (box.yMax > ceilingY)
            {
                return false;
            }
            foreach (PlannedRoom other in layout)
            {
                Rect otherBox = new Rect(other.corner, (Vector2)other.data.prefab.GetSize());
                if (box.Overlaps(otherBox))
                {
                    return false;
                }
            }
            return true;
        }

        // ---------------------------------------------------------------- Tutorial

        // Adds the zone's tutorial rooms to the finished plan, stacked on the entrance's top door (GetTutorialCorners),
        // and moves the sea door up to the top one. The links run downward, like the main path: the sea → the first
        // tutorial room → ... → the last one → the entrance. Uses no random numbers.
        // CheckZone has already made sure every tutorial room has a top and a bottom door.
        private void AddTutorialRooms()
        {
            Vector2[] corners = GetTutorialCorners();
            if (corners == null || corners.Length == 0)
            {
                return;
            }

            int first = layout.Count;
            for (int i = 0; i < corners.Length; i++)
            {
                RoomData data = zone.tutorialRooms[i];
                PlannedRoom placed = NewPlannedRoom(data, corners[i]);
                placed.doorConnected[FindDoor(data.prefab, DoorSide.Top)] = true;
                placed.doorConnected[FindDoor(data.prefab, DoorSide.Bottom)] = true;
                layout.Add(placed);
            }

            // The sea's link (made with the entrance in PlanLayout) now starts at the first tutorial room's top door.
            foreach (PlannedLink link in plannedLinks)
            {
                if (link.toRoom == -1)
                {
                    link.fromRoom = first;
                    link.door = FindDoor(zone.tutorialRooms[0].prefab, DoorSide.Top);
                }
            }

            // Each tutorial room's bottom door leads into the next one down; the last one's into the entrance (room 0).
            for (int i = 0; i < corners.Length; i++)
            {
                int below = i + 1 < corners.Length ? first + i + 1 : 0;
                AddPlannedLink(first + i, FindDoor(zone.tutorialRooms[i].prefab, DoorSide.Bottom), below);
            }
        }

        // Where each tutorial room's bottom-left corner goes, top to bottom (same order as the zone's Tutorial Rooms).
        // Worked out from the bottom up: the last room's bottom door sits on the entrance's top door (this object),
        // and each room above sits with its bottom door on the top door of the room below it.
        // Returns an empty array without tutorial rooms, and null if one can't be stacked (missing, no prefab, or
        // no top or bottom door): CheckZone logs why.
        private Vector2[] GetTutorialCorners()
        {
            if (zone == null)
            {
                return null;
            }

            int count = zone.tutorialRooms.Count;
            Vector2[] corners = new Vector2[count];
            Vector2 doorBelow = transform.position;
            for (int i = count - 1; i >= 0; i--)
            {
                RoomData data = zone.tutorialRooms[i];
                if (data == null || data.prefab == null)
                {
                    return null;
                }
                int bottomDoor = FindDoor(data.prefab, DoorSide.Bottom);
                int topDoor = FindDoor(data.prefab, DoorSide.Top);
                if (bottomDoor < 0 || topDoor < 0)
                {
                    return null;
                }
                corners[i] = doorBelow - data.prefab.GetDoorOffset(bottomDoor);
                doorBelow = corners[i] + data.prefab.GetDoorOffset(topDoor);
            }
            return corners;
        }

        // ---------------------------------------------------------------- Enemies

        // Picks one of its RoomData's enemy combinations for every planned room, by Weight (0 = never).
        // A room without combinations gets none. Uses the plan's random numbers, after the layout is finished,
        // so adding combinations never changes which layout a seed builds.
        private void PickEnemies()
        {
            foreach (PlannedRoom planned in layout)
            {
                List<EnemyCombination> options = new List<EnemyCombination>();
                List<float> weights = new List<float>();
                foreach (EnemyCombination combination in planned.data.enemyCombinations)
                {
                    if (combination.weight > 0f)
                    {
                        options.Add(combination);
                        weights.Add(combination.weight);
                    }
                }
                planned.enemies = options.Count > 0 ? options[PickIndexByWeight(weights)] : null;
            }
        }

        // ---------------------------------------------------------------- Spawn

        // Spawns every planned room, caps its unconnected doors, and hands it its enemies.
        // Then turns the planned links into DoorLinks between the spawned rooms (GetDoorLinks).
        private void SpawnLayout()
        {
            rooms.Clear();
            foreach (PlannedRoom planned in layout)
            {
                Room room = Instantiate(planned.data.prefab, planned.corner, Quaternion.identity, transform);
                rooms.Add(room);
                room.name = planned.enemies != null ? $"{planned.data.name} ({planned.enemies.name})" : planned.data.name;

                for (int door = 0; door < planned.doorConnected.Length; door++)
                {
                    if (!planned.doorConnected[door])
                    {
                        CapDoor(room, door);
                    }
                }

                if (planned.enemies != null)
                {
                    room.SpawnEnemies(planned.enemies);
                }
            }

            doorLinks.Clear();
            foreach (PlannedLink planned in plannedLinks)
            {
                Room from = rooms[planned.fromRoom];
                DoorLink link = new DoorLink();
                link.roomA = from;
                link.roomB = planned.toRoom >= 0 ? rooms[planned.toRoom] : null;
                link.position = (Vector2)from.transform.position + from.GetDoorOffset(planned.door);
                link.side = from.GetDoorSide(planned.door);
                doorLinks.Add(link);
            }
        }

        // Puts the zone's door cap on a door. The cap is drawn for a bottom door, so it's turned for the other edges.
        private void CapDoor(Room room, int door)
        {
            if (zone.doorCapPrefab == null)
            {
                return; // CheckZone already warned
            }

            float angle;
            switch (room.GetDoorSide(door))
            {
                case DoorSide.Left:  angle = -90f; break;
                case DoorSide.Right: angle = 90f;  break;
                case DoorSide.Top:   angle = 180f; break;
                default:             angle = 0f;   break;
            }
            Vector2 position = (Vector2)room.transform.position + room.GetDoorOffset(door);
            Instantiate(zone.doorCapPrefab, position, Quaternion.Euler(0f, 0f, angle), room.transform);
        }

        // ---------------------------------------------------------------- Checks

        // Checks the zone before building. Logs what's wrong; returns false if no level can be built.
        // Broken rooms in the Rooms list are left out (usableRooms); a broken entrance or end room stops everything.
        private bool CheckZone()
        {
            if (zone == null)
            {
                Debug.LogError("DiveDirector: no Zone assigned.", this);
                return false;
            }

            // Both checked before combining, so both log their errors.
            bool entranceOk = IsRoomUsable(zone.entranceRoom, "Entrance Room");
            bool endOk = IsRoomUsable(zone.endRoom, "End Room");
            bool ok = entranceOk && endOk;
            if (entranceOk && FindDoors(zone.entranceRoom.prefab, DoorSide.Top).Count == 0)
            {
                Debug.LogError($"DiveDirector: the entrance room {zone.entranceRoom.name} needs a door on its top edge (to the sea).", this);
                ok = false;
            }
            if (entranceOk && FindDoors(zone.entranceRoom.prefab, DoorSide.Bottom).Count == 0)
            {
                Debug.LogError($"DiveDirector: the entrance room {zone.entranceRoom.name} needs a door on its bottom edge " +
                               "(the main path leaves it going down).", this);
                ok = false;
            }
            if (endOk && FindDoors(zone.endRoom.prefab, DoorSide.Top).Count == 0)
            {
                Debug.LogError($"DiveDirector: the end room {zone.endRoom.name} needs a door on its top edge " +
                               "(the main path enters it going down).", this);
                ok = false;
            }

            // The tutorial rooms: all of them must stack, or the sea door (where the launch goes) would be wrong.
            foreach (RoomData room in zone.tutorialRooms)
            {
                if (!IsRoomUsable(room, "a room in Tutorial Rooms"))
                {
                    ok = false;
                    continue;
                }
                if (FindDoors(room.prefab, DoorSide.Top).Count == 0 || FindDoors(room.prefab, DoorSide.Bottom).Count == 0)
                {
                    Debug.LogError($"DiveDirector: the tutorial room {room.name} needs a door on its top edge and one on " +
                                   "its bottom edge (the tutorial rooms are stacked door on door).", room);
                    ok = false;
                }
            }

            usableRooms.Clear();
            foreach (RoomData room in zone.rooms)
            {
                if (IsRoomUsable(room, "a room in Rooms"))
                {
                    usableRooms.Add(room);
                }
            }
            if (usableRooms.Count == 0)
            {
                Debug.LogError($"DiveDirector: the zone {zone.name} has no usable rooms in its Rooms list.", this);
                ok = false;
            }
            if (zone.minPathRooms > zone.maxPathRooms)
            {
                Debug.LogError($"DiveDirector: the zone {zone.name} has Min Path Rooms above Max Path Rooms.", this);
                ok = false;
            }
            if (zone.minEndDepth > zone.maxEndDepth)
            {
                Debug.LogError($"DiveDirector: the zone {zone.name} has Min End Depth above Max End Depth.", this);
                ok = false;
            }
            else if (usableRooms.Count > 0 && zone.minPathRooms <= zone.maxPathRooms)
            {
                ok = CheckRoomsFitDepth() && ok;
            }
            if (zone.doorCapPrefab == null)
            {
                Debug.LogWarning($"DiveDirector: the zone {zone.name} has no Door Cap Prefab: unconnected doors stay open.", this);
            }
            return ok;
        }

        // Checks that the path's room counts can reach the zone's depth range (see GetDownMoveRange): too few rooms
        // can't go deep enough; too many can't stay shallow enough without breaking Max Rooms In A Row.
        // Logs an error (and returns false) if no room count works, a warning if only some do.
        private bool CheckRoomsFitDepth()
        {
            List<int> badCounts = new List<int>();
            for (int pathRooms = zone.minPathRooms; pathRooms <= zone.maxPathRooms; pathRooms++)
            {
                int fewestDowns;
                int mostDowns;
                GetDownMoveRange(pathRooms + 1, out fewestDowns, out mostDowns);
                if (fewestDowns > mostDowns)
                {
                    badCounts.Add(pathRooms);
                }
            }

            int countsInRange = zone.maxPathRooms - zone.minPathRooms + 1;
            string advice = $"Change Min/Max Path Rooms, Max Rooms In A Row ({zone.maxRoomsInARow}) or the depth range " +
                            $"({zone.minEndDepth:0}–{zone.maxEndDepth:0} m). An average room is " +
                            $"{GetAverageRoomHeight():0} m tall.";
            if (badCounts.Count == countsInRange)
            {
                Debug.LogError($"DiveDirector: in the zone {zone.name}, no path length can reach the depth range. {advice}", this);
                return false;
            }
            if (badCounts.Count > 0)
            {
                Debug.LogWarning($"DiveDirector: in the zone {zone.name}, dives with {string.Join(", ", badCounts)} path " +
                                 $"rooms can't reach the depth range, so they never happen. {advice}", this);
            }
            return true;
        }

        // Whether a RoomData can be used: it exists and has no problems (it has a prefab, the prefab is fine, the
        // enemy combinations fit the spawn spots). Logs why not.
        private bool IsRoomUsable(RoomData room, string role)
        {
            if (room == null)
            {
                Debug.LogError($"DiveDirector: the zone {zone.name} is missing {role}.", this);
                return false;
            }
            List<string> problems = room.FindProblems();
            if (problems.Count > 0)
            {
                Debug.LogError($"DiveDirector: the room {room.name} is left out: {string.Join(" ", problems)}", room);
                return false;
            }
            return true;
        }

        // ---------------------------------------------------------------- Helpers

        // Remembers that door 'door' of planned room 'fromRoom' leads to planned room 'toRoom' (-1 = the sea).
        private void AddPlannedLink(int fromRoom, int door, int toRoom)
        {
            PlannedLink link = new PlannedLink();
            link.fromRoom = fromRoom;
            link.door = door;
            link.toRoom = toRoom;
            plannedLinks.Add(link);
        }

        private PlannedRoom NewPlannedRoom(RoomData data, Vector2 corner)
        {
            PlannedRoom planned = new PlannedRoom();
            planned.data = data;
            planned.corner = corner;
            planned.doorConnected = new bool[data.prefab.GetDoorCount()];
            return planned;
        }

        // The first door on this side, or -1 if there is none.
        private static int FindDoor(Room room, DoorSide side)
        {
            List<int> doors = FindDoors(room, side);
            return doors.Count > 0 ? doors[0] : -1;
        }

        // Every door of the room on this side.
        private static List<int> FindDoors(Room room, DoorSide side)
        {
            List<int> doors = new List<int>();
            for (int door = 0; door < room.GetDoorCount(); door++)
            {
                if (room.GetDoorSide(door) == side)
                {
                    doors.Add(door);
                }
            }
            return doors;
        }

        // The planned route as arrows for the Console, e.g. "↓ → → ↓ ↓ ← ↓".
        private string GetRouteText()
        {
            List<string> arrows = new List<string>();
            foreach (DoorSide move in route)
            {
                if (move == DoorSide.Left)
                {
                    arrows.Add("←");
                }
                else if (move == DoorSide.Right)
                {
                    arrows.Add("→");
                }
                else
                {
                    arrows.Add("↓");
                }
            }
            return string.Join(" ", arrows);
        }

        private int GetTimesUsed(RoomData room)
        {
            int count;
            return timesUsed.TryGetValue(room, out count) ? count : 0;
        }

        // Picks one room at random; a room with Weight 2 is picked twice as often as one with Weight 1.
        // Every option must have a Weight above 0.
        private RoomData PickByWeight(List<RoomData> options)
        {
            List<float> weights = new List<float>();
            foreach (RoomData option in options)
            {
                weights.Add(option.weight);
            }
            return options[PickIndexByWeight(weights)];
        }

        // Picks an index at random: an index with weight 2 is picked twice as often as one with weight 1.
        // Every weight must be above 0. Used for rooms and for enemy combinations.
        private int PickIndexByWeight(List<float> weights)
        {
            float total = 0f;
            foreach (float weight in weights)
            {
                total += weight;
            }

            float roll = (float)random.NextDouble() * total;
            for (int i = 0; i < weights.Count; i++)
            {
                roll -= weights[i];
                if (roll < 0f)
                {
                    return i;
                }
            }
            return weights.Count - 1;
        }

        // Puts the list in a random order (Fisher–Yates shuffle, using the plan's seeded random numbers).
        private void Shuffle(List<int> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                int swap = list[i];
                list[i] = list[j];
                list[j] = swap;
            }
        }
    }
}
