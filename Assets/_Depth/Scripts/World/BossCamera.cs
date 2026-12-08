using System.Collections;
using UnityEngine;
using Unity.Cinemachine;
using Depths.Core;
using Depths.Enemies;
using Depths.World;

/// <summary>
/// The boss room's entrance trigger, just inside its top door. When the sub crosses it (once per dive):
///   1. the room's boss camera takes over from the dive camera (it shows the whole room),
///   2. a door closes the entrance behind the sub, so it can't leave the fight,
///   3. once the camera has finished blending to the boss camera, the sub is held (GameFlow.HoldSub),
///   4. the boss plays its intro (BossEnemy.StartEncounter: the spikes launch, the lightning grows),
///   5. when the fight begins (BossEnemy.IsFighting), the sub is given back (GameFlow.ReleaseSub).
/// The boss is found by itself: the room spawns its enemies as its own children.
/// The intro's timings are on the boss (BossEnemy, "Intro" header).
///
/// Setup: on a child of the boss room with a trigger BoxCollider2D, on the BossCameraTrigger layer (which must
/// collide with Player in the Physics 2D matrix).
/// </summary>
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

        //camera settles, sub is held, boss intro, then the fight
        StartCoroutine(PlayEntrance());
    }

    // Steps 3 to 5 of the class comment. Pausing freezes the waits (they use game time).
    private IEnumerator PlayEntrance()
    {
        BossEnemy boss = FindBoss();

        // Wait until the boss camera is the live camera and the blend to it is over.
        CinemachineBrain brain = CinemachineCore.FindPotentialTargetBrain(bossCamera);
        while (brain != null && (!ReferenceEquals(brain.ActiveVirtualCamera, bossCamera) || brain.IsBlending))
        {
            yield return null;
        }

        if (GameFlow.Current != null)
        {
            GameFlow.Current.HoldSub();
        }

        // The boss plays its intro; the fight begins when it's over.
        if (boss != null)
        {
            boss.StartEncounter();
            while (boss != null && !boss.IsFighting())
            {
                yield return null;
            }
        }

        if (GameFlow.Current != null)
        {
            GameFlow.Current.ReleaseSub();
        }
    }

    // The boss among this room's children (the room spawns its enemies there). Null, with an error, if there is none.
    private BossEnemy FindBoss()
    {
        Room room = GetComponentInParent<Room>();
        BossEnemy boss = room != null ? room.GetComponentInChildren<BossEnemy>() : null;
        if (boss == null)
        {
            Debug.LogError($"[{name}] BossCamera: no BossEnemy found in this room. Does the room's enemy combination include the boss?", this);
        }
        return boss;
    }
}
