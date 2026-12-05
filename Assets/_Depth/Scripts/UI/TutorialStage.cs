using UnityEngine;

namespace Depths.UI
{
    /// <summary>
    /// TUTORIAL STAGE: the root of one tutorial's animation prefab. The prefab is a tiny scene made of the game's
    /// real art (the sub, a crab, the HUD tags...), animated in the Animation window and looping. The pause menu's
    /// Tutorial page films it with its own camera and shows the picture in the page.
    ///
    /// Owns: the frame (what the camera sees: Frame Height world units high, 16:9 wide, centered on this object;
    ///       drawn as a yellow box in the Scene view), the water colour behind the art, and playing or holding the
    ///       animation.
    /// Never does: anything in the game. It is only pictures: no gameplay scripts, colliders or Rigidbodies in a
    ///       stage. Use the sprites (Art/...), not the enemy or sub prefabs, which would start swimming and fighting.
    ///
    /// Time: the game is paused (Time.timeScale = 0) while the page is open, so Awake switches every Animator in the
    /// stage to Unscaled Time and every particle system to unscaled time. They then play in real time.
    ///
    /// How to make one:
    ///   1. Create an empty GameObject, add this component, and put the art under it inside the yellow frame.
    ///   2. Select the root, open Window > Animation > Animation, click Create and animate the children (move the
    ///      sub, swap sprites, fade a glow...). Keep Loop Time ticked on the clip.
    ///   3. Drag it into _Depth/Prefabs/Tutorials (make the folder the first time) to make a prefab, delete it from
    ///      the scene, and drag the prefab into the tutorial's Stage field in _Depth/Data/Tutorials/Tutorials.asset.
    ///
    /// CHANGE CHECKLIST: the frame is 16:9 because the filmed picture and the page's picture box are 16:9. See
    /// "Change the shape of the tutorial picture" in ARCHITECTURE.md.
    /// </summary>
    public class TutorialStage : MonoBehaviour
    {
        /// <summary>
        /// The frame's width divided by its height. The page's picture box (.tutorial-stage in Popup.uss) has the
        /// same shape, so nothing is stretched.
        /// </summary>
        public const float Aspect = 16f / 9f;

        [Tooltip("How many world units high the frame is (its width follows, 16:9). The sub is about 3 units long: " +
                 "9 shows it about as big as in the game.")]
        [Min(1f)]
        [SerializeField] private float frameHeight = 9f;

        [Tooltip("The colour behind the art, where nothing is drawn.")]
        [SerializeField] private Color waterColor = new Color(0.10f, 0.20f, 0.24f, 1f);

        private Animator[] animators;

        // Real time, so the animation plays while the game is paused. Switched-off children are included: an
        // animation may switch on a piece that has its own Animator (e.g. the stun effect in the Stun tutorial).
        private void Awake()
        {
            animators = GetComponentsInChildren<Animator>(true);
            foreach (Animator animator in animators)
            {
                animator.updateMode = AnimatorUpdateMode.UnscaledTime;
            }

            foreach (ParticleSystem particles in GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule main = particles.main;
                main.useUnscaledTime = true;
            }
        }

        /// <summary>
        /// How many world units high the frame is. The camera filming the stage uses it as its size.
        ///
        /// Example:  stageCamera.orthographicSize = stage.GetFrameHeight() / 2f;
        /// </summary>
        /// <returns>World units, at least 1. The width is this times Aspect.</returns>
        public float GetFrameHeight()
        {
            return frameHeight;
        }

        /// <summary>
        /// The colour behind the art. The camera filming the stage clears to it.
        ///
        /// Example:  stageCamera.backgroundColor = stage.GetWaterColor();
        /// </summary>
        /// <returns>The Water Color set on the stage.</returns>
        public Color GetWaterColor()
        {
            return waterColor;
        }

        /// <summary>
        /// Plays the animation (true) or holds it on its first frame (false, for a locked tutorial).
        /// Call it right after the stage is made.
        ///
        /// Example:  stage.SetPlaying(!locked);
        /// </summary>
        /// <param name="playing">true = loop the animation; false = stand still on the first frame.</param>
        public void SetPlaying(bool playing)
        {
            float speed = playing ? 1f : 0f;
            foreach (Animator animator in animators)
            {
                animator.speed = speed;
            }
        }

        // The frame, in the Scene view: what the Tutorial page will show.
        private void OnDrawGizmos()
        {
            Vector3 size = new Vector3(frameHeight * Aspect, frameHeight, 0f);
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireCube(transform.position, size);
        }
    }
}
