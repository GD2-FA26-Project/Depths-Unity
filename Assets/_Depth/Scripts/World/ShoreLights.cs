using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.Serialization;

namespace Depths.World
{
    /// <summary>
    /// SHORE LIGHTS: the lights of the shore picture.
    ///   - Bulbs: the coloured bulbs painted on the light towers' tips. Each gets a coloured 2D point light (it
    ///     lights up the tower, the fog and the sky around it) and a small soft glow drawn OVER the bulb, so it reads
    ///     as a light even from far away. Each twinkles gently at its own pace (brighter and dimmer, never off).
    ///   - House lights: warm light from the house's door and windows. The picture shows the house from the side, so
    ///     the door and windows face left and right, out of sight: each house light sits just past one edge of the
    ///     house, with a warm 2D light that spills onto the ground and a tall glow drawn BEHIND the picture, so it
    ///     peeks out around the house's edge. Steady (lamps indoors don't twinkle).
    /// Everything is made in code and shows in the editor too; nothing it makes is saved in the scene.
    ///
    /// Owns: the light and glow objects (children it makes itself, named "Shore Light: ...").
    /// Never does: change the picture. The lights' places are typed in (Bulbs, House Lights), so if the artist moves
    /// a bulb or the house in the picture, its Pixel must change too.
    ///
    /// To change...
    ///   - where a light is:           its Pixel, in the picture's own pixels, counted from the TOP-LEFT corner (the
    ///                                 way image editors show it), so it can be read straight off the PNG
    ///   - its colour:                 its Color
    ///   - the bulbs' look:            Bulb Intensity, Bulb Radius, Bulb Glow Size, Bulb Glow Strength, Twinkle
    ///   - the house lights' look:     House Intensity, House Radius, House Glow Size, House Glow Strength
    ///
    /// Setup: add it to the object that draws the shore picture (surface_spawn, under Base). Both lists start
    /// filled for surface_spawn.png (12 bulbs, 2 house lights). Nothing to drag in.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(SpriteRenderer))]
    public class ShoreLights : MonoBehaviour
    {
        /// <summary>One light: where it is in the picture and its colour.</summary>
        [System.Serializable]
        public class Bulb
        {
            [Tooltip("Where the light is in the picture, in its pixels, from the TOP-LEFT corner.")]
            public Vector2 pixel;

            [Tooltip("The light's colour (alpha is ignored).")]
            public Color color = Color.white;

            public Bulb(float x, float y, Color color)
            {
                pixel = new Vector2(x, y);
                this.color = color;
            }
        }

        [Header("Bulbs (in surface_spawn.png's pixels, from the top-left)")]
        [SerializeField] private Bulb[] bulbs =
        {
            // The tall tower on the left.
            new Bulb(208, 272, new Color(0.7f, 1f, 0.25f)),
            new Bulb(216, 232, new Color(1f, 0.84f, 0.25f)),
            new Bulb(326, 221, new Color(1f, 0.87f, 0.27f)),
            new Bulb(336, 172, new Color(0.64f, 1f, 0.25f)),
            new Bulb(343, 156, new Color(0.25f, 0.8f, 1f)),
            new Bulb(460, 262, new Color(1f, 0.28f, 0.25f)),
            // The small Y-shaped tower by the greenhouse.
            new Bulb(510, 682, new Color(1f, 0.45f, 0.75f)),
            new Bulb(567, 672, new Color(1f, 0.7f, 0.3f)),
            // The middle tower.
            new Bulb(646, 590, new Color(0.53f, 1f, 0.33f)),
            new Bulb(674, 622, new Color(0.4f, 0.9f, 1f)),
            // The small tower on the right, by the pier.
            new Bulb(1272, 789, new Color(1f, 0.9f, 0.22f)),
            new Bulb(1310, 806, new Color(1f, 0.53f, 0.42f)),
        };

        [Tooltip("How bright each bulb's light is.")]
        [FormerlySerializedAs("lightIntensity")]
        [SerializeField] private float bulbIntensity = 1.2f;

        [Tooltip("How far each bulb's light reaches, in units.")]
        [FormerlySerializedAs("lightRadius")]
        [SerializeField] private float bulbRadius = 0.7f;

        [Tooltip("How wide the glow drawn over each bulb is, in units.")]
        [FormerlySerializedAs("glowSize")]
        [SerializeField] private float bulbGlowSize = 0.45f;

        [Tooltip("How strong a bulb's glow is at its centre (0 = no glow, 1 = solid).")]
        [Range(0f, 1f)]
        [FormerlySerializedAs("glowStrength")]
        [SerializeField] private float bulbGlowStrength = 0.8f;

        [Tooltip("How much each bulb dims and brightens: 0 = steady, 0.5 = between half and full brightness.")]
        [Range(0f, 1f)]
        [SerializeField] private float twinkle = 0.3f;

        [Tooltip("The slowest and fastest a bulb twinkles, in twinkles per second. Each bulb picks its own.")]
        [SerializeField] private Vector2 twinkleSpeed = new Vector2(0.4f, 1.1f);

        [Header("House lights (in surface_spawn.png's pixels, from the top-left)")]
        [Tooltip("Just past the house's left and right edges, where its door and windows would be.")]
        [SerializeField] private Bulb[] houseLights =
        {
            new Bulb(930, 860, new Color(1f, 0.72f, 0.35f)),    // left edge of the house
            new Bulb(1232, 855, new Color(1f, 0.72f, 0.35f)),   // right edge of the house
        };

        [Tooltip("How bright each house light is.")]
        [SerializeField] private float houseIntensity = 1.4f;

        [Tooltip("How far each house light reaches, in units.")]
        [SerializeField] private float houseRadius = 2.2f;

        [Tooltip("How wide and tall the glow behind each edge of the house is, in units (tall, like light from a " +
                 "door).")]
        [SerializeField] private Vector2 houseGlowSize = new Vector2(0.8f, 1.4f);

        [Tooltip("How strong a house light's glow is at its centre (0 = no glow, 1 = solid).")]
        [Range(0f, 1f)]
        [SerializeField] private float houseGlowStrength = 0.55f;

        // The glow picture is drawn in code: this many pixels square.
        private const int GlowTextureSize = 64;

        // The children this makes are named this, plus what they are.
        private const string LightObjectName = "Shore Light: ";

        // Everything built, one entry per light (bulbs first, then house lights).
        private Light2D[] lights = new Light2D[0];
        private SpriteRenderer[] glows = new SpriteRenderer[0];
        private Color[] colors = new Color[0];
        private float[] intensities = new float[0];      // full brightness of the light
        private float[] glowStrengths = new float[0];    // full strength of the glow
        private float[] twinkles = new float[0];         // how much it twinkles: 0 = steady
        private float[] phases = new float[0];           // each light's own place in its twinkle
        private float[] speeds = new float[0];           // each light's own twinkle speed
        private bool needsRebuild = true;

        // ---------------------------------------------------------------- Unity events

        private void OnEnable()
        {
            needsRebuild = true;
        }

        private void OnDisable()
        {
            RemoveBuilt();
        }

        // Any change in the Inspector rebuilds it on the next Update (making objects inside OnValidate isn't allowed).
        private void OnValidate()
        {
            needsRebuild = true;
        }

        private void Update()
        {
            if (needsRebuild)
            {
                needsRebuild = false;
                RemoveBuilt();
                Build();
            }
            Twinkle();
        }

        // ---------------------------------------------------------------- Building

        // One child per light, placed on its pixel, with its 2D light and its glow.
        private void Build()
        {
            SpriteRenderer picture = GetComponent<SpriteRenderer>();
            if (picture.sprite == null)
            {
                return;
            }
            Sprite glowSprite = MakeGlowSprite();

            int count = bulbs.Length + houseLights.Length;
            lights = new Light2D[count];
            glows = new SpriteRenderer[count];
            colors = new Color[count];
            intensities = new float[count];
            glowStrengths = new float[count];
            twinkles = new float[count];
            phases = new float[count];
            speeds = new float[count];

            for (int i = 0; i < count; i++)
            {
                bool isBulb = i < bulbs.Length;
                Bulb bulb = isBulb ? bulbs[i] : houseLights[i - bulbs.Length];
                string objectName = isBulb ? "Bulb " + (i + 1) : "House " + (i - bulbs.Length + 1);

                GameObject lightObject = new GameObject(LightObjectName + objectName);
                lightObject.hideFlags = HideFlags.DontSave | HideFlags.NotEditable;
                lightObject.transform.SetParent(transform, false);
                lightObject.transform.localPosition = PixelToLocal(picture.sprite, bulb.pixel);

                Color color = bulb.color;
                color.a = 1f;
                colors[i] = color;

                Light2D light2D = lightObject.AddComponent<Light2D>();
                light2D.lightType = Light2D.LightType.Point;
                light2D.color = color;
                light2D.pointLightInnerRadius = 0f;
                light2D.pointLightOuterRadius = isBulb ? bulbRadius : houseRadius;
                light2D.falloffIntensity = 0.6f;
                lights[i] = light2D;

                // The glow, the same size whatever the picture's scale. A bulb's is just in front of the picture
                // (over the painted bulb); a house light's just behind it (peeking out around the house).
                SpriteRenderer glow = lightObject.AddComponent<SpriteRenderer>();
                glow.sprite = glowSprite;
                glow.sortingLayerID = picture.sortingLayerID;
                glow.sortingOrder = isBulb ? picture.sortingOrder + 1 : picture.sortingOrder - 1;
                Vector2 glowSize = isBulb ? new Vector2(bulbGlowSize, bulbGlowSize) : houseGlowSize;
                Vector3 parentScale = transform.lossyScale;
                lightObject.transform.localScale = new Vector3(glowSize.x / Mathf.Max(0.0001f, parentScale.x),
                    glowSize.y / Mathf.Max(0.0001f, parentScale.y), 1f);
                glows[i] = glow;

                intensities[i] = isBulb ? bulbIntensity : houseIntensity;
                glowStrengths[i] = isBulb ? bulbGlowStrength : houseGlowStrength;
                twinkles[i] = isBulb ? twinkle : 0f;

                // A steady random per light (not Random), so the twinkle looks the same every time it is rebuilt.
                phases[i] = i * 2.39f;
                speeds[i] = Mathf.Lerp(twinkleSpeed.x, twinkleSpeed.y, Mathf.Repeat(i * 0.618f, 1f));
            }
            Twinkle();
        }

        // Removes everything Build made (and anything left from before, e.g. after scripts reload).
        private void RemoveBuilt()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                if (!child.name.StartsWith(LightObjectName))
                {
                    continue;
                }
                SpriteRenderer glow = child.GetComponent<SpriteRenderer>();
                if (glow != null && glow.sprite != null)
                {
                    DestroyNow(glow.sprite.texture);   // shared by every light: destroying it twice is harmless
                    DestroyNow(glow.sprite);
                }
                DestroyNow(child.gameObject);
            }
            lights = new Light2D[0];
            glows = new SpriteRenderer[0];
        }

        // Where a pixel of the picture (from its top-left corner) is, in this object's own space.
        private static Vector3 PixelToLocal(Sprite sprite, Vector2 pixel)
        {
            Rect rect = sprite.rect;
            float fromLeft = pixel.x - sprite.pivot.x;
            float fromBottom = (rect.height - pixel.y) - sprite.pivot.y;
            return new Vector3(fromLeft, fromBottom, 0f) / sprite.pixelsPerUnit;
        }

        // The glow picture: white (the light's colour tints it), a bright centre fading smoothly to nothing at the
        // edge. One unit wide, so the object's scale is its size.
        private static Sprite MakeGlowSprite()
        {
            Texture2D texture = new Texture2D(GlowTextureSize, GlowTextureSize, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            texture.hideFlags = HideFlags.DontSave;

            Color[] pixels = new Color[GlowTextureSize * GlowTextureSize];
            float half = (GlowTextureSize - 1) * 0.5f;
            for (int y = 0; y < GlowTextureSize; y++)
            {
                for (int x = 0; x < GlowTextureSize; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x, y), new Vector2(half, half)) / half;   // 0 = centre
                    float fade = Mathf.Clamp01(1f - distance);
                    float alpha = fade * fade * fade;   // a tight bright centre and a long soft halo
                    pixels[y * GlowTextureSize + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            texture.SetPixels(pixels);
            texture.Apply();

            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, GlowTextureSize, GlowTextureSize),
                new Vector2(0.5f, 0.5f), GlowTextureSize);
            sprite.hideFlags = HideFlags.DontSave;
            return sprite;
        }

        // ---------------------------------------------------------------- Twinkling

        // Every light and glow go gently brighter and dimmer, each at its own speed (steady when its twinkle is 0).
        private void Twinkle()
        {
            float time = Application.isPlaying ? Time.time : 0f;
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] == null || glows[i] == null)
                {
                    continue;
                }
                float wave = 0.5f + 0.5f * Mathf.Sin(time * speeds[i] * Mathf.PI * 2f + phases[i]);   // 0 to 1
                float brightness = 1f - twinkles[i] * wave;

                lights[i].intensity = intensities[i] * brightness;
                Color glowColor = colors[i];
                glowColor.a = glowStrengths[i] * brightness;
                glows[i].color = glowColor;
            }
        }

        // Destroy works in Play mode, DestroyImmediate in the editor (where this also runs).
        private static void DestroyNow(Object thing)
        {
            if (thing == null)
            {
                return;
            }
            if (Application.isPlaying)
            {
                Destroy(thing);
            }
            else
            {
                DestroyImmediate(thing);
            }
        }
    }
}
