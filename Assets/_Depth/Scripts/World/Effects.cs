using UnityEngine;

namespace Depths.World
{
    /// <summary>The picture a particle shows. Each is a small white texture drawn in code, tinted by the particle's color.</summary>
    public enum ParticleShape
    {
        Dot,      // a soft round dot, solid in the middle (marine snow, dust, sparks)
        Bubble,   // a thin ring with a small highlight (bubbles)
        Shard,    // a small solid splinter with sharp corners (debris, chips)
    }

    /// <summary>The one-off effects anything can play at a point (see Effects.Play).</summary>
    public enum EffectType
    {
        WallHit,     // a shot hits rock: a puff of rock dust, a few chips thrown back out, a couple of bubbles
        EnemyHit,    // a shot hits a creature: bright sparks and a puff of bubbles
        Stunned,     // a creature's stun meter fills: a ring of sparks and bubbles bursting out around it
        Splash,      // something crosses the sea surface (the sub at launch): droplets thrown up, foam, bubbles below
        Bubbles,     // a puff of bubbles, thrown back against the direction (a crawler kicking off the rock)
    }

    /// <summary>
    /// EFFECTS: every particle in the game: the pictures, the particle systems, and the one-off effects
    /// (a shot hitting a wall or a creature, a creature getting stunned, a torpedo's wake, the launch splash) and
    /// the steady ones in the world (bubbles seeping from the rock, spores drifting off coral, ash off an extracted
    /// creature). Nothing needs art or
    /// prefabs: the pictures are drawn in code, and the effects build themselves the first time they play.
    ///
    /// Owns:
    ///   - the particle pictures (dot, bubble, shard) and one shared lit material per picture, so the sub's lamp
    ///     lights every particle like any sprite.
    ///   - MakeSystem / MakeBubbleSystem / MakeShardSystem: particle systems that only show what is Emitted into
    ///     them. Particles stay where they were made in the world, slow down in the water and fade out; bubbles also
    ///     rise and wobble, shards spin and sink. Used here and by the Submarine (its own bubbles and shards) and
    ///     DiveBackground (the marine snow, with the Dot material).
    ///   - Play and Trail: the one-off effects. Seep, Spores and Ash: the steady ones, called every frame by whoever
    ///     owns them (Room, Coral, Enemy). Their particle systems live on one "Effects" object in the scene, made the first
    ///     time an effect plays (and again after a scene reload).
    ///   - Bubbles never show above the sea surface (SurfaceY): they are cut short before they reach it.
    /// Never does: decide when an effect plays. Whoever knows something happened asks for it in one line.
    ///
    /// To change...
    ///   - how a picture looks:              its Draw method (replace with drawn art by loading a texture in GetMaterial)
    ///   - what an effect looks like:        its section in Play, or Seep / Spores / Ash (counts, speeds, sizes, colors)
    ///   - how bubbles or shards move:       MakeBubbleSystem, MakeShardSystem and the constants below
    /// </summary>
    public static class Effects
    {
        // The textures are this many pixels square.
        private const int TextureSize = 32;

        // The one-off effects draw in front of the walls (0), the creatures and the sub (up to 21), behind the front
        // marine snow (30).
        private const int EffectSortingOrder = 25;

        // How hard bubbles are pushed up, and shards down, in units per second each second. The water's drag holds
        // them at a steady speed: bubbles rise at about 1 unit per second, shards sink slower.
        private const float BubbleRise = 2f;
        private const float ShardSink = 2f;
        private const float ShardDrag = 3f;

        /// <summary>The sea surface, in world Y (the same as DiveBackground's Surface Y; 1 unit = 1 meter).</summary>
        public const float SurfaceY = 0f;

        // Splash droplets fall back at this many units per second each second (air, not water).
        private const float DropletGravity = 18f;

        // Bubbles rise at about this speed once the water has slowed them (BubbleRise against the drag).
        private const float BubbleRiseSpeed = 1f;

        private static readonly Color DustColor = new Color(0.45f, 0.55f, 0.62f, 0.35f);
        private static readonly Color ChipColor = new Color(0.22f, 0.27f, 0.32f);
        private static readonly Color BubbleColor = new Color(0.8f, 0.92f, 1f, 0.7f);
        private static readonly Color HitSparkColor = new Color(1f, 0.95f, 0.65f);
        private static readonly Color StunSparkColor = new Color(0.85f, 1f, 0.45f);
        private static readonly Color DropletColor = new Color(0.85f, 0.95f, 1f, 0.9f);
        private static readonly Color FoamColor = new Color(0.9f, 0.97f, 1f, 0.45f);
        private static readonly Color AshColor = new Color(0.16f, 0.14f, 0.13f, 0.8f);
        private static readonly Color EmberColor = new Color(1f, 0.5f, 0.2f, 0.85f);

        // The share of ash specks that still glow, like embers.
        private const float EmberShare = 0.15f;

        private static readonly Material[] materials = new Material[3];

        // The one-off effects' systems, on the "Effects" object (null until the first effect, and after a scene reload).
        private static GameObject effectsObject;
        private static ParticleSystem bubbles;
        private static ParticleSystem chips;
        private static ParticleSystem dust;
        private static ParticleSystem sparks;
        private static ParticleSystem droplets;
        private static ParticleSystem spores;
        private static ParticleSystem ash;

        // ---------------------------------------------------------------- One-off effects

        /// <summary>
        /// Plays a one-off effect at a point. Fire and forget: it fades away by itself.
        ///
        /// Example (in Projectile):  Effects.Play(EffectType.WallHit, transform.position, flyDirection, 1f);
        /// </summary>
        /// <param name="type">Which effect.</param>
        /// <param name="position">Where, in world units.</param>
        /// <param name="direction">The way the thing that caused it was moving (e.g. the shot), so debris flies back
        /// out against it. (0, 0) = no direction: all around.</param>
        /// <param name="size">1 = normal; 2 = twice as many particles, thrown further (a torpedo).</param>
        public static void Play(EffectType type, Vector2 position, Vector2 direction, float size = 1f)
        {
            if (!MakeEffectSystems())
            {
                return;
            }
            bool allAround = direction.sqrMagnitude < 0.0001f;
            Vector2 back = allAround ? Vector2.zero : -direction.normalized;   // the way debris flies back out

            if (type == EffectType.WallHit)
            {
                // Rock dust: big, faint, slow.
                for (int i = 0; i < Count(6, size); i++)
                {
                    Vector2 velocity = Outward(back, allAround) * Random.Range(0.3f, 1.2f) * size + Random.insideUnitCircle * 0.3f;
                    Emit(dust, position, velocity, Random.Range(0.3f, 0.7f) * Mathf.Sqrt(size), Random.Range(0.8f, 1.5f),
                         DustColor, 0f, 0f);
                }
                // Chips thrown back out of the wall.
                for (int i = 0; i < Count(5, size); i++)
                {
                    Vector2 velocity = Outward(back, allAround) * Random.Range(1.5f, 4f) * size + Random.insideUnitCircle * 1.5f;
                    Emit(chips, position, velocity, Random.Range(0.08f, 0.16f), Random.Range(0.7f, 1.3f),
                         ChipColor, Random.Range(0f, 360f), Random.Range(-400f, 400f));
                }
                EmitBubbles(position, back, allAround, Count(3, size), size);
            }
            else if (type == EffectType.EnemyHit)
            {
                // Bright sparks out of the impact, mostly back toward the shooter.
                for (int i = 0; i < Count(6, size); i++)
                {
                    Vector2 velocity = (Outward(back, allAround) + Random.insideUnitCircle).normalized * Random.Range(3f, 7f) * size;
                    Emit(sparks, position, velocity, Random.Range(0.05f, 0.1f), Random.Range(0.2f, 0.45f),
                         HitSparkColor, 0f, 0f);
                }
                EmitBubbles(position, back, allAround, Count(6, size), size);
            }
            else if (type == EffectType.Stunned)
            {
                // A ring bursting out around the creature (size = about its radius).
                int count = Count(14, 1f);
                for (int i = 0; i < count; i++)
                {
                    float angle = (i + Random.value * 0.5f) / count * Mathf.PI * 2f;
                    Vector2 outward = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    Emit(sparks, position + outward * size * 0.6f, outward * Random.Range(3f, 6f), Random.Range(0.06f, 0.12f),
                         Random.Range(0.3f, 0.6f), StunSparkColor, 0f, 0f);
                }
                EmitBubbles(position, Vector2.zero, true, 10, 1f);
            }
            else if (type == EffectType.Bubbles)
            {
                EmitBubbles(position, back, allAround, Count(10, size), size);
            }
            else if (type == EffectType.Splash)
            {
                // Position = where it crosses the surface; direction = its velocity; size = about its width.
                float speed = Mathf.Clamp(direction.magnitude, 2f, 10f);
                float sideways = Mathf.Clamp(direction.x * 0.3f, -2f, 2f);

                // Droplets thrown up and out, falling back into the sea. Each lives until it is back at the surface.
                for (int i = 0; i < Count(24, size); i++)
                {
                    float up = Random.Range(0.4f, 1f) * speed * 0.9f;
                    Vector2 velocity = new Vector2(Random.Range(-1f, 1f) * speed * 0.5f + sideways, up);
                    Vector2 start = new Vector2(position.x + Random.Range(-0.5f, 0.5f) * size, SurfaceY + 0.05f);
                    Emit(droplets, start, velocity, Random.Range(0.06f, 0.16f), 2f * up / DropletGravity,
                         DropletColor, 0f, 0f);
                }
                // Foam spreading out along the surface.
                for (int i = 0; i < Count(10, size); i++)
                {
                    float side = Random.value < 0.5f ? -1f : 1f;
                    Vector2 start = new Vector2(position.x + Random.Range(-0.4f, 0.4f) * size, SurfaceY + Random.Range(-0.1f, 0.05f));
                    Emit(dust, start, new Vector2(side * Random.Range(1f, 3f) * size, 0f), Random.Range(0.3f, 0.6f),
                         Random.Range(0.8f, 1.6f), FoamColor, 0f, 0f);
                }
                // A cloud of bubbles dragged down under the surface behind it.
                for (int i = 0; i < Count(18, size); i++)
                {
                    Vector2 start = new Vector2(position.x + Random.Range(-0.6f, 0.6f) * size, SurfaceY - Random.Range(0.3f, 1.5f) * size);
                    Vector2 velocity = new Vector2(Random.Range(-1f, 1f), -Random.Range(0.3f, 1f) * speed * 0.4f);
                    EmitBubble(start, velocity, Random.Range(0.08f, 0.24f), Random.Range(0.8f, 1.8f), BubbleColor.a * Random.Range(0.6f, 1f));
                }
            }
        }

        /// <summary>
        /// A steady stream of small bubbles rising from one spot (a seep in the rock). Call it every frame while the
        /// spot is on screen.
        ///
        /// Example (in Room):  Effects.Seep(seepSpots[i], 3f, ref seepOwed[i]);
        /// </summary>
        /// <param name="position">Where the bubbles come out, in world units.</param>
        /// <param name="bubblesPerSecond">How many bubbles a second.</param>
        /// <param name="owed">The caller's own counter for the part of a bubble left over between frames (start at 0).</param>
        public static void Seep(Vector2 position, float bubblesPerSecond, ref float owed)
        {
            if (bubblesPerSecond <= 0f || !MakeEffectSystems())
            {
                return;
            }
            owed += bubblesPerSecond * Time.deltaTime;
            while (owed >= 1f)
            {
                owed -= 1f;
                Vector2 start = position + new Vector2(Random.Range(-0.12f, 0.12f), 0f);
                Vector2 velocity = new Vector2(Random.Range(-0.1f, 0.1f), Random.Range(0.3f, 0.8f));
                EmitBubble(start, velocity, Random.Range(0.04f, 0.11f), Random.Range(3f, 5f), BubbleColor.a * Random.Range(0.35f, 0.7f));
            }
        }

        /// <summary>
        /// Faint glowing spores drifting up off something (coral). Call it every frame while it is on screen.
        ///
        /// Example (in Coral):  Effects.Spores(coralRenderer.bounds, sporesPerSecond, sporeColor, ref sporesOwed);
        /// </summary>
        /// <param name="area">The box the spores come out of (they start in its upper half).</param>
        /// <param name="sporesPerSecond">How many spores a second.</param>
        /// <param name="color">Their color; alpha = how visible.</param>
        /// <param name="owed">The caller's own counter for the part of a spore left over between frames (start at 0).</param>
        public static void Spores(Bounds area, float sporesPerSecond, Color color, ref float owed)
        {
            if (sporesPerSecond <= 0f || !MakeEffectSystems())
            {
                return;
            }
            owed += sporesPerSecond * Time.deltaTime;
            while (owed >= 1f)
            {
                owed -= 1f;
                Vector2 start = new Vector2(Random.Range(area.min.x, area.max.x), Random.Range(area.center.y, area.max.y));
                Vector2 velocity = new Vector2(Random.Range(-0.2f, 0.2f), Random.Range(0.1f, 0.4f));
                Color spore = color;
                spore.a *= Random.Range(0.5f, 1f);
                Emit(spores, start, velocity, Random.Range(0.05f, 0.12f), Random.Range(2.5f, 4.5f), spore, 0f, 0f);
            }
        }

        /// <summary>
        /// Ash crumbling off something burnt away (an extracted creature): dark specks, a few still glowing like
        /// embers, come out anywhere in the box and drift slowly up. Call it every frame while it crumbles.
        ///
        /// Example (in Enemy):  Effects.Ash(artBounds, 20f, ref ashOwed);
        /// </summary>
        /// <param name="area">The box the ash comes out of (the creature's art).</param>
        /// <param name="specksPerSecond">How many specks a second.</param>
        /// <param name="owed">The caller's own counter for the part of a speck left over between frames (start at 0).</param>
        public static void Ash(Bounds area, float specksPerSecond, ref float owed)
        {
            if (specksPerSecond <= 0f || !MakeEffectSystems())
            {
                return;
            }
            owed += specksPerSecond * Time.deltaTime;
            while (owed >= 1f)
            {
                owed -= 1f;
                Vector2 start = new Vector2(Random.Range(area.min.x, area.max.x), Random.Range(area.min.y, area.max.y));
                Vector2 velocity = new Vector2(Random.Range(-0.25f, 0.25f), Random.Range(0.2f, 0.7f));
                if (Random.value < EmberShare)
                {
                    Emit(ash, start, velocity, Random.Range(0.03f, 0.06f), Random.Range(0.6f, 1.2f), EmberColor, 0f, 0f);
                }
                else
                {
                    Color speck = AshColor;
                    speck.a *= Random.Range(0.5f, 1f);
                    Emit(ash, start, velocity, Random.Range(0.04f, 0.1f), Random.Range(1.5f, 3f), speck, 0f, 0f);
                }
            }
        }

        /// <summary>
        /// Leaves a line of bubbles behind something moving (a torpedo's wake). Call it every frame with where it
        /// was last frame and where it is now.
        ///
        /// Example (in Projectile):  Effects.Trail(lastPosition, transform.position, 3f, ref trailOwed);
        /// </summary>
        /// <param name="from">Where it was last frame.</param>
        /// <param name="to">Where it is now.</param>
        /// <param name="bubblesPerUnit">How many bubbles per unit it moves.</param>
        /// <param name="owed">The caller's own counter for the part of a bubble left over between frames (start at 0).</param>
        public static void Trail(Vector2 from, Vector2 to, float bubblesPerUnit, ref float owed)
        {
            if (bubblesPerUnit <= 0f || !MakeEffectSystems())
            {
                return;
            }
            Vector2 move = to - from;
            owed += move.magnitude * bubblesPerUnit;
            Vector2 back = move.sqrMagnitude > 0.0001f ? -move.normalized : Vector2.zero;
            while (owed >= 1f)
            {
                owed -= 1f;
                Vector2 position = Vector2.Lerp(from, to, Random.value) + Random.insideUnitCircle * 0.08f;
                Vector2 velocity = back * Random.Range(0.2f, 0.8f) + Random.insideUnitCircle * 0.3f;
                EmitBubble(position, velocity, Random.Range(0.06f, 0.14f), Random.Range(0.6f, 1.2f), BubbleColor.a * Random.Range(0.5f, 0.9f));
            }
        }

        /// <summary>
        /// Puts one bubble into a bubble system, unless it is above the sea surface, and cut short so it pops
        /// before it would rise past the surface.
        ///
        /// Example (in Submarine):  Effects.EmitBubble(bubbleSystem, tail, -facing, 0.15f, 1.2f, bubbleColor);
        /// </summary>
        /// <param name="system">A system made by MakeBubbleSystem.</param>
        /// <param name="position">Where, in world units. Nothing happens above the surface.</param>
        /// <param name="velocity">How fast and which way it starts moving, in units per second.</param>
        /// <param name="size">Its size, in units.</param>
        /// <param name="lifetime">How long it lives at most, in seconds.</param>
        /// <param name="color">Its color; alpha = how visible.</param>
        public static void EmitBubble(ParticleSystem system, Vector2 position, Vector2 velocity, float size, float lifetime, Color color)
        {
            float belowSurface = SurfaceY - position.y;
            if (belowSurface <= 0f)
            {
                return;
            }
            // Gone before it reaches the surface: it rises about BubbleRiseSpeed, plus however fast it starts upward.
            float timeToSurface = belowSurface / (BubbleRiseSpeed + Mathf.Max(0f, velocity.y) * 0.5f);
            lifetime = Mathf.Min(lifetime, timeToSurface);
            if (lifetime < 0.2f)
            {
                return;
            }
            Emit(system, position, velocity, size, lifetime, color, 0f, 0f);
        }

        // A bubble in the one-off bubble system, with the given alpha.
        private static void EmitBubble(Vector2 position, Vector2 velocity, float size, float lifetime, float alpha)
        {
            Color color = BubbleColor;
            color.a = alpha;
            EmitBubble(bubbles, position, velocity, size, lifetime, color);
        }

        // A puff of bubbles, mostly back along the given direction (or all around).
        private static void EmitBubbles(Vector2 position, Vector2 back, bool allAround, int count, float size)
        {
            for (int i = 0; i < count; i++)
            {
                Vector2 velocity = Outward(back, allAround) * Random.Range(0.5f, 2f) * size + Random.insideUnitCircle;
                EmitBubble(position, velocity, Random.Range(0.08f, 0.2f), Random.Range(0.8f, 1.6f), BubbleColor.a * Random.Range(0.6f, 1f));
            }
        }

        // A direction to throw a particle: around "back" (within about 70 degrees), or anywhere.
        private static Vector2 Outward(Vector2 back, bool allAround)
        {
            if (allAround)
            {
                return Random.insideUnitCircle.normalized;
            }
            float turn = Random.Range(-70f, 70f) * Mathf.Deg2Rad;
            float cos = Mathf.Cos(turn);
            float sin = Mathf.Sin(turn);
            return new Vector2(back.x * cos - back.y * sin, back.x * sin + back.y * cos);
        }

        // How many particles for an effect of this size (at least 1).
        private static int Count(int normal, float size)
        {
            return Mathf.Max(1, Mathf.RoundToInt(normal * size));
        }

        // The one-off effects' particle systems, on one "Effects" object. Made the first time an effect plays, and
        // again after a scene reload destroyed them.
        // Returns false if they can't be made (no sprite shader).
        private static bool MakeEffectSystems()
        {
            if (effectsObject != null)
            {
                return true;
            }
            if (GetMaterial(ParticleShape.Dot) == null)
            {
                return false;
            }
            effectsObject = new GameObject("Effects");
            bubbles = MakeBubbleSystem("Effects: Bubbles", effectsObject.transform, EffectSortingOrder, 500);
            chips = MakeShardSystem("Effects: Chips", effectsObject.transform, EffectSortingOrder, 200);
            dust = MakeSystem("Effects: Dust", effectsObject.transform, ParticleShape.Dot, EffectSortingOrder - 1, 200, 2f);
            sparks = MakeSystem("Effects: Sparks", effectsObject.transform, ParticleShape.Dot, EffectSortingOrder + 1, 300, 6f);

            // Splash droplets: in the air, so little drag, and they fall.
            droplets = MakeSystem("Effects: Droplets", effectsObject.transform, ParticleShape.Dot, EffectSortingOrder, 150, 0.3f);
            ParticleSystem.ForceOverLifetimeModule fall = droplets.forceOverLifetime;
            fall.enabled = true;
            fall.space = ParticleSystemSimulationSpace.World;
            fall.x = new ParticleSystem.MinMaxCurve(0f);
            fall.y = new ParticleSystem.MinMaxCurve(-DropletGravity);
            fall.z = new ParticleSystem.MinMaxCurve(0f);

            // Spores: drift slowly, wander a little.
            spores = MakeSystem("Effects: Spores", effectsObject.transform, ParticleShape.Dot, EffectSortingOrder - 2, 200, 1f);
            ParticleSystem.NoiseModule wander = spores.noise;
            wander.enabled = true;
            wander.strength = 0.3f;
            wander.frequency = 0.5f;
            wander.quality = ParticleSystemNoiseQuality.Low;

            // Ash: drifts up off a crumbling creature, wandering like the spores. In front of the creatures.
            ash = MakeSystem("Effects: Ash", effectsObject.transform, ParticleShape.Dot, EffectSortingOrder, 500, 1.5f);
            ParticleSystem.NoiseModule drift = ash.noise;
            drift.enabled = true;
            drift.strength = 0.3f;
            drift.frequency = 0.6f;
            drift.quality = ParticleSystemNoiseQuality.Low;
            return true;
        }

        // ---------------------------------------------------------------- Particle systems

        /// <summary>
        /// Puts one particle into a system made by MakeSystem (or MakeBubbleSystem / MakeShardSystem).
        ///
        /// Example:  Effects.Emit(bubbleSystem, tail, -facing, 0.15f, 1.2f, Color.white, 0f, 0f);
        /// </summary>
        /// <param name="system">The system to emit into. Nothing happens if it is null.</param>
        /// <param name="position">Where, in world units.</param>
        /// <param name="velocity">How fast and which way it starts moving, in units per second.</param>
        /// <param name="size">Its size, in units.</param>
        /// <param name="lifetime">How long it lives, in seconds (it fades out over the last third).</param>
        /// <param name="color">Its color; alpha = how visible.</param>
        /// <param name="rotation">How far it is turned, in degrees. 0 for bubbles, so the highlight stays on top.</param>
        /// <param name="spin">How fast it turns, in degrees per second.</param>
        public static void Emit(ParticleSystem system, Vector2 position, Vector2 velocity, float size, float lifetime,
                                Color color, float rotation, float spin)
        {
            if (system == null)
            {
                return;
            }
            ParticleSystem.EmitParams particle = new ParticleSystem.EmitParams();
            particle.position = new Vector3(position.x, position.y, 0f);
            particle.velocity = velocity;
            particle.startSize = size;
            particle.startLifetime = lifetime;
            particle.startColor = color;
            particle.rotation = rotation;
            particle.angularVelocity = spin;
            system.Emit(particle, 1);
        }

        /// <summary>
        /// The shared lit material for a picture: the normal lit sprite material with the picture's texture.
        /// Lit, so particles get brighter in the sub's lamp like every sprite. Never destroy it: it is shared.
        ///
        /// Example:  particleRenderer.sharedMaterial = Effects.GetMaterial(ParticleShape.Dot);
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
        /// Makes a particle system that only shows what is Emitted into it: no stream of its own. Particles
        /// stay where they were emitted in the world (they don't move with the parent), slow down in the water,
        /// and fade out over the last third of their life.
        ///
        /// Example:  ParticleSystem sparks = Effects.MakeSystem("Sparks", transform, ParticleShape.Dot, 25, 300, 6f);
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

        /// <summary>
        /// MakeSystem for bubbles: they rise (about 1 unit per second), wobble side to side and grow a little.
        ///
        /// Example (in Submarine):  bubbleSystem = Effects.MakeBubbleSystem("Sub Bubbles", transform, 19, 400);
        /// </summary>
        /// <returns>The playing particle system.</returns>
        public static ParticleSystem MakeBubbleSystem(string objectName, Transform parent, int sortingOrder, int maxParticles)
        {
            ParticleSystem system = MakeSystem(objectName, parent, ParticleShape.Bubble, sortingOrder, maxParticles);
            ParticleSystem.ForceOverLifetimeModule rise = system.forceOverLifetime;
            rise.enabled = true;
            rise.space = ParticleSystemSimulationSpace.World;
            rise.x = new ParticleSystem.MinMaxCurve(0f);
            rise.y = new ParticleSystem.MinMaxCurve(BubbleRise);
            rise.z = new ParticleSystem.MinMaxCurve(0f);

            ParticleSystem.NoiseModule wobble = system.noise;
            wobble.enabled = true;
            wobble.separateAxes = true;
            wobble.strengthX = 0.6f;
            wobble.strengthY = 0.2f;
            wobble.strengthZ = 0f;
            wobble.frequency = 1.5f;
            wobble.quality = ParticleSystemNoiseQuality.Low;

            ParticleSystem.SizeOverLifetimeModule grow = system.sizeOverLifetime;
            grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.8f, 1f, 1.25f));
            return system;
        }

        /// <summary>
        /// MakeSystem for shards and chips: the water slows them hard, then they sink. Give each one a spin
        /// when emitting it.
        ///
        /// Example (in Submarine):  shardSystem = Effects.MakeShardSystem("Sub Shards", transform, 21, 150);
        /// </summary>
        /// <returns>The playing particle system.</returns>
        public static ParticleSystem MakeShardSystem(string objectName, Transform parent, int sortingOrder, int maxParticles)
        {
            ParticleSystem system = MakeSystem(objectName, parent, ParticleShape.Shard, sortingOrder, maxParticles, ShardDrag);
            ParticleSystem.ForceOverLifetimeModule sink = system.forceOverLifetime;
            sink.enabled = true;
            sink.space = ParticleSystemSimulationSpace.World;
            sink.x = new ParticleSystem.MinMaxCurve(0f);
            sink.y = new ParticleSystem.MinMaxCurve(-ShardSink);
            sink.z = new ParticleSystem.MinMaxCurve(0f);
            return system;
        }

        // ---------------------------------------------------------------- Drawing the pictures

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
