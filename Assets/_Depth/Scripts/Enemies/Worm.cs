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
    ///               It swims through walls; only a stunned or extracted (sinking) worm stays out of them (see the Walls section).
    ///               After extraction it goes limp, cracks apart, and every part sinks and crumbles on its own
    ///               (see the Falling apart section).
    ///   - Segments: every body part follows EXACTLY the path the head took, like train cars on a track.
    ///               This works by recording the head's path (the "trail") and placing each part a fixed
    ///               distance back along it.
    ///   - Drawing:  the head is drawn on top, each following part one step lower (set automatically).
    ///   - On the rope: the worm lines up behind the part the claw holds, its head away from the sub, and its art
    ///               swims like a snake. The rope's end swings along; the core itself, and so the fight, doesn't.
    ///               For a charge and big turns it swims a path: a short curve into a straight line at the target.
    ///               The head leads and the body follows its trail.
    /// Hitting any part counts as hitting the worm. A worm can have weak points (Core) on several parts;
    /// latching onto any of them works.
    ///
    /// Prefab setup (the head MUST be the first child; any number of parts after it):
    ///   Worm            Worm component (Data assigned), Sorting Group. No Rigidbody2D here.
    ///   ├── Head        Layer Enemy. Rigidbody2D Kinematic (Gravity 0, Freeze Rotation Z, Interpolate, Continuous),
    ///   │               CircleCollider2D. The code makes it Dynamic only while stunned (see the Walls section).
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

        [Tooltip("When stunned inside a wall (it swims through walls), how fast it glides on until the whole worm is " +
                 "out of the rock, in units per second. It turns toward the sub while it does.")]
        [SerializeField] private float stunnedEscapeSpeed = 3f;

        [Header("Worm falling apart (after extraction, only looks)")]
        [Tooltip("Seconds the dead worm sags as one body before it cracks apart.")]
        [Min(0.01f)]
        [SerializeField] private float limpTime = 0.5f;

        [Tooltip("How far the middle of the body droops while it sags, in units.")]
        [SerializeField] private float limpSag = 0.4f;

        [Tooltip("How fast the parts drift apart when it cracks, in units per second. They slow down in the water.")]
        [SerializeField] private float crackSpread = 0.6f;

        [Tooltip("The fastest a part tumbles once cracked, in degrees per second (each part picks its own).")]
        [SerializeField] private float crackSpin = 60f;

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

        // On the rope, swimming: the radius of the head's curve, in units. 0.65 = a half turn 1.3 units wide.
        private const float SwimTurnRadius = 0.65f;

        // On the rope, swimming: the head's speed along the curve, in units per second.
        // 3 = a half turn (about 2 units of curve) in about 0.7 seconds, the charge's wind-up.
        private const float SwimBendSpeed = 3f;

        // On the rope, swimming at a target (aiming a charge) once on the straight line: it keeps creeping forward
        // at this speed (units per second) instead of stopping, so the turn flows into the charge.
        private const float SwimCreepSpeed = 1.5f;

        // On the rope, swimming: how quickly the head changes speed, in units per second, per second.
        // 60 = from creeping to a 12 units per second charge in about a sixth of a second.
        private const float SwimAcceleration = 60f;

        // On the rope, swimming away from the sub: how far ahead the made-up target lies, in units.
        private const float FarAway = 50f;

        // On the rope: a turn bigger than this (degrees) is swum like a snake instead of turning around the middle.
        private const float BigTurnAngle = 90f;

        // On the rope: once it faces within this many degrees of away from the sub, it lines up again.
        private const float LinedUpAngle = 20f;

        // On the rope: how fast the worm straightens out after it is hooked, per second. 3 = in a third of a second.
        private const float TugStraightenSpeed = 3f;

        // While tired: how much of the swing is left, and how much of its speed.
        private const float TiredSwing = 0.25f;
        private const float TiredSwingSpeed = 0.4f;

        // The layer of the rock (see the Walls section).
        private const string WallsLayerName = "Walls";

        // On the rope and falling apart: how close a part may come to the rock before it stops, in units.
        private const float WallContactGap = 0.02f;

        // Falling apart: how much the ends are drawn in while it sags, as a share of Limp Sag.
        private const float LimpDrawIn = 0.25f;

        // Falling apart: how quickly the parts' drift slows down in the water, in units per second, per second.
        private const float CrackDriftDrag = 0.8f;

        // Falling apart: each part sinks up to this share faster or slower than Sink Speed (0.3 = 70% to 130%).
        private const float SinkSpeedSpread = 0.3f;

        private Rigidbody2D[] segments;          // the parts behind the head, in order (body..., tail)
        private Collider2D[] partColliders;      // every part's own collider, head first (not the cores)
        private int wallMask;                    // the Walls layer, for IsAnyPartInWall
        private readonly List<RaycastHit2D> wallHits = new List<RaycastHit2D>();   // CastToWall's results

        // Falling apart (after extraction), one entry per part, head first.
        private float sinkTime;                  // seconds since extraction
        private bool cracked;                    // past the limp: every part is on its own
        private Vector2 fallCenter;              // the middle of the worm when it was extracted
        private Vector2[] partDrift;             // how fast it drifts apart, slowing in the water
        private float[] partSink;                // how fast it sinks right now
        private float[] partSinkFactor;          // its own share of Sink Speed (a little faster or slower)
        private float[] partSpin;                // how fast its art tumbles, in degrees per second
        private SpriteRenderer[] partRenderers;  // the art of every part, head first
        private readonly List<Vector2> trail = new List<Vector2>();  // the head's past positions, newest first
        private float headingAngle;              // the direction the head is swimming, in degrees (0 = right)

        private Maneuver maneuver;
        private float maneuverTimer;             // seconds left in the current maneuver
        private float turnDirection = 1f;        // +1 = counterclockwise, -1 = clockwise (Loop, Encircle)

        private bool movingAsOnePiece;           // On the rope, lined up: the parts are placed in a line, not the trail
        private bool swimmingOnRope;             // On the rope, swimming: the head swims and the body follows the trail
        private float swimSpeed;                 // On the rope, swimming: how fast the head swims, in units per second
        private bool swimAiming;                 // On the rope, swimming: is the current path at a phase's aim point?
        private float turnSide;                  // On the rope, swimming: the curve's side, +1 = left, -1 = right, 0 = not chosen
        private bool onStraightPart;             // On the rope, swimming: done with the curve, on the straight line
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
            partColliders = new Collider2D[parts.Length];
            artPositions = new Vector3[parts.Length];
            swungPositions = new Vector2[parts.Length];
            wallMask = LayerMask.GetMask(WallsLayerName);
            for (int i = 0; i < parts.Length; i++)
            {
                partColliders[i] = parts[i].GetComponent<Collider2D>();   // on the part itself, not its Core child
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

            if (IsTugged() || IsSinking())
            {
                return; // On the rope TugMovement moves the whole worm; after extraction SinkMovement does.
            }
            if (movingAsOnePiece)
            {
                RestartTrail(); // The tug of war just ended: follow the head again from where the parts are now.
            }
            swimmingOnRope = false; // Ended while swimming: the trail is already right.

            RecordTrail();
            MoveSegments(false); // Swimming free: through walls.
        }

        // ---------------------------------------------------------------- Walls
        //
        // A worm swims THROUGH walls (team decision: its maneuvers look good that way, and bumping along rock
        // would look stupid). That works because the head is Kinematic, which walls don't stop. Once stunned, it
        // stays out of rock until it dies (team decision), or its core can't be reached (the claw hits the wall
        // first) and the tug would drag it through rock:
        //   - stunned with any part in a wall: it keeps gliding, Kinematic, turning toward the sub (who is in open
        //     water), until the whole worm is out of the rock;
        //   - stunned and clear: the head is Dynamic, so hits push it around but walls stop it, and the body
        //     follows the head's path, so it stays out too;
        //   - on the rope: every part is Kinematic and placed exactly (walls and the sub mustn't shove it), so it
        //     checks the walls itself (LimitMoveByWalls): a part stops at rock and slides along it. The duel's bar
        //     still counts a pull into a wall (TugDuel);
        //   - falling apart after extraction: every part stops on rock (MovePartUnlessWall).
        // A part that is already inside rock (e.g. hooked while still gliding out) moves freely, so it can get out.

        // Sets whether walls stop the head: Kinematic passes through them, Dynamic is stopped.
        private void SetHeadPassesWalls(bool passesWalls)
        {
            RigidbodyType2D wanted = passesWalls ? RigidbodyType2D.Kinematic : RigidbodyType2D.Dynamic;
            if (body.bodyType != wanted)
            {
                body.bodyType = wanted;
            }
        }

        // Is any part of the worm (head, body, tail) inside a wall? Its collider is checked a little smaller than it
        // is, so a part just brushing the rock doesn't count.
        private bool IsAnyPartInWall()
        {
            for (int i = 0; i < partColliders.Length; i++)
            {
                if (IsPartInWall(i))
                {
                    return true;
                }
            }
            return false;
        }

        // Is this part (0 = the head) inside a wall? Checked a little smaller than it is, like IsAnyPartInWall.
        private bool IsPartInWall(int part)
        {
            Bounds bounds = partColliders[part].bounds;
            return Physics2D.OverlapCircle(bounds.center, bounds.extents.x * 0.8f, wallMask) != null;
        }

        // How much of "move" a part (0 = the head) can make without going into rock: all of it if the way is clear
        // or the part is already inside rock (so it can get out); otherwise up to the wall, then the rest of the
        // move slides along the wall. Returns the move to make, in units.
        private Vector2 LimitMoveByWalls(int part, Vector2 move)
        {
            if (move.sqrMagnitude <= 0f || IsPartInWall(part))
            {
                return move;
            }

            float hitDistance;
            Vector2 wallNormal;
            if (!CastToWall(part, move, out hitDistance, out wallNormal))
            {
                return move;
            }

            Vector2 upToWall = move.normalized * Mathf.Max(0f, hitDistance - WallContactGap);
            Vector2 rest = move - upToWall;
            Vector2 slide = rest - Vector2.Dot(rest, wallNormal) * wallNormal; // Only the part along the wall.
            if (CastToWall(part, slide, out hitDistance, out wallNormal))
            {
                slide = slide.normalized * Mathf.Max(0f, hitDistance - WallContactGap); // A corner: up to it.
            }
            return upToWall + slide;
        }

        // Would this part (0 = the head) run into rock if it moved by "move"? Only rock it moves INTO counts, not
        // rock it is moving away from. Returns true if it would, with how far it gets ("hitDistance") and which
        // way the rock's surface faces ("wallNormal").
        private bool CastToWall(int part, Vector2 move, out float hitDistance, out Vector2 wallNormal)
        {
            hitDistance = move.magnitude;
            wallNormal = Vector2.zero;
            if (hitDistance <= 0f)
            {
                return false;
            }

            Vector2 direction = move / hitDistance;
            ContactFilter2D onlyWalls = new ContactFilter2D();
            onlyWalls.SetLayerMask(wallMask);
            onlyWalls.useTriggers = false;
            int hits = partColliders[part].Cast(direction, onlyWalls, wallHits, hitDistance + WallContactGap);
            for (int i = 0; i < hits; i++)
            {
                if (Vector2.Dot(direction, wallHits[i].normal) < 0f)
                {
                    hitDistance = wallHits[i].distance;
                    wallNormal = wallHits[i].normal;
                    return true;
                }
            }
            return false;
        }

        // Stunned: glide out of any wall first (see the Walls section above), then lie limp like any enemy.
        protected override void StunnedMovement()
        {
            if (!IsAnyPartInWall())
            {
                SetHeadPassesWalls(false);
                base.StunnedMovement();
                return;
            }

            SetHeadPassesWalls(true);
            if (Submarine.Current != null)
            {
                Vector2 toSub = (Vector2)Submarine.Current.transform.position - body.position;
                headingAngle = Mathf.MoveTowardsAngle(headingAngle, DirectionToAngle(toSub),
                    loopTurnSpeed * Time.fixedDeltaTime);
            }
            body.linearVelocity = AngleToDirection(headingAngle) * stunnedEscapeSpeed;
        }

        // ---------------------------------------------------------------- Head movement (overrides)

        // While it has noticed the sub: run the current maneuver, and pick a new one when it ends.
        protected override void ChaseMovement(Vector2 toSub)
        {
            SetHeadPassesWalls(true);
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
            SetHeadPassesWalls(true);
            headingAngle += idleTurnSpeed * Time.fixedDeltaTime;
            MoveToward(AngleToDirection(headingAngle) * data.moveSpeed * idleSpeedFactor);
        }

        // A train doesn't bounce off what it hits: it keeps going.
        protected override void RecoilAfterAttack(Vector2 pushDirection)
        {
        }

        // On the rope the worm moves in one of two ways:
        //   - Lined up: the hooked part moves exactly as the duel wants, and the rest of the worm lines up behind it
        //     in a straight line with the head away from the sub, turning slowly as the sub moves around.
        //     Following the head's trail doesn't work here: the duel moves back and forth along one line, so the
        //     trail folds back on itself and the core would move the other way.
        //   - Swimming: while the phase aims at a point (a charge), and for a big turn. The head swims a path, a
        //     short curve that runs smoothly into a straight line at the target, and the body follows its trail.
        //     The duel still measures the real core, wherever the trail takes it.
        // It lines up again once it no longer aims and faces away from the sub.
        protected override void TugMovement(Vector2 velocity, bool aiming, Vector2 aimPoint)
        {
            SetHeadPassesWalls(true); // The duel places the worm exactly; walls and the sub mustn't shove the head.
                                      // It checks the walls itself instead (LimitMoveByWalls).
            if (!movingAsOnePiece && !swimmingOnRope)
            {
                StartMovingAsOnePiece(); // The first step of a tug of war.
            }

            Vector2 awayFromSub = AngleToDirection(tugAngle);
            if (Submarine.Current != null)
            {
                awayFromSub = GetPartBody(hookedPart).position - (Vector2)Submarine.Current.transform.position;
            }

            if (swimmingOnRope)
            {
                if (!aiming && GetTurnLeft(headingAngle, awayFromSub) < LinedUpAngle)
                {
                    StartMovingAsOnePiece(); // Turned around: line up again.
                }
            }
            else if (aiming || GetTurnLeft(tugAngle, awayFromSub) > BigTurnAngle)
            {
                StartSwimmingOnRope();
            }

            if (!swimmingOnRope)
            {
                LineUpOnRope(velocity, awayFromSub);
                return;
            }

            if (aiming != swimAiming)
            {
                swimAiming = aiming; // A new target (e.g. the charge ended): plan a new curve.
                StartNewSwimPath();
            }
            Vector2 target = aimPoint;
            if (!aiming)
            {
                target = body.position + awayFromSub.normalized * FarAway; // Not a point, just a direction.
            }
            SwimOnRope(velocity, target, aiming);
        }

        // Lined up: the hooked part moves by the duel's velocity, the rest lines up behind it toward "wanted".
        // Every part stops at rock (LimitMoveByWalls), the hooked part first, so the rest line up behind where it
        // really gets to.
        private void LineUpOnRope(Vector2 velocity, Vector2 wanted)
        {
            float step = Time.fixedDeltaTime;
            Vector2 hookMove = LimitMoveByWalls(hookedPart, velocity * step);
            Vector2 hookNext = GetPartBody(hookedPart).position + hookMove;

            tugAngle = Mathf.MoveTowardsAngle(tugAngle, DirectionToAngle(wanted), TugTurnSpeed * step);
            tugStraightness = Mathf.MoveTowards(tugStraightness, 1f, TugStraightenSpeed * step);

            Vector2 towardHead = AngleToDirection(tugAngle);
            for (int i = 0; i < partRenderers.Length; i++)
            {
                Vector2 onLine = towardHead * (segmentSpacing * (hookedPart - i));
                Vector2 target = hookNext + Vector2.Lerp(tugStartShape[i], onLine, tugStraightness);
                Rigidbody2D partBody = GetPartBody(i);
                Vector2 move = i == hookedPart ? hookMove : LimitMoveByWalls(i, target - partBody.position);

                if (i == 0)
                {
                    body.linearVelocity = move / step; // The head moves by its velocity; the other parts are placed.
                }
                else
                {
                    partBody.MovePosition(partBody.position + move);
                }
            }
        }

        // Swimming: the head swims its path to "target" and the body follows its trail.
        //
        //       ___
        //      /   \  <- head        The path: a curve of radius SwimTurnRadius (a snake can't turn on the spot),
        //     |     \___ body        then a straight line that leaves the curve exactly where it points at the
        //      \________________ target    target, so the two join without a corner.
        //
        // It swims the curve at SwimBendSpeed. On the line it takes the duel's speed when that points ahead (the
        // charge), and while aiming it never stops: it creeps on, so the turn flows into the charge.
        // Its speed always changes smoothly. It can't swim backward.
        private void SwimOnRope(Vector2 velocity, Vector2 target, bool aiming)
        {
            float step = Time.fixedDeltaTime;
            Vector2 ahead = AngleToDirection(headingAngle);
            float turnLeft = GetPathTurnLeft(target);
            if (Mathf.Abs(turnLeft) < 1f)
            {
                onStraightPart = true;
            }

            float wantedSpeed = Mathf.Max(Vector2.Dot(velocity, ahead), 0f);
            if (Mathf.Abs(turnLeft) >= 1f)
            {
                wantedSpeed = Mathf.Max(wantedSpeed, SwimBendSpeed);
            }
            else if (aiming)
            {
                wantedSpeed = Mathf.Max(wantedSpeed, SwimCreepSpeed);
            }
            swimSpeed = Mathf.MoveTowards(swimSpeed, wantedSpeed, SwimAcceleration * step);

            // Along the curve the head turns by the distance it swims divided by the radius.
            float maxTurn = swimSpeed * step / SwimTurnRadius * Mathf.Rad2Deg;
            float turn = Mathf.Clamp(turnLeft, -maxTurn, maxTurn);
            headingAngle += turn * 0.5f;
            Vector2 move = AngleToDirection(headingAngle) * (swimSpeed * step); // Along the middle of this bit of curve.
            body.linearVelocity = LimitMoveByWalls(0, move) / step;             // Stops at rock, slides along it.
            headingAngle += turn * 0.5f;

            RecordTrail();
            MoveSegments(true); // The body follows the head's trail, and stops at rock too.
        }

        // How far the head still has to turn along its curve before it is on the straight line to "target", in
        // degrees: + = counterclockwise, - = clockwise, 0 = already on the line.
        private float GetPathTurnLeft(Vector2 target)
        {
            Vector2 head = body.position;
            Vector2 ahead = AngleToDirection(headingAngle);
            Vector2 toTarget = target - head;
            float cross = ahead.x * toTarget.y - ahead.y * toTarget.x; // + = the target is to the left

            if (onStraightPart)
            {
                if (Vector2.Dot(toTarget, ahead) < SwimTurnRadius * 2f)
                {
                    return 0f; // At or past the target: carry straight on (a charge's overshoot).
                }
                turnSide = Mathf.Sign(cross); // On the line: small corrections to either side.
            }
            else if (turnSide == 0f)
            {
                // The side of the curve is chosen once. Straight behind: either side.
                turnSide = Mathf.Sign(cross);
                if (Mathf.Abs(cross) < 0.1f * toTarget.magnitude)
                {
                    turnSide = RandomSign();
                }
            }

            Vector2 center = head + Vector2.Perpendicular(ahead) * (turnSide * SwimTurnRadius);
            Vector2 centerToTarget = target - center;
            float distance = centerToTarget.magnitude;
            if (distance <= SwimTurnRadius * 1.01f)
            {
                return 0f; // The target is inside the curve: no line can reach it, so swim on until it can.
            }

            // Where the line leaves the curve: the point on the circle whose direction points at the target.
            float headAngle = DirectionToAngle(head - center);
            float leaveAngle = DirectionToAngle(centerToTarget)
                               - turnSide * Mathf.Acos(SwimTurnRadius / distance) * Mathf.Rad2Deg;
            float sweep = Mathf.Repeat((leaveAngle - headAngle) * turnSide, 360f);
            if (sweep > 340f)
            {
                sweep = 0f; // Just past the leaving point (rounding): it is on the line.
            }
            return sweep * turnSide;
        }

        // Starts swimming from where the parts are now: the trail goes through them, the head points away from them.
        private void StartSwimmingOnRope()
        {
            RestartTrail();
            swimmingOnRope = true;
            swimSpeed = 0f; // It was lined up and held almost still: it picks up speed from there.
            swimAiming = false;
            StartNewSwimPath();
        }

        // Forgets the old path: the next step plans a new curve from where the head is.
        private void StartNewSwimPath()
        {
            turnSide = 0f;
            onStraightPart = false;
        }

        // How far the worm still has to turn from "angle" to face "direction", in degrees (0 to 180).
        private static float GetTurnLeft(float angle, Vector2 direction)
        {
            return Mathf.Abs(Mathf.DeltaAngle(angle, DirectionToAngle(direction)));
        }

        // ---------------------------------------------------------------- Falling apart (after extraction)
        //
        // The dead worm doesn't swim any more, so its body no longer follows the head's trail. Two stages:
        //   1. Limp (Limp Time): it sags as one body, the middle drooping by Limp Sag and the ends drawn in a little,
        //      each part turned along the sagging curve so it still looks joined.
        //   2. Cracked: every part is on its own. It drifts apart (Crack Spread, slowing in the water), tumbles
        //      (up to Crack Spin), and sinks at its own speed (Sink Speed, a little faster or slower per part).
        // Enemy fades and ashes every part meanwhile (Fade Time counts from the extraction, limp included).
        // Every part is Kinematic and placed exactly, so this checks the walls itself: a part that is clear of rock
        // stops where it would hit a wall. A part the rope left inside rock just carries on.

        protected override void SinkMovement()
        {
            SetHeadPassesWalls(true);
            body.linearVelocity = Vector2.zero;
            float step = Time.fixedDeltaTime;

            if (sinkTime == 0f)
            {
                StartFallingApart();
            }
            sinkTime += step;

            if (sinkTime <= limpTime)
            {
                SagWhileLimp(step);
                return;
            }
            if (!cracked)
            {
                Crack();
            }

            for (int i = 0; i < partColliders.Length; i++)
            {
                partDrift[i] = Vector2.MoveTowards(partDrift[i], Vector2.zero, CrackDriftDrag * step);
                partSink[i] = Mathf.MoveTowards(partSink[i], data.sinkSpeed * partSinkFactor[i],
                    data.acceleration * step);

                Vector2 velocity = partDrift[i] + Vector2.down * partSink[i];
                if (!MovePartUnlessWall(i, velocity * step))
                {
                    partDrift[i] = Vector2.zero; // Resting on the rock.
                    partSink[i] = 0f;
                }
                partRenderers[i].transform.Rotate(0f, 0f, partSpin[i] * step); // Tumbles (only the art turns).
            }
        }

        // The moment of extraction: remembers the middle of the worm, for the sag and the crack.
        private void StartFallingApart()
        {
            int count = partColliders.Length;
            partDrift = new Vector2[count];
            partSink = new float[count];
            partSinkFactor = new float[count];
            partSpin = new float[count];

            fallCenter = Vector2.zero;
            for (int i = 0; i < count; i++)
            {
                fallCenter += GetPartBody(i).position;
            }
            fallCenter /= count;
            cracked = false;
        }

        // Limp: the middle parts droop the most, the ends are drawn in toward the middle, and each part turns to
        // face the part in front of it, so the body bends as one.
        private void SagWhileLimp(float step)
        {
            int count = partColliders.Length;
            float middle = (count - 1) * 0.5f;
            Vector2[] next = new Vector2[count];

            for (int i = 0; i < count; i++)
            {
                Rigidbody2D part = GetPartBody(i);
                float fromMiddle = middle > 0f ? Mathf.Abs(i - middle) / middle : 0f;   // 0 = the middle, 1 = an end
                float droop = 1f - fromMiddle * fromMiddle;

                Vector2 move = Vector2.down * (limpSag * droop / limpTime * step);
                Vector2 toCenter = fallCenter - part.position;
                if (toCenter.sqrMagnitude > 0.0001f)
                {
                    move += toCenter.normalized * (limpSag * LimpDrawIn * fromMiddle / limpTime * step);
                }

                next[i] = part.position;
                if (MovePartUnlessWall(i, move))
                {
                    next[i] += move;
                }
            }

            for (int i = 1; i < count; i++)
            {
                FaceDirection(partRenderers[i], next[i - 1] - next[i]);
            }
            if (count > 1)
            {
                FaceDirection(partRenderers[0], next[0] - next[1]);
            }
        }

        // The end of the limp: every part gets its own drift (away from the middle, plus a little at random), spin
        // and sinking speed.
        private void Crack()
        {
            cracked = true;
            for (int i = 0; i < partColliders.Length; i++)
            {
                Vector2 away = GetPartBody(i).position - fallCenter;
                if (away.sqrMagnitude < 0.01f)
                {
                    away = Random.insideUnitCircle; // The middle part: any way.
                }
                partDrift[i] = (away.normalized + Random.insideUnitCircle * 0.5f) * crackSpread;
                partSpin[i] = Random.Range(-crackSpin, crackSpin);
                partSinkFactor[i] = Random.Range(1f - SinkSpeedSpread, 1f + SinkSpeedSpread);
            }
        }

        // Moves one part (0 = the head) by "move", unless it is clear of rock and would hit a wall on the way.
        // Returns true if it moved.
        private bool MovePartUnlessWall(int part, Vector2 move)
        {
            float distance = move.magnitude;
            if (distance <= 0f)
            {
                return true;
            }

            float hitDistance;
            Vector2 wallNormal;
            if (!IsPartInWall(part) && CastToWall(part, move, out hitDistance, out wallNormal))
            {
                return false;
            }

            Rigidbody2D partBody = GetPartBody(part);
            partBody.MovePosition(partBody.position + move);
            return true;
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

        // Lines up on the rope: finds the part the claw holds and remembers the worm's shape, so it can straighten out
        // smoothly from there. Called on the first step of a tug of war, and after swimming a turn.
        private void StartMovingAsOnePiece()
        {
            movingAsOnePiece = true;
            swimmingOnRope = false;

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

        // Where the head will be after this physics step. The head moves by its velocity during the step, while the
        // other parts are placed (MovePosition) in the same step, so they are placed behind this point, not behind
        // where the head is now. Otherwise the head runs one step ahead: 0.24 units at a 12 units per second charge.
        private Vector2 GetHeadAfterStep()
        {
            return body.position + body.linearVelocity * Time.fixedDeltaTime;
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

            Vector2 head = GetHeadAfterStep();
            if (Vector2.Distance(head, trail[0]) >= TrailPointSpacing)
            {
                trail.Insert(0, head);
            }

            float neededLength = segmentSpacing * segments.Length;
            float length = Vector2.Distance(head, trail[0]);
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
        // stayOutOfWalls: true on the rope, where a part stops at rock instead (see the Walls section); false when
        // swimming free, through walls.
        private void MoveSegments(bool stayOutOfWalls)
        {
            for (int i = 0; i < segments.Length; i++)
            {
                Vector2 position = PointBehindHead(segmentSpacing * (i + 1));
                Vector2 partInFront = PointBehindHead(segmentSpacing * i); // For the first part: the head.

                if (stayOutOfWalls)
                {
                    position = segments[i].position + LimitMoveByWalls(i + 1, position - segments[i].position);
                }
                segments[i].MovePosition(position);
                FaceDirection(partRenderers[i + 1], partInFront - position);
            }

            FaceDirection(partRenderers[0], AngleToDirection(headingAngle));
        }

        // The point on the trail that is "distance" units behind the head, measured along the path.
        private Vector2 PointBehindHead(float distance)
        {
            Vector2 from = GetHeadAfterStep();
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
