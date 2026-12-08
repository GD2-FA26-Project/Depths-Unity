using UnityEngine;

namespace Depths.World
{
    /// <summary>
    /// BASE ATMOSPHERE: the sky and the fog at the base (the surface), so the painted shore sits in air instead of
    /// on a flat camera colour, and the far layers fade back so the menus and the sub stand out.
    ///   - Sky:  a vertical gradient (Sky Top Color at the top, Horizon Color at the sea) behind everything.
    ///   - Fog:  soft, cloudy bands of Fog Layers, each between two painted layers (by Sorting Order), thickest at its
    ///           bottom and fading out upward. Each one sways slowly sideways. The defaults: haze over the far
    ///           mountain (between it and the land strip), a thinner haze over the land strip (in front of it, behind
    ///           the pier), and a low mist on the water line (in front of the water, behind the sub).
    /// Everything is drawn in code (no pictures to import) and shows in the editor too, so it can be tuned in the
    /// Scene view. Nothing it makes is saved in the scene: it is rebuilt every time.
    ///
    /// Owns: the sky and fog objects (children it makes itself, named "Sky" and "Fog: ...").
    /// Never does: move the painted layers or the cameras, or anything below the sea (DiveBackground does the dive).
    ///
    /// To change...
    ///   - the colours, heights or strength:   the Inspector (changes show at once)
    ///   - which painted layers a fog sits between:   its Sorting Order (the far mountain is -15, the land strip -10,
    ///     the pier -6, the sea surface -5; a fog drawn between two of those numbers sits between those layers)
    ///
    /// Setup: add it to the scene's Base object (at 0, 0). Nothing to drag in.
    /// </summary>
    [ExecuteAlways]
    public class BaseAtmosphere : MonoBehaviour
    {
        /// <summary>One band of fog: where it is, which layers it sits between, and how it looks.</summary>
        [System.Serializable]
        public class FogLayer
        {
            [Tooltip("Only for the object's name, e.g. Far haze.")]
            public string name = "Fog";

            [Tooltip("Drawn in front of painted layers with a lower Order in Layer, behind higher ones.")]
            public int sortingOrder = -12;

            [Tooltip("The bottom and top of the band, in world units (the sea is at about 0).")]
            public float bottomY = -0.5f;
            public float topY = 5f;

            [Tooltip("The fog's colour; alpha = how thick it is at its thickest (0 = none, 1 = solid).")]
            public Color color = new Color(0.55f, 0.6f, 0.65f, 0.45f);

            [Tooltip("How much of the band's height, from the bottom, it takes to fade in. 0 = full strength at the " +
                     "very bottom (fine when the bottom is hidden behind the sea).")]
            [Range(0f, 1f)]
            public float bottomFade = 0f;

            [Tooltip("How patchy it is: 0 = an even haze, 1 = thick clouds with clear gaps.")]
            [Range(0f, 1f)]
            public float patchiness = 0.5f;

            [Tooltip("How far it sways sideways, in units, and how many seconds one sway takes. 0 = still.")]
            public float swayDistance = 1.5f;
            public float swaySeconds = 40f;
        }

        [Header("Sky")]
        [Tooltip("The colour at the top of the sky.")]
        [SerializeField] private Color skyTopColor = new Color(0.12f, 0.2f, 0.34f);

        [Tooltip("The colour at the sea (the horizon). Make the far fog about this colour, so the mountains melt into it.")]
        [SerializeField] private Color horizonColor = new Color(0.45f, 0.53f, 0.6f);

        [Tooltip("Where the sky starts (the sea) and ends, in world units. Keep the top above every base camera's view.")]
        [SerializeField] private float skyBottomY = -1f;
        [SerializeField] private float skyTopY = 14f;

        [Tooltip("Where the horizon colour stops and the gradient to the top starts, as a share of the sky's height.")]
        [Range(0f, 1f)]
        [SerializeField] private float horizonBand = 0.15f;

        [Header("Size")]
        [Tooltip("How wide the sky and the fog are, in units, centred on this object. Wider than every base view.")]
        [SerializeField] private float width = 200f;

        [Header("Fog")]
        [SerializeField] private FogLayer[] fogLayers =
        {
            new FogLayer
            {
                name = "Far haze", sortingOrder = -12, bottomY = -0.5f, topY = 6f,
                color = new Color(0.45f, 0.53f, 0.6f, 0.55f), patchiness = 0.35f, swayDistance = 1f, swaySeconds = 60f,
            },
            new FogLayer
            {
                name = "Near haze", sortingOrder = -8, bottomY = -0.5f, topY = 2.6f,
                color = new Color(0.45f, 0.53f, 0.6f, 0.35f), patchiness = 0.5f, swayDistance = 1.5f, swaySeconds = 45f,
            },
            new FogLayer
            {
                name = "Water mist", sortingOrder = -4, bottomY = -0.9f, topY = 1f,
                color = new Color(0.72f, 0.8f, 0.85f, 0.3f), bottomFade = 0.35f, patchiness = 0.7f,
                swayDistance = 2.5f, swaySeconds = 30f,
            },
        };

        // The sky is drawn behind everything (the far mountain is -15, the sea -20 but only below the surface).
        private const int SkySortingOrder = -30;

        // The pictures drawn in code: the sky is one pixel wide (the gradient is only vertical), the fog is a cloudy
        // strip. Bigger fog pictures = finer clouds.
        private const int SkyTextureHeight = 256;
        private const int FogTextureWidth = 512;
        private const int FogTextureHeight = 96;

        // The fog fades out over this share of its width at each end, so its edges never show.
        private const float FogEdgeFade = 0.1f;

        private Transform[] fogObjects = new Transform[0];
        private float[] fogStartX = new float[0];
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

            if (Application.isPlaying)
            {
                Sway();
            }
        }

        // ---------------------------------------------------------------- Building

        // Makes the sky and one object per fog layer, as children of this object.
        private void Build()
        {
            MakeSprite("Sky", MakeSkyTexture(), SkySortingOrder, skyBottomY, skyTopY, Color.white);

            fogObjects = new Transform[fogLayers.Length];
            fogStartX = new float[fogLayers.Length];
            for (int i = 0; i < fogLayers.Length; i++)
            {
                FogLayer fog = fogLayers[i];
                Color tint = fog.color;
                tint.a = 1f;   // the strength is in the picture's alpha (see MakeFogTexture)
                fogObjects[i] = MakeSprite("Fog: " + fog.name, MakeFogTexture(fog, i), fog.sortingOrder,
                    fog.bottomY, fog.topY, tint);
                fogStartX[i] = fogObjects[i].localPosition.x;
            }
        }

        // Removes everything Build made (and anything left from before, e.g. after scripts reload).
        private void RemoveBuilt()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                if (child.name == "Sky" || child.name.StartsWith("Fog: "))
                {
                    SpriteRenderer drawn = child.GetComponent<SpriteRenderer>();
                    if (drawn != null && drawn.sprite != null)
                    {
                        DestroyNow(drawn.sprite.texture);
                        DestroyNow(drawn.sprite);
                    }
                    DestroyNow(child.gameObject);
                }
            }
            fogObjects = new Transform[0];
        }

        // A child object drawing this picture stretched over the full width, from bottomY to topY (world units).
        // It is never saved in the scene and can't be edited by hand (it is rebuilt from the settings).
        private Transform MakeSprite(string objectName, Texture2D texture, int sortingOrder, float bottomY, float topY,
                                     Color tint)
        {
            GameObject made = new GameObject(objectName);
            made.hideFlags = HideFlags.DontSave | HideFlags.NotEditable;
            made.transform.SetParent(transform, false);

            // One unit per picture: the object's scale then sets its size in world units.
            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0f), 1f);
            sprite.hideFlags = HideFlags.DontSave;
            SpriteRenderer drawn = made.AddComponent<SpriteRenderer>();
            drawn.sprite = sprite;
            drawn.sortingOrder = sortingOrder;
            drawn.color = tint;

            float height = Mathf.Max(0.01f, topY - bottomY);
            made.transform.position = new Vector3(transform.position.x, bottomY, transform.position.z);
            made.transform.localScale = new Vector3(width / texture.width, height / texture.height, 1f);
            return made.transform;
        }

        // The sky: Horizon Color at the bottom, staying that colour for the Horizon Band, then a smooth gradient to
        // Sky Top Color.
        private Texture2D MakeSkyTexture()
        {
            Texture2D texture = NewTexture(1, SkyTextureHeight);
            Color[] pixels = new Color[SkyTextureHeight];
            for (int y = 0; y < SkyTextureHeight; y++)
            {
                float up = (float)y / (SkyTextureHeight - 1);   // 0 = the sea, 1 = the top
                float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(horizonBand, 1f, up));
                pixels[y] = Color.Lerp(horizonColor, skyTopColor, t);
            }
            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        // The fog: white (the SpriteRenderer tints it), with its strength in the alpha. Thickest at the bottom
        // (after Bottom Fade), fading out to nothing at the top, faded at both ends, and broken into soft clouds
        // by Patchiness. Each layer gets its own clouds ("seed").
        private Texture2D MakeFogTexture(FogLayer fog, int seed)
        {
            Texture2D texture = NewTexture(FogTextureWidth, FogTextureHeight);
            Color[] pixels = new Color[FogTextureWidth * FogTextureHeight];
            float offset = seed * 37.1f;

            for (int y = 0; y < FogTextureHeight; y++)
            {
                float up = (float)y / (FogTextureHeight - 1);   // 0 = the bottom, 1 = the top
                float strength = 1f - Mathf.SmoothStep(0f, 1f, up);
                if (fog.bottomFade > 0f)
                {
                    strength *= Mathf.SmoothStep(0f, 1f, up / fog.bottomFade);
                }

                for (int x = 0; x < FogTextureWidth; x++)
                {
                    float across = (float)x / (FogTextureWidth - 1);
                    float edges = Mathf.SmoothStep(0f, 1f, Mathf.Min(across, 1f - across) / FogEdgeFade);

                    // Soft clouds: two sizes of Perlin noise, stretched wide like banks of mist.
                    float clouds = 0.65f * Mathf.PerlinNoise(offset + x * 0.012f, offset + y * 0.05f)
                                 + 0.35f * Mathf.PerlinNoise(offset + x * 0.04f, offset + y * 0.12f);
                    float patches = Mathf.Lerp(1f, Mathf.SmoothStep(0.25f, 0.85f, clouds), fog.patchiness);

                    float alpha = fog.color.a * strength * edges * patches;
                    pixels[y * FogTextureWidth + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        // A smooth (bilinear), clamped texture that isn't saved with the scene.
        private static Texture2D NewTexture(int textureWidth, int textureHeight)
        {
            Texture2D texture = new Texture2D(textureWidth, textureHeight, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            texture.hideFlags = HideFlags.DontSave;
            return texture;
        }

        // ---------------------------------------------------------------- Moving

        // Every fog layer sways slowly from side to side, each at its own pace.
        private void Sway()
        {
            for (int i = 0; i < fogObjects.Length && i < fogLayers.Length; i++)
            {
                FogLayer fog = fogLayers[i];
                if (fogObjects[i] == null || fog.swaySeconds <= 0f)
                {
                    continue;
                }
                float swing = Mathf.Sin(Time.time * Mathf.PI * 2f / fog.swaySeconds + i * 1.7f);
                Vector3 position = fogObjects[i].localPosition;
                position.x = fogStartX[i] + swing * fog.swayDistance;
                fogObjects[i].localPosition = position;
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
