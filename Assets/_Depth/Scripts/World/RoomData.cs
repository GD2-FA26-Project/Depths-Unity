using System.Collections.Generic;
using Depths.Enemies;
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
    /// One group of enemies a room can get: one enemy (or none) per spawn spot of the room prefab.
    /// Entry 0 spawns at spawn spot 0, entry 1 at spot 1, and so on. Every dive, one combination is picked
    /// per room, by weight.
    /// </summary>
    [System.Serializable]
    public class EnemyCombination
    {
        [Tooltip("A short description, only for reading the list (e.g. \"two worms\").")]
        public string name = "New combination";

        [Tooltip("How often this combination is picked compared to the room's others. 2 = twice as often as 1; 0 = never.")]
        [Min(0f)]
        public float weight = 1f;

        [Tooltip("One entry per spawn spot of the room prefab, in the same order: entry 0 spawns at spot 0. " +
                 "Drag in an enemy prefab, or leave an entry empty for no enemy at that spot.")]
        public Enemy[] enemies = new Enemy[0];
    }

    /// <summary>
    /// The definition of one room for the generator: which prefab, what it's for, how often to use it, and which
    /// enemies it can get. Each room is one asset (e.g. CaveArena.asset) in _Depth/Data/Rooms.
    ///
    /// Only TUNING lives here. The room's shape (size, doors, spawn spots) lives in its prefab and is read from
    /// there (Room.GetSize, Room.GetDoorOffset, Room.GetSpawnSpotCount), so the two can never disagree. Two
    /// RoomData assets may point to the same prefab, to use one room in two ways (e.g. an easy early version and
    /// a hard late one with different enemy combinations).
    ///
    /// To change...
    ///   - what counts as a broken RoomData:   FindProblems().
    ///
    /// Create one: right-click in the Project window > Create > Depths > Room.
    /// Use it: drag it into a ZoneData's Rooms list (or its Entrance Room / End Room). The Inspector lists the
    /// prefab's spawn spots and shows what's wrong (e.g. a combination with the wrong number of entries).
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

        [Header("Enemies")]
        [Tooltip("The enemy groups this room can get; each dive picks one, by weight. Every combination needs exactly " +
                 "one entry per spawn spot of the prefab. No combinations = no enemies.")]
        public List<EnemyCombination> enemyCombinations = new List<EnemyCombination>();

        /// <summary>
        /// Everything wrong with this RoomData and its prefab, in plain words. The Inspector shows this list; the
        /// DiveDirector won't use a room with problems. An empty list means the room is fine.
        ///
        /// Example:  foreach (string problem in roomData.FindProblems()) Debug.LogWarning(problem);
        /// </summary>
        /// <returns>A list of problem descriptions; empty if there are none.</returns>
        public List<string> FindProblems()
        {
            List<string> problems = new List<string>();
            if (prefab == null)
            {
                problems.Add("There is no prefab.");
                return problems;
            }

            foreach (string problem in prefab.FindProblems())
            {
                problems.Add($"Prefab {prefab.name}: {problem}");
            }

            int spotCount = prefab.GetSpawnSpotCount();
            float totalWeight = 0f;
            for (int i = 0; i < enemyCombinations.Count; i++)
            {
                EnemyCombination combination = enemyCombinations[i];
                int entryCount = combination.enemies != null ? combination.enemies.Length : 0;
                if (entryCount != spotCount)
                {
                    problems.Add($"Enemy combination {i} ({combination.name}) has {entryCount} entries, but the prefab " +
                                 $"has {spotCount} spawn spots: give it exactly one entry per spot.");
                }
                totalWeight += combination.weight;
            }
            if (enemyCombinations.Count > 0 && totalWeight <= 0f)
            {
                problems.Add("Every enemy combination has weight 0, so none can be picked.");
            }
            return problems;
        }

        /// <summary>
        /// Gives every enemy combination exactly one entry per spawn spot of the prefab: adds empty entries at the
        /// end, or cuts entries off the end. Editor tools only: call Undo.RecordObject(roomData, ...) first so
        /// the change can be undone and is saved.
        ///
        /// Example:  roomData.FitCombinationsToSpawnSpots();   // after adding a spawn spot to the prefab
        /// </summary>
        public void FitCombinationsToSpawnSpots()
        {
            if (prefab == null)
            {
                return;
            }
            int spotCount = prefab.GetSpawnSpotCount();
            foreach (EnemyCombination combination in enemyCombinations)
            {
                if (combination.enemies == null)
                {
                    combination.enemies = new Enemy[0];
                }
                System.Array.Resize(ref combination.enemies, spotCount);
            }
        }
    }
}
