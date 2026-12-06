using System;
using Unity.Cinemachine;
using UnityEngine;

namespace Depths.World
{
    /// <summary>
    /// One background layer: a repeating texture of grey shapes on a transparent background, drawn behind the
    /// level (see DiveBackground).
    /// </summary>
    [Serializable]
    public class BackgroundLayer
    {
        [Tooltip("Just a label for the Inspector and the Hierarchy.")]
        public string name = "Layer";

        [Tooltip("Grey shapes on a transparent background, repeating both ways (Texture Type Default, Wrap Mode " +
                 "Repeat, Alpha Is Transparency on). Solid parts become rock; transparent parts show what is behind.")]
        public Texture2D texture;

        [Tooltip("How much the layer moves with the world. 0 = stuck to the screen (infinitely far), " +
                 "1 = fixed in the world like the walls. Far layers low (0.1), near layers higher (0.6).")]
        [Range(0f, 1f)]
        public float followWorld = 0.3f;

        [Tooltip("How big one copy of the texture is in the world, in units. 32 = one screen wide.")]
        public float tileSize = 32f;

        [Tooltip("The layer's own color near the surface, so the player can tell what it is: cool blue-grey for " +
                 "rock, green for kelp. It darkens along with the water the deeper the sub goes.")]
        public Color tint = new Color(0.22f, 0.33f, 0.40f);

        [Tooltip("How far away the layer looks: how much its Tint blends into the water color. " +
                 "0 = the Tint (close), 1 = the same as the water (invisible). Far layers high.")]
        [Range(0f, 1f)]
        public float fog = 0.5f;

        [Tooltip("How much of the art's own shading (its greys) shows inside the shapes, so rock faces and kelp " +
                 "bulbs read as forms. 0 = flat silhouettes, 1 = strong.")]
        [Range(0f, 1f)]
        public float detail = 0.3f;

        [Tooltip("The depth where this layer has vanished into the water (0 = the sea surface, 1 = Deepest Y), so " +
                 "the far layers disappear into the dark first. Above 1 = never vanishes.")]
        public float fadeOutDepth = 1.2f;

        [Tooltip("How much the 2D lights (the sub's lamps) light this layer. 0 = not at all, 1 = as much as the walls. " +
                 "Far layers low, so the lamps seem to reach only what is close.")]
        [Range(0f, 1f)]
        public float lightAmount = 1f;
    }

    /// <summary>
    /// One band of marine snow: specks drifting and sinking around the camera (see DiveBackground).
    /// </summary>
    [Serializable]
    public class SnowBand
    {
        [Tooltip("Just a label for the Inspector and the Hierarchy.")]
        public string name = "Snow";

        [Tooltip("How many specks there are on screen at most (when Amount is 1).")]
        public int count = 200;

        [Tooltip("Speck size in units, from (x) to (y). The screen is 32 units wide.")]
        public Vector2 size = new Vector2(0.05f, 0.14f);

        [Tooltip("How much the specks move with the world. Below 1 = further away than the walls, " +
                 "above 1 = closer to the camera than the walls (they slide past faster).")]
        public float followWorld = 0.7f;

        [Tooltip("How fast the specks sink, in units per second.")]
        public float sinkSpeed = 0.25f;

        [Tooltip("How much the specks sway as they drift. 0 = straight down.")]
        public float sway = 0.15f;

        [Tooltip("The specks' color; alpha = how visible they are. Lit specks get brighter in the sub's lamp.")]
        public Color color = new Color(0.75f, 0.85f, 0.9f, 0.35f);

        [Tooltip("How many of the specks show at the sea surface: 1 = all, 0 = none.")]
        [Range(0f, 1f)]
        public float amountAtSurface = 1f;

        [Tooltip("How many of the specks show at Deepest Y: 1 = all, 0 = none. In between it changes smoothly.")]
        [Range(0f, 1f)]
        public float amountAtDeepest = 0.5f;

        [Tooltip("On = glowing specks (bioluminescence): they keep their color at any depth. " +
                 "Off = they darken along with the water.")]
        public bool glows = false;

        [Tooltip("The Order in Layer. Behind the walls: below 0 (-2). In front of everything in the level: above 21.")]
        public int sortingOrder = -2;
    }

    /// <summary>
    /// DIVE BACKGROUND: the water and the parallax layers behind the level, darker the deeper the camera is
    /// (see ARCHITECTURE.md, section 9, "What a room looks like").
    ///
    /// Owns:
    ///   - the water: a plain screen-sized quad below the surface, colored from Water Color by depth. It covers the
    ///     scene's old Water sprite (Order in Layer -10), so that sprite can stay for scenes without a DiveBackground.
    ///   - the background layers: one screen-sized quad per layer, made at start as children of the camera. Each
    ///     repeats its texture and scrolls it by how much the layer follows the world (parallax), so a far layer
    ///     barely moves. The layers are drawn back to front in the order of the list, in front of the water.
    ///   - the layer colors: each layer is solid (not see-through) in its own Tint (blue-grey rock, green kelp),
    ///     so the player can tell what it is. How far away a layer looks is its Fog: how much the Tint blends into
    ///     the water, so far layers are nearly the water color and near layers keep their Tint. The Tints darken
    ///     along with the water the deeper the camera is. Past its Fade Out Depth a layer's fog goes up to 1, so
    ///     the deep sea gets emptier with the same art.
    ///   - how the lights reach it: the water and the layers are lit by the 2D lights (the sub's lamps) like the
    ///     walls, scaled by Water Light and each layer's Light Amount. The Global Light at intensity 1 leaves the
    ///     colors above exactly as they are; a lamp brightens them where it shines.
    ///   - the marine snow: one particle system per Snow Band, made at start as children of the camera. The specks
    ///     sink and sway, and stay spread over the screen however the camera moves: whatever leaves one edge comes
    ///     back in at the other, moved by how much the band follows the world (parallax, like the layers). They use
    ///     the normal lit sprite material, so the sub's lamp makes them shine. How many show changes with depth.
    /// Depth = 0 at Surface Y, 1 at Deepest Y. Nothing is drawn above Surface Y (the sky and the base stay as they are).
    /// Never does: anything with rooms or gameplay; it only reads the camera.
    ///
    /// To change...
    ///   - the art or how a layer moves / looks:  Layers (Inspector)
    ///   - how fast it gets dark:                 Water Color, Deepest Y
    ///   - what color a layer is, how far it looks: each layer's Tint and Fog
    ///   - how a layer turns the art into rock:   _Depth/Shaders/BackgroundLayer.shader
    ///   - how much the sub's lamps light it:     Water Light, and each layer's Light Amount
    ///   - the drifting specks:                   Snow Bands (Inspector)
    ///
    /// Setup: add it to the Main Camera (the one with the CinemachineBrain). Adding it fills in the three
    /// layers from _Depth/Art/Environment and the shader. The textures must be imported as Texture Type Default,
    /// Wrap Mode Repeat, Alpha Is Transparency on. It updates right after Cinemachine moves the camera, so the layers don't jitter during
    /// camera blends.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class DiveBackground : MonoBehaviour
    {
        [Tooltip("The Depths/BackgroundLayer shader (_Depth/Shaders/BackgroundLayer.shader).")]
        [SerializeField] private Shader layerShader;

        [Tooltip("Back to front: the first layer is drawn furthest back.")]
        [SerializeField] private BackgroundLayer[] layers = new BackgroundLayer[0];

        [Header("Depth")]
        [Tooltip("The sea surface, in world Y. Depth 0 here; nothing is drawn above it.")]
        [SerializeField] private float surfaceY = 0f;

        [Tooltip("The world Y where it's as dark as it gets (depth 1). Deeper stays at depth 1.")]
        [SerializeField] private float deepestY = -300f;

        [Tooltip("The water behind the layers, from the surface (left) to Deepest Y (right).")]
        [SerializeField] private Gradient waterColor = new Gradient();

        [Tooltip("How much the 2D lights (the sub's lamps) light the water itself: a lamp's beam shows in the water. " +
                 "0 = not at all, 1 = as much as the walls.")]
        [Range(0f, 1f)]
        [SerializeField] private float waterLight = 1f;

        [Header("Marine snow")]
        [Tooltip("Bands of drifting specks, each with its own size, speed and depth. Behind the walls, in front of " +
                 "them, and glowing specks for the deep sea.")]
        [SerializeField] private SnowBand[] snowBands = MakeDefaultSnowBands();

        [Header("Drawing")]
        [Tooltip("The Order in Layer of the water; the layers follow (+1 each). It must be above the scene's old " +
                 "Water sprite (-10) and below everything else in the level (decoration from -5, walls 0).")]
        [SerializeField] private int firstSortingOrder = -9;

        // How much bigger than the view each layer quad is, so its edges never show.
        private const float OversizeFactor = 1.05f;

        // How far in front of the camera the layer quads sit (only needs to be between its near and far clip).
        private const float LayerDistance = 50f;

        private Camera outputCamera;
        private MeshRenderer waterRenderer;
        private Material waterMaterial;
        private MeshRenderer[] layerRenderers = new MeshRenderer[0];
        private Material[] layerMaterials = new Material[0];

        // How long one speck lives, in seconds (it fades in and out, then another appears somewhere else).
        private const float SnowLifetimeMin = 6f;
        private const float SnowLifetimeMax = 12f;

        // How much bigger than the view the snow area is, so specks don't pop in at the edges.
        private const float SnowAreaFactor = 1.15f;

        // How far in front of the camera the snow sits (closer than the layers).
        private const float SnowDistance = 20f;

        private ParticleSystem[] snowSystems = new ParticleSystem[0];
        private ParticleSystem.Particle[][] snowParticles = new ParticleSystem.Particle[0][];
        private Vector2 lastCameraPosition;
        private bool hasLastCameraPosition;

        // ---------------------------------------------------------------- Unity events

        private void Awake()
        {
            outputCamera = GetComponent<Camera>();
            MakeSnow();
            if (layerShader == null)
            {
                Debug.LogError("DiveBackground: no Layer Shader assigned, so no background layers are drawn.", this);
                return;
            }

            Mesh quad = MakeQuad();
            waterMaterial = new Material(layerShader);
            waterMaterial.SetFloat("_Solid", 1f);
            waterRenderer = MakeQuadObject("Background: Water", quad, waterMaterial, firstSortingOrder);

            layerRenderers = new MeshRenderer[layers.Length];
            layerMaterials = new Material[layers.Length];
            for (int i = 0; i < layers.Length; i++)
            {
                Material material = new Material(layerShader);
                material.mainTexture = layers[i].texture;
                layerMaterials[i] = material;
                layerRenderers[i] = MakeQuadObject("Background: " + layers[i].name, quad, material, firstSortingOrder + 1 + i);
            }
        }

        // A child of the camera, in front of it, drawing the quad with this material at this Order in Layer.
        private MeshRenderer MakeQuadObject(string objectName, Mesh quad, Material material, int sortingOrder)
        {
            GameObject child = new GameObject(objectName);
            child.transform.SetParent(transform, false);
            child.transform.localPosition = new Vector3(0f, 0f, LayerDistance);
            child.AddComponent<MeshFilter>().sharedMesh = quad;

            MeshRenderer meshRenderer = child.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = material;
            meshRenderer.sortingOrder = sortingOrder;
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            return meshRenderer;
        }

        private void OnEnable()
        {
            CinemachineCore.CameraUpdatedEvent.AddListener(OnCameraUpdated);
        }

        private void OnDisable()
        {
            CinemachineCore.CameraUpdatedEvent.RemoveListener(OnCameraUpdated);
        }

        // Without a CinemachineBrain on this camera nothing calls OnCameraUpdated, so update here instead.
        private void LateUpdate()
        {
            if (GetComponent<CinemachineBrain>() == null)
            {
                UpdateBackground();
            }
        }

        private void OnDestroy()
        {
            if (waterMaterial != null)
            {
                Destroy(waterMaterial);
            }
            foreach (Material material in layerMaterials)
            {
                if (material != null)
                {
                    Destroy(material);
                }
            }
        }

        // Fills in the test layers when the component is added (or Reset from its menu) in the editor.
        private void Reset()
        {
            waterColor = MakeGradient(new Color(0.07f, 0.21f, 0.30f), new Color(0.03f, 0.09f, 0.15f), new Color(0.005f, 0.015f, 0.03f));
            snowBands = MakeDefaultSnowBands();
#if UNITY_EDITOR
            const string folder = "Assets/_Depth/Art/Environment/";
            layerShader = UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>("Assets/_Depth/Shaders/BackgroundLayer.shader");
            layers = new BackgroundLayer[]
            {
                // Far: pale blue haze. Mid: blue-grey rock. Near-back: kelp green.
                MakeLayer("Far", folder + "01-far-layer-2048.png", 0.1f, new Color(0.36f, 0.50f, 0.60f), 0.75f, 0.5f, 0.55f, 0.3f),
                MakeLayer("Mid", folder + "02-mid-layer-2048.png", 0.3f, new Color(0.22f, 0.33f, 0.40f), 0.35f, 0.8f, 0.8f, 0.6f),
                MakeLayer("Near-back", folder + "03-near-back-layer-2048.png", 0.6f, new Color(0.14f, 0.30f, 0.17f), 0.25f, 0.8f, 1.2f, 1f),
            };
#endif
        }

        // ---------------------------------------------------------------- Drawing

        // Called by Cinemachine right after it has moved a camera this frame.
        private void OnCameraUpdated(CinemachineBrain brain)
        {
            if (brain.OutputCamera == outputCamera)
            {
                UpdateBackground();
            }
        }

        // Sizes, scrolls and colors every layer for where the camera is now.
        private void UpdateBackground()
        {
            Vector2 cameraPosition = transform.position;
            float depth = Mathf.InverseLerp(surfaceY, deepestY, cameraPosition.y);
            Color water = waterColor.Evaluate(depth);

            // How much darker the water is here than at the surface: the Tints and the snow darken by the same amount.
            float surfaceBrightness = waterColor.Evaluate(0f).grayscale;
            float depthLight = surfaceBrightness > 0f ? water.grayscale / surfaceBrightness : 1f;

            UpdateSnow(cameraPosition, depth, depthLight);

            if (waterRenderer == null)
            {
                return;   // no shader: Awake made no water or layers
            }

            float height = outputCamera.orthographicSize * 2f * OversizeFactor;
            float width = height * outputCamera.aspect;

            waterRenderer.transform.localScale = new Vector3(width, height, 1f);
            waterMaterial.SetColor("_Color", water);
            waterMaterial.SetFloat("_SurfaceY", surfaceY);
            waterMaterial.SetFloat("_LightAmount", waterLight);

            for (int i = 0; i < layerRenderers.Length; i++)
            {
                BackgroundLayer layer = layers[i];
                layerRenderers[i].transform.localScale = new Vector3(width, height, 1f);

                // Texture scroll: a point on screen shows the texture at (its world position - the camera's
                // position * (1 - followWorld)) / tileSize. So followWorld 1 = fixed in the world, 0 = stuck to the screen.
                float tileSize = Mathf.Max(0.01f, layer.tileSize);
                Vector2 scale = new Vector2(width / tileSize, height / tileSize);
                Vector2 centerUv = cameraPosition * layer.followWorld / tileSize;
                Material material = layerMaterials[i];
                material.mainTextureScale = scale;
                material.mainTextureOffset = centerUv - scale / 2f;   // the quad's UVs start at its bottom-left corner

                // Color: the layer's Tint (darkened like the water) blended into the water by its fog. Fog 0 = the
                // Tint, fog 1 = the water itself. Past the layer's Fade Out Depth its fog rises to 1, so it vanishes
                // into the water instead of turning see-through.
                float vanish = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(layer.fadeOutDepth - 0.2f, layer.fadeOutDepth, depth));
                float fog = Mathf.Lerp(layer.fog, 1f, vanish);
                Color color = Color.Lerp(layer.tint * depthLight, water, fog);
                color.a = 1f;
                material.SetColor("_Color", color);
                material.SetFloat("_Detail", layer.detail);
                material.SetFloat("_SurfaceY", surfaceY);
                material.SetFloat("_LightAmount", layer.lightAmount);
            }
        }

        // ---------------------------------------------------------------- Marine snow

        // One particle system per band, as children of the camera. The particles live in the camera's space;
        // UpdateSnow moves them against the camera's movement (parallax) and wraps them around the screen.
        private void MakeSnow()
        {
            Material snowMaterial = ParticleArt.GetMaterial(ParticleShape.Dot);
            if (snowMaterial == null || snowBands.Length == 0)
            {
                return;
            }

            float viewHeight = outputCamera.orthographicSize * 2f * SnowAreaFactor;
            float viewWidth = viewHeight * outputCamera.aspect;

            snowSystems = new ParticleSystem[snowBands.Length];
            snowParticles = new ParticleSystem.Particle[snowBands.Length][];
            for (int i = 0; i < snowBands.Length; i++)
            {
                SnowBand band = snowBands[i];
                GameObject child = new GameObject("Marine snow: " + band.name);
                child.transform.SetParent(transform, false);
                child.transform.localPosition = new Vector3(0f, 0f, SnowDistance);
                ParticleSystem system = child.AddComponent<ParticleSystem>();
                system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

                int count = Mathf.Max(1, band.count);
                ParticleSystem.MainModule main = system.main;
                main.loop = true;
                main.prewarm = true;   // already full of specks on the first frame
                main.duration = SnowLifetimeMax;
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
                main.startLifetime = new ParticleSystem.MinMaxCurve(SnowLifetimeMin, SnowLifetimeMax);
                main.startSpeed = 0f;
                main.startSize = new ParticleSystem.MinMaxCurve(band.size.x, band.size.y);
                main.maxParticles = count;

                ParticleSystem.EmissionModule emission = system.emission;
                emission.rateOverTime = count / ((SnowLifetimeMin + SnowLifetimeMax) / 2f);

                // New specks appear anywhere on (and just around) the screen.
                ParticleSystem.ShapeModule shape = system.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(viewWidth, viewHeight, 0f);

                // Sinking...
                ParticleSystem.VelocityOverLifetimeModule velocity = system.velocityOverLifetime;
                velocity.enabled = true;
                velocity.space = ParticleSystemSimulationSpace.Local;
                velocity.x = new ParticleSystem.MinMaxCurve(0f);
                velocity.y = new ParticleSystem.MinMaxCurve(-band.sinkSpeed);
                velocity.z = new ParticleSystem.MinMaxCurve(0f);

                // ...and swaying, flat on the screen.
                ParticleSystem.NoiseModule noise = system.noise;
                noise.enabled = band.sway > 0f;
                noise.separateAxes = true;
                noise.strengthX = band.sway;
                noise.strengthY = band.sway * 0.5f;
                noise.strengthZ = 0f;
                noise.frequency = 0.25f;
                noise.scrollSpeed = 0.15f;
                noise.quality = ParticleSystemNoiseQuality.Low;

                ParticleSystemRenderer snowRenderer = child.GetComponent<ParticleSystemRenderer>();
                snowRenderer.sharedMaterial = snowMaterial;
                snowRenderer.sortingOrder = band.sortingOrder;
                snowRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                snowRenderer.receiveShadows = false;

                system.Play();
                snowSystems[i] = system;
                snowParticles[i] = new ParticleSystem.Particle[count];
            }
        }

        // Moves every speck against the camera's movement (by how much its band follows the world), wraps it
        // around the screen, and sets its color: the band's color, darkened with depth (unless it glows), faded in
        // and out over its life, hidden above the surface, and only for as many specks as the depth allows.
        private void UpdateSnow(Vector2 cameraPosition, float depth, float depthLight)
        {
            Vector2 cameraMove = hasLastCameraPosition ? cameraPosition - lastCameraPosition : Vector2.zero;
            lastCameraPosition = cameraPosition;
            hasLastCameraPosition = true;
            if (snowSystems.Length == 0)
            {
                return;
            }

            float halfHeight = outputCamera.orthographicSize * SnowAreaFactor;
            float halfWidth = halfHeight * outputCamera.aspect;

            for (int i = 0; i < snowSystems.Length; i++)
            {
                SnowBand band = snowBands[i];
                ParticleSystem system = snowSystems[i];
                ParticleSystem.Particle[] particles = snowParticles[i];

                // The view can zoom (door views, aiming), so new specks always appear over the current view.
                ParticleSystem.ShapeModule shape = system.shape;
                shape.scale = new Vector3(halfWidth * 2f, halfHeight * 2f, 0f);

                float amount = Mathf.Lerp(band.amountAtSurface, band.amountAtDeepest, depth);
                Color bandColor = band.color;
                if (!band.glows)
                {
                    bandColor.r *= depthLight;
                    bandColor.g *= depthLight;
                    bandColor.b *= depthLight;
                }

                int count = system.GetParticles(particles);
                for (int p = 0; p < count; p++)
                {
                    Vector3 position = particles[p].position;
                    position.x = Wrap(position.x - cameraMove.x * band.followWorld, halfWidth);
                    position.y = Wrap(position.y - cameraMove.y * band.followWorld, halfHeight);
                    particles[p].position = position;

                    // Two fixed random numbers per speck: whether it shows at this Amount, and how bright it is.
                    uint seed = particles[p].randomSeed;
                    float pick = (seed % 1000u) / 1000f;
                    float brightness = 0.5f + 0.5f * ((seed / 1000u) % 1000u) / 1000f;

                    float shown = Mathf.Clamp01((amount - pick) * 10f);
                    float life = 1f - particles[p].remainingLifetime / Mathf.Max(0.01f, particles[p].startLifetime);
                    float fade = Mathf.Clamp01(Mathf.Min(life / 0.2f, (1f - life) / 0.3f));
                    float underwater = cameraPosition.y + position.y <= surfaceY ? 1f : 0f;

                    Color color = bandColor;
                    color.a *= shown * fade * underwater * brightness;
                    particles[p].startColor = color;
                }
                system.SetParticles(particles, count);
            }
        }

        // Keeps a value between -half and +half: what leaves one side comes back in at the other.
        private static float Wrap(float value, float half)
        {
            return Mathf.Repeat(value + half, half * 2f) - half;
        }

        // Three bands: fine specks behind the walls, a few big soft ones in front of everything, and glowing
        // specks that only show deeper down.
        private static SnowBand[] MakeDefaultSnowBands()
        {
            SnowBand back = new SnowBand();
            back.name = "Behind the walls";
            back.count = 220;
            back.size = new Vector2(0.05f, 0.14f);
            back.followWorld = 0.7f;
            back.sinkSpeed = 0.25f;
            back.sway = 0.15f;
            back.color = new Color(0.75f, 0.85f, 0.9f, 0.35f);
            back.amountAtSurface = 1f;
            back.amountAtDeepest = 0.5f;
            back.sortingOrder = -2;

            SnowBand front = new SnowBand();
            front.name = "In front";
            front.count = 25;
            front.size = new Vector2(0.18f, 0.35f);
            front.followWorld = 1.25f;
            front.sinkSpeed = 0.4f;
            front.sway = 0.25f;
            front.color = new Color(0.8f, 0.9f, 0.95f, 0.18f);
            front.amountAtSurface = 1f;
            front.amountAtDeepest = 0.5f;
            front.sortingOrder = 30;

            SnowBand glow = new SnowBand();
            glow.name = "Glowing (deep)";
            glow.count = 40;
            glow.size = new Vector2(0.06f, 0.12f);
            glow.followWorld = 0.85f;
            glow.sinkSpeed = 0.05f;
            glow.sway = 0.3f;
            glow.color = new Color(0.5f, 0.95f, 0.9f, 0.8f);
            glow.amountAtSurface = 0f;
            glow.amountAtDeepest = 1f;
            glow.glows = true;
            glow.sortingOrder = -2;

            return new SnowBand[] { back, front, glow };
        }

        // ---------------------------------------------------------------- Helpers

        // A 1 × 1 quad centered on its origin, UVs 0..1 from the bottom-left corner.
        private static Mesh MakeQuad()
        {
            Mesh mesh = new Mesh();
            mesh.name = "Background quad";
            mesh.vertices = new Vector3[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f),
            };
            mesh.uv = new Vector2[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
            mesh.triangles = new int[] { 0, 2, 1, 2, 3, 1 };
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(1f, 1f, 1f));
            return mesh;
        }

        // A gradient through three colors: surface (0), halfway (0.5), deepest (1).
        private static Gradient MakeGradient(Color surface, Color halfway, Color deepest)
        {
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new GradientColorKey[] { new GradientColorKey(surface, 0f), new GradientColorKey(halfway, 0.5f), new GradientColorKey(deepest, 1f) },
                new GradientAlphaKey[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return gradient;
        }

#if UNITY_EDITOR
        private static BackgroundLayer MakeLayer(string name, string texturePath, float followWorld, Color tint,
                                                 float fog, float detail, float fadeOutDepth, float lightAmount)
        {
            BackgroundLayer layer = new BackgroundLayer();
            layer.name = name;
            layer.texture = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            layer.followWorld = followWorld;
            layer.tint = tint;
            layer.fog = fog;
            layer.detail = detail;
            layer.fadeOutDepth = fadeOutDepth;
            layer.lightAmount = lightAmount;
            return layer;
        }
#endif
    }
}
