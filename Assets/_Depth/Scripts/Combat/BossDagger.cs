using UnityEngine;

/// <summary>
/// One of the boss's spinning lightning daggers. It points along its local +Y, from the boss
/// outwards. BossEnemy spawns it, sets its length with SetLength (0 at first, then it grows during
/// the boss's intro), and destroys it when its spike is broken.
///
/// The art is a child SpriteRenderer (found by itself, nothing to assign) that plays the lightning
/// frames in a loop. Each frame is stretched to fill the dagger (length x artWidth), so the art can
/// be any size.
/// </summary>
public class BossDagger : MonoBehaviour
{
    [Header("Art")]
    [Tooltip("Lightning frames, played in a loop (LIGHTNING_BEAM, LIGHTNING_BEAM_2). Drawn pointing up.")]
    [SerializeField] private Sprite[] frames;
    [Tooltip("Seconds each frame is shown.")]
    [SerializeField] private float frameInterval = 0.1f;
    [Tooltip("How wide the lightning art is drawn, in units. The hitbox is always 1 wide.")]
    [SerializeField] private float artWidth = 1.5f;

    private SpriteRenderer art;   // the child SpriteRenderer that shows the lightning
    private BoxCollider2D hitbox;
    private float length;
    private int frameIndex;
    private float nextFrameTime;

    private void Awake()
    {
        art = GetComponentInChildren<SpriteRenderer>();
        hitbox = GetComponent<BoxCollider2D>();
        if (art == null)
        {
            Debug.LogError($"[{name}] BossDagger: needs a child with a SpriteRenderer for the lightning art.", this);
        }
    }

    /// <summary>
    /// Sizes the hitbox and the art to this length, starting at the boss (local 0) and reaching out
    /// along +Y. At 0 the dagger is hidden and harmless (art and hitbox off).
    /// Called by BossEnemy: 0 right after spawning, then every frame while the lightning grows in the intro.
    ///
    /// Example:  dagger.SetLength(daggerLength * progress);
    /// </summary>
    /// <param name="newLength">The length in units (the boss's local units). 0 or less = hidden.</param>
    public void SetLength(float newLength)
    {
        length = Mathf.Max(0f, newLength);
        bool shown = length > 0f;

        hitbox.enabled = shown;
        hitbox.offset = new Vector2(0f, length / 2f);
        hitbox.size = new Vector2(1f, Mathf.Max(length, 0.01f));

        if (art == null)
        {
            return;
        }

        art.enabled = shown;
        art.transform.localPosition = new Vector3(0f, length / 2f, 0f);
        art.transform.localRotation = Quaternion.identity;
        ShowFrame(frameIndex);
    }

    private void Update()
    {
        if (art == null || frames == null || frames.Length < 2 || Time.time < nextFrameTime)
        {
            return;
        }

        ShowFrame((frameIndex + 1) % frames.Length);
    }

    // Shows frame i and stretches it to fill artWidth x length (frames may differ in size).
    private void ShowFrame(int i)
    {
        if (frames == null || frames.Length == 0 || frames[i] == null)
        {
            return;
        }

        frameIndex = i;
        art.sprite = frames[i];

        Vector2 size = frames[i].bounds.size;
        art.transform.localScale = new Vector3(artWidth / size.x, length / size.y, 1f);

        nextFrameTime = Time.time + frameInterval;
    }
}
