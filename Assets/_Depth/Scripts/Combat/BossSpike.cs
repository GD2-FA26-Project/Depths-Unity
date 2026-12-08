using Depths.Combat;
using Depths.Enemies;
using UnityEngine;
using UnityEngine.Rendering;
using System;

/// <summary>
/// A breakable spike on one of the boss's daggers. It is a child of the boss, so it
/// implements IHittable itself: a torpedo that hits the spike finds the spike first
/// (Projectile uses GetComponentInParent) and the hit never reaches the boss.
/// When its health runs out it raises OnDestroyed, and BossEnemy removes it and its dagger.
///
/// BossEnemy turns the spike so its local +Y (the tip) points at the boss. The spike keeps its
/// stun meter on that side, just past the tip, so the bar sits in open water between the spike
/// and the boss instead of out by the walls, and draws it on top of the spike and the walls.
///
/// Setup: a child Stun Meter (Prefabs/Sprites/Stun Meter). Nothing to assign: the spike finds it.
/// </summary>
public class BossSpike : MonoBehaviour, IHittable
{
    // Drawn above the spike (1), the walls (0 and 1) and the boss (0), like other UI-in-the-world.
    private const int MeterSortingOrder = 20;

    [SerializeField] private float maxHealth = 100;
    [Tooltip("Health lost per torpedo hit.")]
    [SerializeField] private float damagePerHit = 10;
    [Tooltip("Gap between the spike's tip and its stun meter, in units, towards the boss.")]
    [SerializeField] private float meterGap = 0.5f;

    public float currhealth = 100;
    public bool destroyed = false;

    private StunMeterBar stunMeterBar;
    private SpriteRenderer spriteRenderer;
    private BossDagger dagger;

    /// <summary>Raised once, on the hit that brings health to 0. Passes this spike and its dagger.</summary>
    public event Action<BossSpike, BossDagger> OnDestroyed;

    void Awake()
    {
        spriteRenderer = GetComponent<SpriteRenderer>();

        // Torpedoes pass into the spike, they don't bounce off it.
        GetComponent<Collider2D>().isTrigger = true;

        stunMeterBar = GetComponentInChildren<StunMeterBar>(true);
        if (stunMeterBar != null)
        {
            // A Sorting Group draws the meter's parts together, keeping their order among themselves.
            SortingGroup group = stunMeterBar.GetComponent<SortingGroup>();
            if (group == null)
            {
                group = stunMeterBar.gameObject.AddComponent<SortingGroup>();
            }
            group.sortingOrder = MeterSortingOrder;

            stunMeterBar.Show(1, false);
        }
    }

    /// <summary>Called by BossEnemy when it spawns the spike. Links the dagger this spike belongs to.</summary>
    public void initialize(BossDagger dagger)
    {
        this.dagger = dagger;
    }

    /// <summary>
    /// Switches whether torpedoes can hit the spike, and shows or hides its stun meter with it.
    /// BossEnemy turns it off when it spawns the spike (it is still part of the boss's body) and on
    /// when the fight begins.
    ///
    /// Example:  spike.SetHittable(true);
    /// </summary>
    /// <param name="on">true = can be hit and shows its meter; false = torpedoes pass by, no meter.</param>
    public void SetHittable(bool on)
    {
        GetComponent<Collider2D>().enabled = on;

        if (stunMeterBar == null)
        {
            return;
        }

        if (on)
        {
            stunMeterBar.Show(maxHealth > 0f ? currhealth / maxHealth : 0f, false);
        }
        else
        {
            stunMeterBar.Hide();
        }
    }

    // After the boss has spun the daggers this frame: put the meter just past the tip, towards the boss.
    // (StunMeterBar keeps itself level; this only sets where it is.)
    private void LateUpdate()
    {
        if (stunMeterBar == null || spriteRenderer == null || spriteRenderer.sprite == null)
        {
            return;
        }

        float halfLength = spriteRenderer.sprite.bounds.extents.y * transform.lossyScale.y;
        stunMeterBar.transform.position = transform.position + transform.up * (halfLength + meterGap);
    }

    /// <summary>
    /// Called by a player torpedo (Projectile) when it hits this spike.
    /// Takes damagePerHit off the spike's health. The hit stops here and does not stun the boss.
    /// </summary>
    public void Hit(HitInfo hit)
    {
        if (destroyed)
        {
            return;
        }

        currhealth -= damagePerHit;

        if (stunMeterBar != null)
        {
            float ratio = maxHealth > 0f ? currhealth / maxHealth : 0f;
            stunMeterBar.Show(ratio, false);
        }

        if (currhealth <= 0)
        {
            destroyed = true;
            OnDestroyed?.Invoke(this, dagger);
        }
    }
}
