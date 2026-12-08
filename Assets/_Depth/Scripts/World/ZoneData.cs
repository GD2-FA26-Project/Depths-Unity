using System.Collections.Generic;
using UnityEngine;

namespace Depths.World
{
    /// <summary>
    /// The definition of one zone (one depth band of the trench): which rooms it's built from, how long a dive
    /// through it is (rooms) and how deep it goes (metres), and the tutorial rooms stacked above its entrance.
    /// Each zone is one asset (e.g. ShallowReef.asset) in _Depth/Data/Zones.
    ///
    /// The DiveDirector reads it to build the level. Planned: the zone's enemies, difficulty curve, pacing rules
    /// and art kit (wall textures, colour ramp, lights) live here too.
    ///
    /// Create one: right-click in the Project window > Create > Depths > Zone.
    /// Use it: drag it into the DiveDirector's Zone field.
    /// </summary>
    [CreateAssetMenu(fileName = "NewZone", menuName = "Depths/Zone")]
    public class ZoneData : ScriptableObject
    {
        [Tooltip("Name shown to the player.")]
        public string displayName = "New Zone";

        [Header("Rooms")]
        [Tooltip("The first room of every dive. It needs a door on its TOP edge: that's where the sub comes in from the sea.")]
        public RoomData entranceRoom;

        [Tooltip("The last room of the main path.")]
        public RoomData endRoom;

        [Tooltip("The rooms the main path is built from, picked at random by their Weight.")]
        public List<RoomData> rooms = new List<RoomData>();

        [Header("Main path")]
        [Tooltip("The fewest rooms between the entrance and the end room. With the depth range, this also decides how " +
                 "much of the path goes sideways: more rooms for the same depth = more sideways moves.")]
        [Min(1)]
        public int minPathRooms = 5;

        [Tooltip("The most rooms between the entrance and the end room.")]
        [Min(1)]
        public int maxPathRooms = 8;

        [Tooltip("The most rooms side by side on the main path (a row going left or right). 1 = the path only goes down.")]
        [Min(1)]
        public int maxRoomsInARow = 3;

        [Header("Depth")]
        [Tooltip("How deep the end room must be, at least: metres from the entrance's top door (where the sub dives in) " +
                 "down to the end room's top door. 0 = any depth.")]
        [Min(0f)]
        public float minEndDepth = 0f;

        [Tooltip("How deep the end room may be, at most (metres, measured like Min End Depth). Keep the range at least " +
                 "one room tall (about 36 m), or most layouts miss it. 1000 = any depth.")]
        [Min(0f)]
        public float maxEndDepth = 1000f;

        [Header("Tutorial")]
        [Tooltip("The tutorial rooms, TOP TO BOTTOM. Every dive they are stacked above the entrance in this order: " +
                 "each one's bottom door on the top door of the room below it, the last one's on the entrance's top " +
                 "door. The first one's top door is where the sub dives in from the sea. Each needs a door on its " +
                 "top edge and one on its bottom edge (more doors get capped). Empty = no tutorial.")]
        public List<RoomData> tutorialRooms = new List<RoomData>();

        [Header("Doors")]
        [Tooltip("Seals a door that wasn't connected to another room. Drawn for a door on a BOTTOM edge: its pivot at the " +
                 "center of the opening, the wall above the pivot (inside the room), Room.DoorWidth wide. " +
                 "It is rotated for the other edges.")]
        public GameObject doorCapPrefab;
    }
}
