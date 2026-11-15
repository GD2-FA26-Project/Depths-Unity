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
    ///     reaches above the entrance; the main path never leaves a room through its top door; every door that
    ///     isn't connected gets the zone's door cap.
    ///   - each room's enemies: one of the Enemy Combinations in its RoomData, picked by Weight. They come from
    ///     the same seed, so replaying a seed gives the same enemies too.
    ///   - answering questions about the built level: which rooms it has (GetRooms), which doors connect them
    ///     (GetDoorLinks) and which room a point is in (FindRoomAt). The CameraDirector and the MapScreen use them.
    /// Never does: decide anything about a room's inside (Room), know about the phases or the sub (GameFlow), or
    ///   move the camera (CameraDirector).
    ///
    /// How a level is built (in Start, so it's ready before the sub dives):
    ///   1. PLAN (nothing spawned yet; the shapes are read from the room prefabs):
    ///      the entrance goes where this object is (its top door here), then the main path: from the newest room,
    ///      take a free door, pick a room with a matching door (by Weight), line the two doors up, keep it if it
    ///      fits; and finally the end room. If the plan gets stuck, try again with the next seed.
    ///   2. PICK ENEMIES for every planned room (only once a plan worked, so the layout of a seed never changes).
    ///   3. SPAWN the planned rooms (as children of this object), cap their unconnected doors, and hand each room
    ///      its enemies (Room.SpawnEnemies). A room's name in the Hierarchy says which combination it got.
    ///
    /// To change...
    ///   - which rooms, how long the path is, the door cap:   the ZoneData asset
    ///   - which enemies a room can get, and how often:       the room's RoomData (Enemy Combinations)
    ///   - the rules of a layout:                             PlanLayout(), AttachRoom(), Fits()
    ///   - how enemies are picked:                            PickEnemies()
    ///   - replay a dive's layout:                            copy its seed from the Console into Seed
    ///
    /// Setup: ONE per scene with a dive. Place it where the entrance room's top door should be: just below the sea
    /// where the sub dives in (it draws that door as a yellow line in the Scene view). No rotation, scale 1 (the rooms
    /// are spawned as its children). Assign the Zone.
    /// </summary>
    public class DiveDirector : MonoBehaviour
    {
        [Tooltip("The zone this dive goes through: its rooms and its path length.")]
        [SerializeField] private ZoneData zone;

        [Header("Testing")]
        [Tooltip("0 = a new layout every dive. Any other number always builds the same layout: " +
                 "copy a seed from the Console to replay that dive.")]
        [SerializeField] private int seed;

        // How many seeds in a row to try before giving up (a plan can get stuck when no room fits anywhere).
        private const int MaxAttempts = 20;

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
                    PickEnemies();
                    SpawnLayout();
                    Debug.Log($"Dive built from seed {trySeed}: {layout.Count} rooms.", this);
                    return;
                }
            }
            Debug.LogError($"DiveDirector: no layout found with seeds {firstSeed} to {firstSeed + MaxAttempts - 1}. " +
                           "The zone may need more rooms, or rooms with more doors.", this);
        }

        // Draws where the entrance's top door goes (yellow line), in the Scene view only.
        private void OnDrawGizmos()
        {
            Gizmos.color = Color.yellow;
            Vector3 halfOpening = Vector3.right * (Room.DoorWidth / 2f);
            Gizmos.DrawLine(transform.position - halfOpening, transform.position + halfOpening);
            Gizmos.DrawLine(transform.position, transform.position + Vector3.down * 2f);
        }

        // ---------------------------------------------------------------- Public API

        /// <summary>
        /// Every room of the built level, the entrance first, then in the order the main path added them.
        /// Empty until the level is built (in Start). Read it, don't change it.
        ///
        /// Example:  foreach (Room room in DiveDirector.Current.GetRooms()) { Rect box = room.GetBounds(); }
        /// </summary>
        /// <returns>The DiveDirector's own list of spawned rooms.</returns>
        public List<Room> GetRooms()
        {
            return rooms;
        }

        /// <summary>
        /// Every connected door of the built level, including the entrance's top door to the sea (roomB = null).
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

        // Plans a whole layout with this seed (nothing is spawned). Returns false if it got stuck.
        private bool PlanLayout(int planSeed)
        {
            random = new System.Random(planSeed);
            layout.Clear();
            plannedLinks.Clear();
            timesUsed.Clear();

            // The entrance: its top door where this object is.
            Room entrancePrefab = zone.entranceRoom.prefab;
            int seaDoor = FindDoor(entrancePrefab, DoorSide.Top);
            PlannedRoom entrance = NewPlannedRoom(zone.entranceRoom, (Vector2)transform.position - entrancePrefab.GetDoorOffset(seaDoor));
            entrance.doorConnected[seaDoor] = true;
            layout.Add(entrance);
            AddPlannedLink(0, seaDoor, -1);
            ceilingY = entrance.corner.y + entrancePrefab.GetSize().y;

            // The main path: each room attached to the one before it.
            int pathRooms = random.Next(zone.minPathRooms, zone.maxPathRooms + 1);
            PlannedRoom newest = entrance;
            for (int i = 0; i < pathRooms; i++)
            {
                newest = AttachRoom(newest, usableRooms, true);
                if (newest == null)
                {
                    return false;
                }
            }

            // The end room closes the path.
            List<RoomData> endOnly = new List<RoomData>();
            endOnly.Add(zone.endRoom);
            return AttachRoom(newest, endOnly, false) != null;
        }

        // Attaches one of the candidates to a free door of 'from' (never its top door) and adds it to the layout.
        // mustContinue: the new room needs another free door (not on top) for the path to go on.
        // Returns the new room, or null if no candidate fits at any free door.
        private PlannedRoom AttachRoom(PlannedRoom from, List<RoomData> candidates, bool mustContinue)
        {
            List<int> exits = new List<int>();
            for (int door = 0; door < from.doorConnected.Length; door++)
            {
                if (!from.doorConnected[door] && from.data.prefab.GetDoorSide(door) != DoorSide.Top)
                {
                    exits.Add(door);
                }
            }
            Shuffle(exits);

            foreach (int exit in exits)
            {
                Vector2 doorPosition = from.corner + from.data.prefab.GetDoorOffset(exit);
                DoorSide neededSide = Room.OppositeSide(from.data.prefab.GetDoorSide(exit));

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

                    List<int> entries = FindDoors(pick.prefab, neededSide);
                    Shuffle(entries);
                    foreach (int entry in entries)
                    {
                        if (mustContinue && !HasWayOn(pick.prefab, entry))
                        {
                            continue;
                        }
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
            if (entranceOk &&FindDoors(zone.entranceRoom.prefab, DoorSide.Top).Count == 0)
            {
                Debug.LogError($"DiveDirector: the entrance room {zone.entranceRoom.name} needs a door on its top edge (to the sea).", this);
                ok = false;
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
            if (zone.doorCapPrefab == null)
            {
                Debug.LogWarning($"DiveDirector: the zone {zone.name} has no Door Cap Prefab: unconnected doors stay open.", this);
            }
            return ok;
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

        // Whether the room has another door (not on top) to leave through, after coming in through 'entry'.
        private static bool HasWayOn(Room room, int entry)
        {
            for (int door = 0; door < room.GetDoorCount(); door++)
            {
                if (door != entry && room.GetDoorSide(door) != DoorSide.Top)
                {
                    return true;
                }
            }
            return false;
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
