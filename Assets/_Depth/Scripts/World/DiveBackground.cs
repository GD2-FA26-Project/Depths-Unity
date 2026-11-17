using System;
using Unity.Cinemachine;
using UnityEngine;

namespace Depths.World
{
    /// <summary>
    /// One background layer: a repeating grey-on-white texture drawn behind the level (see DiveBackground).
    /// </summary>
    [Serializable]
    public class BackgroundLayer
    {
        [Tooltip("Just a label for the Inspector and the Hierarchy.")]
        public string name = "Layer";

        [Tooltip("Grey shapes on white, repeating both ways (Texture Type Default, Wrap Mode Repeat). " +
                 "Greys darker than Shape Cutoff become solid rock; the rest is see-through.")]
        public Texture2D texture;

        [Tooltip("How much the layer moves with the world. 0 = stuck to the screen (infinitely far), " +
                 "1 = fixed in the world like the walls. Far layers low (0.1), near layers higher (0.6).")]
        [Range(0f, 1f)]
        public float followWorld = 0.3f;

        [Tooltip("How big one copy of the texture is in the world, in units. 32 = one screen wide.")]
        public float tileSize = 32f;

        [Tooltip("How far away the layer looks: how much its rock takes on the water color. " +
                 "0 = as dark as Rock Shade (close), 1 = the same as the water (invisible). Far layers high.")]
        [Range(0f, 1f)]
        public float fog = 0.5f;

        [Tooltip("Greys darker than this become solid rock. Just below white (0.96) catches every shape; " +
                 "lower it to keep only the darkest parts of the art.")]
        [Range(0f, 1f)]
        public float shapeCutoff = 0.96f;

        [Tooltip("How much of the art's shading shows inside the shapes. 0 = flat silhouettes.")]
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
    /// DIVE BACKGROUND: the water and the parallax layers behind the level, darker the deeper the camera is
    /// (see ARCHITECTURE.md, section 9, "What a room looks like").
    ///
    /// Owns:
    ///   - the water: a plain screen-sized quad below the surface, colored from Water Color by depth. It covers the
    ///     scene's old Water sprite (Order in Layer -10), so that sprite can stay for scenes without a DiveBackground.
    ///   - the background layers: one screen-sized quad per layer, made at start as children of the camera. Each
    ///     repeats its texture and scrolls it by how much the layer follows the world (parallax), so a far layer
    ///     barely moves. The layers are drawn back to front in the order of the list, in front of the water.
    ///   - the layer colors: the rock is solid (not see-through) and always a darker shade of the water around it.
    ///     How far away a layer looks is its Fog: far layers are nearly the water color, near layers close to
    ///     Rock Shade. Past its Fade Out Depth a layer's fog goes up to 1, so the deep sea gets emptier with the
    ///     same art.
    ///   - how the lights reach it: the water and the layers are lit by the 2D lights (the sub's lamps) like the
    ///     walls, scaled by Water Light and each layer's Light Amount. The Global Light at intensity 1 leaves the
    ///     colors above exactly as they are; a lamp brightens them where it shines.
    /// Depth = 0 at Surface Y, 1 at Deepest Y. Nothing is drawn above Surface Y (the sky and the base stay as they are).
    /// Never does: anything with rooms or gameplay; it only reads the camera.
    ///
    /// To change...
    ///   - the art or how a layer moves / looks:  Layers (Inspector)
    ///   - how fast it gets dark:                 Water Color, Deepest Y
    ///   - how dark the rock is against the water: Rock Shade, and each layer's Fog
    ///   - how a layer turns grey into shapes:    _Depth/Shaders/BackgroundLayer.shader
    ///   - how much the sub's lamps light it:     Water Light, and each layer's Light Amount
    ///
    /// Setup: add it to the Main Camera (the one with the CinemachineBrain). Adding it fills in the three test
    /// layers from _Depth/Art/Environment and the shader. The textures must be imported as Texture Type Default,
    /// Wrap Mode Repeat. It updates right after Cinemachine moves the camera, so the layers don't jitter during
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

        [Tooltip("The color of the closest rock (Fog 0), as a part of the water color: 0.35 = 35% as bright as " +
                 "the water. Lower = more contrast.")]
        [Range(0f, 1f)]
        [SerializeField] private float rockShade = 0.35f;

        [Tooltip("How much the 2D lights (the sub's lamps) light the water itself: a lamp's beam shows in the water. " +
                 "0 = not at all, 1 = as much as the walls.")]
        [Range(0f, 1f)]
        [SerializeField] private float waterLight = 1f;

        [Header("Drawing")]
        [Tooltip("The Order in Layer of the water; the layers follow (+1 each). It must be above the scene's old " +
                 "Water sprite (-10) and below everything else in the level (decoration from -5, walls 0).")]
        [SerializeField] private int firstSortingOrder = -9;

        // How much bigger than the view each layer quad is, so its edges never show.
        private const float OversizeFactor = 1.05f;

        // How far in front of the camera the layer quads sit (only needs to be between its near and far clip).
        private const float LayerDistance = 50f;

        // How soft the shape edges are, in grey steps either side of the cutoff.
        private const float EdgeSoftness = 0.01f;

        private Camera outputCamera;
        private MeshRenderer waterRenderer;
        private Material waterMaterial;
        private MeshRenderer[] layerRenderers = new MeshRenderer[0];
        private Material[] layerMaterials = new Material[0];

        // ---------------------------------------------------------------- Unity events

        private void Awake()
        {
            outputCamera = GetComponent<Camera>();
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
            rockShade = 0.35f;
#if UNITY_EDITOR
            const string folder = "Assets/_Depth/Art/Environment/";
            layerShader = UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>("Assets/_Depth/Shaders/BackgroundLayer.shader");
            // The far art is very pale (its shapes are 0.95-0.99 grey), so its cutoff sits closer to white.
            layers = new BackgroundLayer[]
            {
                MakeLayer("Far", folder + "01-far-layer-2048.png", 0.1f, 0.8f, 0.985f, 0f, 0.55f, 0.3f),
                MakeLayer("Mid", folder + "02-mid-layer-2048.png", 0.3f, 0.55f, 0.96f, 0.3f, 0.8f, 0.6f),
                MakeLayer("Near-back", folder + "03-near-back-layer-2048.png", 0.6f, 0.35f, 0.96f, 0f, 1.2f, 1f),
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
            if (waterRenderer == null)
            {
                return;   // no shader: Awake made nothing
            }
            Vector2 cameraPosition = transform.position;
            float depth = Mathf.InverseLerp(surfaceY, deepestY, cameraPosition.y);
            Color water = waterColor.Evaluate(depth);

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

                // Color: a darker shade of the water. Fog 0 = Rock Shade, fog 1 = the water itself. Past the
                // layer's Fade Out Depth its fog rises to 1, so it vanishes into the water instead of turning see-through.
                float vanish = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(layer.fadeOutDepth - 0.2f, layer.fadeOutDepth, depth));
                float fog = Mathf.Lerp(layer.fog, 1f, vanish);
                Color color = water * Mathf.Lerp(rockShade, 1f, fog);
                color.a = 1f;
                material.SetColor("_Color", color);
                material.SetFloat("_Cutoff", layer.shapeCutoff);
                material.SetFloat("_Softness", EdgeSoftness);
                material.SetFloat("_Detail", layer.detail);
                material.SetFloat("_SurfaceY", surfaceY);
                material.SetFloat("_LightAmount", layer.lightAmount);
            }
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
        private static BackgroundLayer MakeLayer(string name, string texturePath, float followWorld, float fog,
                                                 float shapeCutoff, float detail, float fadeOutDepth, float lightAmount)
        {
            BackgroundLayer layer = new BackgroundLayer();
            layer.name = name;
            layer.texture = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            layer.followWorld = followWorld;
            layer.fog = fog;
            layer.shapeCutoff = shapeCutoff;
            layer.detail = detail;
            layer.fadeOutDepth = fadeOutDepth;
            layer.lightAmount = lightAmount;
            return layer;
        }
#endif
    }
}
