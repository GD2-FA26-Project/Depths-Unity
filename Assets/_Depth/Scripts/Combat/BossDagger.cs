using System;
using Depths.Enemies;
using Unity.VisualScripting;
using UnityEngine;

public class BossDagger : MonoBehaviour
{

    [SerializeField] private int beamDistance; 
    [SerializeField] private int spikeDistance;
    [SerializeField] private BoxCollider2D spike;
    private bool active;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }
}
