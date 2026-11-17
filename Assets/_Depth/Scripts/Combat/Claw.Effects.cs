using Unity.Cinemachine;
using UnityEngine;

namespace Depths.Combat
{
    // PART OF THE CLAW CLASS (start reading in Claw.cs: the overview and every field are there).
    //
    // The kicks: what the player feels at the big moments of a tug of war. The creature rattles, and the
    // whole picture is thrown in the direction of the pull and rings out. On top of that come flashes and sparks.
    // Only looks: nothing here changes the fight. Nothing kicks during a warning, so the player can read the timing.
    // One cue plays during a warning instead: the creature's Surge Shine (Enemy.PlayTugShine), which tells the
    // player to dodge now.
    //
    // The screen shake needs a Cinemachine Impulse Listener on the DiveCamera. Without one there is simply no shake.
    public partial class Claw
    {
        // How long the screen shake of one kick lasts, in seconds.
        private const float KickDuration = 0.3f;

        // The same colors as the HUD's dodge bar and extraction bar, so the player connects them.
        private static readonly Color DodgeColor = new Color(0.47f, 0.86f, 0.63f);
        private static readonly Color CoreColor = new Color(1f, 0.78f, 0.24f);
        private static readonly Color SurgeColor = new Color(1f, 0.55f, 0.15f);

        // How long a spark lives at most, in seconds.
        private const float SparkLifetime = 0.5f;

        // How strongly water slows the sparks down: the faster a spark, the harder it brakes. Higher = they stop sooner.
        private const float SparkDrag = 1.5f;

        // How far from the center the sparks start, in units.
        private const float SparkRadius = 0.1f;

        // Sparks are drawn above everything else of the fight (see the drawing order in Claw.cs).
        private const int SparkSortingOrder = 5;

        // Sets up the screen shake. Explosion hits at once and then rings out, like an impact. It starts
        // by moving the camera against the direction it is given, so the picture is thrown WITH that direction.
        // Called once by Launch.
        private void CreateEffects()
        {
            screenKick = new CinemachineImpulseDefinition
            {
                ImpulseChannel = 1,
                ImpulseShape = CinemachineImpulseDefinition.ImpulseShapes.Explosion,
                ImpulseDuration = KickDuration,
                ImpulseType = CinemachineImpulseDefinition.ImpulseTypes.Uniform,
            };
        }

        // Shows one moment of the duel. Bigger moments kick harder, see the Kicks numbers in the Inspector.
        private void PlayMoment(TugMoment moment)
        {
            if (moment == TugMoment.None)
            {
                return;
            }
            if (moment == TugMoment.SurgeShine)
            {
                latchedEnemy.PlayTugShine(); // A cue, not a kick: nothing shakes during a warning.
                return;
            }

            Vector2 towardCreature = ((Vector2)transform.position - sub.GetPhysicsPosition()).normalized;

            float kick;
            Vector2 direction;
            if (moment == TugMoment.Latched)
            {
                kick = latchKick;
                direction = towardCreature;
            }
            else if (moment == TugMoment.SurgeDodged)
            {
                kick = dodgeKick;
                direction = -towardCreature;
            }
            else if (moment == TugMoment.SurgeHit)
            {
                kick = surgeKick;
                direction = towardCreature;
            }
            else if (moment == TugMoment.ChargeMissed)
            {
                kick = dodgeKick;
                direction = towardCreature;    // It is past the sub now: the picture follows it.
            }
            else if (moment == TugMoment.ChargeHit)
            {
                kick = surgeKick;
                direction = -towardCreature;   // Rammed: thrown away from it.
            }
            else if (moment == TugMoment.CoreOut)
            {
                kick = coreOutKick;
                direction = -towardCreature;
            }
            else
            {
                kick = breakFreeKick;
                direction = towardCreature;
            }

            latchedEnemy.PlayTugKick(kick);
            screenKick.CreateEvent(transform.position, direction * (kick * screenShake));
            PlayFlashes(moment, kick);
        }

        // Each moment shows who just gained: green sparks for a correct answer (a dodged surge, a missed charge),
        // gold for the core, the sub's hull for a failed one.
        private void PlayFlashes(TugMoment moment, float kick)
        {
            if (moment == TugMoment.SurgeDodged || moment == TugMoment.ChargeMissed)
            {
                latchedEnemy.PlayTugFlash(DodgeColor);
                PlaySparks(DodgeColor, kick);
            }
            else if (moment == TugMoment.SurgeHit || moment == TugMoment.ChargeHit)
            {
                sub.FlashHull(SurgeColor);
            }
            else if (moment == TugMoment.CoreOut)
            {
                latchedEnemy.PlayTugFlash(CoreColor);
                PlaySparks(CoreColor, kick);
            }
            else if (moment == TugMoment.BrokeFree)
            {
                SnapRope();                    // Claw.Rope.cs
            }
        }

        // A short burst of sparks at the claw. Built here and on its own object, because the claw can be gone
        // before the sparks are. It uses the rope's material, so it needs no art.
        private void PlaySparks(Color color, float kick)
        {
            GameObject sparks = new GameObject("Claw Sparks");
            sparks.transform.position = transform.position;
            ParticleSystem system = sparks.AddComponent<ParticleSystem>();

            ParticleSystem.MainModule main = system.main;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(SparkLifetime * 0.5f, SparkLifetime);
            main.startSpeed = new ParticleSystem.MinMaxCurve(sparkSpeed * 0.3f, sparkSpeed);
            main.startSize = new ParticleSystem.MinMaxCurve(sparkSize * 0.5f, sparkSize);
            main.startColor = color;

            // Only the burst below: no steady stream.
            ParticleSystem.EmissionModule emission = system.emission;
            emission.enabled = false;

            // Out in all directions, flat on the screen.
            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = SparkRadius;

            ParticleSystem.LimitVelocityOverLifetimeModule water = system.limitVelocityOverLifetime;
            water.enabled = true;
            water.drag = SparkDrag;
            water.multiplyDragByParticleSize = false;
            water.multiplyDragByParticleVelocity = true;

            Gradient fade = new Gradient();
            fade.SetKeys(
                new GradientColorKey[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new GradientAlphaKey[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            ParticleSystem.ColorOverLifetimeModule fading = system.colorOverLifetime;
            fading.enabled = true;
            fading.color = fade;

            ParticleSystemRenderer sparkRenderer = sparks.GetComponent<ParticleSystemRenderer>();
            sparkRenderer.sharedMaterial = line.sharedMaterial;
            sparkRenderer.sortingOrder = SparkSortingOrder;

            system.Play();
            system.Emit(Mathf.RoundToInt(maxSparks * kick));
            Destroy(sparks, SparkLifetime + 0.1f);
        }
    }
}
