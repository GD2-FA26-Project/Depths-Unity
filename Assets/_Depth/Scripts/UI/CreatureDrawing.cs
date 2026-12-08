using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Depths.UI
{
    /// <summary>
    /// [helper] Draws a creature of the CreatureLog in a UI window, from its own animation pictures (no camera).
    /// Each drawn part is an element in the window with the part's picture as its background, placed and sized as a
    /// share of the window (percent), so the same code draws any window of any size.
    ///
    /// Used by the BaseScreen (the creature log page's window, each card's small window, the shots in flight) and
    /// the Hud (the small window on the "new creature log page" tag).
    ///
    /// CHANGE CHECKLIST (window shape): every window drawn in is 16:9 (WindowAspect). Keep these that shape:
    /// .creature-stage and .creature-thumb in Base.uss, .new-page-thumb in Hud.uss.
    /// </summary>
    public static class CreatureDrawing
    {
        /// <summary>
        /// The shape of every window a creature is drawn in: width / height (16:9).
        /// </summary>
        public const float WindowAspect = 16f / 9f;

        /// <summary>
        /// Draws one animation's parts in a window, each showing its first picture. Drawn in the parts' order, so
        /// the last one is on top.
        ///
        /// Example:  List&lt;VisualElement&gt; parts = CreatureDrawing.DrawParts(thumb, creature, creature.animations[0]);
        /// </summary>
        /// <param name="window">The window to draw in. Its own style should clip what's outside (overflow: hidden).</param>
        /// <param name="creature">The creature (its Picture Size says how big).</param>
        /// <param name="animation">Which of its animations.</param>
        /// <returns>The elements made, one per part, in the parts' order (to swap their pictures while it plays).</returns>
        public static List<VisualElement> DrawParts(VisualElement window, Creature creature, CreatureAnimation animation)
        {
            List<VisualElement> made = new List<VisualElement>();
            foreach (CreaturePart part in animation.parts)
            {
                VisualElement element = MakePicture(window);
                if (part.frames.Length > 0)
                {
                    PlacePicture(element, part.frames[0], part.offset, creature.pictureSize);
                }
                made.Add(element);
            }
            return made;
        }

        /// <summary>
        /// Adds an empty picture element to the window, ready for PlacePicture: free of the window's layout, its
        /// picture stretched to fill it, ignoring the mouse.
        ///
        /// Example:  VisualElement shot = CreatureDrawing.MakePicture(stage);  CreatureDrawing.PlacePicture(shot, ...);
        /// </summary>
        /// <param name="window">The window it goes in (added last, so on top of what's there).</param>
        /// <returns>The new element.</returns>
        public static VisualElement MakePicture(VisualElement window)
        {
            VisualElement element = new VisualElement();
            element.pickingMode = PickingMode.Ignore;
            element.style.position = Position.Absolute;
            element.style.backgroundSize = new BackgroundSize(Length.Percent(100f), Length.Percent(100f));

            // Its top left corner at the window's centre; PlacePicture moves it back from there.
            element.style.left = Length.Percent(50f);
            element.style.top = Length.Percent(50f);

            window.Add(element);
            return element;
        }

        /// <summary>
        /// Shows a picture on an element made by MakePicture, sized and placed the way it sits in its image file: the
        /// whole image is Picture Size window heights high, centred in the window and moved by Offset (in image
        /// heights). Most pictures are the whole image (600 x 600). A picture cut out of its image (the lionfish's
        /// frames are 552 x 391 pieces of theirs) keeps its own shape and its place in the image, instead of being
        /// stretched into a square. Call it again for every new frame, since each frame may be cut differently.
        ///
        /// Example:  CreatureDrawing.PlacePicture(element, part.frames[frame], part.offset, creature.pictureSize);
        /// </summary>
        /// <param name="element">An element made by MakePicture.</param>
        /// <param name="picture">The picture. Null = shows nothing.</param>
        /// <param name="offset">Where the image's centre goes, in image heights from the window's centre (x right, y up).</param>
        /// <param name="pictureSize">How many window heights high the whole image is (the creature's Picture Size).</param>
        public static void PlacePicture(VisualElement element, Sprite picture, Vector2 offset, float pictureSize)
        {
            if (picture == null)
            {
                element.style.backgroundImage = StyleKeyword.Null;
                return;
            }

            // The picture's size and where its centre is, in image heights (x right, y up from the image's centre).
            // (Sprite.rect is in the image's pixels, counted from its bottom left corner.)
            Rect rect = picture.rect;
            float imageWidth = picture.texture.width;
            float imageHeight = picture.texture.height;
            float width = rect.width / imageHeight;
            float height = rect.height / imageHeight;
            float centreX = (rect.center.x - imageWidth / 2f) / imageHeight + offset.x;
            float centreY = (rect.center.y - imageHeight / 2f) / imageHeight + offset.y;

            // Height as a share of the window's height; width as a share of its width (hence the aspect).
            element.style.height = Length.Percent(pictureSize * height * 100f);
            element.style.width = Length.Percent(pictureSize * width * 100f / WindowAspect);

            // Translate percents are of the element's own size: back by half its size (its centre on the window's
            // centre), then over to where its centre belongs.
            element.style.translate = new Translate(Length.Percent(-50f + centreX / width * 100f),
                                                    Length.Percent(-50f - centreY / height * 100f));

            element.style.backgroundImage = new StyleBackground(picture);
        }
    }
}
