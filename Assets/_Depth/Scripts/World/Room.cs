using System.Collections.Generic;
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
    ///   - what's wrong with the room (FindProblems): shown in the Inspector and drawn red in the Scene view.
    /// Never does: choose its neighbours or its enemies (the DiveDirector does).
    ///
    /// To change...
    ///   - the door width (for every room at once):  DoorWidth below. Rebuild the greybox walls of test rooms.
    ///   - the smallest allowed room:                MinSize below.
    ///   - what counts as a broken room:             FindProblems().
    ///
    /// Setup: the root of a room prefab (position (0, 0), no rotation, scale 1). Set Size, add an empty child per
    /// door at the center of its opening, and drag the door children into Doors. The walls are art (SpriteShape,
    /// or greybox walls for testing: the Inspector's "Build greybox walls" button). The bounds are drawn in
    /// cyan in the Scene view, doors in yellow, problems in red.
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

        // How far a door may be from an edge, or from a whole unit, and still count as on it (floating-point slack).
        private const float Tolerance = 0.01f;

        [Tooltip("Width and height of the room in whole units (meters). The standard room is 2 × 2 screens = 64 × 36. " +
                 "The room's bottom-left corner is this object's position.")]
        [SerializeField] private Vector2Int size = new Vector2Int(64, 36);

        [Tooltip("One empty child per door, placed at the CENTER of the opening, exactly on one of the room's edges.")]
        [SerializeField] private Transform[] doors = new Transform[0];

        // ---------------------------------------------------------------- Unity events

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
            return problems;
        }

        // ---------------------------------------------------------------- Helpers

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
    }
}
