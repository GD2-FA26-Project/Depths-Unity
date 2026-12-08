
using System.Collections.Generic;
using Depths.Combat;
using UnityEngine;

namespace Depths.Enemies
{
    /// <summary>
    /// The boss's laser. BossEnemy spawns it pointing along its local +X and scales the root to
    /// (beam length, beam width), so the 1 x 1 hitbox becomes the full beam.
    ///
    /// The art is a child SpriteRenderer (found by itself, nothing to assign) that plays the laser
    /// frames in a loop. The frames are drawn pointing DOWN, so the child is turned 90 degrees to
    /// point along +X and each frame is stretched to fill the 1 x 1 box (and so the whole beam once
    /// the root is scaled).
    /// </summary>
    [RequireComponent(typeof(BoxCollider2D))]
    public class LaserBeam : MonoBehaviour
    {
        [Header("Art")]
        [Tooltip("Laser frames, played in a loop (laser_projectile_0000 to 0002). Drawn pointing down.")]
        [SerializeField] private Sprite[] frames;
        [Tooltip("Seconds each frame is shown.")]
        [SerializeField] private float frameInterval = 0.1f;

        private SpriteRenderer art;   // the child SpriteRenderer that shows the laser
        private int frameIndex;
        private float nextFrameTime;

        private void Awake()
        {
            art = GetComponentInChildren<SpriteRenderer>();
        }

        private float damage;
        private float pushForce;
        private float duration;
        private float timer;

        private Vector2 pushDirection;

        private readonly HashSet<IHittable> hitTargets =
            new HashSet<IHittable>();

        public void Initialize(
            float beamDamage,
            float beamPushForce,
            Vector2 direction,
            float beamDuration)
        {
            damage = beamDamage;
            pushForce = beamPushForce;
            pushDirection = direction.normalized;
            duration = beamDuration;

            BoxCollider2D hitbox = GetComponent<BoxCollider2D>();
            hitbox.isTrigger = true;

            if (art == null)
            {
                Debug.LogError($"[{name}] LaserBeam: needs a child with a SpriteRenderer for the laser art.", this);
                return;
            }

            art.transform.localPosition = Vector3.zero;
            art.transform.localRotation = Quaternion.Euler(0f, 0f, 90f); // drawn pointing down -> points along +X
            ShowFrame(0);
        }

        private void Update()
        {
            timer += Time.deltaTime;

            if (timer >= duration)
            {
                Destroy(gameObject);
                return;
            }

            if (art != null && frames != null && frames.Length > 1 && Time.time >= nextFrameTime)
            {
                ShowFrame((frameIndex + 1) % frames.Length);
            }
        }

        // Shows frame i and stretches it to fill the 1 x 1 box (frames may differ in size).
        // The child is turned 90 degrees, so the art's height runs along the beam.
        private void ShowFrame(int i)
        {
            if (frames == null || frames.Length == 0 || frames[i] == null)
            {
                return;
            }

            frameIndex = i;
            art.sprite = frames[i];

            Vector2 size = frames[i].bounds.size;
            art.transform.localScale = new Vector3(1f / size.x, 1f / size.y, 1f);

            nextFrameTime = Time.time + frameInterval;
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            IHittable hittable = other.GetComponentInParent<IHittable>();

            if (hittable == null || hitTargets.Contains(hittable))
                return;

            hitTargets.Add(hittable);

            hittable.Hit(new HitInfo
            {
                Damage = damage,
                Push = pushDirection * pushForce
            });
        }
    }
}
