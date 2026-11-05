using Depths.Enemies;
using UnityEngine;

namespace Depths.Enemies
{
    public class Crab : Enemy

    {
        [SerializeField] private LayerMask wallLayer;

        // Start is called once before the first execution of Update after the MonoBehaviour is created
        void Start()
        {
            
        }

        protected override void Awake()
        {
            base.Awake();
        }

        // Update is called once per frame
        void Update()
        {
            
        }

        protected override void ChaseMovement(Vector2 toSub)
        {
            Vector2 direction = body.linearVelocity.normalized;
            
            base.ChaseMovement(toSub);
        }

        protected override void IdleMovement()
        {
            base.IdleMovement();
        }
    }

}
