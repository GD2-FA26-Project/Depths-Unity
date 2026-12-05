using UnityEngine;

namespace Depths.Enemies
{
    /// <summary>
    /// The small bar under a creature that shows its stun meter. While the creature is stunned it shows how much of
    /// the stun is left instead, in the stamp colour, so the player can see how long they have to latch the claw on.
    /// Its Enemy tells it what to show every frame (Show, Hide); the bar never reads the enemy itself.
    ///
    /// Looks like a HUD bar on its paper tag (Hud.uss: .panel, .bar and .bar-fill), using the same art: a small paper
    /// card (Art/UI/paper_card.png, 9-sliced so its inked corners stay sharp), and on it an ink box filled with
    /// pencil hatching (Art/UI/pencil_hatch.png) with an ink line on its moving edge. Every size is the HUD's size in
    /// pixels at 100 pixels per unit (the art's own), so it is the HUD tag shrunk into the world.
    ///
    /// Owns:        how the bar looks (its size, colours and fill), keeping it level and at the same spot under the
    ///              body, even when the body turns (a worm's head) or moves away from the prefab's root.
    /// Never does:  deciding when it shows or what the numbers are (that is Enemy).
    ///
    /// Setup: drag Prefabs/Sprites/Stun Meter onto an enemy prefab, as a child of the root (not under Visuals, or it
    /// shakes on the rope). Move it to just under the body and set its Width to fit the creature (change Width,
    /// not the X scale, so the hatching isn't stretched). Nothing to assign: the Enemy finds it by itself.
    /// Without one the creature simply has no bar.
    /// The prefab's parts (sized by this script, so leave their scales and sizes alone): Card (the paper tag, drawn
    /// Sliced), Outline (the bar's ink box), Paper (its empty part), Fill (the hatching, drawn Tiled so it repeats
    /// instead of stretching) and Fill Edge (the ink line).
    /// </summary>
    public class StunMeterBar : MonoBehaviour
    {
        // One HUD pixel in units (the art is imported at 100 pixels per unit). The sizes below are the HUD's, in pixels.
        private const float Pixel = 0.01f;

        // The inside of the bar is one hatch tile tall, its ink 2 px (Hud.uss .bar: 16 px with a 2 px border).
        private const float InsideHeight = 12f * Pixel;
        private const float InkWidth = 2f * Pixel;

        // The paper card's space around the bar (Hud.uss .panel padding). More on the right and bottom, where the
        // card's shadow is.
        private const float CardLeft = 12f * Pixel;
        private const float CardRight = 16f * Pixel;
        private const float CardTop = 10f * Pixel;
        private const float CardBottom = 14f * Pixel;

        // The card art is drawn at half size, so its 20 px corners take 10 px. The tag is only 40 px tall: at full size
        // its top and bottom corners would meet with no middle piece between them, and the hand-drawn edge doesn't line
        // up there (a step on both sides). Half size leaves a middle piece and matches the card's ink to the bar's.
        private const float CardArtScale = 0.5f;

        [Tooltip("How wide the inside of the bar is, in units. Set it to fit the creature. The paper card grows with it.")]
        [SerializeField] private float width = 1f;

        [Header("Parts of the prefab (already set, sized by the script)")]
        [SerializeField] private SpriteRenderer card;
        [SerializeField] private SpriteRenderer outline;
        [SerializeField] private SpriteRenderer paper;
        [SerializeField] private SpriteRenderer fill;
        [SerializeField] private SpriteRenderer fillEdge;

        [Tooltip("The hatching's colour while hits are adding up. The HUD bars' ink.")]
        [SerializeField] private Color fillingColor = new Color32(58, 42, 34, 255);

        [Tooltip("The hatching's colour while the creature is stunned (the bar then drains as the stun wears off). " +
                 "The stamp colour, which the UI keeps for the moment to act: here, latch the claw on.")]
        [SerializeField] private Color stunnedColor = new Color32(184, 65, 15, 255);

        private Transform target;      // the body it stays under, or null to stay where the prefab put it
        private Vector3 targetOffset;  // from the body to the bar, in world space

        /// <summary>
        /// Keeps the bar at the same spot under a moving body: where it sits now, compared to the body, is the spot.
        /// Called once by Enemy.Awake with its moving body (for a worm: the head).
        ///
        /// Example (in Enemy):  stunMeterBar.Follow(body.transform);
        /// </summary>
        /// <param name="body">The object to stay under.</param>
        public void Follow(Transform body)
        {
            target = body;
            targetOffset = transform.position - body.position;
        }

        /// <summary>
        /// Shows the bar with this much filled. An empty bar that isn't stunned hides itself, so creatures nobody has
        /// shot carry no bar. Called by Enemy every frame.
        ///
        /// Example (in Enemy):  stunMeterBar.Show(stunMeter / data.stunThreshold, false);
        /// </summary>
        /// <param name="amount">0 = empty, 1 = full. Clamped.</param>
        /// <param name="stunned">True = hatched in the Stunned colour (the stun time left), false = the Filling colour.</param>
        public void Show(float amount, bool stunned)
        {
            amount = Mathf.Clamp01(amount);
            if (amount <= 0f && !stunned)
            {
                Hide();
                return;
            }

            if (!gameObject.activeSelf)
            {
                gameObject.SetActive(true);
                StayUnderTarget(); // Right away, so it never shows a frame in the wrong place.
            }

            LayOut(amount);
            fill.color = stunned ? stunnedColor : fillingColor;
        }

        /// <summary>
        /// Hides the bar (switches it off). Called by Enemy while the creature is on the rope or fleeing.
        ///
        /// Example (in Enemy):  stunMeterBar.Hide();
        /// </summary>
        public void Hide()
        {
            if (gameObject.activeSelf)
            {
                gameObject.SetActive(false);
            }
        }

        // After everything has moved this frame, so it never lags a frame behind the body.
        private void LateUpdate()
        {
            StayUnderTarget();
        }

        // In the editor: when Width changes, resize the parts right away, shown two-thirds full so the hatching shows.
        private void OnValidate()
        {
            width = Mathf.Max(width, 0.1f);
            if (card != null && outline != null && paper != null && fill != null && fillEdge != null)
            {
                LayOut(0.66f);
            }
        }

        // Same spot under the body, and always level, whichever way the body faces.
        private void StayUnderTarget()
        {
            if (target != null)
            {
                transform.position = target.position + targetOffset;
            }
            transform.rotation = Quaternion.identity;
        }

        // Sizes every part from Width. The bar is centered on this object, the card around it. The fill starts at the
        // left edge of the paper and grows to the right; its sprite's pivot is on its left edge, so the hatching stays
        // still while the fill grows.
        private void LayOut(float amount)
        {
            float barWidth = width + 2f * InkWidth;
            float barHeight = InsideHeight + 2f * InkWidth;
            Vector2 cardSize = new Vector2(CardLeft + barWidth + CardRight, CardTop + barHeight + CardBottom);
            card.transform.localScale = new Vector3(CardArtScale, CardArtScale, 1f);
            card.size = cardSize / CardArtScale; // Size is before the scale, so the card still covers cardSize.
            card.transform.localPosition = new Vector3((CardRight - CardLeft) / 2f, (CardTop - CardBottom) / 2f, 0f);

            outline.transform.localPosition = Vector3.zero;
            outline.transform.localScale = new Vector3(barWidth, barHeight, 1f);
            paper.transform.localPosition = Vector3.zero;
            paper.transform.localScale = new Vector3(width, InsideHeight, 1f);

            float left = -width / 2f;
            float filledWidth = width * amount;
            fill.enabled = filledWidth > 0f;
            fillEdge.enabled = filledWidth > 0f;

            fill.transform.localPosition = new Vector3(left, 0f, 0f);
            fill.size = new Vector2(filledWidth, InsideHeight);
            fillEdge.transform.localPosition = new Vector3(left + filledWidth - InkWidth / 2f, 0f, 0f);
            fillEdge.transform.localScale = new Vector3(InkWidth, InsideHeight, 1f);
        }
    }
}
