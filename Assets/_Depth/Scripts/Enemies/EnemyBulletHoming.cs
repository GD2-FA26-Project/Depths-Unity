
using Depths.Combat;
using Depths.World;
using Depths.Player;
using UnityEngine;

namespace Depths.Enemies
{
    [RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
    public class HomingEnemyBullet : MonoBehaviour
    {
        [Header("Bullet Settings")]
        [SerializeField] private float speed = 5f;
        [SerializeField] private float lifetime = 5f;
        [SerializeField] private float damage = 10f;
        [SerializeField] private float pushForce = 2f;

        [Header("Homing Settings")]
        [SerializeField] private float turnSpeed = 45f;
        [SerializeField] private float homingDuration = 2f;

        private Vector2 direction;
        private Rigidbody2D body;
        private float homingTimer;
        private bool hasHit;

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();

            body.bodyType = RigidbodyType2D.Kinematic;
            body.gravityScale = 0f;

            GetComponent<Collider2D>().isTrigger = true;
        }

        public void Initialize(
            Vector2 shootDirection,
            float projectileDamage
        )
        {
            direction = shootDirection.normalized;
            damage = projectileDamage;
            homingTimer = homingDuration;

            Destroy(gameObject, lifetime);
        }

        private void FixedUpdate()
        {
            // Gradually turn toward the submarine.
            if (homingTimer > 0f && Submarine.Current != null)
            {
                Vector2 targetDirection =
                    ((Vector2)Submarine.Current.transform.position - body.position).normalized;

                float maxTurn = turnSpeed * Mathf.Deg2Rad * Time.fixedDeltaTime;

                float currentAngle = Mathf.Atan2(direction.y, direction.x);
                float targetAngle = Mathf.Atan2(targetDirection.y, targetDirection.x);

                float newAngle = Mathf.MoveTowardsAngle(
                    currentAngle * Mathf.Rad2Deg,
                    targetAngle * Mathf.Rad2Deg,
                    turnSpeed * Time.fixedDeltaTime
                );

                direction = new Vector2(
                    Mathf.Cos(newAngle * Mathf.Deg2Rad),
                    Mathf.Sin(newAngle * Mathf.Deg2Rad)
                );

                homingTimer -= Time.fixedDeltaTime;
            }

            // Move bullet forward.
            body.MovePosition(
                body.position + direction * speed * Time.fixedDeltaTime
            );
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (hasHit)
                return;

            hasHit = true;

            IHittable hittable = other.GetComponentInParent<IHittable>();

            if (hittable != null)
            {
                hittable.Hit(new HitInfo
                {
                    Damage = damage,
                    Push = direction * pushForce
                });
            }
            else
            {
                // A wall: a small puff of rock dust (the sub makes its own shards when it is hit).
                Effects.Play(EffectType.WallHit, transform.position, direction, 0.6f);
            }

            Destroy(gameObject);
        }
    }
}
