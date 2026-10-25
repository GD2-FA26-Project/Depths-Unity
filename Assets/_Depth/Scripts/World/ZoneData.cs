using System.Collections.Generic;
using UnityEngine;

namespace Depths.World
{
    /// <summary>
    /// The definition of one zone (one depth band of the trench): which rooms it's built from and how long a
    /// dive through it is. Each zone is one asset (e.g. ShallowReef.asset) in _Depth/Data/Zones.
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
        [Tooltip("The fewest rooms between the entrance and the end room.")]
        [Min(1)]
        public int minPathRooms = 5;

        [Tooltip("The most rooms between the entrance and the end room.")]
        [Min(1)]
        public int maxPathRooms = 8;

        [Header("Doors")]
        [Tooltip("Seals a door that wasn't connected to another room. Drawn for a door on a BOTTOM edge: its pivot at the " +
                 "center of the opening, the wall above the pivot (inside the room), Room.DoorWidth wide. " +
                 "It is rotated for the other edges.")]
        public GameObject doorCapPrefab;
    }
}
