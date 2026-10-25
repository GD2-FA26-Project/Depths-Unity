using UnityEngine;

namespace Depths.World
{
    /// <summary>
    /// What a room is used for. The DiveDirector reads it to decide where a room may go.
    /// </summary>
    public enum RoomType
    {
        Entrance,  // the first room of a dive: its top door opens to the sea
        Arena,     // a fight
        Shaft,     // a tall room for dropping down
        Corridor,  // a connector, a short breather
        Rest,      // no enemies: oxygen or repair pickups
        Treasure,  // the reward at the end of a side branch
        Boss,      // a boss fight
        End,       // the end of the main path (until bosses exist)
    }

    /// <summary>
    /// The definition of one room for the generator: which prefab, what it's for, how often to use it.
    /// Each room is one asset (e.g. CaveArena.asset) in _Depth/Data/Rooms.
    ///
    /// Only TUNING lives here. The room's shape (size, doors) lives in its prefab and is read from there
    /// (Room.GetSize, Room.GetDoorOffset), so the two can never disagree. Two RoomData assets may point to the
    /// same prefab, to use one room in two ways (e.g. an easy early version and a hard late one).
    ///
    /// Create one: right-click in the Project window > Create > Depths > Room.
    /// Use it: drag it into a ZoneData's Rooms list (or its Entrance Room / End Room).
    /// </summary>
    [CreateAssetMenu(fileName = "NewRoom", menuName = "Depths/Room")]
    public class RoomData : ScriptableObject
    {
        [Tooltip("The room prefab (a prefab with a Room component on its root).")]
        public Room prefab;

        [Tooltip("What the room is used for.")]
        public RoomType type = RoomType.Arena;

        [Tooltip("How often the room is picked compared to the others in the zone. 2 = twice as often as 1; 0 = never.")]
        [Min(0f)]
        public float weight = 1f;

        [Tooltip("The most times this room may appear in one dive.")]
        [Min(1)]
        public int maxUsesPerDive = 2;
    }
}
