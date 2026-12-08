using UnityEngine;
using Unity.Cinemachine;

public class BossCamera : MonoBehaviour
{
    [Header("Boss Camera")]
    [SerializeField] private CinemachineCamera bossCamera;

    [Header("Boss Room Door")]
    [SerializeField] private GameObject doorPrefab;
    [SerializeField] private Transform doorSpawnPoint;
    [SerializeField] private Vector3 doorSpawnOffset;

    private bool hasActivated = false;

    private void OnTriggerEnter2D(Collider2D obj)
    {
        if (hasActivated)
            return;

        if (obj.gameObject.layer != LayerMask.NameToLayer("Player"))
            return;

        hasActivated = true;

        //boss camera takes over from dive camera
        bossCamera.Priority = 100;

        //door instatiate at entrance: prevent player from leaving boss fight
        Instantiate(
            doorPrefab,
            doorSpawnPoint.position + doorSpawnOffset,
            doorSpawnPoint.rotation
        );

        //disable trigger
        GetComponent<BoxCollider2D>().enabled = false;
    }
}
