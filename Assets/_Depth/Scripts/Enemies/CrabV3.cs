using Depths.Enemies;
using UnityEngine;

namespace Depths.Enemies {

    public class CrabV3 : Enemy
    {
        [SerializeField] private int numBlades = 4;
        private float rotationSpeed = 30f;
        [SerializeField] private Transform pivot;
        // Start is called once before the first execution of Update after the MonoBehaviour is created
        void Start()
        {
            
        }

        // Update is called once per frame
        void Update()
        {
            pivot.Rotate(Vector3.forward * rotationSpeed * Time.deltaTime);
        }


        protected override void IdleMovement()
        {
            base.IdleMovement();
        }

        protected override void ChaseMovement(Vector2 toSub)
        {
            base.ChaseMovement(toSub);
        }

    }
}
