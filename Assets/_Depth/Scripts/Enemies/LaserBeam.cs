
using System.Collections.Generic;
using Depths.Combat;
using UnityEngine;

namespace Depths.Enemies
{
    [RequireComponent(typeof(BoxCollider2D))]
    public class LaserBeam : MonoBehaviour
    {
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
        }

        private void Update()
        {
            timer += Time.deltaTime;

            if (timer >= duration)
            {
                Destroy(gameObject);
            }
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
