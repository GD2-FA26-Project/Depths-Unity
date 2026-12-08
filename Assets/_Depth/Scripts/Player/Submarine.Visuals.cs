using Depths.Combat;
using Depths.World;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Depths.Player
{
    // PART OF THE SUBMARINE CLASS (start reading in Submarine.cs: the overview and every field are there).
    //
    // Visuals: what the player sees of the sub, and nothing that changes how it plays.
    //   - The hull art faces the direction the sub is actually moving, and blinks after a hit. Everything under the
    //     hull art (the lights) is mirrored with it.
    //   - On the rope, while the player pulls: the hull faces away from the creature, and the hull and weapon art
    //     shake harder the more the rope pulls back.
    //   - The hull can flash a color for a moment, when something big hits the sub.
    //   - Below Leak Below Hull the hull art changes to the Hurt Hull Sprite (and back when the hull is refilled).
    //   - A dash leaves afterimages: a few tinted copies of the hull, left behind along the dash and fading away.
    //     They are separate objects in the scene (not under the sub), so they stay where the sub was.
    //   - Bubbles and shards (made with Effects): the propeller trails bubbles while the sub is driven
    //     (more the faster it goes), a dodge throws a burst out behind it, a hit knocks hull shards and a puff of
    //     bubbles off the side it came from, and below Leak Below Hull air streams out of a crack in the hull.
    //     They stay in the water where they were made (not under the sub's movement): bubbles rise and wobble,
    //     shards spin and sink.
    //   - The turret shows the active weapon; while its claw is out, the weapon without its claw.
    //   - The deep lamps (the spotlights) are off at the surface and brighten as the sub goes deeper (Lamps On
    //     Depth), dimming again on the way up. The other lights (the warm viewport light) are always on.
    //   - Values that only exist for the HUD and the results screen (depth, deepest depth, extraction bar and
    //     time left, dodge bar).
    public partial class Submarine
    {
        // How quickly a hull flash fades, per second. 3 = in a third of a second.
        private const float HullFlashFadeSpeed = 3f;

        // While pulling, the hull only turns away from the creature once it is at least this far to one side,
        // in units, so it doesn't flicker while the creature is right above or below.
        private const float PullFacingMinDistance = 0.5f;

        // How fast the hull shakes while pulling. Higher = a faster rattle.
        private const float PullShakeSpeed = 25f;

        /// <summary>
        /// Tints the hull for a moment. Only looks: it does not hurt the sub or make it invulnerable.
        /// Sprites can only be tinted, so use a strong color, not white.
        ///
        /// Example (in Claw):  sub.FlashHull(SurgeColor);
        /// </summary>
        /// <param name="color">The color the hull flashes.</param>
        public void FlashHull(Color color)
        {
            hullFlashColor = color;
            hullFlashAmount = 1f;
        }

        // The active weapon's art on the turret. While the claw is out it is on the rope, not on the turret,
        // so the weapon's Turret Empty Sprite is shown (if it has one). Runs every frame: the claw can come back
        // any time.
        private void UpdateTurretArt()
        {
            WeaponData weapon = GetActiveWeapon();
            if (weapon == null)
            {
                weaponRenderer.sprite = null; // Empty: nothing on the turret.
                return;
            }

            bool clawIsOut = activeSlot == WeaponKind.Extraction && activeClaw != null;
            if (clawIsOut && weapon.turretEmptySprite != null)
            {
                weaponRenderer.sprite = weapon.turretEmptySprite;
            }
            else
            {
                weaponRenderer.sprite = weapon.turretSprite;
            }
        }

        // Values that only exist for showing on the HUD and the results screen.
        private void UpdateRunDisplayValues()
        {
            run.Depth = Mathf.Max(0f, -transform.position.y);  // The surface is at y = 0; 1 unit = 1 meter.
            run.DeepestDepth = Mathf.Max(run.DeepestDepth, run.Depth);

            run.ExtractProgress = -1f;
            run.ExtractTimeLeft = -1f;
            if (activeClaw != null)
            {
                run.ExtractProgress = activeClaw.GetExtractProgress();
                run.ExtractTimeLeft = activeClaw.GetExtractTimeLeft();
            }

            run.DodgeCharge = 1f - Mathf.Clamp01((nextDodgeTime - Time.time) / dodgeCooldown);

            // The weapon cooldowns, for the HUD's cards and the ring at the mouse.
            run.StunCharge = GetSlotCharge(nextStunFireTime, GetWeapon(WeaponKind.Stun, selectedStunWeapon));
            run.ExtractionCharge = GetSlotCharge(nextExtractionFireTime,
                GetWeapon(WeaponKind.Extraction, selectedExtractionWeapon));
            run.ClawOut = activeClaw != null;
            run.AimScreenPosition = input.GetAimScreenPosition();
        }

        /// <summary>
        /// How ready a slot is to fire again, from when it may fire next and the selected weapon's cooldown.
        /// </summary>
        /// <returns>0 = just fired, 1 = ready. 1 when the slot's place is empty or the weapon has no cooldown.</returns>
        private float GetSlotCharge(float nextFireTime, WeaponData weapon)
        {
            if (weapon == null || weapon.fireCooldown <= 0f)
            {
                return 1f;
            }
            return 1f - Mathf.Clamp01((nextFireTime - Time.time) / weapon.fireCooldown);
        }

        // Face the direction the sub is actually moving left or right.
        // When reversing, the hull turns once the sub has slowed down and starts moving the other way.
        // On the rope, while the player pulls, the hull faces away from the creature instead, so a yank back
        // doesn't turn the sub around. Without keys it faces where it moves again, also when it's dragged in.
        // Only the hull art flips; the collider and the turret are not affected.
        private void UpdateFacing()
        {
            if (IsPullingOnRope())
            {
                float awayFromCreature = body.position.x - activeClaw.transform.position.x;
                if (Mathf.Abs(awayFromCreature) > PullFacingMinDistance)
                {
                    hullRenderer.flipX = awayFromCreature < 0f; // The creature is to the right: face left.
                }
                return; // Creature right above or below: keep facing the same way.
            }

            float sidewaysSpeed = body.linearVelocity.x;

            if (sidewaysSpeed < -facingSpeedThreshold)
            {
                hullRenderer.flipX = true;   // Moving left: face left.
            }
            else if (sidewaysSpeed > facingSpeedThreshold)
            {
                hullRenderer.flipX = false;  // Moving right: face right.
            }
            // Nearly still sideways (idle, or only moving up/down): keep facing the same way.
        }

        // Remembers where everything under the hull art sits while the sub faces right. Called once by Awake.
        private void RememberHullAttachments()
        {
            Transform[] all = hullRenderer.GetComponentsInChildren<Transform>(true);
            hullAttachments = new Transform[all.Length - 1];       // all[0] is the hull art itself
            attachmentRestPositions = new Vector3[hullAttachments.Length];
            attachmentRestRotations = new Quaternion[hullAttachments.Length];
            for (int i = 0; i < hullAttachments.Length; i++)
            {
                hullAttachments[i] = all[i + 1];
                attachmentRestPositions[i] = hullAttachments[i].localPosition;
                attachmentRestRotations[i] = hullAttachments[i].localRotation;
            }
        }

        // Flipping the hull sprite only flips its picture, so everything under it is mirrored here: left and right
        // swap, and each one turns the mirrored way. A 2D spot light can't be flipped with a negative scale (it only
        // reads its rotation), so this is how its cone turns around. Only when the facing changes, so it doesn't
        // fight anything else that moves them.
        private void MirrorHullAttachments()
        {
            if (hullRenderer.flipX == attachmentsMirrored)
            {
                return;
            }
            attachmentsMirrored = hullRenderer.flipX;

            for (int i = 0; i < hullAttachments.Length; i++)
            {
                Vector3 position = attachmentRestPositions[i];
                Quaternion rotation = attachmentRestRotations[i];
                if (attachmentsMirrored)
                {
                    position.x = -position.x;
                    rotation = new Quaternion(rotation.x, -rotation.y, -rotation.z, rotation.w); // mirror left-right
                }
                hullAttachments[i].localPosition = position;
                hullAttachments[i].localRotation = rotation;
            }
        }

        // While the player pulls on the rope, the hull and weapon art shake together: harder the more the rope
        // pulls back. Only the art moves, never the body or the turret itself, so aiming, firing and the fight
        // don't change.
        private void UpdatePullShake()
        {
            Vector3 shake = Vector3.zero;
            if (IsPullingOnRope())
            {
                float size = pullShake * activeClaw.GetRopeLoad();
                float time = Time.time * PullShakeSpeed;
                shake.x = (Mathf.PerlinNoise(time, 0f) * 2f - 1f) * size;    // Smooth noise, from -1 to 1.
                shake.y = (Mathf.PerlinNoise(0f, time) * 2f - 1f) * size;
            }
            hullRenderer.transform.localPosition = hullRestPosition + shake;

            // The weapon art sits on the turret, which turns while aiming, so its shake is added in world space.
            // That way it moves exactly with the hull. Runs after aiming, so it uses this frame's turret angle.
            weaponRenderer.transform.position = turret.TransformPoint(weaponRestPosition) + transform.TransformVector(shake);
        }

        // Is the player pulling on the rope right now: a tug of war is on, and the keys point at least
        // a little away from the creature?
        private bool IsPullingOnRope()
        {
            if (activeClaw == null || !activeClaw.IsTugging())
            {
                return false;
            }
            Vector2 awayFromCreature = body.position - (Vector2)activeClaw.transform.position;
            return Vector2.Dot(GetSteering(), awayFromCreature) > 0f;
        }

        // The hurt hull art while the hull is below Leak Below Hull (the same moment the leak starts), the normal art
        // otherwise. Runs every frame, so the normal art comes back by itself when the hull is refilled.
        private void UpdateHurtHullArt()
        {
            if (hurtHullSprite == null)
            {
                return;
            }
            if (GetHullLeft() < leakBelowHull)
            {
                hullRenderer.sprite = hurtHullSprite;
            }
            else
            {
                hullRenderer.sprite = normalHullSprite;
            }
        }

        // How much hull is left, for the hurt look and the leak: 0 = none, 1 = full. Always 1 before this scene's dive
        // has started (at the base): the RunState asset survives the scene reload, so until StartRun it still holds
        // the last dive's hull (0 after the sub was destroyed), and the sub would look hurt at the base.
        private float GetHullLeft()
        {
            if (!runStarted || run.MaxHull <= 0f)
            {
                return 1f;
            }
            return run.Hull / run.MaxHull;
        }

        // Fades a flash out. Only touches the hull's color, the blink below owns its alpha.
        private void UpdateHullFlash()
        {
            hullFlashAmount = Mathf.MoveTowards(hullFlashAmount, 0f, HullFlashFadeSpeed * Time.deltaTime);

            Color color = Color.Lerp(normalHullColor, hullFlashColor, hullFlashAmount);
            color.a = hullRenderer.color.a;
            hullRenderer.color = color;
        }

        // While invulnerable after a hit, the hull blinks so the player knows they can't be hit, and turns red
        // (Hit Blink Color), fading back to its normal colour by the end of the blink. Runs after UpdateHullFlash, so
        // the red goes on top of a flash.
        private void UpdateDamageBlink()
        {
            Color color = hullRenderer.color;

            if (Time.time < invulnerableUntil)
            {
                float redLeft = Mathf.Clamp01((invulnerableUntil - Time.time) / Mathf.Max(invulnerableTime, 0.01f));
                color = Color.Lerp(color, color * hitBlinkColor, redLeft);   // a tint: multiplies, like the sprite's own colour


                bool dimmed = Mathf.FloorToInt(Time.time * 12f) % 2 == 0;  // switches 12 times per second
                if (dimmed)
                {
                    color.a = 0.35f;
                }
                else
                {
                    color.a = 1f;
                }
            }
            else
            {
                color.a = 1f;
            }

            hullRenderer.color = color;
        }

        // Makes the hull copies the afterimages use, hidden until a dash. Called once, from Awake.
        private void CreateDashAfterimages()
        {
            dashAfterimages = new SpriteRenderer[dashAfterimageCount];
            dashAfterimageStartTimes = new float[dashAfterimageCount];
            for (int i = 0; i < dashAfterimageCount; i++)
            {
                GameObject copy = new GameObject(name + " Dash Afterimage " + (i + 1));
                SpriteRenderer copyRenderer = copy.AddComponent<SpriteRenderer>();
                copyRenderer.sharedMaterial = hullRenderer.sharedMaterial;
                copyRenderer.sortingLayerID = hullRenderer.sortingLayerID;
                copyRenderer.sortingOrder = hullRenderer.sortingOrder - 1; // behind the hull
                copy.SetActive(false);
                dashAfterimages[i] = copyRenderer;
            }
        }

        // Removes the hull copies. Called from OnDestroy.
        private void DestroyDashAfterimages()
        {
            if (dashAfterimages == null)
            {
                return;
            }
            foreach (SpriteRenderer copy in dashAfterimages)
            {
                if (copy != null)
                {
                    Destroy(copy.gameObject);
                }
            }
        }

        // A dash just started: its first afterimage appears this frame, the others follow one interval apart.
        private void StartDashAfterimages()
        {
            dashAfterimagesLeft = dashAfterimageCount;
            nextDashAfterimageTime = Time.time;
        }

        // Leaves the dash's next afterimage where the hull is now (when it is due), and fades the ones already left.
        private void UpdateDashAfterimages()
        {
            if (dashAfterimagesLeft > 0 && Time.time >= nextDashAfterimageTime)
            {
                PlaceDashAfterimage();
                dashAfterimagesLeft--;
                nextDashAfterimageTime += dashAfterimageInterval;
            }

            for (int i = 0; i < dashAfterimages.Length; i++)
            {
                SpriteRenderer copy = dashAfterimages[i];
                if (copy == null || !copy.gameObject.activeSelf)
                {
                    continue;
                }

                float faded = (Time.time - dashAfterimageStartTimes[i]) / Mathf.Max(dashAfterimageFadeTime, 0.01f);
                if (faded >= 1f)
                {
                    copy.gameObject.SetActive(false);
                    continue;
                }
                Color color = dashAfterimageColor;
                color.a = dashAfterimageColor.a * (1f - faded);
                copy.color = color;
            }
        }

        // ---------------------------------------------------------------- Deep lamps

        // Remembers each deep lamp's full brightness (its Intensity on the prefab), since UpdateDeepLamps changes it.
        // Called once, from Awake.
        private void RememberDeepLamps()
        {
            if (deepLamps == null)
            {
                deepLamps = new Light2D[0];
            }
            deepLampIntensities = new float[deepLamps.Length];
            for (int i = 0; i < deepLamps.Length; i++)
            {
                if (deepLamps[i] != null)
                {
                    deepLampIntensities[i] = deepLamps[i].intensity;
                }
            }
            UpdateDeepLamps();   // so they don't shine for a frame at the surface
        }

        // Every frame: how far on the deep lamps are, from the sub's depth. Off above Lamps On Depth, full from
        // Lamps Fade Distance metres below it. A lamp that is fully off is switched off (it costs nothing then).
        private void UpdateDeepLamps()
        {
            float depth = Effects.SurfaceY - transform.position.y;   // 1 unit = 1 metre
            float on = Mathf.Clamp01((depth - lampsOnDepth) / Mathf.Max(lampsFadeDistance, 0.01f));
            for (int i = 0; i < deepLamps.Length; i++)
            {
                if (deepLamps[i] == null)
                {
                    continue;
                }
                deepLamps[i].intensity = deepLampIntensities[i] * on;
                deepLamps[i].enabled = on > 0f;
            }
        }

        // ---------------------------------------------------------------- Bubbles and shards

        // Makes the sub's two particle systems: bubbles (rise and wobble) drawn just behind the hull, shards (spin
        // and sink) just in front of it. Called once, from Awake.
        private void CreateBubblesAndShards()
        {
            bubbleSystem = Effects.MakeBubbleSystem("Sub Bubbles", transform, hullRenderer.sortingOrder - 1, 400);
            shardSystem = Effects.MakeShardSystem("Sub Shards", transform, hullRenderer.sortingOrder + 1, 150);
            underwaterLastFrame = transform.position.y < Effects.SurfaceY;
        }

        // Every frame: the splash when the sub crosses the sea surface (the launch), the propeller's bubbles (while
        // the sub is driven, more the faster it goes) and the leak (while the hull is below Leak Below Hull). The
        // bubbles come out a fraction of a bubble per frame, so they're owed until there is a whole one. No bubbles
        // above the surface (Effects.EmitBubble skips them).
        private void UpdateBubbles()
        {
            Bounds hull = hullRenderer.bounds;
            Vector2 facing = hullRenderer.flipX ? Vector2.left : Vector2.right;

            // Splash: the sub's middle crossed the surface while moving (not a jump back to the base).
            bool underwater = transform.position.y < Effects.SurfaceY;
            if (underwater != underwaterLastFrame && body.linearVelocity.sqrMagnitude > 1f)
            {
                Effects.Play(EffectType.Splash, new Vector2(hull.center.x, Effects.SurfaceY), body.linearVelocity, hull.extents.x);
            }
            underwaterLastFrame = underwater;

            // Propeller: at the tail, pushed out backwards.
            bool driven = GetSteering() != Vector2.zero || autoPath != null;
            float speed = Mathf.Clamp01(body.linearVelocity.magnitude / Mathf.Max(horizontalMaxSpeed, 0.01f));
            if (driven)
            {
                thrusterBubblesOwed += thrusterBubbles * speed * Time.deltaTime;
            }
            Vector2 tail = (Vector2)hull.center - facing * hull.extents.x * 0.9f;
            while (thrusterBubblesOwed >= 1f)
            {
                thrusterBubblesOwed -= 1f;
                Vector2 position = tail + Random.insideUnitCircle * hull.extents.y * 0.3f;
                Vector2 velocity = -facing * Random.Range(0.5f, 1.5f) + Random.insideUnitCircle * 0.4f;
                EmitBubble(position, velocity, Random.Range(0.08f, 0.2f), Random.Range(0.8f, 1.6f));
            }

            // Leak: from one crack on top of the hull, toward the front. Starts as a trickle at Leak Below Hull.
            float hullLeft = GetHullLeft();
            if (hullLeft < leakBelowHull)
            {
                float howBad = 1f - hullLeft / Mathf.Max(leakBelowHull, 0.01f);
                leakBubblesOwed += leakBubbles * (0.3f + 0.7f * howBad) * Time.deltaTime;
            }
            Vector2 crack = (Vector2)hull.center + new Vector2(facing.x * hull.extents.x * 0.25f, hull.extents.y * 0.55f);
            while (leakBubblesOwed >= 1f)
            {
                leakBubblesOwed -= 1f;
                Vector2 velocity = new Vector2(Random.Range(-0.3f, 0.3f), Random.Range(0.3f, 0.9f));
                EmitBubble(crack, velocity, Random.Range(0.05f, 0.12f), Random.Range(1.5f, 2.5f));
            }
        }

        // A dodge: a burst of bubbles from along the hull, thrown out the opposite way to the dodge.
        private void PlayDodgeBubbles(Vector2 dodgeDirection)
        {
            Bounds hull = hullRenderer.bounds;
            for (int i = 0; i < dodgeBubbles; i++)
            {
                Vector2 position = (Vector2)hull.center + new Vector2(Random.Range(-0.6f, 0.6f) * hull.extents.x,
                                                                      Random.Range(-0.5f, 0.5f) * hull.extents.y);
                Vector2 velocity = -dodgeDirection * Random.Range(2f, 5f) + Random.insideUnitCircle;
                EmitBubble(position, velocity, Random.Range(0.1f, 0.25f), Random.Range(0.8f, 1.5f));
            }
        }

        // A hit: hull shards and a puff of bubbles fly off the side the hit came from (the push points away
        // from it). No push (the sub being destroyed): from the middle, all around. Size 3 = three times as many.
        private void PlayHitBurst(Vector2 push, float size)
        {
            Bounds hull = hullRenderer.bounds;
            bool allAround = push.sqrMagnitude < 0.0001f;
            Vector2 hitSide = allAround ? Vector2.zero : -push.normalized;
            Vector2 impact = (Vector2)hull.center + new Vector2(hitSide.x * hull.extents.x, hitSide.y * hull.extents.y) * 0.7f;

            int shards = Mathf.RoundToInt(hitShards * size);
            for (int i = 0; i < shards; i++)
            {
                Vector2 outward = allAround ? Random.insideUnitCircle.normalized : hitSide;
                Vector2 velocity = outward * Random.Range(1.5f, 4.5f) + Random.insideUnitCircle * 1.5f;
                Color color = Random.value < 0.7f ? shardColor : shardAccentColor;
                Effects.Emit(shardSystem, impact, velocity, Random.Range(0.1f, 0.22f), Random.Range(0.8f, 1.6f),
                             color, Random.Range(0f, 360f), Random.Range(-360f, 360f));
            }

            int bubbles = Mathf.RoundToInt(hitShards * 0.5f * size);
            for (int i = 0; i < bubbles; i++)
            {
                Vector2 outward = allAround ? Random.insideUnitCircle.normalized : hitSide;
                Vector2 velocity = outward * Random.Range(0.5f, 2f) + Random.insideUnitCircle;
                EmitBubble(impact, velocity, Random.Range(0.08f, 0.2f), Random.Range(0.8f, 1.6f));
            }
        }

        // One bubble, upright (so its highlight stays at the top), a little more or less see-through than the next.
        private void EmitBubble(Vector2 position, Vector2 velocity, float size, float lifetime)
        {
            Color color = bubbleColor;
            color.a *= Random.Range(0.6f, 1f);
            Effects.EmitBubble(bubbleSystem, position, velocity, size, lifetime, color);
        }

        // Shows the next hull copy exactly over the hull as it is right now: same picture, facing, place and size.
        // The copies are reused in turn, so a new dash takes over the oldest one if it is still fading.
        private void PlaceDashAfterimage()
        {
            if (dashAfterimages.Length == 0)
            {
                return;
            }
            SpriteRenderer copy = dashAfterimages[nextDashAfterimage];
            dashAfterimageStartTimes[nextDashAfterimage] = Time.time;
            nextDashAfterimage = (nextDashAfterimage + 1) % dashAfterimages.Length;
            if (copy == null)
            {
                return;
            }

            Transform hull = hullRenderer.transform;
            copy.transform.SetPositionAndRotation(hull.position, hull.rotation);
            copy.transform.localScale = hull.lossyScale;
            copy.sprite = hullRenderer.sprite;
            copy.flipX = hullRenderer.flipX;
            copy.flipY = hullRenderer.flipY;
            copy.color = dashAfterimageColor;
            copy.gameObject.SetActive(true);
        }
    }
}
