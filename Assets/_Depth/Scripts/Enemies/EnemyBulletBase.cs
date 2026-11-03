using Depths.Combat;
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

        private Vector2 direction;
        private Rigidbody2D body;

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();

            body.bodyType = RigidbodyType2D.Kinematic;
            body.gravityScale = 0f;

            GetComponent<Collider2D>().isTrigger = true;
        }

        public void Initialize(Vector2 shootDirection)
        {
            direction = shootDirection.normalized;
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
         //   Debug.Log("Bullet collided with: " + other.name);
            IHittable hittable = other.GetComponentInParent<IHittable>();

                       if (hittable == null)
                     {
                       return;
                 }

                 hittable.Hit(new HitInfo
               {
                 Damage = damage,
               Push = direction * pushForce
            });

                        Destroy(gameObject);
        }
    }
}
