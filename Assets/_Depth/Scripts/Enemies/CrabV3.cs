using System;
using System.Collections.Generic;
using Depths.Enemies;
using UnityEngine;
using UnityEngine.Serialization;

namespace Depths.Enemies {

    public class CrabV3 : Enemy
    {
        [SerializeField] private int numBlades = 4;
        private float rotationSpeed = 30f;
        [SerializeField] private Transform pivot;
        [SerializeField] private List<Rigidbody2D> arms = new List<Rigidbody2D>();
        // FormerlySerializedAs keeps the value you already set in the Inspector after the rename.
        [FormerlySerializedAs("bladeThrsustSpeed")]
        [SerializeField] private int bladeThrustSpeed = 30;

        private float armLaunchTime = 2.5f;
        private float armLaunchCooldown;
        private Vector2 lastKnownSubPos;
        private Rigidbody2D closestBladeToSub;
        private int closestBladeIndex;

        // Each arm's resting spot, relative to the pivot, so Retract can send it back where it started.
        private Vector3[] armHomeLocal;

        // Set by ChaseMovement, so FixedUpdate can tell when the chase has stopped (lost sub, stunned, tugged...).
        private bool chasedThisStep;

        enum BladeState
        {
            // all blades are not moving
            Idle,
            // stops all blade spin, shoots the closest one to the player's last position, 
            // and returns the blade to it's original position
            Thrust,
            Retract,
            // spins all blades
            Spin
        }

        private BladeState currBladeState = BladeState.Spin;


        void Start()
        {
            armLaunchCooldown = armLaunchTime;

            armHomeLocal = new Vector3[arms.Count];
            for (int i = 0; i < arms.Count; i++)
            {
                armHomeLocal[i] = pivot.InverseTransformPoint(arms[i].position);
            }
        }

        protected override void FixedUpdate()
        {
            chasedThisStep = false;
            base.FixedUpdate();

            // The base class only calls ChaseMovement while chasing. If we were mid-thrust or mid-retract
            // and the chase ended, send the blade home and go back to spinning instead of freezing.
            if (!chasedThisStep && currBladeState != BladeState.Spin)
            {
                ResetBlades();
            }
        }

        protected override void ChaseMovement(Vector2 toSub)
        {
            chasedThisStep = true;

            if (currBladeState == BladeState.Spin)
            {
                base.ChaseMovement(toSub);
                pivot.Rotate(Vector3.forward * rotationSpeed * Time.deltaTime);
                armLaunchCooldown -= Time.deltaTime;
                if (armLaunchCooldown <= 0 && arms.Count > 0)
                {
                    currBladeState = BladeState.Thrust;
                    // toSub is the full vector to the sub, so this is the sub's actual position.
                    lastKnownSubPos = body.position + toSub;

                    closestBladeIndex = 0;
                    closestBladeToSub = arms[0];
                    float closestSqrDist = (lastKnownSubPos - arms[0].position).sqrMagnitude;
                    for (int i = 1; i < arms.Count; i++)
                    {
                        float sqrDist = (lastKnownSubPos - arms[i].position).sqrMagnitude;
                        if (sqrDist < closestSqrDist)
                        {
                            closestSqrDist = sqrDist;
                            closestBladeIndex = i;
                            closestBladeToSub = arms[i];
                        }
                    }
                }
            }
            else if (currBladeState == BladeState.Thrust)
            {
                Vector2 newPos = Vector2.MoveTowards(closestBladeToSub.position, lastKnownSubPos,
                    bladeThrustSpeed * Time.deltaTime);
                closestBladeToSub.MovePosition(newPos);
                if ((newPos - lastKnownSubPos).sqrMagnitude < 0.0001f)
                {
                    currBladeState = BladeState.Retract;
                }
            }
            else if (currBladeState == BladeState.Retract)
            {
                Vector2 home = pivot.TransformPoint(armHomeLocal[closestBladeIndex]);
                Vector2 newPos = Vector2.MoveTowards(closestBladeToSub.position, home,
                    bladeThrustSpeed * Time.deltaTime);
                closestBladeToSub.MovePosition(newPos);
                if ((newPos - home).sqrMagnitude < 0.0001f)
                {
                    currBladeState = BladeState.Spin;
                    armLaunchCooldown = armLaunchTime;
                }
            }
        }

        // Snaps the launched blade back to its resting spot and goes back to spinning.
        private void ResetBlades()
        {
            if (closestBladeToSub != null)
            {
                closestBladeToSub.MovePosition(pivot.TransformPoint(armHomeLocal[closestBladeIndex]));
            }
            currBladeState = BladeState.Spin;
            armLaunchCooldown = armLaunchTime;
        }
    }
}
// using System.Collections.Generic;
// using UnityEngine;

// namespace Depths.Enemies {

//     public class CrabV3 : Enemy
//     {
//         [SerializeField] private int numBlades = 4;
//         private float rotationSpeed = 30f;
//         [SerializeField] private Transform pivot;
//         [SerializeField] private List<Rigidbody2D> arms = new List<Rigidbody2D>();
//         [SerializeField] private int bladeThrustSpeed = 30;

//         private float bladeLaunchTime = 2.5f;
//         private float bladeLaunchCooldown;
//         private Vector2 lastKnownSubPos;
//         private Rigidbody2D closestBladeToSub;
//         private Vector2 bladeReturnPos;

//         // Start is called once before the first execution of Update after the MonoBehaviour is created
//         // [Serializable] private float duration;

//         enum BladeState
//         {
//             // all blades are not moving
//             Idle,
//             // stops all blade spin, shoots the closest one to the player's last position, 
//             // and returns the blade to it's original position
//             Thrust,
//             Retract,
//             // spins all blades
//             Spin
//         }

//         private BladeState currBladeState = BladeState.Spin;


//         void Start()
//         {
//             bladeLaunchCooldown = bladeLaunchTime;
//         }

//         // Update is called once per frame
//         void Update()
//         {
            
//         }


//         protected override void IdleMovement()
//         {
            
//             base.IdleMovement();
//         }

//         protected override void ChaseMovement(Vector2 toSub)
//         {
//             print(currBladeState != BladeState.Retract );
//             if (currBladeState == BladeState.Spin)
//             {
//                 base.ChaseMovement(toSub);
//                 pivot.Rotate(Vector3.forward * rotationSpeed * Time.deltaTime);
//                 bladeLaunchCooldown -= Time.deltaTime;
//                 if (bladeLaunchCooldown <= 0)
//                 {
//                     currBladeState = BladeState.Thrust;
//                     closestBladeToSub = arms[0];
//                     lastKnownSubPos = body.position + (toSub * 2);
//                     foreach (Rigidbody2D arm in arms)
//                     {
//                         Vector2 armToSub = lastKnownSubPos - arm.position;
//                         Vector2 prevArmToSub = closestBladeToSub.position - body.position;
//                         if (armToSub.magnitude < prevArmToSub.magnitude)
//                         {
//                             closestBladeToSub = arm;
//                         }
//                     }
//                 }
//             }
//             else if (currBladeState == BladeState.Thrust)
//             {
//                 Vector2 toTarget = lastKnownSubPos - closestBladeToSub.position;
//                 Vector2 direction = toTarget.normalized;

//                 // closestBladeToSub.position += direction * bladeThrustSpeed * Time.deltaTime;
//                 // if (toTarget.sqrMagnitude < 0.001 * 0.001) {
//                 //     currBladeState = BladeState.Retract;
//                 // }

//                 Vector2 newPos = Vector2.MoveTowards(closestBladeToSub.position, lastKnownSubPos, bladeThrustSpeed * Time.deltaTime);
//                 closestBladeToSub.position = newPos;
//                 if ((newPos - lastKnownSubPos).sqrMagnitude < 0.0001f)
//                     currBladeState = BladeState.Retract;
//             }
//             else if (currBladeState == BladeState.Retract)
//             {
//                 Vector2 toHome = body.position - closestBladeToSub.position;
//                 Vector2 direction = toHome.normalized;

//                 closestBladeToSub.position += direction * bladeThrustSpeed * Time.deltaTime;
//                 if (toHome.sqrMagnitude < 0.001 * 0.001) {
//                     currBladeState = BladeState.Spin;
//                     bladeLaunchCooldown = bladeLaunchTime;
//                 }
//             }
//         }
//     }
// }
