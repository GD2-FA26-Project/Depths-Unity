using Depths.Core;
using Depths.Player;
using Unity.Cinemachine;
using UnityEngine;

namespace Depths.World
{
    /// <summary>
    /// CAMERA DIRECTOR: decides what the dive camera shows while the sub moves from room to room
    /// (see ARCHITECTURE.md, section 9, "Camera between rooms").
    ///
    /// Two views:
    ///   - ROOM VIEW: the DiveCamera follows the sub, kept inside the room the sub is in (its CinemachineConfiner2D
    ///     gets that room's box). In the sea above the entrance it follows the sub freely.
    ///   - DOOR VIEW: a still camera (a DoorCamera) centred on a door, showing half of each room. If centring it
    ///     would show outside the walls (a door near a corner), it slides along the wall until it fits, and zooms
    ///     in only if sliding isn't enough (FrameDoor).
    ///
    /// Switching between them (the buffer): every door has two boxes inside its door view:
    ///   - ENTER box: room view → door view when the sub goes inside it.
    ///   - LEAVE box (bigger than the enter box): door view → room view of whichever room the sub is in when it
    ///     goes outside it.
    ///   Each box is measured two ways (GetDoorBox):
    ///   - ACROSS the door (the way the sub passes through): a distance from the door line, set separately for
    ///     left/right doors (Side Door ...) and top/bottom doors (Up Down Door ...). The leave distance stays well
    ///     short of the screen edge, because the blend to the room view takes time and the sub keeps moving while
    ///     it plays: leaving near the edge would let the sub slip off screen before the camera catches up.
    ///   - ALONG the wall: the door view shrunk by Enter Margin / Leave Margin.
    ///   Leaving a leave box while already inside another door's enter box (two doors close together) goes
    ///   straight to that door view. The gap between the two boxes stops the camera switching back and forth.
    ///   Cinemachine blends every switch (the CinemachineBrain's Custom Blends: DiveCamera ↔ DoorCamera,
    ///   DoorCamera → DoorCamera).
    ///   Fallback: if the sub ends up in another room without passing through an enter box (only possible at a
    ///   door very near a corner), the room view switches straight to the new room, which can jump.
    ///   Zoom to fit: a room narrower than the screen (a one-screen-wide room on a screen wider than 16:9) would show
    ///   past its walls, so the room view zooms in just enough for the room to fill the width (FitViewToBox, every
    ///   frame, so resizing the window works too). The view gets a little shorter and scrolls up and down instead.
    ///   The door view already does the same (FrameDoor), and the Sub's aim camera uses FitViewToBox when it zooms in.
    ///   Tug of war: while the claw holds a creature, the room view follows the point halfway between the sub and
    ///   the creature (a Duel Focus object) instead of the sub, so pulling up or down never puts the creature (and its
    ///   Surge Shine, the cue to dash) off screen. The rope is at most about 10 units long and the view 18 tall, so
    ///   both always fit. Cinemachine's damping glides the view over and back. Door views stay still as usual.
    ///   Jumps: if the sub moves more than JumpDistance in one frame (put somewhere else: the launch to Zone 1, a
    ///   teleport cheat), the camera cuts straight to the room view on the sub (CutToRoom).
    ///
    /// Owns: which view is showing; what the room view follows (the sub, or the Duel Focus during a tug of war); the two DoorCameras (made at start as copies of the DiveCamera, so their lens
    ///   and screen shake always match it; they take turns, so a blend never starts from a camera that just moved); giving the cameras their room bounds, the Sub's aim camera included.
    /// Never does: build rooms or work out where the doors are (asks the DiveDirector), move the sub.
    /// Others may ask whether the camera has settled (IsSettledOn, IsBlending): the TutorialGuide does.
    ///
    /// To change...
    ///   - how far from a door its view starts / ends:         Side Door / Up Down Door Enter and Leave Distance
    ///   - how far along the wall a door view reaches:         Enter Margin / Leave Margin (Inspector)
    ///   - how fast the switches blend:                        the Custom Blends asset (AimBlends), not here
    ///   - where the door view goes:                           FrameDoor()
    ///
    /// Setup: add it to the DiveDirector's object (it reads the DiveDirector from there) and drag the scene's
    /// DiveCamera into Dive Camera. Nothing else: the confiner and the DoorCameras are added when the game starts.
    /// It acts during Launching and Diving. At the base the base's own cameras show; until the launch reaches the
    /// entrance's top door, the DiveCamera follows the sub freely.
    /// While playing, the Scene view draws every door's view (white), enter box (green) and leave box (yellow).
    /// </summary>
    [RequireComponent(typeof(DiveDirector))]
    public class CameraDirector : MonoBehaviour
    {
        [Tooltip("The scene's DiveCamera: the CinemachineCamera that follows the Sub.")]
        [SerializeField] private CinemachineCamera diveCamera;

        [Header("Door view: left/right doors (the sub passes sideways)")]
        [Tooltip("The door view starts when the sub is this close to the door line, in units. " +
                 "Must be less than Side Door Leave Distance.")]
        [SerializeField] private float sideDoorEnterDistance = 7f;

        [Tooltip("The door view ends when the sub is this far past the door line, in units. Keep it well inside the " +
                 "screen (half the view is 16 wide): the sub keeps moving while the blend to the room view plays.")]
        [SerializeField] private float sideDoorLeaveDistance = 9f;

        [Header("Door view: top/bottom doors (the sub passes up or down)")]
        [Tooltip("The door view starts when the sub is this close to the door line, in units. " +
                 "Must be less than Up Down Door Leave Distance.")]
        [SerializeField] private float upDownDoorEnterDistance = 5f;

        [Tooltip("The door view ends when the sub is this far past the door line, in units. Keep it inside the " +
                 "screen (half the view is 9 tall).")]
        [SerializeField] private float upDownDoorLeaveDistance = 7f;

        [Header("Door view: along the wall")]
        [Tooltip("Along the wall, the door view starts when the sub is at least this far inside its edges, in units. " +
                 "Must be more than Leave Margin.")]
        [SerializeField] private float enterMargin = 4f;

        [Tooltip("Along the wall, the door view ends when the sub gets closer than this to its edges, in units. " +
                 "Keep it above 0, so the sub never reaches the edge of the screen.")]
        [SerializeField] private float leaveMargin = 1.5f;

        // The screen shape used before the camera has drawn its first frame.
        private const float DefaultAspect = 16f / 9f;

        // The door cameras' name in the Custom Blends asset. CHANGE CHECKLIST: renaming it means renaming it there too.
        private const string DoorCameraName = "DoorCamera";

        private DiveDirector diveDirector;
        private CinemachineConfiner2D diveConfiner;
        private CinemachineBrain brain;  // the brain that blends the cameras; found the first time it's asked for
        private float roomViewSize;      // the DiveCamera's Orthographic Size as set in the scene: the view the room
                                         // view and door views start from, before any zoom to fit

        // Two door cameras that take turns: each new door view uses the one NOT used last. A camera that Cinemachine
        // may still be blending away from is never moved, so going from one door view to a nearby one blends
        // instead of jumping. Both are named DoorCamera, so the same Custom Blends apply to both.
        private readonly CinemachineCamera[] doorCameras = new CinemachineCamera[2];
        private int lastDoorCamera;      // index into doorCameras of the one used last

        private Room currentRoom;        // the room the room view is kept inside; null = following freely (the sea)
        private DoorLink currentDoor;    // the door the door view shows; null = the room view is showing
        private Rect currentLeaveBox;    // the leave box of currentDoor

        private Room aimRoom;            // the room the Sub's aim camera was last kept inside
        private bool aimRoomSet;         // false until the aim camera has been given a room (or the sea) once

        // Tug of war: how far from the sub toward the creature the room view's centre goes. 0.5 = halfway.
        private const float DuelFocusShare = 0.5f;

        private Transform subTarget;     // what the DiveCamera follows as set in the scene (the Sub)
        private Transform duelFocus;     // what it follows during a tug of war: the point between sub and creature

        // Moving farther than this in one frame is a jump, not swimming (even a dash covers far less): the camera cuts.
        private const float JumpDistance = 10f;
        private Vector2 lastSubPosition; // where the sub was last frame (during Launching and Diving)
        private bool hasLastSubPosition; // false until the first frame of the launch

        // ---------------------------------------------------------------- Unity events

        private void Awake()
        {
            diveDirector = GetComponent<DiveDirector>();
            if (diveCamera == null)
            {
                Debug.LogError("CameraDirector: no Dive Camera assigned, so the camera won't stay inside the rooms.", this);
                enabled = false;
                return;
            }
            roomViewSize = diveCamera.Lens.OrthographicSize;
            subTarget = diveCamera.Target.TrackingTarget;
            duelFocus = new GameObject("Duel Camera Focus").transform;
            duelFocus.SetParent(transform, false);

            // The door cameras: copies of the DiveCamera (same lens, same screen shake) that stand still.
            for (int i = 0; i < doorCameras.Length; i++)
            {
                CinemachineCamera doorCamera = Instantiate(diveCamera, diveCamera.transform.parent);
                doorCamera.name = DoorCameraName;
                doorCamera.Target.TrackingTarget = null;   // no target: it stays where it's put
                CinemachineConfiner2D copiedConfiner = doorCamera.GetComponent<CinemachineConfiner2D>();
                if (copiedConfiner != null)
                {
                    Destroy(copiedConfiner);   // FrameDoor already keeps the door view inside the rooms
                }
                doorCamera.gameObject.SetActive(false);
                doorCameras[i] = doorCamera;
            }

            // The room view's confiner. With no shape it does nothing, so the camera follows freely until a room is set.
            diveConfiner = diveCamera.GetComponent<CinemachineConfiner2D>();
            if (diveConfiner == null)
            {
                diveConfiner = diveCamera.gameObject.AddComponent<CinemachineConfiner2D>();
            }
            diveConfiner.BoundingShape2D = null;
            diveConfiner.OversizeWindow = MakeOversizeWindow(diveCamera.Lens.OrthographicSize);
        }

        private void Update()
        {
            Submarine sub = Submarine.Current;
            if (sub == null)
            {
                return;
            }
            // The launch counts too: the sub drives itself down through the entrance's top door, and that door's
            // view blends in and out like any other door's (no jump when the player takes over).
            if (GameFlow.Current != null && GameFlow.Current.GetPhase() != GamePhase.Launching &&
                GameFlow.Current.GetPhase() != GamePhase.Diving)
            {
                return;
            }

            Vector2 subPosition = sub.transform.position;
            Room here = diveDirector.FindRoomAt(subPosition);

            // A jump (the sub was put somewhere else: the launch to Zone 1, a teleport cheat): cut to its room at once.
            if (hasLastSubPosition && Vector2.Distance(subPosition, lastSubPosition) > JumpDistance)
            {
                CutToRoom(here);
            }
            lastSubPosition = subPosition;
            hasLastSubPosition = true;

            UpdateView(subPosition, here);
            UpdateAimBounds(sub, here);
            UpdateDuelFocus(sub);

            // Zoom to fit (see the header): the room view never shows past the walls of a narrow room.
            float fitted = roomViewSize;
            if (currentRoom != null)
            {
                fitted = FitViewToBox(roomViewSize, currentRoom.GetBounds(), GetAspect());
            }
            diveCamera.Lens.OrthographicSize = fitted;
        }

        private void OnValidate()
        {
            leaveMargin = Mathf.Max(0f, leaveMargin);
            enterMargin = Mathf.Max(enterMargin, leaveMargin);
            sideDoorEnterDistance = Mathf.Max(0f, sideDoorEnterDistance);
            sideDoorLeaveDistance = Mathf.Max(sideDoorLeaveDistance, sideDoorEnterDistance);
            upDownDoorEnterDistance = Mathf.Max(0f, upDownDoorEnterDistance);
            upDownDoorLeaveDistance = Mathf.Max(upDownDoorLeaveDistance, upDownDoorEnterDistance);
        }

        // While playing, draws every door's view (white), enter box (green) and leave box (yellow) in the Scene view.
        private void OnDrawGizmos()
        {
            if (!Application.isPlaying || diveDirector == null || diveCamera == null)
            {
                return;
            }
            foreach (DoorLink link in diveDirector.GetDoorLinks())
            {
                Vector2 center;
                float orthographicSize;
                FrameDoor(link, out center, out orthographicSize);
                DrawRect(GetView(center, orthographicSize), Color.white);
                DrawRect(GetDoorBox(link, center, orthographicSize, true), Color.green);
                DrawRect(GetDoorBox(link, center, orthographicSize, false), Color.yellow);
            }
        }

        // ---------------------------------------------------------------- Switching views

        // Picks the view for where the sub is now. 'here' is the room the sub is in (null = the sea).
        private void UpdateView(Vector2 subPosition, Room here)
        {
            // Door view: stays until the sub leaves the leave box. Then, if the sub is already inside a nearby door's
            // enter box (two doors close together), straight to that door's view; otherwise the room it's in.
            if (currentDoor != null)
            {
                if (!currentLeaveBox.Contains(subPosition) && !TryShowDoorNear(subPosition, here, currentDoor))
                {
                    ShowRoom(here);
                }
                return;
            }

            // Room view: switch to the door view of one of this room's doors when the sub enters its enter box.
            if (TryShowDoorNear(subPosition, currentRoom, null))
            {
                return;
            }

            // Fallback: the sub is in another room without having passed through a door view (or the dive just began).
            if (here != currentRoom)
            {
                ShowRoom(here);
            }
        }

        // Shows the door view of a door of 'room' (null = the sea) whose enter box the sub is inside, except 'skip'.
        // Returns true if it switched, false if the sub is in no such enter box.
        private bool TryShowDoorNear(Vector2 subPosition, Room room, DoorLink skip)
        {
            foreach (DoorLink link in diveDirector.GetDoorLinks())
            {
                if (link == skip || (link.roomA != room && link.roomB != room))
                {
                    continue;
                }
                Vector2 center;
                float orthographicSize;
                FrameDoor(link, out center, out orthographicSize);
                if (GetDoorBox(link, center, orthographicSize, true).Contains(subPosition))
                {
                    ShowDoor(link, center, orthographicSize, GetDoorBox(link, center, orthographicSize, false));
                    return true;
                }
            }
            return false;
        }

        // Switches to the door view of this door, using the door camera NOT used last (see doorCameras).
        // Cinemachine blends from whatever was showing: the room view or another door view.
        private void ShowDoor(DoorLink link, Vector2 center, float orthographicSize, Rect leaveBox)
        {
            currentDoor = link;
            currentLeaveBox = leaveBox;

            int next = 1 - lastDoorCamera;
            CinemachineCamera doorCamera = doorCameras[next];
            doorCamera.transform.position = new Vector3(center.x, center.y, diveCamera.transform.position.z);
            doorCamera.Lens.OrthographicSize = orthographicSize;
            doorCamera.PreviousStateIsValid = false;   // start exactly here, don't drift in from its last door
            doorCamera.gameObject.SetActive(true);
            doorCameras[lastDoorCamera].gameObject.SetActive(false);
            diveCamera.gameObject.SetActive(false);
            lastDoorCamera = next;
        }

        // Switches to the room view of this room (null = follow freely, in the sea). Cinemachine blends from the
        // door view. Coming from another room view (the fallback), the camera jumps into the new room.
        private void ShowRoom(Room room)
        {
            bool fromDoorView = currentDoor != null;
            currentRoom = room;
            currentDoor = null;

            diveConfiner.BoundingShape2D = room != null ? room.GetCameraBounds() : null;
            diveConfiner.InvalidateBoundingShapeCache();   // without this it keeps using the old room

            if (fromDoorView)
            {
                diveCamera.PreviousStateIsValid = false;   // start on the sub, don't drift in from where it was
                diveCamera.gameObject.SetActive(true);
                foreach (CinemachineCamera doorCamera in doorCameras)
                {
                    doorCamera.gameObject.SetActive(false);
                }
            }
        }

        // After a jump: the room view of the room the sub is in now, shown at once on the sub (no drifting in from
        // where the camera was). From a door view, Cinemachine still blends back to the room view.
        private void CutToRoom(Room room)
        {
            ShowRoom(room);
            diveCamera.gameObject.SetActive(true);
            foreach (CinemachineCamera doorCamera in doorCameras)
            {
                doorCamera.gameObject.SetActive(false);
            }
            diveCamera.PreviousStateIsValid = false;
        }

        // Keeps the Sub's aim camera inside the room the sub is in, so aiming near a wall doesn't show past it.
        private void UpdateAimBounds(Submarine sub, Room here)
        {
            if (aimRoomSet && here == aimRoom)
            {
                return;
            }
            aimRoom = here;
            aimRoomSet = true;
            sub.SetCameraBounds(here != null ? here.GetCameraBounds() : null);
        }

        // Tug of war (see the header): the room view follows the point between the sub and the creature on the rope,
        // and the sub again once the tug of war is over.
        private void UpdateDuelFocus(Submarine sub)
        {
            Transform follow = subTarget != null ? subTarget : sub.transform;
            Vector2 creature;
            if (sub.TryGetTugPoint(out creature))
            {
                Vector3 subPosition = sub.transform.position;
                Vector2 focus = Vector2.Lerp(subPosition, creature, DuelFocusShare);
                duelFocus.position = new Vector3(focus.x, focus.y, subPosition.z);
                follow = duelFocus;
            }

            if (diveCamera.Target.TrackingTarget != follow)
            {
                diveCamera.Target.TrackingTarget = follow;
            }
        }

        // ---------------------------------------------------------------- Door view

        // Where the door view of this door goes (center) and how big it is (orthographicSize), so it shows both
        // rooms and nothing outside them: centred on the door, slid along the wall if the door is near a corner,
        // and zoomed in only if the wall both rooms share is shorter than the view.
        private void FrameDoor(DoorLink link, out Vector2 center, out float orthographicSize)
        {
            float aspect = GetAspect();
            orthographicSize = roomViewSize;
            center = link.position;

            // 'along' is the axis along the wall: y (1) for a door on a left/right edge, x (0) for a top/bottom one.
            bool sideDoor = link.side == DoorSide.Left || link.side == DoorSide.Right;
            int along = sideDoor ? 1 : 0;
            float halfView = sideDoor ? orthographicSize : orthographicSize * aspect;

            // The stretch of wall both rooms have around the door. The sea is open, so there only roomA counts.
            Rect boundsA = link.roomA.GetBounds();
            float wallStart = boundsA.min[along];
            float wallEnd = boundsA.max[along];
            if (link.roomB != null)
            {
                Rect boundsB = link.roomB.GetBounds();
                wallStart = Mathf.Max(wallStart, boundsB.min[along]);
                wallEnd = Mathf.Min(wallEnd, boundsB.max[along]);
            }

            if (wallEnd - wallStart >= halfView * 2f)
            {
                // Centred on the door, slid along the wall just enough to stay inside both rooms.
                center[along] = Mathf.Clamp(link.position[along], wallStart + halfView, wallEnd - halfView);
            }
            else
            {
                // The shared wall is shorter than the view: zoom in until the view fits it.
                center[along] = (wallStart + wallEnd) / 2f;
                float fitHalf = (wallEnd - wallStart) / 2f;
                orthographicSize = sideDoor ? fitHalf : fitHalf / aspect;
            }
        }

        // The enter box (entering = true) or leave box of a door view placed by FrameDoor (see the header):
        // across the door, the door type's Enter / Leave Distance on each side of the door line; along the wall,
        // the view shrunk by Enter / Leave Margin. Never reaches past the view's edge minus Leave Margin.
        private Rect GetDoorBox(DoorLink link, Vector2 center, float orthographicSize, bool entering)
        {
            Rect view = GetView(center, orthographicSize);
            Rect box = Shrink(view, entering ? enterMargin : leaveMargin);   // along the wall

            bool sideDoor = link.side == DoorSide.Left || link.side == DoorSide.Right;
            float distance;
            if (sideDoor)
            {
                distance = entering ? sideDoorEnterDistance : sideDoorLeaveDistance;
            }
            else
            {
                distance = entering ? upDownDoorEnterDistance : upDownDoorLeaveDistance;
            }

            // Across the door. The view's center is always on the door line across the door (FrameDoor only slides
            // it along the wall), so measuring from the center is measuring from the door line.
            float halfViewAcross = (sideDoor ? view.width : view.height) / 2f;
            float halfAcross = Mathf.Min(distance, Mathf.Max(0f, halfViewAcross - leaveMargin));
            if (sideDoor)
            {
                return new Rect(center.x - halfAcross, box.y, halfAcross * 2f, box.height);
            }
            return new Rect(box.x, center.y - halfAcross, box.width, halfAcross * 2f);
        }

        // ---------------------------------------------------------------- Helpers

        /// <summary>
        /// Whether the camera has settled on this room: the room view is showing (not a door view) and no blend is
        /// playing. The TutorialGuide waits for it, so a card never pops up halfway through a camera move.
        ///
        /// Example:  if (cameraDirector.IsSettledOn(room)) { /* the player can see the whole room now */ }
        /// </summary>
        /// <param name="room">The room to check (null = the sea).</param>
        /// <returns>true once the room view of this room shows and the camera has stopped blending.</returns>
        public bool IsSettledOn(Room room)
        {
            return currentDoor == null && currentRoom == room && !IsBlending();
        }

        /// <summary>
        /// Whether the camera is blending from one view to another right now (into or out of a door view, or the
        /// sub's aim camera).
        ///
        /// Example:  if (!cameraDirector.IsBlending()) { /* the view is still */ }
        /// </summary>
        /// <returns>true while a blend plays; false when the view is still (or there is no camera brain).</returns>
        public bool IsBlending()
        {
            if (brain == null)
            {
                brain = CinemachineCore.FindPotentialTargetBrain(diveCamera);
            }
            return brain != null && brain.IsBlending;
        }

        /// <summary>
        /// Zoom to fit: the Orthographic Size a camera needs so its view fits inside this box. Normally the size
        /// asked for; smaller only if the box is narrower (or shorter) than that view on this screen, e.g. a
        /// one-screen-wide room on a screen wider than 16:9. The Sub's aim camera uses it too.
        ///
        /// Example:  lens.OrthographicSize = CameraDirector.FitViewToBox(9f, room.GetBounds(), camera.aspect);
        /// </summary>
        /// <param name="orthographicSize">The size the camera normally has (half the view's height, in units).</param>
        /// <param name="box">The box to stay inside, in world units (a room's bounds).</param>
        /// <param name="aspect">The screen's width / height.</param>
        /// <returns>orthographicSize, or smaller so the whole view fits inside the box.</returns>
        public static float FitViewToBox(float orthographicSize, Rect box, float aspect)
        {
            if (box.width <= 0f || box.height <= 0f || aspect <= 0f)
            {
                return orthographicSize;   // no real box to fit: keep the normal view rather than zoom in to nothing
            }
            float fitWidth = box.width / (2f * aspect);
            float fitHeight = box.height / 2f;
            return Mathf.Min(orthographicSize, fitWidth, fitHeight);
        }

        /// <summary>
        /// The confiner setting every room camera needs: Oversize Window ON. Without it, a room exactly one screen
        /// wide or tall (a 32-wide shaft, an 18-tall corridor) leaves the camera no room to move, and the confiner
        /// parks it in the middle of the room, losing the sub. With it, the camera slides along the room's middle.
        /// The Sub's aim camera uses it too.
        ///
        /// Example:  confiner.OversizeWindow = CameraDirector.MakeOversizeWindow(camera.Lens.OrthographicSize);
        /// </summary>
        /// <param name="orthographicSize">The camera's Lens Orthographic Size (the biggest view it will have).</param>
        /// <returns>Settings for CinemachineConfiner2D.OversizeWindow.</returns>
        public static CinemachineConfiner2D.OversizeWindowSettings MakeOversizeWindow(float orthographicSize)
        {
            CinemachineConfiner2D.OversizeWindowSettings settings = new CinemachineConfiner2D.OversizeWindowSettings();
            settings.Enabled = true;
            settings.MaxWindowSize = orthographicSize + 1f;   // a little above the view, so an exact fit is covered
            settings.Padding = 0f;
            return settings;
        }

        // The screen's width / height, from the DiveCamera (DefaultAspect before its first frame).
        private float GetAspect()
        {
            float aspect = diveCamera.State.Lens.Aspect;
            return aspect > 0.01f ? aspect : DefaultAspect;
        }

        // The box a camera at 'center' with this Orthographic Size shows.
        private Rect GetView(Vector2 center, float orthographicSize)
        {
            float halfWidth = orthographicSize * GetAspect();
            return new Rect(center.x - halfWidth, center.y - orthographicSize, halfWidth * 2f, orthographicSize * 2f);
        }

        // The box made smaller by 'margin' on every side (never below zero size), around the same center.
        private static Rect Shrink(Rect box, float margin)
        {
            float width = Mathf.Max(0f, box.width - margin * 2f);
            float height = Mathf.Max(0f, box.height - margin * 2f);
            return new Rect(box.center.x - width / 2f, box.center.y - height / 2f, width, height);
        }

        private static void DrawRect(Rect box, Color color)
        {
            Gizmos.color = color;
            Gizmos.DrawWireCube(box.center, box.size);
        }
    }
}
