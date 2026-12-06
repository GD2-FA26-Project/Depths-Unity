using Depths.Combat;
using Depths.World;
using UnityEngine;

namespace Depths.Enemies
{
    [RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
    public class EnemyBullet : MonoBehaviour
    {
        [Header("Bullet Settings")]
        [SerializeField] private float speed = 5f;
        [SerializeField] private float lifetime = 5f;
        [SerializeField] private float damage = 10f;
        [SerializeField] private float pushForce = 2f;
        private bool hasHit;

        private Vector2 direction;
        private Rigidbody2D body;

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

            Destroy(gameObject, lifetime);
        }

        private void FixedUpdate()
        {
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
