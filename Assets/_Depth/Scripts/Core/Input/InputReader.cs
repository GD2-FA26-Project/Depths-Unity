using UnityEngine;
using UnityEngine.InputSystem;

namespace Depths.Core
{
    /// <summary>
    /// The only class in the game that talks to the Input System.
    /// Every other script asks this class what the player wants to do.
    ///
    /// How to use it from any script:
    ///   1. Add a field:  [SerializeField] private InputReader input;
    ///   2. In the Inspector, drag the InputReader asset (in _Depth/Settings) into that field.
    ///   3. Call the methods below, e.g.  Vector2 move = input.GetMove();
    /// </summary>
    [CreateAssetMenu(fileName = "InputReader", menuName = "Depths/Input Reader")]
    public class InputReader : ScriptableObject
    {
        // The actions defined in DepthsControls.inputactions: the Sub map (Move, Aim, PrimaryFire, SecondaryFire,
        // Dodge, slot keys Q/E) and the Menu map (Pause, Map). Each map is switched on and off on its own.
        private DepthsControls controls;

        // Runs automatically when the asset is loaded: creates the controls (once).
        // It does NOT turn them on; see EnableGameplayInput for why.
        private void OnEnable()
        {
            if (controls == null)
            {
                controls = new DepthsControls();
            }
        }

        /// <summary>
        /// Turns on the sub controls (WASD, mouse aim, fire buttons, dodge).
        /// Until this is called, every method below reports "nothing pressed".
        ///
        /// Must be called each time Play mode starts, e.g. from OnEnable of a script in the scene.
        /// The Input System switches all controls off when you exit Play mode, and because
        /// domain reload is disabled, this asset is not reloaded to switch them back on by itself.
        /// Example:  input.EnableGameplayInput();
        /// </summary>
        public void EnableGameplayInput()
        {
            controls.Sub.Enable();
        }

        /// <summary>
        /// Turns off the sub controls, e.g. while a menu is open or after the sub is destroyed.
        /// Every method below then reports "nothing pressed" until EnableGameplayInput is called again.
        /// Example:  input.DisableGameplayInput();
        /// </summary>
        public void DisableGameplayInput()
        {
            controls.Sub.Disable();
        }

        /// <summary>
        /// Turns on the menu keys (Escape to pause, M for the map). They are separate from the sub controls and stay
        /// on while the game is paused, so Escape and M still work after the sub controls are switched off.
        ///
        /// Must be called each time Play mode starts (same reason as EnableGameplayInput). GameFlow does it in Start.
        /// Example:  input.EnableMenuInput();
        /// </summary>
        public void EnableMenuInput()
        {
            controls.Menu.Enable();
        }

        /// <summary>
        /// Turns off the menu keys. GameFlow does it in OnDisable (when the scene unloads or Play mode exits).
        /// Example:  input.DisableMenuInput();
        /// </summary>
        public void DisableMenuInput()
        {
            controls.Menu.Disable();
        }

        /// <summary>
        /// Was the pause key (Escape) pressed down this frame? Works while the game is paused too,
        /// because it belongs to the menu keys, not the sub controls.
        ///
        /// Call this from Update only (see PrimaryFirePressedThisFrame for why).
        /// Example:  if (input.PausePressedThisFrame()) { /* pause, or resume if already paused */ }
        /// </summary>
        /// <returns>
        /// True only on the single frame the key went down. False while the menu keys are off.
        /// </returns>
        public bool PausePressedThisFrame()
        {
            return controls.Menu.Pause.WasPressedThisFrame();
        }

        /// <summary>
        /// Was the map key (M) pressed down this frame? Works while the game is paused too,
        /// because it belongs to the menu keys, not the sub controls.
        ///
        /// Call this from Update only (see PrimaryFirePressedThisFrame for why).
        /// Example:  if (input.MapPressedThisFrame()) { /* open the map, or close it if it's open */ }
        /// </summary>
        /// <returns>
        /// True only on the single frame the key went down. False while the menu keys are off.
        /// </returns>
        public bool MapPressedThisFrame()
        {
            return controls.Menu.Map.WasPressedThisFrame();
        }

        /// <summary>
        /// The direction the player wants to move (WASD).
        ///
        /// Safe to call from Update or FixedUpdate.
        /// Example:  rb.linearVelocity = input.GetMove() * speed;
        /// </summary>
        /// <returns>
        /// x: -1 = left, 1 = right.  y: -1 = down, 1 = up.
        /// (0, 0) when no key is pressed.
        /// Each axis is independent: W + D returns (1, 1), not (0.71, 0.71).
        /// This lets the sub use separate horizontal and vertical speeds.
        /// </returns>
        public Vector2 GetMove()
        {
            return controls.Sub.Move.ReadValue<Vector2>();
        }

        /// <summary>
        /// Where the mouse cursor is on the screen.
        ///
        /// This is a SCREEN position, not a position in the game world.
        /// To aim at something in the world, convert it first:
        ///   Vector2 worldPoint = Camera.main.ScreenToWorldPoint(input.GetAimScreenPosition());
        ///   Vector2 aimDirection = (worldPoint - (Vector2)transform.position).normalized;
        /// </summary>
        /// <returns>
        /// Position in pixels. (0, 0) is the bottom-left corner of the screen,
        /// (Screen.width, Screen.height) is the top-right corner.
        /// </returns>
        public Vector2 GetAimScreenPosition()
        {
            return controls.Sub.Aim.ReadValue<Vector2>();
        }

        /// <summary>
        /// Moves the mouse cursor to a point on the screen, e.g. to keep it inside an area.
        /// GetAimScreenPosition reports the new position from the next frame on.
        /// Does nothing without a mouse.
        ///
        /// Example:  input.MoveAimCursor(mainCamera.WorldToScreenPoint(allowedWorldPoint));
        /// </summary>
        /// <param name="screenPosition">Position in pixels, as GetAimScreenPosition returns it
        /// ((0, 0) = bottom-left corner of the screen).</param>
        public void MoveAimCursor(Vector2 screenPosition)
        {
            if (Mouse.current != null)
            {
                Mouse.current.WarpCursorPosition(screenPosition);
            }
        }

        /// <summary>
        /// Was the primary fire button (left mouse) pressed down this frame?
        /// Fires the selected weapon of the active slot.
        ///
        /// Call this from Update only. In FixedUpdate a click can be missed or counted twice,
        /// because FixedUpdate does not run exactly once per frame.
        /// Example:  if (input.PrimaryFirePressedThisFrame()) FireSelectedWeapon();
        /// </summary>
        /// <returns>
        /// True only on the single frame the button went down.
        /// Holding the button does NOT keep returning true; the player must click again.
        /// </returns>
        public bool PrimaryFirePressedThisFrame()
        {
            return controls.Sub.PrimaryFire.WasPressedThisFrame();
        }

        /// <summary>
        /// Is the primary fire button (left mouse) held down right now? Used to aim the claw: hold to aim.
        ///
        /// Safe to call from Update or FixedUpdate.
        /// Example:  if (input.PrimaryFireHeld()) { /* keep aiming */ }
        /// </summary>
        /// <returns>True on every frame while the button is down, including the frame it went down.</returns>
        public bool PrimaryFireHeld()
        {
            return controls.Sub.PrimaryFire.IsPressed();
        }

        /// <summary>
        /// Was the primary fire button (left mouse) let go this frame? Used to fire the aimed claw.
        ///
        /// Call this from Update only (see PrimaryFirePressedThisFrame for why).
        /// Example:  if (input.PrimaryFireReleasedThisFrame()) { /* fire the claw */ }
        /// </summary>
        /// <returns>True only on the single frame the button came up.</returns>
        public bool PrimaryFireReleasedThisFrame()
        {
            return controls.Sub.PrimaryFire.WasReleasedThisFrame();
        }

        /// <summary>
        /// Was the secondary fire button (right mouse) pressed down this frame?
        /// Not used yet: reserved for a later design decision.
        ///
        /// Call this from Update only (see PrimaryFirePressedThisFrame for why).
        /// </summary>
        /// <returns>
        /// True only on the single frame the button went down.
        /// Holding the button does NOT keep returning true; the player must click again.
        /// </returns>
        public bool SecondaryFirePressedThisFrame()
        {
            return controls.Sub.SecondaryFire.WasPressedThisFrame();
        }

        /// <summary>
        /// Was the dodge key (Space) pressed down this frame?
        ///
        /// Call this from Update only (see PrimaryFirePressedThisFrame for why).
        /// Example:  if (input.DodgePressedThisFrame()) { /* burst of speed */ }
        /// </summary>
        /// <returns>
        /// True only on the single frame the key went down.
        /// Holding the key does NOT keep returning true; the player must press again.
        /// </returns>
        public bool DodgePressedThisFrame()
        {
            return controls.Sub.Dodge.WasPressedThisFrame();
        }

        /// <summary>
        /// Which slot key (Q or E) was pressed down this frame? Q is the stun slot, E the extraction slot.
        /// The sub then switches to that slot, or to the slot's other weapon if that slot is already in use.
        ///
        /// Call this from Update only (see PrimaryFirePressedThisFrame for why).
        /// Example:  int slot = input.GetSlotPressedThisFrame();  if (slot == 1) { /* extraction slot */ }
        /// </summary>
        /// <returns>
        /// 0 if Q was pressed, 1 if E was pressed (numbers start at 0, like array indexes).
        /// -1 if no slot key was pressed this frame.
        /// </returns>
        public int GetSlotPressedThisFrame()
        {
            if (controls.Sub.StunSlot.WasPressedThisFrame())
            {
                return 0;
            }
            if (controls.Sub.ExtractionSlot.WasPressedThisFrame())
            {
                return 1;
            }
            return -1;
        }
    }
}
