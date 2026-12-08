using System.Collections.Generic;
using Depths.Combat;
using Depths.Player;
using Depths.World;
using UnityEngine;

namespace Depths.Enemies
{
    /// <summary>
    /// A creature that always walks on the rock. Everything else (stun meter, noticing the sub, attacking, colors)
    /// comes from Enemy. Only the movement is different:
    ///   - The rail: it walks along the outline of the wall it stands on (the points of the rock's collider), so it
    ///               can't fall off a corner or snag on a bump. Its feet face the rock and its back faces the water.
    ///               Parts of the outline that are buried under other rock (where two rooms' walls overlap) are
    ///               closed: it turns around there.
    ///   - Idle:     it patrols: walks a while, stops a moment, sometimes turns around.
    ///   - Noticed:  it stalks the sub. It doesn't walk straight at it: it picks a spot on its wall that keeps a
    ///               distance from the sub (a new random distance each time, inside Perch Distance), walks there at
    ///               full speed, stops a moment facing the sub, then picks again. If the sub moves so much that the
    ///               spot is no good any more, it picks a new one on the way. If the sub is far from its wall, it
    ///               goes to the spot closest to the sub.
    ///   - Leap:     standing at its spot, with its cooldown over and a clear shot, it leaps at the sub:
    ///                 1. Wind-up: it turns orange (Wind Up Color) while it aims at the sub as it moves.
    ///                 2. Aim lock: it turns red (Aimed Color); where the sub is now is where it flies.
    ///                 3. Flight: a straight line through that point, on until the line hits rock. That rock is where
    ///                    it lands, so it always lands on a wall. Its feet turn toward the landing on the way.
    ///                 4. Landing: that wall's outline is its new rail. It stops a moment (Land Pause), then stalks.
    ///               A clear shot: the sub is closer than Leap Range, no rock between them, and the line hits rock
    ///               within Leap Range (not through a door) at a spot that isn't buried. If the shot is gone when
    ///               the aim locks, it calls the leap off. It doesn't leap within Leap Cooldown of noticing the sub.
    ///   - Stunned:  on the wall it clings where it is, limp (team decision). Shot out of the air, it goes limp right
    ///               there: the flight stops, it drifts on a little and floats; walls stop it and hits push it.
    ///               When the stun wears off in open water, it flies straight to the nearest wall (the leap's flight,
    ///               without a wind-up: it isn't an attack, though touching it still hurts) and carries on.
    ///   - The sub:  it never bumps the sub, on the wall or in the air (team decision: a solid leaping crawler
    ///               carried the sub along with it). Its colliders ignore the Player layer, so the sub swims through
    ///               it. Instead it checks every physics step whether it overlaps the sub, and if so attacks like
    ///               any enemy (Enemy.TryAttack: damage, push away from its centre, attack cooldown, never while
    ///               stunned). A hit doesn't stop a leap. Weapon shots still hit it.
    ///   - Extraction (the Hook, both ways; team design):
    ///               stunned in the air, it is a free pull, like the fish and coral: the duel uses Air Tug Profile.
    ///               Stunned on the wall, it fights with the Tug Profile in its data, and walks its rail: away from
    ///               the sub when it wins ground (a surge = a dash along the wall), dragged back when the player
    ///               does (see WalkOnRope). It keeps facing the way it did when caught, so the hooked core never
    ///               swings to its other side. Its charge is its leap: through the charge's wind-up (the duel's
    ///               purple glow and effects) it crouches; when the charge starts it leaps along the
    ///               charge's line and flies on until it lands on the next wall, whatever the duel says meanwhile.
    ///               A leap past the rope's length yanks the sub along (team decision). A hit is a ram as usual
    ///               (it overlaps the sub: Enemy.IsTouching), but it flies on.
    ///               Extracted, it sinks like any creature: walls stop it, so it falls off the wall it was on.
    ///   - Animation: idle frames loop all the time (Enemy). The attack frames follow the leap, not the clock:
    ///               the first Wind Up Frames (crouching) spread over the wind-up and hold during the aim lock, the
    ///               last frame (landed) shows during Land Pause, and the ones in between spread over the flight.
    ///               The artist drew the jump moving up the picture and ending upside down on a ceiling. The code
    ///               moves and turns the body itself, so in the import settings each jump frame's Pivot sits on the
    ///               body (not the picture's centre), and frames from Upside Down From Frame on are drawn turned
    ///               the right way up (flipped both ways). The body's turn then puts its feet on the landing wall.
    /// At the start it grabs the nearest wall around it, so place it in open water near a wall.
    /// Select it while playing to see its rail in the Scene view: green = it can walk there, red = buried. A yellow
    /// line runs to the spot it is walking to, a red one to where a locked leap will land.
    ///
    /// Prefab setup:
    ///   Crawler         Layer Enemy. Crawler component (Data assigned). Rigidbody2D (the code makes it Kinematic,
    ///   │               no gravity, free to rotate). A CircleCollider2D (not a trigger). An AudioSource (Play On
    ///   │               Awake off) for the Jump Sound, Audio/Crawler_Jump_Sound.
    ///   ├── Visuals     SpriteRenderer. The art standing upright, feet down, facing right (or untick Art Faces Right).
    ///   │               In the Crawler's Art Parts: this renderer, Idle Frames crawler_sprite_*, Attack Frames
    ///   │               crawler_attack_0000-0007 in order, Stunned Sprite crawler_stunned.
    ///   ├── Core        Layer Core, small collider, where the core is drawn.
    ///   └── Stun Meter  (dragged in from Prefabs/Sprites, see Enemy)
    /// The root's position is the body's center: Foot Height is how far that center sits above the rock.
    /// </summary>
    public class Crawler : Enemy
    {
        private enum Leap
        {
            None,     // on the wall, walking or standing
            WindUp,   // aiming at the sub as it moves
            Aimed,    // aim locked, about to jump
            Flying,   // in the air, on its way to the landing
        }

        [Header("Crawler on the wall")]
        [Tooltip("How far the body's center sits off the rock, in units. About half the art's height.")]
        [SerializeField] private float footHeight = 0.4f;

        [Tooltip("At the start it snaps onto the nearest wall within this distance, in units. With no wall that " +
                 "close it flies to the nearest one farther away.")]
        [SerializeField] private float grabRange = 10f;

        [Tooltip("Which way the art faces in the picture. Ticked = right. The art is flipped to face where it walks.")]
        [SerializeField] private bool artFacesRight = true;

        [Header("Crawler patrol (while it hasn't noticed the sub)")]
        [Tooltip("Walking speed while patrolling, as a fraction of its normal speed (0.4 = 40%).")]
        [SerializeField] private float patrolSpeedFactor = 0.4f;

        [Tooltip("Shortest and longest walk before it stops, in seconds.")]
        [SerializeField] private Vector2 walkTime = new Vector2(1.5f, 4f);

        [Tooltip("Shortest and longest stop, in seconds.")]
        [SerializeField] private Vector2 pauseTime = new Vector2(0.4f, 1.2f);

        [Tooltip("After a stop, the chance it walks back the way it came. 0 = never, 1 = always.")]
        [Range(0f, 1f)]
        [SerializeField] private float turnAroundChance = 0.4f;

        [Header("Crawler stalking (while it has noticed the sub)")]
        [Tooltip("Shortest and longest distance from the sub it likes to stand, in units. Each new spot picks a " +
                 "random distance in between, which gives it its own pattern of moving around.")]
        [SerializeField] private Vector2 perchDistance = new Vector2(4f, 8f);

        [Tooltip("How far along its wall it looks for a spot, each way, in units.")]
        [SerializeField] private float perchSearch = 12f;

        [Tooltip("Shortest and longest stop at a spot before it picks the next, in seconds.")]
        [SerializeField] private Vector2 stalkPause = new Vector2(0.2f, 0.8f);

        [Header("Crawler leap")]
        [Tooltip("Seconds it winds up before a leap, aiming at the sub as it moves. The player's warning.")]
        [SerializeField] private float windUpTime = 0.6f;

        [Tooltip("Seconds its aim is locked before it jumps. Where the sub was at the lock is where it flies.")]
        [SerializeField] private float aimLockTime = 0.2f;

        [Tooltip("Flying speed, in units per second.")]
        [SerializeField] private float leapSpeed = 14f;

        [Tooltip("The farthest it leaps, in units: both the sub and the landing wall must be within this distance.")]
        [SerializeField] private float leapRange = 16f;

        [Tooltip("Seconds after landing (or after noticing the sub) before it may leap again.")]
        [SerializeField] private float leapCooldown = 2.5f;

        [Tooltip("Seconds it stops after landing before it stalks again.")]
        [SerializeField] private float landPause = 0.5f;

        [Tooltip("The color it turns while winding up (fading in over Wind Up Time).")]
        [SerializeField] private Color windUpColor = new Color(1f, 0.55f, 0.2f, 1f);

        [Tooltip("The color once its aim is locked, and while it flies.")]
        [SerializeField] private Color aimedColor = new Color(1f, 0.15f, 0.15f, 1f);

        [Header("Crawler jump sound and bubbles (every jump: attack, charge on the rope, back to a wall)")]
        [Tooltip("Plays the jump sound. Empty = the AudioSource on this object, if it has one.")]
        [SerializeField] private AudioSource audioSource;

        [Tooltip("The sound when it jumps (Audio/Crawler_Jump_Sound). Empty = silent.")]
        [SerializeField] private AudioClip jumpSound;

        [Tooltip("How loud the jump sound is. 1 = the clip's own loudness.")]
        [Range(0f, 1f)]
        [SerializeField] private float jumpVolume = 0.6f;

        [Tooltip("How many bubbles it leaves behind per unit it flies. 0 = no wake. A puff of bubbles at the take-off " +
                 "always plays.")]
        [Min(0f)]
        [SerializeField] private float flightBubbles = 2f;

        [Header("Crawler extraction")]
        [Tooltip("How it fights the claw when it was stunned in the air (floating, off the wall): a free pull, " +
                 "e.g. CoralTug. Stunned on the wall it uses the Tug Profile in its data. Empty = always the data's.")]
        [SerializeField] private TugProfile airTugProfile;

        [Header("Crawler leap animation")]
        [Tooltip("How many of the first attack frames are the wind-up (crouching on the wall). The last attack " +
                 "frame is the landing; the ones in between are the flight.")]
        [Min(1)]
        [SerializeField] private int windUpFrames = 3;

        [Tooltip("The first attack frame that is drawn upside down (counting from 0). From this frame on they are " +
                 "shown turned the right way up, because the code already turns the body to land feet first.")]
        [SerializeField] private int upsideDownFromFrame = 5;

        // The layer of the rock.
        private const string WallsLayerName = "Walls";

        // The sub's layer: the crawler's colliders ignore it.
        private const string PlayerLayerName = "Player";

        // The name of the child that holds the art (the same name Enemy looks for).
        private const string VisualsName = "Visuals";

        // The layer of the weak points (cores): they are mirrored with the art.
        private const string CoreLayerName = "Core";

        // How many directions it looks in for the nearest wall (at the start, and when flying back to a wall).
        private const int GrabRays = 24;

        // On the rope, on the wall: where the wall runs nearly across the rope, it still gets away at least as if
        // the wall ran this much along it (0.35 = up to about 3 times faster along the wall than the duel's speed).
        private const float MinRopeAlignment = 0.35f;

        // Awake in open water, it looks this far for a wall to fly back to, in units (a whole room).
        private const float ReturnRange = 40f;

        // Shot out of the air, it drifts on at this part of its flying speed (0.3 = 30%)...
        private const float LimpCarry = 0.3f;

        // ...and slows down this fast, in units per second, per second.
        private const float LimpDrag = 6f;

        // The feet's direction is measured over this distance along the rail, in units, so it turns smoothly
        // around corners instead of snapping at every point of the outline.
        private const float CornerSmoothing = 0.4f;

        // A part of the rail is buried when the water side of it, this far out, is inside other rock, in units.
        private const float BuriedProbe = 0.25f;

        // How far ahead it checks for a buried part before walking on, in units.
        private const float LookAhead = 0.3f;

        // Stalking: how far apart the spots are that it tries along the wall, in units.
        private const float PerchSampleStep = 0.5f;

        // Stalking: a spot counts as good when its distance to the sub is this close to the wanted one, in units.
        private const float PerchTolerance = 0.75f;

        // Stalking: once the sub has moved so that the spot is this far off the wanted distance, it picks again.
        private const float PerchDrift = 2f;

        // Stalking: it picks a new spot on the way at most this often, in seconds, so it doesn't dither.
        private const float MinRethinkTime = 0.4f;

        // ---- The rail: the outline it walks on. All points in world space, in order around the rock (a closed loop).
        private Vector2[] railPoints;
        private float[] railStarts;      // distance along the rail where each segment starts (segment i: point i to i+1)
        private bool[] railOpen;         // false = segment i is buried under other rock, it can't walk there
        private float railLength;        // the whole loop, in units
        private float waterSide = 1f;    // +1 = the water is on the left when walking from point 0 to point 1, -1 = right

        private float railPosition;      // where it is: the distance along the rail from point 0, in units
        private int walkDirection = 1;   // +1 = toward higher points, -1 = back
        private bool onRail;             // false = off the wall: floating limp, or flying back to a wall
        private bool warnedNoWall;       // the "no wall in reach" warning was shown (only once)
        private int ropeAwayDirection = 1;   // on the rope: the way along the rail that leads away from the sub
        private bool wasTugMovingFreely;     // on the rope: the duel moved it freely last step (so a charge starts once)
        private bool tugAiming;              // on the rope: a charge's wind-up, before the charge (crouching)
        private float tugAimStart;           // on the rope: when that wind-up began (a Time.time value)

        private float patrolTimer;       // seconds left in this walk or stop
        private bool patrolPaused;       // stopping right now

        private bool stalking;           // false = it starts stalking fresh the next time it notices the sub
        private float perchLeft;         // stalking: how far it still has to walk to its spot, in units (0 = there)
        private Vector2 perchPoint;      // stalking: the spot, on the rock
        private float perchWanted;       // stalking: the distance to the sub it wanted when it picked the spot
        private float stalkTimer;        // stalking: walking = seconds until it may pick again; at the spot = pause left

        private Leap leap = Leap.None;
        private float leapTimer;         // wind-up and aimed: seconds left in this part
        private float nextLeapTime;      // it may not leap before this time (a Time.time value)
        private Collider2D landingRock;  // aimed and flying: the rock it will land on
        private Vector2 landingPoint;    // aimed and flying: the spot on that rock
        private Vector2 landingNormal;   // aimed and flying: the direction out of the rock there, length 1
        private Vector2 flightStart;     // flying: where the body's center took off
        private Vector2 flightEnd;       // flying: where the body's center lands (Foot Height off the rock)
        private float flightStartAngle;  // flying: the body's turn at take-off, in degrees
        private float flightEndAngle;    // flying: the body's turn at landing (feet on the rock), in degrees
        private float flightLength;      // flying: the whole flight, in units
        private float flightDone;        // flying: how far it has flown, in units
        private float landedUntil;       // the landing frame shows until this time (a Time.time value)
        private float trailOwed;         // flying: the part of a wake bubble left over between steps (Effects.Trail)
        private bool artFacingRight = true;   // which way it looks, as the player sees it (relative to its body)

        private int wallMask;
        private SpriteRenderer[] artRenderers;
        private Transform[] artFollowers;      // the cores and the effects on the art: mirrored with it (FlipArt)
        private Vector3[] artFollowerHomes;    // where each sits in the prefab
        private Collider2D[] bodyColliders;   // every collider of the crawler (body and cores), for the touch check
        private Submarine touchedSub;         // the sub whose collider is remembered below
        private Collider2D touchedSubCollider;

        // ---------------------------------------------------------------- Unity events

        protected override void Awake()
        {
            base.Awake();

            // Placed exactly on the rail every step, so physics must not move or turn it.
            body.bodyType = RigidbodyType2D.Kinematic;
            body.gravityScale = 0f;
            body.constraints = RigidbodyConstraints2D.None;

            wallMask = LayerMask.GetMask(WallsLayerName);

            // The sub swims through it (see "The sub" in the class summary); TouchSub deals the damage instead.
            bodyColliders = GetComponentsInChildren<Collider2D>();
            int subMask = LayerMask.GetMask(PlayerLayerName);
            for (int i = 0; i < bodyColliders.Length; i++)
            {
                bodyColliders[i].excludeLayers |= subMask;
            }

            Transform visuals = transform.Find(VisualsName);
            if (visuals != null)
            {
                artRenderers = visuals.GetComponentsInChildren<SpriteRenderer>();
            }
            else
            {
                artRenderers = new SpriteRenderer[0];
            }
            FindArtFollowers(visuals);

            if (audioSource == null)
            {
                audioSource = GetComponent<AudioSource>();   // the prefab's own, if the field was left empty
            }
        }

        private void Start()
        {
            // In Start, not Awake: by then every object in the scene, walls included, has finished setting up.
            StartPatrolWalk();
            RaycastHit2D wall;
            onRail = FindNearestWall(grabRange, out wall) && BuildRail(wall.collider, wall.point);
            if (onRail)
            {
                PlaceOnRail();
            }
            // Otherwise it floats, and ReturnToWall flies it to a wall farther away.
        }

        // Enemy thinks and moves it (the movement hooks), then it checks whether it touches the sub.
        protected override void FixedUpdate()
        {
            base.FixedUpdate();
            TouchSub();
        }

        // The leap picks the attack frame; then Enemy draws it; then the art is flipped to face the right way.
        protected override void Update()
        {
            int frame = GetLeapFrame();
            ShowAttackFrame(frame);
            base.Update();
            FlipArt(frame);
        }

        // ---------------------------------------------------------------- Movement hooks (from Enemy)

        protected override void IdleMovement()
        {
            stalking = false;
            if (leap == Leap.Flying)
            {
                Fly();   // lost the sub in mid-air: land first
                return;
            }
            CallOffLeap();
            Patrol();
        }

        protected override void ChaseMovement(Vector2 toSub)
        {
            Stalk(body.position + toSub);
        }

        // On the wall it clings where it is. Shot out of the air, it goes limp there and floats.
        protected override void StunnedMovement()
        {
            stalking = false;
            wasTugMovingFreely = false;   // a duel always starts from a stun: start it fresh
            tugAiming = false;
            if (leap == Leap.Flying)
            {
                GoLimp();
            }
            CallOffLeap();
            if (onRail)
            {
                PlaceOnRail();
            }
            else
            {
                DriftLimp();
            }
        }

        // It holds on to the wall: no bounce after hitting the sub.
        protected override void RecoilAfterAttack(Vector2 pushDirection)
        {
        }

        // On the rope. On the wall it walks its rail (WalkOnRope). Floating (caught in the air): it moves as the duel
        // says, and walls stop it (Enemy's way).
        // The charge is its leap: while the phase aims (purple, from the TugProfile's looks) it crouches; the moment the charge itself starts, it leaps along the charge's line until it hits rock, and
        // flies on to that wall whatever the duel says meanwhile (a ram, the charge ending), like its normal leap.
        protected override void TugMovement(Vector2 velocity, bool aiming, Vector2 aimPoint)
        {
            bool free = IsTugMovingFreely();
            bool chargeStarted = free && !wasTugMovingFreely;
            wasTugMovingFreely = free;

            if (leap == Leap.Flying)
            {
                Fly();
                return;
            }

            if (onRail)
            {
                if (chargeStarted && LeapAlong(velocity))
                {
                    return;
                }

                bool crouching = aiming && !free;
                if (crouching && !tugAiming)
                {
                    tugAimStart = Time.time;   // the wind-up just began
                }
                tugAiming = crouching;

                WalkOnRope(velocity);
                PlaceOnRail();
                return;
            }
            SetLimp(true);
            base.TugMovement(velocity, aiming, aimPoint);
        }

        // While its own leap carries it on the rope, the duel isn't moving it: count only where it really goes
        // (TugDuel's wall rule must not count the player's pull as ground won while it flies off).
        public override bool IsHoldingOn()
        {
            return IsTugged() && leap == Leap.Flying;
        }

        // Extracted: it lets go of the wall (or stops its leap) and sinks like any creature. Limp (Dynamic), so walls
        // stop it.
        protected override void SinkMovement()
        {
            if (leap != Leap.None)
            {
                leap = Leap.None;
                ShowAttackWarning(0f, aimedColor);
            }
            onRail = false;
            SetLimp(true);
            base.SinkMovement();
        }

        // On the rope, the charge starts: leaps along its line (velocity's direction) to the first rock it meets.
        // Returns false (it doesn't leap) when that line meets no rock it can land on within ReturnRange.
        private bool LeapAlong(Vector2 velocity)
        {
            if (velocity.sqrMagnitude < 0.0001f)
            {
                return false;
            }
            RaycastHit2D hit = Physics2D.Raycast(body.position, velocity.normalized, ReturnRange, wallMask);
            if (hit.collider == null || hit.distance < footHeight)
            {
                return false;   // no rock, or only its own wall right in front of it
            }
            if (!(hit.collider is PolygonCollider2D) && !(hit.collider is BoxCollider2D))
            {
                return false;
            }
            if (Physics2D.OverlapPoint(hit.point + hit.normal * BuriedProbe, wallMask) != null)
            {
                return false;
            }
            tugAiming = false;
            landingRock = hit.collider;
            landingPoint = hit.point;
            landingNormal = hit.normal;
            TakeOff();
            return true;
        }

        // Caught in the air (floating), it is a free pull; on the wall it fights (see Extraction in the summary).
        public override TugProfile GetTugProfile()
        {
            if (!onRail && airTugProfile != null)
            {
                return airTugProfile;
            }
            return base.GetTugProfile();
        }

        // ---------------------------------------------------------------- Patrol

        // Walk a while, stop a moment, maybe turn around, walk again.
        private void Patrol()
        {
            if (!onRail)
            {
                ReturnToWall();
                return;
            }

            patrolTimer -= Time.fixedDeltaTime;
            if (patrolTimer <= 0f)
            {
                if (patrolPaused)
                {
                    if (Random.value < turnAroundChance)
                    {
                        walkDirection = -walkDirection;
                    }
                    StartPatrolWalk();
                }
                else
                {
                    patrolPaused = true;
                    patrolTimer = Random.Range(pauseTime.x, pauseTime.y);
                }
            }

            if (!patrolPaused)
            {
                // In front of a buried part it turns around.
                if (!StepAlongRail(data.moveSpeed * patrolSpeedFactor * Time.fixedDeltaTime))
                {
                    walkDirection = -walkDirection;
                }
            }
            PlaceOnRail();
        }

        private void StartPatrolWalk()
        {
            patrolPaused = false;
            patrolTimer = Random.Range(walkTime.x, walkTime.y);
        }

        // ---------------------------------------------------------------- Stalk

        // Walk to a spot that keeps a distance from the sub, stop a moment facing it, pick the next spot.
        // subPosition: where the sub is, in world space.
        private void Stalk(Vector2 subPosition)
        {
            if (leap == Leap.Flying)
            {
                Fly();   // a leap, or flying back to a wall
                return;
            }
            if (!onRail)
            {
                ReturnToWall();
                return;
            }

            if (!stalking)
            {
                stalking = true;   // it just noticed the sub: no leap straight away
                nextLeapTime = Mathf.Max(nextLeapTime, Time.time + leapCooldown);
                PickPerch(subPosition);
            }

            if (leap != Leap.None)
            {
                UpdateLeap(subPosition);
                return;
            }

            // Standing at its spot with a clear shot: wind up a leap.
            if (perchLeft <= 0f && Time.time >= nextLeapTime)
            {
                RaycastHit2D landing;
                if (FindLeap(subPosition, out landing))
                {
                    leap = Leap.WindUp;
                    leapTimer = windUpTime;
                    UpdateLeap(subPosition);
                    return;
                }
            }

            stalkTimer -= Time.fixedDeltaTime;
            if (perchLeft > 0f)
            {
                // On the way. If the sub moved so much that the spot is no good any more, pick again.
                if (stalkTimer <= 0f && Mathf.Abs(Vector2.Distance(perchPoint, subPosition) - perchWanted) > PerchDrift)
                {
                    PickPerch(subPosition);
                }
            }
            else if (stalkTimer <= 0f)
            {
                PickPerch(subPosition);   // the stop is over
            }

            if (perchLeft > 0f)
            {
                float step = Mathf.Min(data.moveSpeed * Time.fixedDeltaTime, perchLeft);
                if (StepAlongRail(step))
                {
                    perchLeft -= step;
                }
                else
                {
                    perchLeft = 0f;   // buried rock in the way (the sub moved): stop here instead
                }
                if (perchLeft <= 0f)
                {
                    ArriveAtPerch(subPosition);
                }
            }
            PlaceOnRail();
        }

        // Picks the next spot: a random distance from the sub inside Perch Distance, then a random spot along the
        // wall (within Perch Search, each way, not past buried rock) that is about that far from the sub. With no
        // such spot (e.g. the sub is far from this wall), the spot that comes closest to that distance.
        private void PickPerch(Vector2 subPosition)
        {
            perchWanted = Random.Range(perchDistance.x, perchDistance.y);

            int bestDirection = walkDirection;
            float bestTravel = 0f;
            float bestError = float.MaxValue;
            int goodFound = 0;

            for (int direction = -1; direction <= 1; direction += 2)
            {
                for (float travel = 0f; travel <= perchSearch; travel += PerchSampleStep)
                {
                    float spot = railPosition + direction * travel;
                    if (travel > 0f && !railOpen[GetSegment(spot + direction * LookAhead)])
                    {
                        break;   // buried rock: it can't walk past here
                    }

                    float error = Mathf.Abs(Vector2.Distance(GetRailPoint(spot), subPosition) - perchWanted);
                    if (error <= PerchTolerance)
                    {
                        // A good spot. Every good spot gets the same chance of being the one picked.
                        goodFound++;
                        if (Random.Range(0, goodFound) == 0)
                        {
                            bestDirection = direction;
                            bestTravel = travel;
                            bestError = error;
                        }
                    }
                    else if (goodFound == 0 && error < bestError)
                    {
                        // No good spot yet: remember the closest miss.
                        bestDirection = direction;
                        bestTravel = travel;
                        bestError = error;
                    }
                }
            }

            walkDirection = bestDirection;
            perchLeft = bestTravel;
            perchPoint = GetRailPoint(railPosition + bestDirection * bestTravel);
            stalkTimer = MinRethinkTime;
            if (perchLeft <= 0f)
            {
                ArriveAtPerch(subPosition);   // it is already standing on the spot
            }
        }

        // At the spot: turn to face the sub and stop a moment.
        private void ArriveAtPerch(Vector2 subPosition)
        {
            FaceToward(subPosition);
            stalkTimer = Random.Range(stalkPause.x, stalkPause.y);
        }

        // ---------------------------------------------------------------- Leap

        // One physics step of a leap, from the wind-up to the landing.
        // subPosition: where the sub is, in world space.
        private void UpdateLeap(Vector2 subPosition)
        {
            if (leap == Leap.Flying)
            {
                Fly();
                return;
            }

            leapTimer -= Time.fixedDeltaTime;
            if (leap == Leap.WindUp)
            {
                FaceToward(subPosition);
                ShowAttackWarning(1f - leapTimer / Mathf.Max(windUpTime, 0.01f), windUpColor);
                if (leapTimer <= 0f)
                {
                    LockAim(subPosition);
                }
            }
            else if (leap == Leap.Aimed)
            {
                if (leapTimer <= 0f)
                {
                    TakeOff();
                    return;
                }
            }
            PlaceOnRail();
        }

        // The aim locks on where the sub is now. If the shot is gone (the sub hid behind rock or went too far),
        // the leap is called off.
        private void LockAim(Vector2 subPosition)
        {
            RaycastHit2D landing;
            if (!FindLeap(subPosition, out landing))
            {
                CallOffLeap();
                nextLeapTime = Time.time + MinRethinkTime;   // try again soon
                return;
            }
            landingRock = landing.collider;
            landingPoint = landing.point;
            landingNormal = landing.normal;
            leap = Leap.Aimed;
            leapTimer = aimLockTime;
            ShowAttackWarning(1f, aimedColor);
        }

        // Starts the flight to landingPoint (a leap, or flying back to a wall).
        private void TakeOff()
        {
            SetLimp(false);
            flightStart = body.position;
            flightEnd = landingPoint + landingNormal * footHeight;
            flightLength = Vector2.Distance(flightStart, flightEnd);
            flightDone = 0f;
            flightStartAngle = body.rotation;
            flightEndAngle = Mathf.Atan2(landingNormal.y, landingNormal.x) * Mathf.Rad2Deg - 90f;
            leap = Leap.Flying;

            // Every jump (an attack, the charge on the rope, flying back to a wall): the splat and a puff of
            // bubbles kicked back against the jump.
            Effects.Play(EffectType.Bubbles, flightStart, flightEnd - flightStart, 1f);
            if (audioSource != null && jumpSound != null)
            {
                audioSource.PlayOneShot(jumpSound, jumpVolume);
            }
            trailOwed = 0f;
            Fly();
        }

        // Where the body is along the flight now (flightDone units from the start), in world space.
        private Vector2 GetFlightPoint()
        {
            if (flightLength <= 0.001f)
            {
                return flightEnd;
            }
            return Vector2.Lerp(flightStart, flightEnd, Mathf.Clamp01(flightDone / flightLength));
        }

        // One physics step of the flight: straight on toward the landing, turning its feet toward the rock on the way.
        private void Fly()
        {
            Vector2 wasAt = GetFlightPoint();
            flightDone += leapSpeed * Time.fixedDeltaTime;
            float progress = 1f;
            if (flightLength > 0.001f)
            {
                progress = Mathf.Clamp01(flightDone / flightLength);
            }

            // It turns in the first half of the flight, so its feet face the rock well before it lands.
            float turn = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress * 2f));
            Vector2 nowAt = Vector2.Lerp(flightStart, flightEnd, progress);
            body.linearVelocity = Vector2.zero;   // hits don't push it off its line
            body.angularVelocity = 0f;
            body.MovePosition(nowAt);
            body.MoveRotation(Mathf.LerpAngle(flightStartAngle, flightEndAngle, turn));
            Effects.Trail(wasAt, nowAt, flightBubbles, ref trailOwed);   // a wake of bubbles behind it

            if (progress >= 1f)
            {
                Land();
            }
        }

        // The landing wall's outline becomes the new rail. It stops a moment before it stalks again.
        private void Land()
        {
            leap = Leap.None;
            ShowAttackWarning(0f, aimedColor);
            onRail = BuildRail(landingRock, landingPoint);
            nextLeapTime = Time.time + leapCooldown;
            landedUntil = Time.time + landPause;
            perchLeft = 0f;
            perchPoint = landingPoint;
            stalkTimer = landPause;
            if (onRail)
            {
                // Keep looking the same way it flew: pick the walking direction that faces that way on the new rail.
                Vector2 tangent = GetRailTangent(railPosition);
                Vector2 up = GetWaterNormal(tangent);
                Vector2 right = new Vector2(up.y, -up.x);
                bool alongFacesRight = Vector2.Dot(tangent, right) > 0f;
                walkDirection = alongFacesRight == artFacingRight ? 1 : -1;
                PlaceOnRail();
            }
        }

        // Stops a wind-up or aim (not a flight: that always lands). Does nothing when it isn't leaping.
        private void CallOffLeap()
        {
            if (leap == Leap.WindUp || leap == Leap.Aimed)
            {
                leap = Leap.None;
                ShowAttackWarning(0f, aimedColor);
            }
        }

        // Is there a clear shot at the sub from here? The sub is closer than leapRange with no rock in between,
        // and the line through it hits rock within leapRange (not out through a door), at a spot that isn't buried.
        // landing: where the line hits the rock (only set when it returns true).
        // Returns true if it can leap now.
        private bool FindLeap(Vector2 subPosition, out RaycastHit2D landing)
        {
            landing = new RaycastHit2D();
            Vector2 from = body.position;
            Vector2 toSub = subPosition - from;
            float subDistance = toSub.magnitude;
            if (subDistance < 0.01f || subDistance >= leapRange)
            {
                return false;
            }

            RaycastHit2D hit = Physics2D.Raycast(from, toSub / subDistance, leapRange, wallMask);
            if (hit.collider == null || hit.distance <= subDistance)
            {
                return false;   // no rock in reach behind the sub, or rock in front of it
            }
            if (!(hit.collider is PolygonCollider2D) && !(hit.collider is BoxCollider2D))
            {
                return false;   // a wall it can't walk on
            }
            if (Physics2D.OverlapPoint(hit.point + hit.normal * BuriedProbe, wallMask) != null)
            {
                return false;   // the spot is buried under other rock
            }
            landing = hit;
            return true;
        }

        // ---------------------------------------------------------------- Touching the sub

        // The sub swims through the crawler, so Unity reports no collision: it checks the overlap itself. If any of
        // its colliders overlaps the sub's, it attacks (TryAttack decides about the cooldown and being stunned).
        private void TouchSub()
        {
            Submarine sub = Submarine.Current;
            if (sub == null)
            {
                return;
            }
            if (sub != touchedSub)
            {
                touchedSub = sub;   // a new sub (e.g. a new dive): find its collider once
                touchedSubCollider = sub.GetComponent<Collider2D>();
            }
            if (touchedSubCollider == null || !touchedSubCollider.enabled)
            {
                return;
            }

            for (int i = 0; i < bodyColliders.Length; i++)
            {
                if (!bodyColliders[i].enabled)
                {
                    continue;
                }
                ColliderDistance2D gap = bodyColliders[i].Distance(touchedSubCollider);
                if (gap.isValid && gap.isOverlapped)
                {
                    // Pushed away from the crawler's centre, so a leap knocks the sub aside.
                    TryAttack(sub, body.position);
                    return;
                }
            }
        }

        // ---------------------------------------------------------------- On the rope, on the wall

        // The duel wants the creature to move along the rope (toward the sub or away from it). On the wall it can
        // only walk its rail, so it walks the way that does the same to its distance from the sub:
        //   - getting away (the creature wins ground, a surge): fast enough that its distance grows as quickly as
        //     the duel wants, even where the wall runs across the rope (up to 1 / MinRopeAlignment times faster);
        //   - dragged in (the player wins ground): only the part of the pull that runs along the wall, so it
        //     slides toward the spot closest to the sub and stops there instead of rocking back and forth. Where
        //     it can't come closer, the duel still counts the player's pull, as for a creature pinned against a
        //     wall (see TugDuel, THE TUG BAR).
        // It keeps facing the way it did when caught (see PlaceOnRail), so the hooked core never swings sides.
        // Buried rock ahead stops it, like the end of the wall.
        // velocity: what the duel wants, in world space, in units per second.
        private void WalkOnRope(Vector2 velocity)
        {
            Transform core = GetTugCore();
            Vector2 from = core != null ? (Vector2)core.position : body.position;
            Vector2 toSub = Vector2.right;
            if (Submarine.Current != null)
            {
                toSub = ((Vector2)Submarine.Current.transform.position - from).normalized;
            }

            float wanted = Vector2.Dot(velocity, toSub);   // + = toward the sub, - = away
            Vector2 tangent = GetRailTangent(railPosition);
            float alignment = Vector2.Dot(tangent, toSub); // how much walking "forward" on the rail closes in

            // Along the rail, the way that leads away from the sub. Where the wall runs straight across the rope
            // either way does, so it keeps the way it had, instead of flipping every step.
            if (Mathf.Abs(alignment) > MinRopeAlignment * 0.5f)
            {
                ropeAwayDirection = alignment > 0f ? -1 : 1;
            }

            float railSpeed;   // along the rail, + = away from the sub
            if (wanted < 0f)
            {
                railSpeed = -wanted / Mathf.Max(Mathf.Abs(alignment), MinRopeAlignment);
            }
            else
            {
                railSpeed = -wanted * Mathf.Abs(alignment);
            }

            walkDirection = railSpeed >= 0f ? ropeAwayDirection : -ropeAwayDirection;
            StepAlongRail(Mathf.Abs(railSpeed) * Time.fixedDeltaTime);
            // Doesn't place the body: call PlaceOnRail.
        }

        // ---------------------------------------------------------------- Off the wall (shot out of the air)

        // Stunned in mid-air: the flight stops and it floats, carried on a little by its speed.
        private void GoLimp()
        {
            Vector2 flightDirection = (flightEnd - flightStart).normalized;
            leap = Leap.None;
            ShowAttackWarning(0f, aimedColor);
            onRail = false;
            SetLimp(true);
            body.linearVelocity = flightDirection * leapSpeed * LimpCarry;
        }

        // Floating limp: it slows to a stop. Hits still push it (Enemy.Hit), and walls stop it.
        private void DriftLimp()
        {
            SetLimp(true);
            body.linearVelocity = Vector2.MoveTowards(body.linearVelocity, Vector2.zero, LimpDrag * Time.fixedDeltaTime);
        }

        // Awake again in open water: flies straight to the nearest wall. With no wall in reach it keeps floating.
        private void ReturnToWall()
        {
            RaycastHit2D wall;
            if (!FindNearestWall(ReturnRange, out wall))
            {
                if (!warnedNoWall)
                {
                    warnedNoWall = true;
                    Debug.LogWarning($"{name}: no wall within {ReturnRange} units, so the crawler floats where it is.", this);
                }
                DriftLimp();
                return;
            }
            landingRock = wall.collider;
            landingPoint = wall.point;
            landingNormal = wall.normal;
            TakeOff();
        }

        // Limp = Dynamic, so walls stop it and hits push it (it doesn't spin). Otherwise Kinematic: the code
        // places it exactly, on the rail or along a flight.
        private void SetLimp(bool limp)
        {
            RigidbodyType2D wanted = limp ? RigidbodyType2D.Dynamic : RigidbodyType2D.Kinematic;
            if (body.bodyType == wanted)
            {
                return;
            }
            body.bodyType = wanted;
            body.gravityScale = 0f;
            body.constraints = limp ? RigidbodyConstraints2D.FreezeRotation : RigidbodyConstraints2D.None;
        }

        // ---------------------------------------------------------------- Leap animation

        // Which attack frame the leap shows right now (see Animation in the class summary).
        // Returns -1 when it isn't leaping or landing (idle frames), or when the prefab has no attack frames.
        private int GetLeapFrame()
        {
            int count = GetAttackFrameCount();
            if (count == 0)
            {
                return -1;
            }
            int lastWindUp = Mathf.Min(windUpFrames, count) - 1;
            int landing = count - 1;

            // On the rope, a charge's wind-up: it crouches over Wind Up Time, then holds the crouch.
            if (leap == Leap.None && IsTugged() && tugAiming)
            {
                float crouched = (Time.time - tugAimStart) / Mathf.Max(windUpTime, 0.01f);
                return Mathf.Clamp(Mathf.FloorToInt(crouched * (lastWindUp + 1)), 0, lastWindUp);
            }

            if (leap == Leap.WindUp)
            {
                float done = 1f - leapTimer / Mathf.Max(windUpTime, 0.01f);   // 0 = just started, 1 = over
                return Mathf.Clamp(Mathf.FloorToInt(done * (lastWindUp + 1)), 0, lastWindUp);
            }
            if (leap == Leap.Aimed)
            {
                return lastWindUp;
            }
            if (leap == Leap.Flying)
            {
                int firstFlight = lastWindUp + 1;
                int flightFrames = landing - firstFlight;   // the frames between the wind-up and the landing
                if (flightFrames <= 0)
                {
                    return lastWindUp;
                }
                float progress = 0f;
                if (flightLength > 0.001f)
                {
                    progress = Mathf.Clamp01(flightDone / flightLength);
                }
                return firstFlight + Mathf.Min(Mathf.FloorToInt(progress * flightFrames), flightFrames - 1);
            }
            if (Time.time < landedUntil)
            {
                return landing;
            }
            return -1;
        }

        // Faces the art where it looks (artFacingRight), and turns upside-down drawn frames the right way up.
        // frame: the attack frame showing (-1 = none).
        private void FlipArt(int frame)
        {
            bool turnOver = frame >= upsideDownFromFrame && !IsStunned();   // a stunned picture is drawn upright
            bool mirror = artFacingRight != artFacesRight;
            for (int i = 0; i < artRenderers.Length; i++)
            {
                // Turning a picture over = flipping it both ways, so a turned frame also flips sideways.
                artRenderers[i].flipX = mirror != turnOver;
                artRenderers[i].flipY = turnOver;
            }

            // The cores and the effects placed on the art (Stun Effect, Surge Shine) go to the other side with it.
            // Only for facing: the upside-down jump frames last a moment in the air, and moving a core then would
            // jolt the rope during a duel.
            for (int i = 0; i < artFollowers.Length; i++)
            {
                Vector3 home = artFollowerHomes[i];
                artFollowers[i].localPosition = new Vector3(mirror ? -home.x : home.x, home.y, home.z);
            }
        }

        // Finds what must stay on the art when it is mirrored: the cores (children of this object on the Core
        // layer) and everything placed under Visuals (Stun Effect, Surge Shine), and remembers where each sits in
        // the prefab (where the art faces Art Faces Right).
        private void FindArtFollowers(Transform visuals)
        {
            List<Transform> found = new List<Transform>();
            int coreLayer = LayerMask.NameToLayer(CoreLayerName);
            foreach (Transform child in transform)
            {
                if (child.gameObject.layer == coreLayer)
                {
                    found.Add(child);
                }
            }
            if (visuals != null)
            {
                foreach (Transform child in visuals)
                {
                    found.Add(child);
                }
            }

            artFollowers = found.ToArray();
            artFollowerHomes = new Vector3[artFollowers.Length];
            for (int i = 0; i < artFollowers.Length; i++)
            {
                artFollowerHomes[i] = artFollowers[i].localPosition;
            }
        }

        // Turns the art to face a point (it doesn't move).
        private void FaceToward(Vector2 point)
        {
            Vector2 toPoint = point - GetRailPoint(railPosition);
            walkDirection = Vector2.Dot(GetRailTangent(railPosition), toPoint) >= 0f ? 1 : -1;
        }

        // ---------------------------------------------------------------- The rail

        // Moves railPosition a step along the rail in walkDirection (doesn't place the body: call PlaceOnRail).
        // step: in units, 0 or more.
        // Returns false, without moving, when a buried part is just ahead.
        private bool StepAlongRail(float step)
        {
            float ahead = railPosition + walkDirection * (step + LookAhead);
            if (!railOpen[GetSegment(ahead)])
            {
                return false;
            }
            railPosition = Mathf.Repeat(railPosition + walkDirection * step, railLength);
            return true;
        }

        // Puts the body at railPosition: Foot Height out from the rock, feet toward the rock, art facing where it walks.
        private void PlaceOnRail()
        {
            Vector2 tangent = GetRailTangent(railPosition);
            Vector2 up = GetWaterNormal(tangent);
            Vector2 position = GetRailPoint(railPosition) + up * footHeight;
            float angle = Mathf.Atan2(up.y, up.x) * Mathf.Rad2Deg - 90f;   // the art's up points into the water

            body.linearVelocity = Vector2.zero;      // hits push other enemies; this one holds on to the wall
            body.angularVelocity = 0f;
            body.MovePosition(position);
            body.MoveRotation(angle);

            // The body's own right, after turning: walking that way = facing right (drawn in FlipArt).
            // Not on the rope: turning round would swing the hooked core (and the rope's end) to its other side,
            // which the duel would count as the core moving. It keeps the way it faced when caught.
            if (!IsTugged())
            {
                Vector2 right = new Vector2(up.y, -up.x);
                artFacingRight = Vector2.Dot(tangent * walkDirection, right) > 0f;
            }
        }

        // Looks in every direction for the nearest wall it can walk on (cave or greybox), not buried.
        // range: how far it looks, in units. nearest: where the wall was hit (only set when it returns true).
        // Returns false if there is no such wall within range.
        private bool FindNearestWall(float range, out RaycastHit2D nearest)
        {
            nearest = new RaycastHit2D();
            bool found = false;
            for (int i = 0; i < GrabRays; i++)
            {
                float angle = i * Mathf.PI * 2f / GrabRays;
                Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                RaycastHit2D hit = Physics2D.Raycast(body.position, direction, range, wallMask);
                if (hit.collider == null || (found && hit.distance >= nearest.distance))
                {
                    continue;
                }
                if (!(hit.collider is PolygonCollider2D) && !(hit.collider is BoxCollider2D))
                {
                    continue;   // a wall it can't walk on
                }
                if (Physics2D.OverlapPoint(hit.point + hit.normal * BuriedProbe, wallMask) != null)
                {
                    continue;   // the spot is buried under other rock
                }
                nearest = hit;
                found = true;
            }
            return found;
        }

        // Makes the rail from one rock's outline: the outline (path) closest to nearPoint, and places railPosition
        // on the closest spot. Works for cave walls (PolygonCollider2D) and greybox walls (BoxCollider2D).
        // Returns false for any other kind of collider.
        private bool BuildRail(Collider2D rock, Vector2 nearPoint)
        {
            Vector2[] points = null;
            if (rock is PolygonCollider2D)
            {
                points = GetClosestPath((PolygonCollider2D)rock, nearPoint);
            }
            else if (rock is BoxCollider2D)
            {
                points = GetBoxCorners((BoxCollider2D)rock);
            }
            if (points == null || points.Length < 3)
            {
                Debug.LogWarning($"{name}: the wall {rock.name} has no outline a crawler can walk on.", this);
                return false;
            }

            railPoints = points;
            int count = railPoints.Length;
            railStarts = new float[count];
            railLength = 0f;
            for (int i = 0; i < count; i++)
            {
                railStarts[i] = railLength;
                railLength += Vector2.Distance(railPoints[i], railPoints[(i + 1) % count]);
            }

            waterSide = FindWaterSide(rock);
            FindBuriedParts();
            railPosition = GetClosestRailPosition(nearPoint);
            return true;
        }

        // Which side of the outline is water: tests a point just to the left of every segment. Rock is on the
        // side most of those points land in (a vote, so one odd spot of the outline doesn't decide it).
        // Returns +1 = water on the left (walking from point 0 to point 1), -1 = water on the right.
        private float FindWaterSide(Collider2D rock)
        {
            int rockOnLeft = 0;
            for (int i = 0; i < railPoints.Length; i++)
            {
                Vector2 from = railPoints[i];
                Vector2 to = railPoints[(i + 1) % railPoints.Length];
                Vector2 left = Perpendicular((to - from).normalized);
                if (rock.OverlapPoint((from + to) * 0.5f + left * BuriedProbe))
                {
                    rockOnLeft++;
                }
            }
            return rockOnLeft * 2 > railPoints.Length ? -1f : 1f;
        }

        // A segment is buried when the water just outside it is inside some other rock.
        private void FindBuriedParts()
        {
            railOpen = new bool[railPoints.Length];
            for (int i = 0; i < railPoints.Length; i++)
            {
                Vector2 from = railPoints[i];
                Vector2 to = railPoints[(i + 1) % railPoints.Length];
                Vector2 water = Perpendicular((to - from).normalized) * waterSide;
                railOpen[i] = Physics2D.OverlapPoint((from + to) * 0.5f + water * BuriedProbe, wallMask) == null;
            }
        }

        // The point on the rail at a distance along it (any distance: it wraps around the loop).
        private Vector2 GetRailPoint(float distance)
        {
            distance = Mathf.Repeat(distance, railLength);
            int i = GetSegment(distance);
            Vector2 from = railPoints[i];
            Vector2 to = railPoints[(i + 1) % railPoints.Length];
            float segmentLength = Vector2.Distance(from, to);
            if (segmentLength < 0.0001f)
            {
                return from;
            }
            return Vector2.Lerp(from, to, (distance - railStarts[i]) / segmentLength);
        }

        // The direction of the rail at a distance along it (toward higher points), length 1. Measured over
        // CornerSmoothing, so it turns smoothly around corners.
        private Vector2 GetRailTangent(float distance)
        {
            Vector2 tangent = GetRailPoint(distance + CornerSmoothing) - GetRailPoint(distance - CornerSmoothing);
            if (tangent.sqrMagnitude < 0.000001f)
            {
                return Vector2.right;
            }
            return tangent.normalized;
        }

        // The direction away from the rock, into the water, for a rail direction. Length 1.
        private Vector2 GetWaterNormal(Vector2 tangent)
        {
            return Perpendicular(tangent) * waterSide;
        }

        // Which segment a distance along the rail is on (any distance: it wraps around the loop).
        private int GetSegment(float distance)
        {
            distance = Mathf.Repeat(distance, railLength);
            for (int i = railStarts.Length - 1; i > 0; i--)
            {
                if (distance >= railStarts[i])
                {
                    return i;
                }
            }
            return 0;
        }

        // The distance along the rail of the rail's closest spot to a point.
        private float GetClosestRailPosition(Vector2 point)
        {
            float best = 0f;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < railPoints.Length; i++)
            {
                Vector2 from = railPoints[i];
                Vector2 to = railPoints[(i + 1) % railPoints.Length];
                Vector2 closest = ClosestPointOnSegment(point, from, to);
                float distance = Vector2.Distance(point, closest);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = railStarts[i] + Vector2.Distance(from, closest);
                }
            }
            return best;
        }

        // The outline (path) of a polygon collider that passes closest to a point, in world space.
        private static Vector2[] GetClosestPath(PolygonCollider2D rock, Vector2 point)
        {
            Vector2[] bestPath = null;
            float bestDistance = float.MaxValue;
            for (int path = 0; path < rock.pathCount; path++)
            {
                Vector2[] points = rock.GetPath(path);   // in the rock object's own space
                for (int i = 0; i < points.Length; i++)
                {
                    points[i] = rock.transform.TransformPoint(points[i] + rock.offset);
                }
                for (int i = 0; i < points.Length; i++)
                {
                    Vector2 closest = ClosestPointOnSegment(point, points[i], points[(i + 1) % points.Length]);
                    float distance = Vector2.Distance(point, closest);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        bestPath = points;
                    }
                }
            }
            return bestPath;
        }

        // A box collider's four corners, in world space, in order around the box.
        private static Vector2[] GetBoxCorners(BoxCollider2D box)
        {
            Vector2 half = box.size * 0.5f;
            Vector2[] corners =
            {
                box.offset + new Vector2(-half.x, -half.y),
                box.offset + new Vector2(half.x, -half.y),
                box.offset + new Vector2(half.x, half.y),
                box.offset + new Vector2(-half.x, half.y),
            };
            for (int i = 0; i < corners.Length; i++)
            {
                corners[i] = box.transform.TransformPoint(corners[i]);
            }
            return corners;
        }

        private static Vector2 ClosestPointOnSegment(Vector2 point, Vector2 from, Vector2 to)
        {
            Vector2 segment = to - from;
            float lengthSquared = segment.sqrMagnitude;
            if (lengthSquared < 0.000001f)
            {
                return from;
            }
            float t = Mathf.Clamp01(Vector2.Dot(point - from, segment) / lengthSquared);
            return from + segment * t;
        }

        // The direction turned 90 degrees to the left.
        private static Vector2 Perpendicular(Vector2 direction)
        {
            return new Vector2(-direction.y, direction.x);
        }

        // ---------------------------------------------------------------- Scene view

        // While playing, select the crawler to see its rail: green = it can walk there, red = buried.
        // While stalking, a yellow line runs to the spot it is heading for.
        private void OnDrawGizmosSelected()
        {
            if (railPoints == null)
            {
                return;
            }
            for (int i = 0; i < railPoints.Length; i++)
            {
                Gizmos.color = railOpen[i] ? Color.green : Color.red;
                Gizmos.DrawLine(railPoints[i], railPoints[(i + 1) % railPoints.Length]);
            }
            if (leap == Leap.Aimed || leap == Leap.Flying)
            {
                Gizmos.color = Color.red;
                Gizmos.DrawLine(body.position, landingPoint);
                Gizmos.DrawWireSphere(landingPoint, 0.25f);
            }
            else if (stalking)
            {
                Gizmos.color = Color.yellow;
                Gizmos.DrawLine(body.position, perchPoint);
                Gizmos.DrawWireSphere(perchPoint, 0.25f);
            }
        }
    }
}
