using UnityEngine;

namespace Depths.World
{
    /// <summary>The picture a particle shows. Each is a small white texture drawn in code, tinted by the particle's color.</summary>
    public enum ParticleShape
    {
        Dot,      // a soft round dot, solid in the middle (marine snow)
        Bubble,   // a thin ring with a small highlight (bubbles)
        Shard,    // a small solid splinter with sharp corners (debris, chips)
    }

    /// <summary>
    /// PARTICLE ART: the pictures and the particle systems every effect in the game uses, so they all look alike
    /// and nothing needs art or prefabs. Used by DiveBackground (marine snow) and the Submarine (bubbles, shards).
    ///
    /// Owns: the particle textures (drawn in code), one lit material per shape (shared by everyone, made once, so
    ///       the sub's lamp lights every particle), and MakeSystem: a particle system ready for scripts to Emit into.
    /// Never does: decide when or where an effect plays; whoever owns the effect does that.
    ///
    /// To change how a shape looks: its Draw method below. Replace a shape with drawn art later by loading a
    /// texture in GetMaterial instead of drawing it.
    /// </summary>
    public static class ParticleArt
    {
        // The textures are this many pixels square.
        private const int TextureSize = 32;

        private static readonly Material[] materials = new Material[3];

        /// <summary>
        /// The shared lit material for a shape: the normal lit sprite material with the shape's texture.
        /// Lit, so particles get brighter in the sub's lamp like every sprite. Never destroy it: it is shared.
        ///
        /// Example:  particleRenderer.sharedMaterial = ParticleArt.GetMaterial(ParticleShape.Bubble);
        /// </summary>
        /// <returns>The material, made the first time it is asked for. null if no sprite shader is found.</returns>
        public static Material GetMaterial(ParticleShape shape)
        {
            int index = (int)shape;
            if (materials[index] != null)
            {
                return materials[index];
            }

            Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default");
            if (shader == null)
            {
                shader = Shader.Find("Sprites/Default");
            }
            if (shader == null)
            {
                return null;
            }

            Material material = new Material(shader);
            material.name = "Particles: " + shape;
            material.mainTexture = DrawTexture(shape);
            materials[index] = material;
            return material;
        }

        /// <summary>
        /// Makes a particle system that only shows what a script Emits into it: no stream of its own. Particles
        /// stay where they were emitted in the world (they don't move with the parent), drift to a stop in the
        /// water, and fade out at the end of their life. Add any other behavior (rising, sinking) to the
        /// returned system.
        ///
        /// Example:
        ///   ParticleSystem bubbles = ParticleArt.MakeSystem("Sub bubbles", transform, ParticleShape.Bubble, 19, 300);
        ///   ParticleSystem.EmitParams bubble = new ParticleSystem.EmitParams();
        ///   bubble.position = tail; bubble.velocity = -facing; bubble.startSize = 0.15f; bubble.startLifetime = 1.5f;
        ///   bubbles.Emit(bubble, 1);
        /// </summary>
        /// <param name="objectName">The name of the new object in the Hierarchy.</param>
        /// <param name="parent">The object it is made under (it is destroyed with it).</param>
        /// <param name="shape">The picture every particle shows.</param>
        /// <param name="sortingOrder">The Order in Layer it draws at.</param>
        /// <param name="maxParticles">How many particles can be alive at once; the oldest give way to new ones.</param>
        /// <param name="waterDrag">How quickly the water slows the particles, per second. 0 = they keep going.</param>
        /// <returns>The playing particle system.</returns>
        public static ParticleSystem MakeSystem(string objectName, Transform parent, ParticleShape shape,
                                                int sortingOrder, int maxParticles, float waterDrag = 2f)
        {
            GameObject holder = new GameObject(objectName);
            holder.transform.SetParent(parent, false);
            ParticleSystem system = holder.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = system.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxParticles;
            main.startSpeed = 0f;

            // Only what scripts Emit.
            ParticleSystem.EmissionModule emission = system.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule emitShape = system.shape;
            emitShape.enabled = false;

            // The water slows everything down.
            ParticleSystem.LimitVelocityOverLifetimeModule water = system.limitVelocityOverLifetime;
            water.enabled = waterDrag > 0f;
            water.drag = waterDrag;
            water.multiplyDragByParticleSize = false;
            water.multiplyDragByParticleVelocity = false;

            // Full until the last third of its life, then fades out.
            Gradient fade = new Gradient();
            fade.SetKeys(
                new GradientColorKey[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new GradientAlphaKey[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.65f), new GradientAlphaKey(0f, 1f) });
            ParticleSystem.ColorOverLifetimeModule fading = system.colorOverLifetime;
            fading.enabled = true;
            fading.color = fade;

            ParticleSystemRenderer particleRenderer = holder.GetComponent<ParticleSystemRenderer>();
            particleRenderer.sharedMaterial = GetMaterial(shape);
            particleRenderer.sortingOrder = sortingOrder;
            particleRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            particleRenderer.receiveShadows = false;

            system.Play();
            return system;
        }

        // ---------------------------------------------------------------- Drawing the textures

        private static Texture2D DrawTexture(ParticleShape shape)
        {
            Texture2D texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false);
            texture.name = "Particle " + shape;
            texture.wrapMode = TextureWrapMode.Clamp;
            Color[] pixels = new Color[TextureSize * TextureSize];
            for (int y = 0; y < TextureSize; y++)
            {
                for (int x = 0; x < TextureSize; x++)
                {
                    // From the middle: -1 .. 1 across the texture.
                    float u = (x + 0.5f) / TextureSize * 2f - 1f;
                    float v = (y + 0.5f) / TextureSize * 2f - 1f;
                    float alpha;
                    if (shape == ParticleShape.Bubble)
                    {
                        alpha = DrawBubble(u, v);
                    }
                    else if (shape == ParticleShape.Shard)
                    {
                        alpha = DrawShard(u, v);
                    }
                    else
                    {
                        alpha = DrawDot(u, v);
                    }
                    pixels[y * TextureSize + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        // Solid in the middle, fading out to the edge.
        private static float DrawDot(float u, float v)
        {
            float fromMiddle = Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v));
            return fromMiddle * fromMiddle;
        }

        // A thin ring, a faint inside, and a small bright spot at the upper left.
        private static float DrawBubble(float u, float v)
        {
            float distance = Mathf.Sqrt(u * u + v * v);
            float ring = Mathf.Clamp01(1f - Mathf.Abs(distance - 0.8f) / 0.14f);
            float inside = distance < 0.8f ? 0.15f : 0f;
            float highlightDistance = Mathf.Sqrt((u + 0.32f) * (u + 0.32f) + (v - 0.32f) * (v - 0.32f));
            float highlight = Mathf.Clamp01(1f - highlightDistance / 0.2f);
            return Mathf.Clamp01(Mathf.Max(ring, inside) + highlight);
        }

        // A splinter: a diamond, longer one way than the other, with a slightly soft edge.
        private static float DrawShard(float u, float v)
        {
            float diamond = Mathf.Abs(u) / 0.95f + Mathf.Abs(v) / 0.55f;
            return Mathf.Clamp01((1f - diamond) * 8f);
        }
    }
}
