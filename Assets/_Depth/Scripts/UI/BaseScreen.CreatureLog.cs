using System.Collections.Generic;
using System.Globalization;
using Depths.Combat;
using Depths.Core;
using Depths.Enemies;
using UnityEngine;
using UnityEngine.UIElements;

namespace Depths.UI
{
    /// <summary>
    /// THE BASE SCREEN, second file: the creature log page (CREATURE LOG on the shore view). Same class as
    /// BaseScreen.cs, where its fields are; see the header there for what the page shows.
    ///
    /// How the animation is drawn: no camera. Each drawn part of the creature (one for most, five for the worm) is an
    /// element in the window with the part's picture as its background (CreatureDrawing, which the Hud's new page
    /// tag uses too); UpdateCreatureAnimation (called by Update)
    /// swaps the pictures at the animation's Frames Per Second, in real time. The card's small window in the list is
    /// drawn the same way, held on the first pictures.
    /// An animation with a Shot (the coral's Attack) also fires: each time it reaches the shot's frame, one more
    /// element with the shot's picture flies in a straight line from the shot's Start until it leaves the window.
    ///
    /// Locked or not: a creature is unlocked once the Profile has its id (GameFlow saves it when a dive in which its
    /// core was extracted ends). This page only reads the Profile.
    ///
    /// NEW stamps: a page unlocked but not looked at yet (Profile.IsCreatureNew) has a rust NEW stamp on its card, and
    /// the CREATURE LOG button has one while any page does. Opening the log picks the first new page; picking a card
    /// asks GameFlow.MarkCreaturePageSeen (saved at once), which takes its stamp off for good.
    ///
    /// To change...
    ///   - a creature (name, notes, pictures, animations), or add one:  _Depth/Data/CreatureLog/CreatureLog.asset.
    ///   - the page layout:                                             Base.uxml (creature-log-page).
    ///   - how it looks:                                                Base.uss (Creature log page).
    ///   - a creature's stats:                                          its EnemyData (the asset entry's Stats).
    ///   - which stats show, their names:                               ShowCreatureStats below.
    ///   - what a locked page says:                                     LockedName / LockedNote below.
    /// </summary>
    public partial class BaseScreen
    {
        // What a locked creature shows instead of its name and notes.
        private const string LockedName = "???";
        private const string LockedNote = "Not studied yet.\nExtract this creature's core to fill in this page.";

        // ---------------------------------------------------------------- Set up, open, close

        // Finds the page's parts and hooks up its buttons. Without a CreatureLog asset, CREATURE LOG stays disabled.
        private void SetUpCreatureLogPage(VisualElement root)
        {
            creatureLogPage = root.Q<VisualElement>(CreatureLogPageName);
            creatureLogPage.style.display = DisplayStyle.None;
            creatureLogNewStamp = root.Q<Label>(CreatureLogNewStampName);
            creatureLogNewStamp.style.display = DisplayStyle.None;

            Button creatureLogButton = root.Q<Button>(CreatureLogButtonName);
            if (creatureLog == null)
            {
                Debug.LogWarning("BaseScreen: no Creature Log assigned, so CREATURE LOG is disabled. Drag " +
                                 "_Depth/Data/CreatureLog/CreatureLog.asset into the BaseScreen's Creature Log field.", this);
                creatureLogButton.SetEnabled(false);
                return;
            }

            creatureCountLabel = root.Q<Label>(CreatureLogCountName);
            creatureList = root.Q<VisualElement>(CreatureListName);
            creatureStage = root.Q<VisualElement>(CreatureStageName);
            creatureStageLock = root.Q<VisualElement>(CreatureStageLockName);
            creatureAnimationNameLabel = root.Q<Label>(CreatureAnimationNameName);
            creatureNextAnimationButton = root.Q<Button>(CreatureNextAnimationButtonName);
            creatureNumberLabel = root.Q<Label>(CreatureNumberName);
            creatureNameLabel = root.Q<Label>(CreatureNameName);
            creatureDescriptionScroll = root.Q<ScrollView>(CreatureDescriptionScrollName);
            creatureDescriptionLabel = root.Q<Label>(CreatureDescriptionName);
            creatureStatsRows = root.Q<VisualElement>(CreatureStatsRowsName);

            creatureLogButton.clicked += OpenCreatureLog;
            root.Q<Button>(CreatureLogCloseButtonName).clicked += CloseCreatureLog;
            creatureNextAnimationButton.clicked += ShowNextCreatureAnimation;

            CheckCreatureLog();
            ShowCreatureLogNewStamp();
        }

        // CREATURE LOG on the shore view. The list is made again each time, so a creature unlocked by the last dive
        // shows. A page not looked at yet is picked first (the first one in the list). Otherwise the picked creature
        // is kept while the base is open; the first time, the first unlocked one is picked.
        private void OpenCreatureLog()
        {
            menuPanel.style.display = DisplayStyle.None;
            creatureLogPage.style.display = DisplayStyle.Flex;
            creatureLogOpen = true;

            BuildCreatureList();
            if (creatureLog.creatures.Count == 0)
            {
                return;
            }
            int firstNew = FindFirstNewCreature();
            if (firstNew >= 0)
            {
                selectedCreature = firstNew;
            }
            else if (selectedCreature < 0 || selectedCreature >= creatureLog.creatures.Count)
            {
                selectedCreature = FindFirstUnlockedCreature();
            }
            SelectCreature(selectedCreature);
        }

        // X on the creature log page: back to the shore view. The window's parts go (nothing animates while closed).
        private void CloseCreatureLog()
        {
            creatureLogOpen = false;
            RemoveCreatureStageParts();
            creatureLogPage.style.display = DisplayStyle.None;
            menuPanel.style.display = DisplayStyle.Flex;
        }

        // ---------------------------------------------------------------- The list

        // One big card per creature, and the "3 / 6" count in the header.
        private void BuildCreatureList()
        {
            creatureList.Clear();
            creatureButtons.Clear();
            creatureNewStamps.Clear();

            int unlocked = 0;
            for (int i = 0; i < creatureLog.creatures.Count; i++)
            {
                Button button = MakeCreatureButton(i);
                creatureList.Add(button);
                creatureButtons.Add(button);
                if (IsCreatureUnlocked(creatureLog.creatures[i]))
                {
                    unlocked++;
                }
            }
            creatureCountLabel.text = unlocked + " / " + creatureLog.creatures.Count;
        }

        // A creature's card: its small window (the first pictures of its first animation; a black shape while
        // locked), and to the right its number and its name (??? while locked). A page not looked at yet also gets a
        // NEW stamp (kept in creatureNewStamps, null for the others).
        private Button MakeCreatureButton(int index)
        {
            Creature creature = creatureLog.creatures[index];
            bool locked = !IsCreatureUnlocked(creature);

            Button button = new Button();
            button.AddToClassList(CreatureItemClass);
            button.EnableInClassList(CreatureItemLockedClass, locked);

            VisualElement thumb = new VisualElement();
            thumb.AddToClassList(CreatureThumbClass);
            thumb.pickingMode = PickingMode.Ignore;
            button.Add(thumb);
            if (creature.animations.Count > 0)
            {
                DrawCreatureParts(thumb, creature, creature.animations[0], locked, null);
            }

            VisualElement text = new VisualElement();
            text.AddToClassList(CreatureItemTextClass);
            text.pickingMode = PickingMode.Ignore;
            button.Add(text);

            Label numberLabel = new Label("No. " + (index + 1));
            numberLabel.AddToClassList(CreatureItemNumberClass);
            text.Add(numberLabel);

            Label nameLabel = new Label(locked ? LockedName : creature.displayName);
            nameLabel.AddToClassList(CreatureItemNameClass);
            text.Add(nameLabel);

            Label newStamp = null;
            if (IsCreatureNew(creature))
            {
                newStamp = new Label("NEW");
                newStamp.AddToClassList(NewStampClass);
                newStamp.pickingMode = PickingMode.Ignore;
                button.Add(newStamp);
            }
            creatureNewStamps.Add(newStamp);

            // "() => SelectCreature(index)" is a tiny method made on the spot: a click picks this creature.
            button.clicked += () => SelectCreature(index);
            return button;
        }

        // ---------------------------------------------------------------- The picked creature

        // Picks a creature: outlines its card, and shows its page: number, name, notes, and its first animation
        // (its idle). A locked one shows ???, a note saying how to unlock it, and its black shape under a lock.
        private void SelectCreature(int index)
        {
            selectedCreature = index;
            for (int i = 0; i < creatureButtons.Count; i++)
            {
                creatureButtons[i].EnableInClassList(CreatureItemSelectedClass, i == index);
            }

            Creature creature = creatureLog.creatures[index];
            bool locked = !IsCreatureUnlocked(creature);

            creatureNumberLabel.text = "SPECIMEN No. " + (index + 1);
            creatureNameLabel.text = locked ? LockedName : creature.displayName;
            creatureNameLabel.EnableInClassList(CreatureNameLockedClass, locked);
            creatureDescriptionLabel.text = locked ? LockedNote : creature.description;
            creatureDescriptionScroll.scrollOffset = Vector2.zero;   // a new page starts at the top of its notes
            creatureStageLock.style.display = locked ? DisplayStyle.Flex : DisplayStyle.None;

            ShowCreatureStats(creature, locked);
            ShowCreatureAnimation(0);

            // Looked at now: its NEW stamp goes for good (GameFlow saves it).
            if (IsCreatureNew(creature))
            {
                GameFlow.Current.MarkCreaturePageSeen(creature.id);
                creatureNewStamps[index].style.display = DisplayStyle.None;
                ShowCreatureLogNewStamp();
            }
        }

        // The small paper arrow inside the window: the creature's next animation (after the last one, its first again).
        private void ShowNextCreatureAnimation()
        {
            Creature creature = creatureLog.creatures[selectedCreature];
            if (creature.animations.Count > 1)
            {
                ShowCreatureAnimation((creatureAnimationIndex + 1) % creature.animations.Count);
            }
        }

        // Puts one of the picked creature's animations in the window, from its first pictures, with its name under
        // the window. The arrow hides when there is no other animation, or the creature is locked (its shape stands
        // still, and its animations stay a secret).
        private void ShowCreatureAnimation(int animationIndex)
        {
            Creature creature = creatureLog.creatures[selectedCreature];
            bool locked = !IsCreatureUnlocked(creature);

            RemoveCreatureStageParts();
            creatureAnimationIndex = animationIndex;
            creatureAnimationStart = Time.unscaledTime;
            creatureFrameShown = 0;

            if (creature.animations.Count == 0)
            {
                creatureAnimationNameLabel.style.visibility = Visibility.Hidden;
                creatureNextAnimationButton.style.visibility = Visibility.Hidden;
                return;
            }

            CreatureAnimation animation = creature.animations[animationIndex];
            DrawCreatureParts(creatureStage, creature, animation, locked, creatureStageParts);
            creatureStageLock.BringToFront();   // the parts were added after the lock and the arrow: both go back on top
            creatureNextAnimationButton.BringToFront();

            creatureAnimationNameLabel.text = animation.name.ToUpper();
            creatureAnimationNameLabel.style.visibility = locked ? Visibility.Hidden : Visibility.Visible;

            bool hasArrow = creature.animations.Count > 1 && !locked;
            creatureNextAnimationButton.style.visibility = hasArrow ? Visibility.Visible : Visibility.Hidden;
        }

        // Called every frame by Update while at the base: while the page is open, swaps each part of the animation
        // on show to the picture it should show now (at the animation's Frames Per Second, in real time, looping),
        // moves the shots in flight and fires the animation's shot on its frame.
        // A locked creature stands still. A part with one picture stays as it is.
        private void UpdateCreatureAnimation()
        {
            if (!creatureLogOpen || selectedCreature < 0 || creatureStageParts.Count == 0)
            {
                return;
            }
            Creature creature = creatureLog.creatures[selectedCreature];
            if (!IsCreatureUnlocked(creature))
            {
                return;
            }

            CreatureAnimation animation = creature.animations[creatureAnimationIndex];
            MoveCreatureShots(creature);

            int frame = Mathf.FloorToInt((Time.unscaledTime - creatureAnimationStart) * animation.framesPerSecond);
            if (frame == creatureFrameShown)
            {
                return;
            }
            creatureFrameShown = frame;

            for (int i = 0; i < creatureStageParts.Count; i++)
            {
                CreaturePart part = animation.parts[i];
                if (part.frames.Length > 1)
                {
                    CreatureDrawing.PlacePicture(creatureStageParts[i], part.frames[frame % part.frames.Length],
                                                 part.offset, creature.pictureSize);
                }
            }

            // A shot leaves when the first part's loop reaches the shot's frame (Fire On Frame).
            CreatureShot shot = animation.shot;
            int firstPartFrames = animation.parts[0].frames.Length;
            if (shot.picture != null && firstPartFrames > 0 && frame % firstPartFrames == shot.fireOnFrame)
            {
                FireCreatureShot(creature, shot);
            }
        }

        // ---------------------------------------------------------------- Stats

        // The Field Notes beside the window, read from the creature's EnemyData (the asset entry's Stats), so they
        // always match the game:
        //   Toughness     how much stun knocks it out (Stun Threshold)
        //   Speed         its top speed, in m/s (Move Speed); 0 = "Stationary"
        //   Touch damage  hull lost when it touches the sub (Contact Damage); 0 = "Peace and Love"
        //   Tool requirement  which claw can extract it (Extracted By)
        //   Core worth    the salvage its core brings back (Salvage Amount), with the coin
        // A locked creature shows ??? for every value. No EnemyData = no rows.
        private void ShowCreatureStats(Creature creature, bool locked)
        {
            creatureStatsRows.Clear();
            EnemyData data = creature.stats;
            if (data == null)
            {
                return;
            }

            AddCreatureStat("Toughness", locked ? null : FormatNumber(data.stunThreshold), false);
            AddCreatureStat("Speed", locked ? null : (data.moveSpeed > 0f ? FormatNumber(data.moveSpeed) + " m/s" : "Stationary"), false);
            AddCreatureStat("Touch damage", locked ? null : (data.contactDamage > 0f ? FormatNumber(data.contactDamage) : "Peace and Love"), false);
            AddCreatureStat("Tool requirement", locked ? null : (data.extractedBy == ClawKind.Hook ? "Hook" : "Harpoon"), false);
            AddCreatureStat("Core worth", locked ? null : data.salvageAmount.ToString(), !locked);
        }

        // One row of the Field Notes: the stat's name, then its value (null = ??? for a locked creature), with the
        // salvage coin in front of it if 'coin'.
        private void AddCreatureStat(string label, string value, bool coin)
        {
            VisualElement row = new VisualElement();
            row.AddToClassList(CreatureStatRowClass);

            Label labelPart = new Label(label);
            labelPart.AddToClassList(CreatureStatLabelClass);
            row.Add(labelPart);

            VisualElement valueRow = new VisualElement();
            valueRow.AddToClassList(CreatureStatValueRowClass);
            row.Add(valueRow);

            if (coin)
            {
                VisualElement coinIcon = new VisualElement();
                coinIcon.AddToClassList(IconClass);
                coinIcon.AddToClassList(CoinIconClass);
                valueRow.Add(coinIcon);
            }

            Label valuePart = new Label(value ?? LockedName);
            valuePart.AddToClassList(CreatureStatValueClass);
            valueRow.Add(valuePart);

            creatureStatsRows.Add(row);
        }

        // A number without needless decimals: 24, 2.5.
        private static string FormatNumber(float value)
        {
            return value.ToString("0.#", CultureInfo.InvariantCulture);
        }

        // ---------------------------------------------------------------- Drawing the parts

        // Draws the animation's parts in the window, each showing its first picture (CreatureDrawing). The same code
        // draws the page's window and a card's small one. 'hidden' draws the black shape of a locked creature.
        // The elements made are also added to 'made' (if not null), in the parts' order, so they can be animated.
        private void DrawCreatureParts(VisualElement window, Creature creature, CreatureAnimation animation,
                                       bool hidden, List<VisualElement> made)
        {
            foreach (VisualElement element in CreatureDrawing.DrawParts(window, creature, animation))
            {
                element.AddToClassList(CreaturePartClass);
                element.EnableInClassList(CreaturePartHiddenClass, hidden);
                if (made != null)
                {
                    made.Add(element);
                }
            }
        }

        // The parts of the animation on show, and its shots in flight, leave the window (another animation or
        // creature, or the page closed).
        private void RemoveCreatureStageParts()
        {
            foreach (VisualElement part in creatureStageParts)
            {
                part.RemoveFromHierarchy();
            }
            creatureStageParts.Clear();

            foreach (FlyingCreatureShot shot in creatureShots)
            {
                shot.element.RemoveFromHierarchy();
            }
            creatureShots.Clear();
        }

        // ---------------------------------------------------------------- Shots

        // How far past the window's edge a shot's centre goes before it is removed, in picture sizes (so the shot is
        // fully out of view first: the coral's bullet is about 0.06 picture sizes wide).
        private const float ShotLeaveMargin = 0.1f;

        // One shot flying in the page's window.
        private class FlyingCreatureShot
        {
            public VisualElement element;   // shows the shot's picture
            public Sprite picture;          // the shot's picture (CreatureShot.picture)
            public Vector2 start;           // where it left, in picture sizes from the window's centre
            public Vector2 velocity;        // picture sizes per second
            public float fireTime;          // a Time.unscaledTime value
        }

        // Fires one shot of the animation on show: from the shot's Start, Angle give or take up to Aim Error degrees.
        // It is drawn over the creature, under the arrow.
        private void FireCreatureShot(Creature creature, CreatureShot shot)
        {
            float angle = (shot.angle + Random.Range(-shot.aimError, shot.aimError)) * Mathf.Deg2Rad;

            FlyingCreatureShot flying = new FlyingCreatureShot();
            flying.picture = shot.picture;
            flying.start = shot.start;
            flying.velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * shot.speed;
            flying.fireTime = Time.unscaledTime;

            flying.element = CreatureDrawing.MakePicture(creatureStage);   // added last: over the creature
            CreatureDrawing.PlacePicture(flying.element, flying.picture, flying.start, creature.pictureSize);
            creatureNextAnimationButton.BringToFront();
            creatureShots.Add(flying);
        }

        // Moves every shot in flight along its straight line, in real time. A shot that has left the window is
        // removed.
        private void MoveCreatureShots(Creature creature)
        {
            // Half the window's width and height, in picture sizes (a picture is Picture Size window heights high),
            // plus the margin.
            float halfWidth = CreatureDrawing.WindowAspect / 2f / creature.pictureSize + ShotLeaveMargin;
            float halfHeight = 0.5f / creature.pictureSize + ShotLeaveMargin;

            // Backwards, so removing one doesn't skip the next.
            for (int i = creatureShots.Count - 1; i >= 0; i--)
            {
                FlyingCreatureShot shot = creatureShots[i];
                Vector2 position = shot.start + shot.velocity * (Time.unscaledTime - shot.fireTime);

                if (Mathf.Abs(position.x) > halfWidth || Mathf.Abs(position.y) > halfHeight)
                {
                    shot.element.RemoveFromHierarchy();
                    creatureShots.RemoveAt(i);
                    continue;
                }

                CreatureDrawing.PlacePicture(shot.element, shot.picture, position, creature.pictureSize);
            }
        }

        // ---------------------------------------------------------------- Locks and checks

        // Whether the creature's page is open: its core was extracted in some dive (its id is in the Profile).
        private bool IsCreatureUnlocked(Creature creature)
        {
            return profile.HasCreature(creature.id);
        }

        // Whether the creature's page is unlocked but hasn't been looked at yet (its NEW stamp shows).
        private bool IsCreatureNew(Creature creature)
        {
            return IsCreatureUnlocked(creature) && profile.IsCreatureNew(creature.id);
        }

        // The index of the first creature whose page is new, or -1 if none is.
        private int FindFirstNewCreature()
        {
            for (int i = 0; i < creatureLog.creatures.Count; i++)
            {
                if (IsCreatureNew(creatureLog.creatures[i]))
                {
                    return i;
                }
            }
            return -1;
        }

        // The NEW stamp on the CREATURE LOG button: shown while any page is new.
        private void ShowCreatureLogNewStamp()
        {
            bool anyNew = FindFirstNewCreature() >= 0;
            creatureLogNewStamp.style.display = anyNew ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // The index of the first unlocked creature, or 0 if none is (its locked page shows).
        private int FindFirstUnlockedCreature()
        {
            for (int i = 0; i < creatureLog.creatures.Count; i++)
            {
                if (IsCreatureUnlocked(creatureLog.creatures[i]))
                {
                    return i;
                }
            }
            return 0;
        }

        // An empty or repeated id would keep a page locked forever (or open two at once), without any error.
        // So this says it in the Console as soon as the base opens.
        private void CheckCreatureLog()
        {
            List<string> seenIds = new List<string>();
            foreach (Creature creature in creatureLog.creatures)
            {
                if (string.IsNullOrEmpty(creature.id))
                {
                    Debug.LogError("BaseScreen: the creature \"" + creature.displayName + "\" in the CreatureLog asset " +
                                   "has no Id, so it can never be unlocked. Type the Creature Log Id of its EnemyData.",
                                   creatureLog);
                }
                else if (seenIds.Contains(creature.id))
                {
                    Debug.LogError("BaseScreen: two creatures in the CreatureLog asset have the Id \"" + creature.id +
                                   "\". Every creature needs a different one.", creatureLog);
                }
                else
                {
                    seenIds.Add(creature.id);
                }

                if (creature.animations.Count == 0)
                {
                    Debug.LogWarning("BaseScreen: the creature \"" + creature.displayName + "\" in the CreatureLog " +
                                     "asset has no animation, so its window stays empty.", creatureLog);
                }
            }
        }
    }
}
