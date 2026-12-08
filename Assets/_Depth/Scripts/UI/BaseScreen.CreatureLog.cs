using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Depths.UI
{
    /// <summary>
    /// THE BASE SCREEN, second file: the creature log page (CREATURE LOG on the shore view). Same class as
    /// BaseScreen.cs, where its fields are; see the header there for what the page shows.
    ///
    /// How the animation is drawn: no camera. Each drawn part of the creature (one for most, five for the worm) is an
    /// element in the window with the part's picture as its background; UpdateCreatureAnimation (called by Update)
    /// swaps the pictures at the animation's Frames Per Second, in real time. The card's small window in the list is
    /// drawn the same way, held on the first pictures.
    ///
    /// Locked or not: a creature is unlocked once the Profile has its id (GameFlow saves it when a dive in which its
    /// core was extracted ends). This page only reads the Profile.
    ///
    /// To change...
    ///   - a creature (name, notes, pictures, animations), or add one:  _Depth/Data/CreatureLog/CreatureLog.asset.
    ///   - the page layout:                                             Base.uxml (creature-log-page).
    ///   - how it looks:                                                Base.uss (Creature log page).
    ///   - what a locked page says:                                     LockedNumberText / LockedNote below.
    /// </summary>
    public partial class BaseScreen
    {
        // Both windows (the page's and each card's small one) are 16:9. Each part is placed as a share of its
        // window's size, so only this shape is needed here, not their sizes.
        // CHANGE CHECKLIST: keep .creature-stage and .creature-thumb in Base.uss this shape.
        private const float CreatureWindowAspect = 16f / 9f;

        // What a locked creature shows instead of its name and notes.
        private const string LockedName = "???";
        private const string LockedNote = "Not studied yet.\nExtract this creature's core to fill in this page.";

        // ---------------------------------------------------------------- Set up, open, close

        // Finds the page's parts and hooks up its buttons. Without a CreatureLog asset, CREATURE LOG stays disabled.
        private void SetUpCreatureLogPage(VisualElement root)
        {
            creatureLogPage = root.Q<VisualElement>(CreatureLogPageName);
            creatureLogPage.style.display = DisplayStyle.None;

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

            creatureLogButton.clicked += OpenCreatureLog;
            root.Q<Button>(CreatureLogCloseButtonName).clicked += CloseCreatureLog;
            creatureNextAnimationButton.clicked += ShowNextCreatureAnimation;

            CheckCreatureLog();
        }

        // CREATURE LOG on the shore view. The list is made again each time, so a creature unlocked by the last dive
        // shows. The picked creature is kept while the base is open; the first time, the first unlocked one is picked.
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
            if (selectedCreature < 0 || selectedCreature >= creatureLog.creatures.Count)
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
        // locked), and to the right its number and its name (??? while locked).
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

            ShowCreatureAnimation(0);
        }

        // The paper arrow beside the window: the creature's next animation (after the last one, its first again).
        private void ShowNextCreatureAnimation()
        {
            Creature creature = creatureLog.creatures[selectedCreature];
            if (creature.animations.Count > 1)
            {
                ShowCreatureAnimation((creatureAnimationIndex + 1) % creature.animations.Count);
            }
        }

        // Puts one of the picked creature's animations in the window, from its first pictures, with its name under
        // the window and the next one's name on the arrow. The arrow keeps its place but hides when there is no other
        // animation, or the creature is locked (its shape stands still, and its animations stay a secret).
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
            creatureStageLock.BringToFront();   // the parts were added after it: the lock goes back on top

            creatureAnimationNameLabel.text = animation.name.ToUpper();
            creatureAnimationNameLabel.style.visibility = locked ? Visibility.Hidden : Visibility.Visible;

            bool hasArrow = creature.animations.Count > 1 && !locked;
            creatureNextAnimationButton.style.visibility = hasArrow ? Visibility.Visible : Visibility.Hidden;
            if (hasArrow)
            {
                int next = (animationIndex + 1) % creature.animations.Count;
                creatureNextAnimationButton.text = creature.animations[next].name;
            }
        }

        // Called every frame by Update while at the base: while the page is open, swaps each part of the animation
        // on show to the picture it should show now (at the animation's Frames Per Second, in real time, looping).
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
            int frame = Mathf.FloorToInt((Time.unscaledTime - creatureAnimationStart) * animation.framesPerSecond);
            if (frame == creatureFrameShown)
            {
                return;
            }
            creatureFrameShown = frame;

            for (int i = 0; i < creatureStageParts.Count; i++)
            {
                Sprite[] frames = animation.parts[i].frames;
                if (frames.Length > 1)
                {
                    ShowPicture(creatureStageParts[i], frames[frame % frames.Length]);
                }
            }
        }

        // ---------------------------------------------------------------- Drawing the parts

        // Makes one element per part of the animation in the window, showing each part's first picture: as many
        // window heights big as the creature's Picture Size, its centre at the window's centre moved by the part's
        // Offset (in picture sizes). Everything is a share of the window's size (percent), so the same code draws the
        // page's window and a card's small one. 'hidden' draws the black shape of a locked creature.
        // The elements made are also added to 'made' (if not null), in the parts' order, so they can be animated.
        private void DrawCreatureParts(VisualElement window, Creature creature, CreatureAnimation animation,
                                       bool hidden, List<VisualElement> made)
        {
            float heightPercent = creature.pictureSize * 100f;              // of the window's height
            float widthPercent = heightPercent / CreatureWindowAspect;      // the same size, as a share of its width

            foreach (CreaturePart part in animation.parts)
            {
                VisualElement element = new VisualElement();
                element.AddToClassList(CreaturePartClass);
                element.EnableInClassList(CreaturePartHiddenClass, hidden);
                element.pickingMode = PickingMode.Ignore;

                // Its top left corner at the window's centre, then moved back by half its size (so its centre is
                // there) plus the offset. Translate percents are of the element's own size, i.e. picture sizes.
                element.style.left = Length.Percent(50f);
                element.style.top = Length.Percent(50f);
                element.style.width = Length.Percent(widthPercent);
                element.style.height = Length.Percent(heightPercent);
                element.style.translate = new Translate(Length.Percent(-50f + part.offset.x * 100f),
                                                        Length.Percent(-50f - part.offset.y * 100f));

                if (part.frames.Length > 0)
                {
                    ShowPicture(element, part.frames[0]);
                }

                window.Add(element);
                if (made != null)
                {
                    made.Add(element);
                }
            }
        }

        // Shows a picture as the element's background (stretched over it; the pictures are square, like the part).
        private static void ShowPicture(VisualElement element, Sprite picture)
        {
            if (picture == null)
            {
                element.style.backgroundImage = StyleKeyword.Null;
                return;
            }
            element.style.backgroundImage = new StyleBackground(picture);
        }

        // The parts of the animation on show leave the window (another animation or creature, or the page closed).
        private void RemoveCreatureStageParts()
        {
            foreach (VisualElement part in creatureStageParts)
            {
                part.RemoveFromHierarchy();
            }
            creatureStageParts.Clear();
        }

        // ---------------------------------------------------------------- Locks and checks

        // Whether the creature's page is open: its core was extracted in some dive (its id is in the Profile).
        private bool IsCreatureUnlocked(Creature creature)
        {
            return profile.HasCreature(creature.id);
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
