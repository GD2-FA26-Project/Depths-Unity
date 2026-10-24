using UnityEngine;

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
        // The actions defined in DepthsControls.inputactions (Move, Aim, PrimaryFire, SecondaryFire).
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
        /// Turns on the sub controls (WASD, mouse aim, fire buttons).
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
        /// Was the primary fire button (left mouse) pressed down this frame?
        /// Fires the weapon in the selected slot.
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
        /// Which weapon slot key (1 or 2) was pressed down this frame?
        ///
        /// Call this from Update only (see PrimaryFirePressedThisFrame for why).
        /// Example:  int slot = input.GetSlotPressedThisFrame();  if (slot != -1) SelectSlot(slot);
        /// </summary>
        /// <returns>
        /// 0 if key 1 was pressed, 1 if key 2 was pressed (slot numbers start at 0, like array indexes).
        /// -1 if no slot key was pressed this frame.
        /// </returns>
        public int GetSlotPressedThisFrame()
        {
            if (controls.Sub.SelectSlot1.WasPressedThisFrame())
            {
                return 0;
            }
            if (controls.Sub.SelectSlot2.WasPressedThisFrame())
            {
                return 1;
            }
            return -1;
        }
    }
}
