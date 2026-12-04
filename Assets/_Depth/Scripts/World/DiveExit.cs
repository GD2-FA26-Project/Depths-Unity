using System.Collections.Generic;
using UnityEngine;

namespace Depths.World
{
    /// <summary>
    /// A DIVE EXIT: the level's entrance. When the sub comes back to it, the dive ends and the player
    /// goes back to the base. Place one at the zone's entrance (where the DiveDirector is). The sub drives
    /// through it during the launch without ending the dive: exits only count once the player has the sub.
    ///
    /// Owns: where the exit is: a box of Size, centered on this object (rotation and scale are ignored).
    ///       The box is drawn in the Scene view in green.
    /// Never does: end the dive or know about the sub. GameFlow asks DiveExit.IsInsideAny(sub position)
    ///       every frame while diving, and decides what that means (it only counts once the sub has left the exit).
    ///
    /// It uses no physics (no collider), so projectiles, the claw and the sub's own collisions never notice it.
    ///
    /// Setup: an empty GameObject with this component; move it into place and set Size. Any number per scene.
    /// </summary>
    public class DiveExit : MonoBehaviour
    {
        [Tooltip("Width and height of the exit zone, in units (meters). The zone is centered on this object.")]
        [SerializeField] private Vector2 size = new Vector2(6f, 3f);

        // Every switched-on exit in the scene. Each one adds itself in OnEnable and removes itself in OnDisable
        // (which also runs when Play mode exits, so the list never keeps exits from an old Play session).
        private static readonly List<DiveExit> enabledExits = new List<DiveExit>();

        // ---------------------------------------------------------------- Unity events

        private void OnEnable()
        {
            enabledExits.Add(this);
        }

        private void OnDisable()
        {
            enabledExits.Remove(this);
        }

        // Draws the zone in the Scene view (never in the game).
        private void OnDrawGizmos()
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireCube(transform.position, size);
        }

        // ---------------------------------------------------------------- Public API

        /// <summary>
        /// Whether a point is inside any dive exit in the scene. GameFlow checks the sub's position with it
        /// every frame while diving.
        ///
        /// Example:  if (DiveExit.IsInsideAny(sub.transform.position)) { /* the sub is at an exit */ }
        /// </summary>
        /// <param name="point">A position in the world.</param>
        /// <returns>true if the point is inside at least one exit; false if not, or if the scene has no exit.</returns>
        public static bool IsInsideAny(Vector2 point)
        {
            foreach (DiveExit exit in enabledExits)
            {
                if (exit.Contains(point))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Whether the scene has at least one dive exit. GameFlow uses it to warn when the exit was forgotten.
        /// Only correct from Start on (exits register themselves in OnEnable).
        ///
        /// Example:  if (!DiveExit.AnyInScene()) Debug.LogWarning("No exit!");
        /// </summary>
        /// <returns>true if at least one switched-on DiveExit is in the scene.</returns>
        public static bool AnyInScene()
        {
            return enabledExits.Count > 0;
        }

        /// <summary>
        /// The center of the first dive exit in the scene. The DevCheats panel moves the sub there to end a dive.
        /// Only correct from Start on, and only when AnyInScene() is true.
        ///
        /// Example:  if (DiveExit.AnyInScene()) { Vector2 exit = DiveExit.GetFirstCenter(); }
        /// </summary>
        /// <returns>The exit's center in the world, or (0, 0) if the scene has no exit.</returns>
        public static Vector2 GetFirstCenter()
        {
            if (enabledExits.Count == 0)
            {
                return Vector2.zero;
            }
            return enabledExits[0].transform.position;
        }

        // ---------------------------------------------------------------- Helpers

        // Whether the point is inside this exit's box.
        private bool Contains(Vector2 point)
        {
            Rect zone = new Rect((Vector2)transform.position - size / 2f, size);
            return zone.Contains(point);
        }
    }
}
