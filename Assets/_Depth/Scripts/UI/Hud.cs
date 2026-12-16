using System.Collections.Generic;
using Depths.Combat;
using Depths.Core;
using Depths.Player;
using Depths.Progression;
using UnityEngine;
using UnityEngine.UIElements;

namespace Depths.UI
{
    /// <summary>
    /// THE DIVE HUD: hull, salvage, depth, weapon slots, dash, oxygen and the extraction meter. Also the mouse
    /// pointer: the crosshair (Art/UI/cursor.png) replaces the system's arrow for the whole game, menus too.
    ///
    /// Owns: showing the RunState's values (read every frame), setting the mouse pointer once at the start, the
    ///       low air warning (the OXYGEN tag turns stamp colour, shows the seconds left, blinks and beeps) and the new
    ///       creature log page tag.
    /// Never does: change the game. It only reads the RunState, GameFlow's phase, and asks GameFlow whether a
    ///       creature's page was unlocked before (HasCreaturePage). Unlocking pages is GameFlow's (at the dive's end).
    ///
    /// New creature log page tag: the first time ever a creature's core is extracted (it lands in the RunState's
    /// Extracted Creatures and GameFlow says its page wasn't unlocked before), a paper tag slides in under the
    /// salvage tag: the creature drawn in a small window (CreatureDrawing), its number in the log and its name, and
    /// a NEW stamp. It stays New Page Seconds of game time (so it waits while the world is frozen behind a tutorial
    /// card), then slides out. Two at once show one after the other. Needs the CreatureLog asset (Creature Log).
    ///
    /// Low air warning: from Low Air Seconds left (20) the OXYGEN tag shows seconds instead of percent, turns stamp
    /// colour and beeps every Low Air Beep Interval; from Critical Air Seconds left (10) it beeps faster. The tag
    /// flashes red with each beep. The beep is _Depth/Audio/Resources/Low_Air_Beep.wav, loaded by name (no
    /// Inspector wiring): replace that file to change the sound. It is silent while the world is frozen (paused,
    /// tutorial cards) and once the dive has ended.
    ///
    /// Visibility rule: hidden while GameFlow's phase is StoryIntro, MainMenu, AtBase or Ending; shown from the launch on, also behind the
    /// results popup (the screen fade is drawn by GameFlow, not here). The crosshair is always shown.
    ///
    /// CHANGE CHECKLIST (crosshair size): the cooldown ring (.cooldown-ring in Hud.uss) is drawn around the
    /// crosshair, so it must stay bigger than the crosshair picture. A new picture also needs the import settings
    /// listed on the Crosshair field's tooltip.
    ///
    /// The layout is in _Depth/UI/Hud.uxml and its looks in Hud.uss. This script finds the elements
    /// by the names given in Hud.uxml (the constants below) and fills in their values.
    ///
    /// Setup: a GameObject with a UIDocument (Source Asset = Hud.uxml, Panel Settings assigned)
    /// and this component with the RunState and CreatureLog assets assigned. The scene also needs a GameFlow.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class Hud : MonoBehaviour
    {
        [SerializeField] private RunState run;

        [Header("Mouse pointer")]
        [Tooltip("The picture shown instead of the system's mouse arrow, for the whole game. The middle of the " +
                 "picture is the point that aims and clicks. Import settings it needs: Read/Write ticked, " +
                 "Compression None, no Mip Maps. Empty = the system's arrow.")]
        [SerializeField] private Texture2D crosshair;

        [Header("Cooldown ring (around the mouse)")]
        [Tooltip("The part of the ring that has filled up (the cooldown that has run out). The journal paper.")]
        [SerializeField] private Color ringFillColor = new Color(0.914f, 0.878f, 0.788f, 1f);

        [Tooltip("The empty ring behind it. The journal ink, a little see-through.")]
        [SerializeField] private Color ringTrackColor = new Color(0.227f, 0.165f, 0.133f, 0.75f);

        [Tooltip("How thick the filled line is, in pixels (at the 1920x1080 reference size). The track is a bit thicker.")]
        [Min(1f)]
        [SerializeField] private float ringLineWidth = 4f;

        [Header("New creature log page tag")]
        [Tooltip("The CreatureLog asset (_Depth/Data/CreatureLog): the creature's picture, number and name on the " +
                 "tag. Empty = no tag.")]
        [SerializeField] private CreatureLog creatureLog;

        [Tooltip("Seconds the tag stays in (game time, so not while the world is frozen), not counting its slide " +
                 "in and out.")]
        [Min(0.5f)]
        [SerializeField] private float newPageSeconds = 3f;

        [Header("Low air warning")]
        [Tooltip("Seconds of air left when the warning starts: the OXYGEN tag shows seconds, turns stamp colour, " +
                 "blinks and beeps. In seconds, not percent, so it gives the same time to turn back at every " +
                 "oxygen level.")]
        [Min(0f)]
        [SerializeField] private float lowAirSeconds = 20f;

        [Tooltip("Seconds of air left when the beeping gets faster.")]
        [Min(0f)]
        [SerializeField] private float criticalAirSeconds = 10f;

        [Tooltip("Seconds between beeps while air is low.")]
        [Min(0.1f)]
        [SerializeField] private float lowAirBeepInterval = 2f;

        [Tooltip("Seconds between beeps in the last (critical) seconds.")]
        [Min(0.1f)]
        [SerializeField] private float criticalAirBeepInterval = 0.7f;

        [Tooltip("How loud the beep is: 0 = silent, 1 = the file's full loudness.")]
        [Range(0f, 1f)]
        [SerializeField] private float beepVolume = 0.5f;

        // Element names in Hud.uxml. If you rename an element there, change it here too.
        private const string HudName = "hud";
        private const string HullLabelName = "hull-label";
        private const string HullFillName = "hull-fill";
        private const string CoreLabelName = "core-label";       // the number next to the core art (the salvage)
        private const string DepthLabelName = "depth-label";
        private const string OxygenPanelName = "oxygen-panel";
        private const string OxygenFillName = "oxygen-fill";
        private const string OxygenLabelName = "oxygen-label";
        private const string ExtractPanelName = "extract-panel";
        private const string ExtractFillName = "extract-fill";
        private const string ExtractTimeName = "extract-time";
        private const string DodgeFillName = "dodge-fill";
        private const string DashPanelName = "dash-panel";
        private const string StunSlotName = "stun-slot";
        private const string ExtractionSlotName = "extraction-slot";
        private const string StunCardName = "stun-card-";             // + index: "stun-card-0", "stun-card-1"; one per Submarine.WeaponsPerSlot
        private const string ExtractionCardName = "extraction-card-"; // + index: "extraction-card-0", "extraction-card-1"
        private const string CooldownRingName = "cooldown-ring";
        private const string NewPageTagName = "new-page-tag";
        private const string NewPageThumbName = "new-page-thumb";
        private const string NewPageNumberName = "new-page-number";
        private const string NewPageNameName = "new-page-name";

        // Class names in Hud.uss: the parts of a weapon card this script finds by class, and the classes it sets.
        private const string CardPictureClass = "weapon-card-picture";
        private const string CardNameClass = "weapon-card-name";
        private const string CardReloadFillClass = "weapon-card-reload-fill";
        private const string CardNoteClass = "weapon-card-note";        // only on the extraction cards
        private const string ActiveSlotClass = "slot--active";
        private const string CardFrontClass = "weapon-card--front";
        private const string CardBackClass = "weapon-card--back";
        private const string CardOutClass = "weapon-card--out";
        private const string CardEmptyClass = "weapon-card--empty";

        // How long the old front card is pulled out to the side before it tucks behind (a bit longer than the
        // .weapon-card transition in Hud.uss, so it reaches the side first).
        private const long SwapOutMilliseconds = 170;

        // The class Hud.uss uses to gray out the dodge bar until the dodge is ready again.
        private const string DodgeChargingClass = "bar-fill--dodge-charging";

        // The class Hud.uss uses to turn the extraction time red, and when the time starts blinking with it.
        private const string ExtractTimeUrgentClass = "extract-time--urgent";
        private const float UrgentTime = 3f;      // seconds left
        private const float BlinksPerSecond = 4f;

        // The classes Hud.uss uses for the low air warning: the stamp colour while air is low, and the red flash
        // that goes with each beep.
        private const string OxygenLowClass = "oxygen-panel--low";
        private const string OxygenFlashClass = "oxygen-panel--flash";

        // The class Hud.uss uses to slide the new creature log page tag in (without it, it's off the right edge).
        private const string NewPageShownClass = "new-page-tag--shown";

        // Seconds between one tag sliding out and the next sliding in (the .new-page-tag transition in Hud.uss).
        private const float NewPageSlideSeconds = 0.35f;

        // The beep's file name in a Resources folder, without .wav.
        private const string LowAirBeepClipName = "Low_Air_Beep";

        private VisualElement hud;
        private Label hullLabel;
        private VisualElement hullFill;
        private Label coreLabel;
        private Label depthLabel;
        private VisualElement oxygenPanel;
        private VisualElement oxygenFill;
        private Label oxygenLabel;
        private AudioClip lowAirBeep;
        private AudioSource beepSource;
        private float nextBeepIn;          // seconds until the next low air beep; 0 = beep now
        private VisualElement extractPanel;
        private VisualElement extractFill;
        private Label extractTimeLabel;
        private VisualElement dodgeFill;
        private VisualElement dashPanel;
        private SlotCards stunSlot;
        private SlotCards extractionSlot;
        private VisualElement cooldownRing;
        private float ringCharge = 1f;    // what the ring shows: 0 = just fired, 1 = ready
        private VisualElement newPageTag;
        private VisualElement newPageThumb;
        private Label newPageNumberLabel;
        private Label newPageNameLabel;
        private int checkedExtractions;                         // how many of run.ExtractedCreatures were checked
        private List<int> newPagesWaiting = new List<int>();    // creatures (index in the log) whose tag is still to show
        private bool newPageShowing;                            // the tag is in (or sliding in)
        private float newPageChangeTime;                        // a Time.time: when it slides out, or the next may slide in

        // One weapon slot on the HUD: a stack of cards, one per weapon of the slot.
        private class SlotCards
        {
            public VisualElement root;                                          // the slot (gets slot--active)
            public VisualElement[] cards = new VisualElement[Submarine.WeaponsPerSlot];
            public VisualElement[] pictures = new VisualElement[Submarine.WeaponsPerSlot];
            public Label[] names = new Label[Submarine.WeaponsPerSlot];
            public VisualElement[] reloadFills = new VisualElement[Submarine.WeaponsPerSlot];
            public Label[] notes = new Label[Submarine.WeaponsPerSlot];         // null on the stun cards
            public WeaponData[] shownWeapons = new WeaponData[Submarine.WeaponsPerSlot]; // what each card shows now
            public bool[] shownClawOut = new bool[Submarine.WeaponsPerSlot];   // whether it shows the claw-out look
            public bool[] filled = new bool[Submarine.WeaponsPerSlot];         // false until the card was filled once
            public int front = -1;                                              // the card in front; -1 = none yet
            public bool swapping;                                               // true while the swap plays
        }

        // ---------------------------------------------------------------- Unity events

        // Find every element we update, once. (The UIDocument builds the screen from Hud.uxml
        // in its own OnEnable, which runs before this one because it is added first.)
        private void OnEnable()
        {
            VisualElement root = GetComponent<UIDocument>().rootVisualElement;

            hud = root.Q<VisualElement>(HudName);
            hullLabel = root.Q<Label>(HullLabelName);
            hullFill = root.Q<VisualElement>(HullFillName);
            coreLabel = root.Q<Label>(CoreLabelName);
            depthLabel = root.Q<Label>(DepthLabelName);
            oxygenPanel = root.Q<VisualElement>(OxygenPanelName);
            oxygenFill = root.Q<VisualElement>(OxygenFillName);
            oxygenLabel = root.Q<Label>(OxygenLabelName);
            extractPanel = root.Q<VisualElement>(ExtractPanelName);
            extractFill = root.Q<VisualElement>(ExtractFillName);
            extractTimeLabel = root.Q<Label>(ExtractTimeName);
            dodgeFill = root.Q<VisualElement>(DodgeFillName);
            dashPanel = root.Q<VisualElement>(DashPanelName);

            stunSlot = FindSlot(root, StunSlotName, StunCardName);
            extractionSlot = FindSlot(root, ExtractionSlotName, ExtractionCardName);

            cooldownRing = root.Q<VisualElement>(CooldownRingName);
            cooldownRing.generateVisualContent += DrawCooldownRing;

            newPageTag = root.Q<VisualElement>(NewPageTagName);
            newPageThumb = root.Q<VisualElement>(NewPageThumbName);
            newPageNumberLabel = root.Q<Label>(NewPageNumberName);
            newPageNameLabel = root.Q<Label>(NewPageNameName);
        }

        private void OnDisable()
        {
            if (cooldownRing != null)
            {
                cooldownRing.generateVisualContent -= DrawCooldownRing;
            }
        }

        // Finds one slot and its cards (each card's picture and name are found by class inside the card).
        private static SlotCards FindSlot(VisualElement root, string slotName, string cardName)
        {
            SlotCards slot = new SlotCards();
            slot.root = root.Q<VisualElement>(slotName);
            for (int i = 0; i < Submarine.WeaponsPerSlot; i++)
            {
                slot.cards[i] = root.Q<VisualElement>(cardName + i);
                slot.pictures[i] = slot.cards[i].Q<VisualElement>(className: CardPictureClass);
                slot.names[i] = slot.cards[i].Q<Label>(className: CardNameClass);
                slot.reloadFills[i] = slot.cards[i].Q<VisualElement>(className: CardReloadFillClass);
                slot.notes[i] = slot.cards[i].Q<Label>(className: CardNoteClass);
            }
            return slot;
        }

        // Start runs after every object's OnEnable, so a GameFlow in the scene has registered itself by now.
        private void Start()
        {
            ShowCrosshair();

            lowAirBeep = Resources.Load<AudioClip>(LowAirBeepClipName);
            if (lowAirBeep == null)
            {
                Debug.LogError("Hud: no sound named " + LowAirBeepClipName + " in a Resources folder, " +
                               "the low air warning is silent.");
            }
            beepSource = gameObject.AddComponent<AudioSource>();
            beepSource.playOnAwake = false;

            if (GameFlow.Current == null)
            {
                Debug.LogError("Hud: the scene needs a GameFlow.");
                enabled = false;
            }
        }

        // Puts the crosshair in place of the system's mouse arrow. Its hot spot (the point that clicks) is the
        // picture's middle, counted from its top left corner. It stays until the game closes.
        private void ShowCrosshair()
        {
            if (crosshair == null)
            {
                Debug.LogWarning("Hud: no Crosshair picture assigned, the system's mouse arrow is used.");
                return;
            }
            Vector2 middle = new Vector2(crosshair.width / 2f, crosshair.height / 2f);
            UnityEngine.Cursor.SetCursor(crosshair, middle, CursorMode.Auto);  // UnityEngine's, not UI Toolkit's Cursor
        }

        // Show the current values. Reading a few numbers every frame is cheap and keeps this simple.
        private void Update()
        {
            ShowOnlyDuringDive();
            ShowHull();
            ShowSalvageAndDepth();
            ShowOxygen();
            ShowWeaponSlots();
            ShowCooldownRing();
            ShowExtraction();
            ShowDodge();
            ShowNewCreaturePage();
        }

        // ---------------------------------------------------------------- Each part of the HUD

        // Visibility rule: hidden during the opening credits, the story intro, the main menu, at the base and during the ending; shown from
        // the launch on.
        private void ShowOnlyDuringDive()
        {
            GamePhase phase = GameFlow.Current.GetPhase();
            if (phase == GamePhase.OpeningCredits || phase == GamePhase.StoryIntro || phase == GamePhase.MainMenu ||
                phase == GamePhase.AtBase || phase == GamePhase.Ending)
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

        // Salvage is shown as the core art (drawn by Hud.uss) and just the number.
        private void ShowSalvageAndDepth()
        {
            coreLabel.text = run.Salvage.ToString();
            depthLabel.text = Mathf.FloorToInt(run.Depth) + " m"; // "Depth:" is fixed text in Hud.uxml
        }

        // Percent normally. When air is low: seconds left, stamp colour, and (only while diving) a beep with a red
        // flash, faster in the last seconds.
        private void ShowOxygen()
        {
            float percent = Percent(run.Oxygen, run.MaxOxygen);
            oxygenFill.style.height = Length.Percent(percent);

            bool low = run.MaxOxygen > 0f && run.Oxygen <= lowAirSeconds;
            oxygenPanel.EnableInClassList(OxygenLowClass, low);
            if (low)
            {
                oxygenLabel.text = Mathf.CeilToInt(run.Oxygen) + " s";
            }
            else
            {
                oxygenLabel.text = Mathf.CeilToInt(percent) + "%";
            }

            if (!low || GameFlow.Current.GetPhase() != GamePhase.Diving)
            {
                oxygenPanel.RemoveFromClassList(OxygenFlashClass);
                nextBeepIn = 0f;   // so the first beep comes the moment air gets low
                return;
            }

            float interval = lowAirBeepInterval;
            if (run.Oxygen <= criticalAirSeconds)
            {
                interval = criticalAirBeepInterval;
            }
            // Time.deltaTime is 0 while the world is frozen (paused, a tutorial card), so the beeping waits too.
            nextBeepIn = Mathf.Min(nextBeepIn - Time.deltaTime, interval);
            if (nextBeepIn <= 0f)
            {
                if (lowAirBeep != null)
                {
                    beepSource.PlayOneShot(lowAirBeep, beepVolume);
                }
                nextBeepIn = interval;
            }
            // The tag flashes during the first half of each interval, so the flash and the beep go together.
            oxygenPanel.EnableInClassList(OxygenFlashClass, nextBeepIn > interval * 0.5f);
        }

        private void ShowWeaponSlots()
        {
            ShowSlot(stunSlot, run.StunWeapons, run.SelectedStunWeapon, run.ActiveSlot == WeaponKind.Stun,
                run.StunCharge, false);
            ShowSlot(extractionSlot, run.ExtractionWeapons, run.SelectedExtractionWeapon,
                run.ActiveSlot == WeaponKind.Extraction, run.ExtractionCharge, run.ClawOut);
        }

        // The active slot is highlighted. Each card shows its weapon (picture lying on its side, and name); the
        // selected weapon's card is in front. When the selection changes, the cards swap with a short animation.
        // The front card also shows the slot's cooldown (pencil hatching that clears as it runs out) and, on the
        // extraction slot, the claw-out look while a claw is out (it is always the selected weapon's claw).
        // charge: 0 = just fired, 1 = ready.
        private void ShowSlot(SlotCards slot, WeaponData[] weapons, int selected, bool isActive, float charge,
            bool clawOut)
        {
            slot.root.EnableInClassList(ActiveSlotClass, isActive);

            if (selected < 0 || selected >= slot.cards.Length)
            {
                selected = 0;
            }

            for (int i = 0; i < slot.cards.Length; i++)
            {
                WeaponData weapon = null;
                if (weapons != null && i < weapons.Length)
                {
                    weapon = weapons[i];
                }
                ShowCard(slot, i, weapon, clawOut && i == selected);

                // Only the front card shows the cooldown; the cards behind are covered anyway.
                float hatched = 0f;
                if (i == slot.front)
                {
                    hatched = 1f - charge;
                }
                slot.reloadFills[i].style.width = Length.Percent(hatched * 100f);
            }

            if (slot.swapping || slot.front == selected)
            {
                return;
            }

            // The first time: no animation, just put the selected card in front.
            if (slot.front < 0)
            {
                PutInFront(slot, selected);
                return;
            }

            // A swap: the old front card is pulled out to the side (still on top), then the selected card is
            // brought to the front and the old one tucks behind it. Hud.uss animates both moves.
            VisualElement oldFront = slot.cards[slot.front];
            oldFront.AddToClassList(CardOutClass);
            slot.swapping = true;
            oldFront.schedule.Execute(() =>
            {
                oldFront.RemoveFromClassList(CardOutClass);
                PutInFront(slot, selected);
                slot.swapping = false;
            }).StartingIn(SwapOutMilliseconds);
        }

        // Fills one card with its weapon, only when something changed (setting a picture every frame is wasteful).
        // No weapon: the faded card named "Empty". Claw out: the turret without its claw (if the weapon has that
        // art) and the "on the line" note.
        private static void ShowCard(SlotCards slot, int index, WeaponData weapon, bool clawOut)
        {
            if (slot.filled[index] && slot.shownWeapons[index] == weapon && slot.shownClawOut[index] == clawOut)
            {
                return;
            }
            slot.filled[index] = true;
            slot.shownWeapons[index] = weapon;
            slot.shownClawOut[index] = clawOut;

            slot.cards[index].EnableInClassList(CardEmptyClass, weapon == null);
            if (slot.notes[index] != null)
            {
                slot.notes[index].style.display = clawOut ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (weapon == null)
            {
                slot.pictures[index].style.backgroundImage = StyleKeyword.Null;   // back to Hud.uss (no picture)
                slot.names[index].text = "Empty";
                return;
            }

            Sprite picture = weapon.turretSprite;
            if (clawOut && weapon.turretEmptySprite != null)
            {
                picture = weapon.turretEmptySprite;
            }
            slot.pictures[index].style.backgroundImage = new StyleBackground(picture);
            slot.names[index].text = weapon.displayName;
        }

        // The ring around the mouse: shown only during the dive while the active slot is reloading (not while a
        // claw is out: the extraction card says so instead). It fills up as the cooldown runs out.
        private void ShowCooldownRing()
        {
            float charge = run.StunCharge;
            bool waitingForClaw = false;
            if (run.ActiveSlot == WeaponKind.Extraction)
            {
                charge = run.ExtractionCharge;
                waitingForClaw = run.ClawOut;
            }

            bool show = GameFlow.Current.GetPhase() == GamePhase.Diving && charge < 1f && !waitingForClaw;
            cooldownRing.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show || cooldownRing.panel == null)
            {
                return;
            }

            // The mouse's screen position (0, 0 = bottom left) into the HUD's own coordinates (0, 0 = top left).
            Vector2 screen = run.AimScreenPosition;
            Vector2 panelPosition = RuntimePanelUtils.ScreenToPanel(cooldownRing.panel,
                new Vector2(screen.x, Screen.height - screen.y));
            Vector2 local = cooldownRing.parent.WorldToLocal(panelPosition);
            cooldownRing.style.left = local.x;    // Hud.uss's translate centers the ring on this point
            cooldownRing.style.top = local.y;

            if (!Mathf.Approximately(ringCharge, charge))
            {
                ringCharge = charge;
                cooldownRing.MarkDirtyRepaint();  // draw it again (DrawCooldownRing)
            }
        }

        // Draws the ring: the empty track all the way round, then the filled part clockwise from the top.
        private void DrawCooldownRing(MeshGenerationContext context)
        {
            Rect area = cooldownRing.contentRect;
            Vector2 center = area.center;
            float radius = Mathf.Min(area.width, area.height) / 2f - ringLineWidth - 1f;

            Painter2D painter = context.painter2D;
            painter.lineCap = LineCap.Round;

            painter.lineWidth = ringLineWidth + 3f;
            painter.strokeColor = ringTrackColor;
            painter.BeginPath();
            painter.Arc(center, radius, Angle.Degrees(0f), Angle.Degrees(360f));
            painter.Stroke();

            if (ringCharge <= 0f)
            {
                return;
            }
            painter.lineWidth = ringLineWidth;
            painter.strokeColor = ringFillColor;
            painter.BeginPath();
            painter.Arc(center, radius, Angle.Degrees(-90f), Angle.Degrees(-90f + 360f * ringCharge));
            painter.Stroke();
        }

        // Puts one card in front (drawn last, so on top) and every other card behind it.
        private static void PutInFront(SlotCards slot, int index)
        {
            for (int i = 0; i < slot.cards.Length; i++)
            {
                slot.cards[i].EnableInClassList(CardFrontClass, i == index);
                slot.cards[i].EnableInClassList(CardBackClass, i != index);
            }
            slot.cards[index].BringToFront();
            slot.front = index;
        }

        // The meter is only shown while the claw is latched (progress 0 to 1; -1 = not latched), with the time left.
        private void ShowExtraction()
        {
            if (run.ExtractProgress < 0f)
            {
                extractPanel.style.display = DisplayStyle.None;
                return;
            }

            extractPanel.style.display = DisplayStyle.Flex;
            extractFill.style.width = Length.Percent(run.ExtractProgress * 100f);
            ShowExtractionTime();
        }

        // Time left in whole seconds, rounded up, so it reads 0 only when time is up. Hidden without a time limit
        // (-1). Blinks red in the last seconds.
        private void ShowExtractionTime()
        {
            if (run.ExtractTimeLeft < 0f)
            {
                extractTimeLabel.style.display = DisplayStyle.None;
                return;
            }

            extractTimeLabel.style.display = DisplayStyle.Flex;
            extractTimeLabel.text = Mathf.CeilToInt(run.ExtractTimeLeft).ToString();

            bool urgent = run.ExtractTimeLeft <= UrgentTime;
            bool blinkOn = Mathf.Repeat(Time.time * BlinksPerSecond, 1f) < 0.5f;
            extractTimeLabel.EnableInClassList(ExtractTimeUrgentClass, urgent && blinkOn);
        }

        // The dash bar: hidden until the Dash upgrade is owned. It refills after a dash, and is grayed out until
        // the dash is ready again.
        private void ShowDodge()
        {
            dashPanel.style.display = run.HasDash ? DisplayStyle.Flex : DisplayStyle.None;
            dodgeFill.style.width = Length.Percent(run.DodgeCharge * 100f);
            dodgeFill.EnableInClassList(DodgeChargingClass, run.DodgeCharge < 1f);
        }

        // ---------------------------------------------------------------- Helpers

        // value / max as 0 - 100. Returns 0 if max is 0 (e.g. before the dive has started).
        // ---------------------------------------------------------------- New creature log page

        // Checks the creatures extracted since the last frame: one whose page wasn't unlocked before gets a tag. Then
        // slides the tag: in for New Page Seconds, out, and the next waiting one in.
        private void ShowNewCreaturePage()
        {
            if (creatureLog == null)
            {
                return;
            }

            // A new dive cleared the list: check it from the start again.
            if (run.ExtractedCreatures.Count < checkedExtractions)
            {
                checkedExtractions = 0;
            }
            while (checkedExtractions < run.ExtractedCreatures.Count)
            {
                string creatureId = run.ExtractedCreatures[checkedExtractions];
                checkedExtractions++;
                int index = FindCreature(creatureId);
                if (index >= 0 && !GameFlow.Current.HasCreaturePage(creatureId))
                {
                    newPagesWaiting.Add(index);
                }
            }

            if (Time.time < newPageChangeTime)
            {
                return;
            }

            if (newPageShowing)
            {
                newPageTag.RemoveFromClassList(NewPageShownClass);
                newPageShowing = false;
                newPageChangeTime = Time.time + NewPageSlideSeconds;   // fully out before the next one comes in
                return;
            }

            if (newPagesWaiting.Count > 0)
            {
                FillNewPageTag(newPagesWaiting[0]);
                newPagesWaiting.RemoveAt(0);
                newPageTag.AddToClassList(NewPageShownClass);
                newPageShowing = true;
                newPageChangeTime = Time.time + NewPageSlideSeconds + newPageSeconds;
            }
        }

        // Puts a creature on the tag: its first pictures in the small window, "No. 3 in the creature log", its name.
        private void FillNewPageTag(int index)
        {
            Creature creature = creatureLog.creatures[index];
            newPageNumberLabel.text = "No. " + (index + 1) + " in the creature log";
            newPageNameLabel.text = creature.displayName;

            newPageThumb.Clear();
            if (creature.animations.Count > 0)
            {
                CreatureDrawing.DrawParts(newPageThumb, creature, creature.animations[0]);
            }
        }

        // The creature's place in the log (0 = No. 1), or -1 if the log has no creature with this id.
        private int FindCreature(string creatureId)
        {
            for (int i = 0; i < creatureLog.creatures.Count; i++)
            {
                if (creatureLog.creatures[i].id == creatureId)
                {
                    return i;
                }
            }
            return -1;
        }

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
