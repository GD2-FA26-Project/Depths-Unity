using Depths.Enemies;
using UnityEngine;
using System;

public class BossSpike : MonoBehaviour
{
    [SerializeField] private float maxHealth = 100;
    [SerializeField] private LayerMask targetLayers;
    [SerializeField] private StunMeterBar stunMeterBar;
    public float currhealth = 100;
    public bool destroyed = false;
    private BossDagger dagger;
    public event Action<BossSpike, BossDagger> OnDestroyed;

    // Start is called once before the first execution of Update after the MonoBehaviour is create
    void Awake()
    {
        stunMeterBar.Show(1, false);
    }
    public void initialize(BossDagger dagger)
    {
        this.dagger = dagger;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        // Runs once on the frame another Collider2D enters this trigger
        if (currhealth > 0)
        {
            if ((targetLayers.value & (1 << other.gameObject.layer)) != 0)
            {
                currhealth -= 10;

                if (stunMeterBar != null)
                 {
                    float ratio = maxHealth > 0f ? currhealth / maxHealth : 0f;
                    stunMeterBar.Show(ratio, false);
                }
            }
        }
        else
        {
            OnDestroyed?.Invoke(this, dagger);
            destroyed = true;
        }
        
    }
}
