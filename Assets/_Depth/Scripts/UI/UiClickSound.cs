using UnityEngine;
using UnityEngine.UIElements;

namespace Depths.UI
{
    /// <summary>
    /// THE UI CLICK SOUND: plays one short click whenever any Button on a screen is clicked.
    ///
    /// Owns: the click sound for every screen. Each screen calls Watch once on its root, so buttons made later
    ///       in code (weapon choices, upgrade cards, tutorial list) click too, with nothing else to do.
    /// Never does: react to the click. The buttons' own clicked methods still do the work.
    ///
    /// The sound is _Depth/Audio/Resources/UI_Click_Sound.mp3, loaded by name (no Inspector wiring).
    /// To change it, replace that file or change ClipName below. To change how loud it is, change Volume.
    ///
    /// The sound plays from its own object that survives scene loads, so a click that changes the scene
    /// (CONTINUE, MAIN MENU, RETURN TO BASE) is not cut off. It also plays while the game is paused.
    /// </summary>
    public static class UiClickSound
    {
        private const string ClipName = "UI_Click_Sound";   // file name in a Resources folder, without .mp3
        private const float Volume = 0.3f;                  // 0 = silent, 1 = the file's full loudness

        private static AudioClip clip;
        private static AudioSource source;

        /// <summary>
        /// Makes every Button inside root play the click sound when clicked. Call it once per screen,
        /// in Start, next to the buttons' own clicked += lines.
        ///
        /// Example (in a screen's Start):  UiClickSound.Watch(root);
        /// </summary>
        public static void Watch(VisualElement root)
        {
            // One listener on the root hears clicks on everything inside it (clicks bubble up to it).
            root.RegisterCallback<ClickEvent>(OnClick);
        }

        // The click may land on a label or picture inside a button, so look up from it for a Button.
        private static void OnClick(ClickEvent evt)
        {
            VisualElement element = evt.target as VisualElement;
            while (element != null)
            {
                Button button = element as Button;
                if (button != null)
                {
                    if (button.enabledInHierarchy)
                    {
                        Play();
                    }
                    return;
                }
                element = element.parent;
            }
        }

        // Loads the clip and makes the sound object the first time; after that just plays.
        private static void Play()
        {
            if (clip == null)
            {
                clip = Resources.Load<AudioClip>(ClipName);
                if (clip == null)
                {
                    Debug.LogError("UiClickSound: no sound named " + ClipName + " in a Resources folder.");
                    return;
                }
            }

            // Also true after leaving Play mode, which destroys the object (the field itself stays).
            if (source == null)
            {
                GameObject soundObject = new GameObject("UI Click Sound");
                Object.DontDestroyOnLoad(soundObject);
                source = soundObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.ignoreListenerPause = true;
            }

            source.PlayOneShot(clip, Volume);
        }
    }
}
