using System.Collections.Generic;
using Depths.Player;
using UnityEngine;

namespace Depths.Enemies
{
    /// <summary>
    /// A worm that moves like a train and is hard to predict. Everything else (stun meter, noticing the sub,
    /// attacking, colors) comes from Enemy. Only the movement is different:
    ///   - Head:     never chases directly. While it has noticed the sub it performs random maneuvers
    ///               (straight, snap turn, loop, encircle the sub, cut off the sub's path, leave).
    ///               It turns instantly. If it gets too far away, it always comes back by cutting off the sub.
    ///               While it hasn't noticed the sub it cruises in a slow circle (it never stops).
    ///   - Segments: every body part follows EXACTLY the path the head took, like train cars on a track.
    ///               This works by recording the head's path (the "trail") and placing each part a fixed
    ///               distance back along it.
    ///   - Drawing:  the head is drawn on top, each following part one step lower (set automatically).
    ///   - On the rope: the worm lines up behind the part the claw holds, its head away from the sub, and its art
    ///               swims like a snake. The rope's end swings along; the core itself, and so the fight, doesn't.
    /// Hitting any part counts as hitting the worm. A worm can have weak points (Core) on several parts;
    /// latching onto any of them works.
    ///
    /// Prefab setup (the head MUST be the first child; any number of parts after it):
    ///   Worm            Worm component (Data assigned), Sorting Group. No Rigidbody2D here.
    ///   ├── Head        Layer Enemy. Rigidbody2D Dynamic (Gravity 0, Freeze Rotation Z, Interpolate), CircleCollider2D
    ///   │   └── Visuals SpriteRenderer
    ///   ├── Body1       Layer Enemy. Rigidbody2D Kinematic (Interpolate), CircleCollider2D
    ///   │   └── Visuals SpriteRenderer
    ///   └── ... Tail    same as Body1
    /// Place the parts in a line behind the head, segmentSpacing apart.
    /// </summary>
    public class Worm : Enemy
    {
        private enum Maneuver
        {
            Straight,   // keep going the current way
            SnapTurn,   // turn 45-135 degrees instantly, then go straight
            Loop,       // swim in a circle
            Encircle,   // swim circles around the sub, boxing it in
            CutOff,     // aim at where the sub will be soon and cross its path
            Leave,      // turn away from the sub and swim off (may leave the screen)
        }

        [Header("Worm maneuvers (while it has noticed the sub)")]
        [Tooltip("Shortest time one maneuver lasts, in seconds.")]
        [SerializeField] private float minManeuverTime = 0.8f;

        [Tooltip("Longest time one maneuver lasts, in seconds.")]
        [SerializeField] private float maxManeuverTime = 2.5f;

        [Tooltip("How fast it turns during a Loop, in degrees per second. Higher = smaller circles.")]
        [SerializeField] private float loopTurnSpeed = 120f;

        [Tooltip("How far from the sub it swims while encircling it, in units.")]
        [SerializeField] private float encircleRadius = 6f;

        [Tooltip("Cut off aims at where the sub will be this many seconds from now.")]
        [SerializeField] private float cutOffLeadTime = 1f;

        [Tooltip("If it is farther than this from the sub when picking a maneuver, it always cuts the sub off " +
                 "(comes back). Keep it smaller than the Lose Interest Range in the worm's data.")]
        [SerializeField] private float returnDistance = 14f;

        [Header("Worm movement")]
        [Tooltip("How fast the worm circles while it hasn't noticed the sub, in degrees per second.")]
        [SerializeField] private float idleTurnSpeed = 20f;

        [Tooltip("Speed while it hasn't noticed the sub, as a fraction of its normal speed (0.4 = 40%).")]
        [SerializeField] private float idleSpeedFactor = 0.4f;

        [Tooltip("Distance between the centers of two neighboring parts, measured along the path, in units.")]
        [SerializeField] private float segmentSpacing = 1.6f;

        [Tooltip("Which way the worm art points before rotation, in degrees. 0 = right, 90 = up.")]
        [SerializeField] private float artAngle = 0f;

        [Header("Worm on the rope (only looks)")]
        [Tooltip("How far the tail swings to the sides under full rope load, in units. The head swings less.")]
        [SerializeField] private float swingSize = 0.5f;

        [Tooltip("How many swings per second while it fights.")]
        [SerializeField] private float swingSpeed = 1.2f;

        [Tooltip("How much harder it thrashes just before a move hits. 1 = swings twice as wide and twice as fast.")]
        [SerializeField] private float warningThrash = 1f;

        [Tooltip("How far the body whips at the biggest kick, in units. Smaller moments scale it down.")]
        [SerializeField] private float kickWhip = 0.8f;

        // How far apart the recorded points of the head's path are. Smaller = smoother curves.
        private const float TrailPointSpacing = 0.1f;

        // How much a swing lags from one part to the next, in radians. Makes the wave run from head to tail.
        private const float SwingWaveStep = 1.4f;

        // How much the head swings, compared to the tail. A swimming snake leads with a calm head.
        private const float HeadSwing = 0.35f;

        // On the rope: how fast the worm turns to point away from the sub, in degrees per second.
        private const float TugTurnSpeed = 180f;

        // On the rope: how fast the worm straightens out after it is hooked, per second. 3 = in a third of a second.
        private const float TugStraightenSpeed = 3f;

        // While tired: how much of the swing is left, and how much of its speed.
        private const float TiredSwing = 0.25f;
        private const float TiredSwingSpeed = 0.4f;

        private Rigidbody2D[] segments;          // the parts behind the head, in order (body..., tail)
        private SpriteRenderer[] partRenderers;  // the art of every part, head first
        private readonly List<Vector2> trail = new List<Vector2>();  // the head's past positions, newest first
        private float headingAngle;              // the direction the head is swimming, in degrees (0 = right)

        private Maneuver maneuver;
        private float maneuverTimer;             // seconds left in the current maneuver
        private float turnDirection = 1f;        // +1 = counterclockwise, -1 = clockwise (Loop, Encircle)

        private bool movingAsOnePiece;           // On the rope: the parts are placed by TugMovement, not the trail
        private Vector2[] tugStartShape;         // On the rope: where each part sat when hooked, from the hooked part
        private float tugStraightness;           // On the rope: 0 = still the hooked shape, 1 = a straight line
        private float tugAngle;                  // On the rope: the way the body points, hook to head, in degrees
        private int hookedPart;                  // On the rope: which part the claw holds (0 = the head)
        private Vector2 hookSwing;               // how far the swing moves the hooked part's art (the rope's end)
        private Vector3[] artPositions;          // where each part's art normally sits on its part, head first
        private Vector2[] swungPositions;        // where each part's art is drawn this frame, head first
        private float swingPhase;                // how far the swing wave has run, in radians

        // ---------------------------------------------------------------- Unity events

        protected override void Awake()
        {
            base.Awake(); // Finds the head as "body" (the first Rigidbody2D in the hierarchy).

            // All parts in hierarchy order: [0] is the head, the rest follow it.
            Rigidbody2D[] parts = GetComponentsInChildren<Rigidbody2D>();
            segments = new Rigidbody2D[parts.Length - 1];
            tugStartShape = new Vector2[parts.Length];
            partRenderers = new SpriteRenderer[parts.Length];
            artPositions = new Vector3[parts.Length];
            swungPositions = new Vector2[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                partRenderers[i] = parts[i].GetComponentInChildren<SpriteRenderer>();
                artPositions[i] = partRenderers[i].transform.localPosition;
                if (i > 0)
                {
                    segments[i - 1] = parts[i];
                }
            }

            SetDrawingOrder();
            RestartTrail();
        }

        protected override void FixedUpdate()
        {
            base.FixedUpdate(); // The AI decides and moves the head.

            if (IsTugged())
            {
                return; // On the rope TugMovement moves the whole worm.
            }
            if (movingAsOnePiece)
            {
                RestartTrail(); // The tug of war just ended: follow the head again from where the parts are now.
            }

            RecordTrail();
            MoveSegments();
        }

        // ---------------------------------------------------------------- Head movement (overrides)

        // While it has noticed the sub: run the current maneuver, and pick a new one when it ends.
        protected override void ChaseMovement(Vector2 toSub)
        {
            maneuverTimer -= Time.fixedDeltaTime;
            if (maneuverTimer <= 0f)
            {
                StartNextManeuver(toSub);
            }

            UpdateManeuver(toSub);
            MoveToward(AngleToDirection(headingAngle) * data.moveSpeed);
        }

        // A worm never stops: while idle it cruises slowly in a wide circle.
        protected override void IdleMovement()
        {
            headingAngle += idleTurnSpeed * Time.fixedDeltaTime;
            MoveToward(AngleToDirection(headingAngle) * data.moveSpeed * idleSpeedFactor);
        }

        // A train doesn't bounce off what it hits: it keeps going.
        protected override void RecoilAfterAttack(Vector2 pushDirection)
        {
        }

        // On the rope the hooked part moves exactly as the duel wants, and the rest of the worm lines up behind it in
        // a straight line with the head away from the sub, turning as the sub moves around.
        // Following the head's trail doesn't work here: the duel moves back and forth along one line, so the trail
        // folds back on itself and the core would move the other way.
        protected override void TugMovement(Vector2 velocity)
        {
            if (!movingAsOnePiece)
            {
                StartMovingAsOnePiece();
            }

            float step = Time.fixedDeltaTime;
            Vector2 hookNext = GetPartBody(hookedPart).position + velocity * step;

            if (Submarine.Current != null)
            {
                Vector2 awayFromSub = hookNext - (Vector2)Submarine.Current.transform.position;
                tugAngle = Mathf.MoveTowardsAngle(tugAngle, DirectionToAngle(awayFromSub), TugTurnSpeed * step);
            }
            tugStraightness = Mathf.MoveTowards(tugStraightness, 1f, TugStraightenSpeed * step);

            Vector2 towardHead = AngleToDirection(tugAngle);
            for (int i = 0; i < partRenderers.Length; i++)
            {
                Vector2 onLine = towardHead * (segmentSpacing * (hookedPart - i));
                Vector2 target = hookNext + Vector2.Lerp(tugStartShape[i], onLine, tugStraightness);

                if (i == 0)
                {
                    body.linearVelocity = (target - body.position) / step; // The head is the only Dynamic part.
                }
                else
                {
                    segments[i - 1].MovePosition(target);
                }
            }
        }

        // After extraction: turn instantly and swim straight away (the body follows as usual).
        protected override void FleeMovement(Vector2 direction)
        {
            headingAngle = DirectionToAngle(direction);
            base.FleeMovement(direction);
        }

        // ---------------------------------------------------------------- Maneuvers

        // Picks the next maneuver at random and does its one-time setup (instant turns happen here).
        private void StartNextManeuver(Vector2 toSub)
        {
            maneuverTimer = Random.Range(minManeuverTime, maxManeuverTime);
            turnDirection = RandomSign();

            if (toSub.magnitude > returnDistance)
            {
                maneuver = Maneuver.CutOff; // Too far away: come back across the sub's path.
            }
            else
            {
                maneuver = (Maneuver)Random.Range(0, 6); // Any of the 6 maneuvers, equally likely.
            }

            if (maneuver == Maneuver.SnapTurn)
            {
                headingAngle += turnDirection * Random.Range(45f, 135f);
            }
            else if (maneuver == Maneuver.CutOff)
            {
                headingAngle = DirectionToAngle(PredictedSubPosition() - body.position);
            }
            else if (maneuver == Maneuver.Leave)
            {
                headingAngle = DirectionToAngle(-toSub) + Random.Range(-30f, 30f);
            }
        }

        // Steering that continues during the maneuver. Straight, SnapTurn, CutOff and Leave
        // just keep the heading they got when they started.
        private void UpdateManeuver(Vector2 toSub)
        {
            if (maneuver == Maneuver.Loop)
            {
                headingAngle += turnDirection * loopTurnSpeed * Time.fixedDeltaTime;
            }
            else if (maneuver == Maneuver.Encircle)
            {
                // Swim sideways around the sub, and steer in or out to stay at encircleRadius.
                Vector2 sideways = new Vector2(-toSub.y, toSub.x).normalized * turnDirection;
                float tooFar = Mathf.Clamp((toSub.magnitude - encircleRadius) / encircleRadius, -1f, 1f);
                Vector2 wanted = sideways + toSub.normalized * tooFar;
                headingAngle = DirectionToAngle(wanted);
            }
        }

        // Where the sub will be in cutOffLeadTime seconds if it keeps moving the same way.
        private Vector2 PredictedSubPosition()
        {
            Submarine sub = Submarine.Current;
            return (Vector2)sub.transform.position + sub.GetVelocity() * cutOffLeadTime;
        }

        // ---------------------------------------------------------------- Segments (the train cars)

        // Starts the trail through where the parts are now, so nothing jumps, and points the head away from the
        // first body part. Used when the worm appears and when a tug of war ends.
        private void RestartTrail()
        {
            movingAsOnePiece = false;

            trail.Clear();
            for (int i = 0; i < segments.Length; i++)
            {
                trail.Add(segments[i].position);
            }

            if (segments.Length > 0)
            {
                headingAngle = DirectionToAngle(body.position - segments[0].position);
            }
        }

        // Finds the part the claw holds and remembers the worm's shape, so it can straighten out smoothly from there.
        // Called on the first step of a tug of war.
        private void StartMovingAsOnePiece()
        {
            movingAsOnePiece = true;

            hookedPart = 0;
            Transform core = GetTugCore();
            for (int i = 0; i < segments.Length; i++)
            {
                if (core != null && core.IsChildOf(segments[i].transform))
                {
                    hookedPart = i + 1;
                }
            }

            Vector2 hook = GetPartBody(hookedPart).position;
            for (int i = 0; i < partRenderers.Length; i++)
            {
                tugStartShape[i] = GetPartBody(i).position - hook;
            }

            tugStraightness = 0f;
            tugAngle = headingAngle;
            if (segments.Length > 0)
            {
                tugAngle = DirectionToAngle(body.position - segments[0].position);
            }
        }

        // A part's physics body. 0 = the head.
        private Rigidbody2D GetPartBody(int part)
        {
            if (part == 0)
            {
                return body;
            }
            return segments[part - 1];
        }

        // Adds the head's position to the trail each time it has moved far enough,
        // and forgets the part of the trail that is behind the tail.
        private void RecordTrail()
        {
            if (segments.Length == 0)
            {
                return;
            }

            if (Vector2.Distance(body.position, trail[0]) >= TrailPointSpacing)
            {
                trail.Insert(0, body.position);
            }

            float neededLength = segmentSpacing * segments.Length;
            float length = Vector2.Distance(body.position, trail[0]);
            for (int i = 1; i < trail.Count; i++)
            {
                if (length > neededLength)
                {
                    trail.RemoveRange(i, trail.Count - i); // Everything from here on is behind the tail.
                    break;
                }
                length += Vector2.Distance(trail[i - 1], trail[i]);
            }
        }

        // Places every part on the trail, segmentSpacing behind the part in front of it,
        // and turns every part's art to face along the path.
        private void MoveSegments()
        {
            for (int i = 0; i < segments.Length; i++)
            {
                Vector2 position = PointBehindHead(segmentSpacing * (i + 1));
                Vector2 partInFront = PointBehindHead(segmentSpacing * i); // For the first part: the head.

                segments[i].MovePosition(position);
                FaceDirection(partRenderers[i + 1], partInFront - position);
            }

            FaceDirection(partRenderers[0], AngleToDirection(headingAngle));
        }

        // The point on the trail that is "distance" units behind the head, measured along the path.
        private Vector2 PointBehindHead(float distance)
        {
            Vector2 from = body.position;
            for (int i = 0; i < trail.Count; i++)
            {
                Vector2 to = trail[i];
                float step = Vector2.Distance(from, to);
                if (step >= distance && step > 0f)
                {
                    return Vector2.Lerp(from, to, distance / step); // The point lies on this piece of the trail.
                }
                distance -= step;
                from = to;
            }
            return from; // Trail too short (e.g. just spawned): stay at its end.
        }

        // ---------------------------------------------------------------- Visuals

        // The head keeps the Order in Layer set on it in the prefab; every following part is drawn
        // one step lower, so the head is on top and the parts overlap like scales.
        // To move the whole worm in front of / behind other things, change only the head's Order in Layer.
        private void SetDrawingOrder()
        {
            int headOrder = partRenderers[0].sortingOrder;
            for (int i = 0; i < partRenderers.Length; i++)
            {
                partRenderers[i].sortingOrder = headOrder - i;
            }
        }

        // On the rope the worm swims like a snake: a wave runs from head to tail, the head calm and the tail swinging
        // widest. It thrashes before a move, whips at a kick and goes limp when tired. Only the art moves (and the
        // rope's end with it, see GetHookArtOffset), so the core and the fight don't feel it.
        protected override void PoseTugArt(bool tugged, float warning, float strain, float tiredness, float kick)
        {
            int partCount = partRenderers.Length;
            if ((!tugged && kick <= 0f) || partCount < 2)
            {
                for (int i = 0; i < partCount; i++)
                {
                    partRenderers[i].transform.localPosition = artPositions[i]; // Put the art back.
                }
                hookSwing = Vector2.zero;
                return;
            }

            float thrash = 1f;
            float size = kickWhip * kick;
            if (tugged)
            {
                thrash = 1f + warningThrash * warning;
                float fight = strain * (1f - tiredness) + TiredSwing * tiredness;
                size += swingSize * fight * thrash;
            }
            float speed = swingSpeed * thrash * Mathf.Lerp(1f, TiredSwingSpeed, tiredness);
            swingPhase += speed * Mathf.PI * 2f * Time.deltaTime;

            for (int i = 0; i < partCount; i++)
            {
                Vector2 sideways = Vector2.Perpendicular(GetBodyDirection(i)).normalized;
                float reach = Mathf.Lerp(HeadSwing, 1f, i / (partCount - 1f));  // calm head, wide tail
                float wave = Mathf.Sin(swingPhase - i * SwingWaveStep);
                Vector2 offset = sideways * (size * reach * wave);

                Transform art = partRenderers[i].transform;
                art.localPosition = artPositions[i] + art.parent.InverseTransformVector(offset);
                swungPositions[i] = (Vector2)GetPartPosition(i) + offset;
                if (i == hookedPart)
                {
                    hookSwing = offset;
                }
            }

            // Turn each part along the swung body, so it stays one smooth curve.
            for (int i = 0; i < partCount; i++)
            {
                int front = Mathf.Max(i - 1, 0);
                FaceDirection(partRenderers[i], swungPositions[front] - swungPositions[front + 1]);
            }
        }

        // The rope's end swings along with the hooked part's art.
        protected override Vector3 GetHookArtOffset()
        {
            return hookSwing;
        }

        // Where a part is this frame (smoothed between physics steps). 0 = the head.
        private Vector3 GetPartPosition(int part)
        {
            if (part == 0)
            {
                return body.transform.position;
            }
            return segments[part - 1].transform.position;
        }

        // The way a part points along the body, toward the head. The head points away from the first body part.
        private Vector2 GetBodyDirection(int part)
        {
            int front = Mathf.Max(part - 1, 0);
            return GetPartPosition(front) - GetPartPosition(front + 1);
        }

        // Rotates a part's art to point in a direction. The art is never flipped
        // (moving left, it is simply rotated upside down).
        private void FaceDirection(SpriteRenderer part, Vector2 direction)
        {
            if (direction.sqrMagnitude < 0.0001f)
            {
                return; // Not moving: keep the current rotation.
            }

            part.transform.rotation = Quaternion.Euler(0f, 0f, DirectionToAngle(direction) - artAngle);
        }

        // ---------------------------------------------------------------- Helpers

        // (1, 0) = 0 degrees, (0, 1) = 90, (-1, 0) = 180, (0, -1) = -90.
        private static float DirectionToAngle(Vector2 direction)
        {
            return Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        }

        private static Vector2 AngleToDirection(float angle)
        {
            float radians = angle * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
        }

        // +1 or -1, 50/50.
        private static float RandomSign()
        {
            if (Random.value < 0.5f)
            {
                return -1f;
            }
            return 1f;
        }
    }
}
