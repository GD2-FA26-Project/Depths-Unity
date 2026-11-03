using Depths.Combat;
using Depths.Core;
using Depths.Player;
using Depths.Progression;
using UnityEngine;
using UnityEngine.UIElements;

namespace Depths.UI
{
    /// <summary>
    /// THE DIVE HUD: hull, salvage, depth, weapon slots, dodge, oxygen and the extraction meter.
    ///
    /// Owns: showing the RunState's values (read every frame).
    /// Never does: change the game. It only reads the RunState and GameFlow's phase.
    ///
    /// Visibility rule: hidden while GameFlow's phase is AtBase; shown from the launch on, also behind the
    /// results popup (the screen fade is drawn by GameFlow, not here).
    ///
    /// The layout is in _Depth/UI/Hud.uxml and its looks in Hud.uss. This script finds the elements
    /// by the names given in Hud.uxml (the constants below) and fills in their values.
    ///
    /// Setup: a GameObject with a UIDocument (Source Asset = Hud.uxml, Panel Settings assigned)
    /// and this component with the RunState asset assigned. The scene also needs a GameFlow.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class Hud : MonoBehaviour
    {
        [SerializeField] private RunState run;

        // Element names in Hud.uxml. If you rename an element there, change it here too.
        private const string HudName = "hud";
        private const string HullLabelName = "hull-label";
        private const string HullFillName = "hull-fill";
        private const string SalvageLabelName = "salvage-label";
        private const string DepthLabelName = "depth-label";
        private const string OxygenFillName = "oxygen-fill";
        private const string OxygenLabelName = "oxygen-label";
        private const string ExtractPanelName = "extract-panel";
        private const string ExtractFillName = "extract-fill";
        private const string DodgeFillName = "dodge-fill";
        private const string SlotName = "slot-";           // + slot number: "slot-0", "slot-1"; one per Submarine.SlotCount
        private const string SlotWeaponNameSuffix = "-name"; // "slot-0-name"

        // The class Hud.uss uses to highlight the selected weapon slot.
        private const string SelectedSlotClass = "slot--selected";

        // The class Hud.uss uses to gray out the dodge bar until the dodge is ready again.
        private const string DodgeChargingClass = "bar-fill--dodge-charging";

        private VisualElement hud;
        private Label hullLabel;
        private VisualElement hullFill;
        private Label salvageLabel;
        private Label depthLabel;
        private VisualElement oxygenFill;
        private Label oxygenLabel;
        private VisualElement extractPanel;
        private VisualElement extractFill;
        private VisualElement dodgeFill;
        private VisualElement[] slots = new VisualElement[Submarine.SlotCount];
        private Label[] slotWeaponNames = new Label[Submarine.SlotCount];

        // ---------------------------------------------------------------- Unity events

        // Find every element we update, once. (The UIDocument builds the screen from Hud.uxml
        // in its own OnEnable, which runs before this one because it is added first.)
        private void OnEnable()
        {
            VisualElement root = GetComponent<UIDocument>().rootVisualElement;

            hud = root.Q<VisualElement>(HudName);
            hullLabel = root.Q<Label>(HullLabelName);
            hullFill = root.Q<VisualElement>(HullFillName);
            salvageLabel = root.Q<Label>(SalvageLabelName);
            depthLabel = root.Q<Label>(DepthLabelName);
            oxygenFill = root.Q<VisualElement>(OxygenFillName);
            oxygenLabel = root.Q<Label>(OxygenLabelName);
            extractPanel = root.Q<VisualElement>(ExtractPanelName);
            extractFill = root.Q<VisualElement>(ExtractFillName);
            dodgeFill = root.Q<VisualElement>(DodgeFillName);

            for (int i = 0; i < Submarine.SlotCount; i++)
            {
                slots[i] = root.Q<VisualElement>(SlotName + i);
                slotWeaponNames[i] = root.Q<Label>(SlotName + i + SlotWeaponNameSuffix);
            }
        }

        // Start runs after every object's OnEnable, so a GameFlow in the scene has registered itself by now.
        private void Start()
        {
            if (GameFlow.Current == null)
            {
                Debug.LogError("Hud: the scene needs a GameFlow.");
                enabled = false;
            }
        }

        // Show the current values. Reading a few numbers every frame is cheap and keeps this simple.
        private void Update()
        {
            ShowOnlyDuringDive();
            ShowHull();
            ShowSalvageAndDepth();
            ShowOxygen();
            ShowWeaponSlots();
            ShowExtraction();
            ShowDodge();
        }

        // ---------------------------------------------------------------- Each part of the HUD

        // Visibility rule: hidden at the base, shown from the launch on.
        private void ShowOnlyDuringDive()
        {
            if (GameFlow.Current.GetPhase() == GamePhase.AtBase)
            {
                hud.style.display = DisplayStyle.None;
            }
            else
            {
                hud.style.display = DisplayStyle.Flex;
            }
        }

        private void ShowHull()
        {
            float percent = Percent(run.Hull, run.MaxHull);
            hullLabel.text = "HULL " + Mathf.CeilToInt(percent) + "%";
            hullFill.style.width = Length.Percent(percent);
        }

        private void ShowSalvageAndDepth()
        {
            salvageLabel.text = "Salvage: " + run.Salvage;
            depthLabel.text = "Depth: " + Mathf.FloorToInt(run.Depth) + " m";
        }

        private void ShowOxygen()
        {
            float percent = Percent(run.Oxygen, run.MaxOxygen);
            oxygenLabel.text = Mathf.CeilToInt(percent) + "%";
            oxygenFill.style.height = Length.Percent(percent);
        }

        // Each slot shows its weapon's name; the selected one is highlighted.
        private void ShowWeaponSlots()
        {
            for (int i = 0; i < Submarine.SlotCount; i++)
            {
                WeaponData weapon = null;
                if (run.Weapons != null && i < run.Weapons.Length)
                {
                    weapon = run.Weapons[i];
                }

                if (weapon != null)
                {
                    slotWeaponNames[i].text = weapon.displayName;
                }
                else
                {
                    slotWeaponNames[i].text = "-"; // Empty slot.
                }

                slots[i].EnableInClassList(SelectedSlotClass, i == run.SelectedSlot);
            }
        }

        // The meter is only shown while the claw is latched (progress 0 to 1; -1 = not latched).
        private void ShowExtraction()
        {
            if (run.ExtractProgress < 0f)
            {
                extractPanel.style.display = DisplayStyle.None;
                return;
            }

            extractPanel.style.display = DisplayStyle.Flex;
            extractFill.style.width = Length.Percent(run.ExtractProgress * 100f);
        }

        // The bar refills after a dodge, and is grayed out until the dodge is ready again.
        private void ShowDodge()
        {
            dodgeFill.style.width = Length.Percent(run.DodgeCharge * 100f);
            dodgeFill.EnableInClassList(DodgeChargingClass, run.DodgeCharge < 1f);
        }

        // ---------------------------------------------------------------- Helpers

        // value / max as 0 - 100. Returns 0 if max is 0 (e.g. before the dive has started).
        private static float Percent(float value, float max)
        {
            if (max <= 0f)
            {
                return 0f;
            }
            return Mathf.Clamp(value / max * 100f, 0f, 100f);
        }
    }
}
