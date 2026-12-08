using Depths.World;
using Unity.Cinemachine;
using UnityEngine;

namespace Depths.UI
{
    /// <summary>
    /// THE SEA BEHIND THE JOURNAL: the real game sea shown behind the story page and the main menu, with bubbles
    /// rising through it. A Sea Camera (a CinemachineCamera made here at start) looks at open water to the left of
    /// everything in the level (the base, the seabed, every dive room: it measures them each time it turns on, as
    /// the rooms are built differently each game), so no wall is ever in view. The DiveBackground on the Main
    /// Camera draws the water, the layers and the marine snow for whatever depth it is at (1 unit = 1 m, the
    /// surface at Y 0).
    ///
    /// Owns: the Sea Camera (where it is, whether it is on) and the bubbles around it.
    /// Never does: decide when it shows or how deep. The screens ask:
    ///   - StoryScreen: Show at the story's start depth, then FollowY as the text scrolls.
    ///   - MainMenu:    a quick GlideTo the deepest depth reached when the story hands over, Show there when the
    ///                  menu opens without the story, and Hide when the menu leaves.
    ///
    /// Show and Hide are cuts (the view jumps), never a camera move: the sea is far from the base. The main menu
    /// hides the jump behind its water cover (a dip through dark water).
    ///
    /// Setup: on the MainMenu prefab (_Depth/Prefabs/UI), next to MainMenu and StoryScreen. Nothing to assign.
    /// </summary>
    public class SeaBackdrop : MonoBehaviour
    {
        // Above every other camera: the base's (5 to 15), the aim camera (20) and the boss camera (100, still on
        // when the ending opens).
        private const int ShownPriority = 200;

        [Header("Camera")]
        [Tooltip("How much open water is left between the edge of the view and the leftmost thing in the level " +
                 "(a wall, the seabed, the base), in units.")]
        [Min(0f)]
        [SerializeField] private float clearance = 20f;

        [Tooltip("The highest the camera goes, in world Y: keeps the top of the view under the surface (Y 0).")]
        [SerializeField] private float shallowestY = -12f;

        [Tooltip("Half the view's height, in units (the DiveCamera uses 9).")]
        [Min(0.1f)]
        [SerializeField] private float cameraSize = 9f;

        [Tooltip("Seconds the camera takes to catch up while following the story's text.")]
        [Min(0.01f)]
        [SerializeField] private float followSmoothing = 1.5f;

        [Tooltip("Seconds for the quick camera move from the story's depth to the main menu's depth.")]
        [Min(0.05f)]
        [SerializeField] private float glideSeconds = 1.6f;

        [Header("Bubbles")]
        [Tooltip("How many bubbles start each second.")]
        [Min(0f)]
        [SerializeField] private float bubblesPerSecond = 5f;

        [Tooltip("The smallest and largest bubble, in units.")]
        [SerializeField] private Vector2 bubbleSize = new Vector2(0.1f, 0.45f);

        [Tooltip("How fast the bubbles start rising, in units per second (the water slows them to about 1).")]
        [SerializeField] private Vector2 bubbleRise = new Vector2(0.5f, 2f);

        [Tooltip("The bubbles' colour; alpha = how visible they are.")]
        [SerializeField] private Color bubbleColor = new Color(0.8f, 0.92f, 1f, 0.55f);

        [Tooltip("How many bubbles fill the view when it first shows, so it doesn't start empty.")]
        [Min(0)]
        [SerializeField] private int startingBubbles = 40;

        // In front of the background layers (from -9) and the walls (0).
        private const int BubbleSortingOrder = 5;

        private CinemachineCamera seaCamera;
        private ParticleSystem bubbles;
        private bool showing;
        private float followVelocity;    // for SmoothDamp
        private bool gliding;
        private float glideFromY;
        private float glideToY;
        private float glideStartTime;    // a Time.unscaledTime value
        private float bubblesOwed;       // the part of a bubble left over between frames

        private void Awake()
        {
            GameObject cameraObject = new GameObject("Sea Camera");
            cameraObject.transform.SetParent(transform, false);
            seaCamera = cameraObject.AddComponent<CinemachineCamera>();
            LensSettings lens = LensSettings.Default;
            lens.OrthographicSize = cameraSize;
            seaCamera.Lens = lens;
            cameraObject.SetActive(false);

            bubbles = Effects.MakeBubbleSystem("Sea Bubbles", transform, BubbleSortingOrder, 300);
        }

        // ---------------------------------------------------------------- What the screens ask

        /// <summary>
        /// Turns the sea on at this depth: the view jumps straight there (a cut). Already showing: same as GlideTo.
        ///
        /// Example:  seaBackdrop.Show(seaBackdrop.GetYForDepth(profile.DeepestDepth));
        /// </summary>
        /// <param name="y">The world Y to look at (see GetYForDepth).</param>
        public void Show(float y)
        {
            if (showing)
            {
                GlideTo(y);
                return;
            }

            showing = true;
            gliding = false;
            followVelocity = 0f;
            seaCamera.transform.position = new Vector3(GetOpenWaterX(), ClampY(y), -10f);
            seaCamera.gameObject.SetActive(true);
            seaCamera.Priority = ShownPriority;
            FillWithBubbles();
            CutToHighestPriority();
        }

        /// <summary>
        /// Moves the camera smoothly towards this depth, catching up over Follow Smoothing. Call it every frame
        /// (the story does, as its text scrolls).
        ///
        /// Example:  seaBackdrop.FollowY(Mathf.Lerp(startY, endY, progress));
        /// </summary>
        public void FollowY(float y)
        {
            if (!showing)
            {
                return;
            }
            gliding = false;
            Vector3 position = seaCamera.transform.position;
            position.y = Mathf.SmoothDamp(position.y, ClampY(y), ref followVelocity, followSmoothing,
                                          Mathf.Infinity, Time.unscaledDeltaTime);
            seaCamera.transform.position = position;
        }

        /// <summary>
        /// A quick camera move to this depth over Glide Seconds (slow at both ends). The main menu asks for it when
        /// the story hands over.
        ///
        /// Example:  seaBackdrop.GlideTo(seaBackdrop.GetYForDepth(profile.DeepestDepth));
        /// </summary>
        public void GlideTo(float y)
        {
            if (!showing)
            {
                return;
            }
            gliding = true;
            glideFromY = seaCamera.transform.position.y;
            glideToY = ClampY(y);
            glideStartTime = Time.unscaledTime;
        }

        /// <summary>
        /// Turns the sea off: the view jumps back to the camera that was showing before (the base's). The bubbles
        /// already rising finish on their own, out of view.
        ///
        /// Example:  seaBackdrop.Hide();
        /// </summary>
        public void Hide()
        {
            if (!showing)
            {
                return;
            }
            showing = false;
            gliding = false;
            seaCamera.gameObject.SetActive(false);
            CutToHighestPriority();
        }

        // The brain forgets its current camera and cuts straight to the one with the highest Priority.
        private static void CutToHighestPriority()
        {
            for (int i = 0; i < CinemachineBrain.ActiveBrainCount; i++)
            {
                CinemachineBrain.GetActiveBrain(i).ResetState();
            }
        }

        /// <summary>Returns true while the sea is on (between Show and Hide).</summary>
        public bool IsShowing()
        {
            return showing;
        }

        /// <summary>
        /// Returns the world Y that shows this depth in metres (1 unit = 1 m below the surface), but never higher
        /// than Shallowest Y.
        ///
        /// Example:  float y = seaBackdrop.GetYForDepth(profile.DeepestDepth);   // 120 m → -120
        /// </summary>
        public float GetYForDepth(float metres)
        {
            return ClampY(-metres);
        }

        // ---------------------------------------------------------------- Every frame

        // Real time for the camera (unscaledTime), so it never depends on whether the world is frozen.
        private void Update()
        {
            if (gliding)
            {
                float progress = Mathf.Clamp01((Time.unscaledTime - glideStartTime) / glideSeconds);
                Vector3 position = seaCamera.transform.position;
                position.y = Mathf.Lerp(glideFromY, glideToY, Mathf.SmoothStep(0f, 1f, progress));
                seaCamera.transform.position = position;
                if (progress >= 1f)
                {
                    gliding = false;
                }
            }

            if (showing)
            {
                EmitBubbles();
            }
        }

        // New bubbles start just below the view and rise through it; a few start anywhere in it, so the view
        // doesn't empty out when the camera moves quickly.
        private void EmitBubbles()
        {
            bubblesOwed += bubblesPerSecond * Time.unscaledDeltaTime;
            while (bubblesOwed >= 1f)
            {
                bubblesOwed -= 1f;
                EmitBubble(Random.value < 0.3f);
            }
        }

        // When the view first shows: bubbles all over it.
        private void FillWithBubbles()
        {
            bubbles.Clear();
            for (int i = 0; i < startingBubbles; i++)
            {
                EmitBubble(true);
            }
        }

        // One bubble, below the view (anywhere = false) or anywhere in it.
        private void EmitBubble(bool anywhere)
        {
            Vector3 center = seaCamera.transform.position;
            float halfHeight = cameraSize;
            float halfWidth = cameraSize * GetAspect();
            float x = center.x + Random.Range(-halfWidth, halfWidth);
            float y = anywhere ? center.y + Random.Range(-halfHeight, halfHeight)
                               : center.y - halfHeight - Random.Range(0.5f, 2f);
            Vector2 velocity = new Vector2(Random.Range(-0.15f, 0.15f), Random.Range(bubbleRise.x, bubbleRise.y));
            float size = Random.Range(bubbleSize.x, bubbleSize.y);
            Color color = bubbleColor;
            color.a *= Random.Range(0.5f, 1f);
            Effects.EmitBubble(bubbles, new Vector2(x, y), velocity, size, Random.Range(10f, 18f), color);
        }

        // A world X where the whole view is open water: left of every drawn thing in the scene (walls, rooms, the
        // seabed, the base), by Clearance. Skips what only belongs to a view (the Main Camera's background layers
        // and snow), particles, and this object's own parts.
        private float GetOpenWaterX()
        {
            Camera main = Camera.main;
            float leftmost = 0f;
            foreach (Renderer drawn in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!drawn.enabled || drawn is ParticleSystemRenderer || drawn.transform.IsChildOf(transform) ||
                    (main != null && drawn.transform.IsChildOf(main.transform)))
                {
                    continue;
                }
                leftmost = Mathf.Min(leftmost, drawn.bounds.min.x);
            }
            return leftmost - clearance - cameraSize * GetAspect();
        }

        // The Main Camera's width / height (16:9 if there is none).
        private static float GetAspect()
        {
            Camera main = Camera.main;
            return main != null ? main.aspect : 16f / 9f;
        }

        private float ClampY(float y)
        {
            return Mathf.Min(y, shallowestY);
        }
    }
}
