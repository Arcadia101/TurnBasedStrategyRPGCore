using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class ToroidMirrorIA : MonoBehaviour
{
    [Header("Referencias de las Unidades")]
    [Tooltip("Emotista ENEMIGO en Grid 1 (Iniciativa): define la POSICION relativa del reflejo en Introspeccion.")]
    [SerializeField] private Unit bossUnitGrid1;

    [Tooltip("Emotista del JUGADOR en Grid 1 (Iniciativa): define el EMOTIPO y los NUDOS del reflejo (si se deja vacio, se detecta automaticamente).")]
    [SerializeField] private Unit playerEmotistaGrid1;

    [Tooltip("Reflejo en Grid 2 (Introspeccion / Toroide).")]
    [SerializeField] private Unit cloneUnitGrid2;

    private MoveAction bossMoveAction;
    private UnitMotor cloneUnitMotor;
    private HealthSystem playerHealth;
    private HealthSystem cloneHealth;
    private UnitEnergy playerEnergy;
    private UnitEnergy cloneEnergy;

    private bool isSyncingHealth;
    private int lastCloneHealth;

    private void Start()
    {
        if (bossUnitGrid1 == null || cloneUnitGrid2 == null)
        {
            Debug.LogError($"[{gameObject.name}] ToroidMirrorIA: Faltan referencias criticas (bossUnitGrid1 o cloneUnitGrid2) en el Inspector.");
            return;
        }

        cloneUnitGrid2.IsMirrorClone = true;
        cloneUnitMotor = cloneUnitGrid2.GetComponent<UnitMotor>();
        cloneHealth = cloneUnitGrid2.GetComponent<HealthSystem>();
        cloneEnergy = cloneUnitGrid2.GetComponent<UnitEnergy>();

        bossMoveAction = bossUnitGrid1.GetAction<MoveAction>();
        if (bossMoveAction != null)
        {
            bossMoveAction.OnStopMoving += BossMoveAction_OnStopMoving;
        }

        if (cloneHealth != null)
        {
            cloneHealth.OnDamaged += HandleCloneHealthChanged;
        }

        if (RelationshipPoolManager.Instance != null)
        {
            RelationshipPoolManager.Instance.OnUnitMoodChanged += HandleMoodChanged;
        }

        StartCoroutine(InitialMirrorSyncRoutine());
    }

    private IEnumerator InitialMirrorSyncRoutine()
    {
        // Esperamos 2 frames para que UnitManager y RelationshipPoolManager inicialicen unidades y Emotipos
        yield return null;
        yield return null;

        ResolvePlayerEmotistaReference();
        SyncPositionFromEnemyBoss(immediate: true);
        SyncEmotypeAndHealthFromPlayerEmotista();
    }

    private void ResolvePlayerEmotistaReference()
    {
        if (playerEmotistaGrid1 == null && UnitManager.Instance != null)
        {
            foreach (Unit u in UnitManager.Instance.GetFriendlyUnitList())
            {
                if (u != null && !u.IsDefigia && !u.IsTalismoria && !u.IsMirrorClone && u.GetCurrentGridType() == GridType.Normal)
                {
                    playerEmotistaGrid1 = u;
                    break;
                }
            }
        }

        if (playerEmotistaGrid1 == null)
        {
            Debug.LogWarning($"[{gameObject.name}] ToroidMirrorIA: No se encontro Emotista del jugador en Iniciativa.");
            return;
        }

        if (playerHealth != null)
        {
            playerHealth.OnDamaged -= HandlePlayerHealthChanged;
        }

        playerHealth = playerEmotistaGrid1.GetComponent<HealthSystem>();
        playerEnergy = playerEmotistaGrid1.GetComponent<UnitEnergy>();

        if (playerHealth != null)
        {
            playerHealth.OnDamaged += HandlePlayerHealthChanged;
        }
    }

    private void SyncEmotypeAndHealthFromPlayerEmotista()
    {
        if (playerEnergy == null || cloneEnergy == null || playerHealth == null || cloneHealth == null) return;

        isSyncingHealth = true;

        EmotypeData playerAspect = playerEnergy.GetCurrentAspect();
        if (playerAspect != null && cloneEnergy.GetCurrentAspect() != playerAspect)
        {
            cloneEnergy.SetEmotype(playerAspect);
            cloneHealth.SetupFromEmotype(playerAspect);
        }

        cloneHealth.SyncHealthSilent(playerHealth.GetHealth(), playerHealth.GetMaxHealth());
        lastCloneHealth = cloneHealth.GetHealth();

        isSyncingHealth = false;
    }

    private void HandleMoodChanged(RelationshipPoolManager.MoodChangeInfo info)
    {
        if (info.unit == playerEmotistaGrid1)
        {
            SyncEmotypeAndHealthFromPlayerEmotista();
        }
    }

    private void HandlePlayerHealthChanged(object sender, EventArgs e)
    {
        if (isSyncingHealth || playerHealth == null || cloneHealth == null) return;

        isSyncingHealth = true;
        cloneHealth.SyncHealthSilent(playerHealth.GetHealth(), playerHealth.GetMaxHealth());
        lastCloneHealth = cloneHealth.GetHealth();
        isSyncingHealth = false;
    }

    // Cuando el Arconte ata/desata nudos al reflejo en Introspeccion, se transfiere al Emotista del JUGADOR en Iniciativa
    private void HandleCloneHealthChanged(object sender, EventArgs e)
    {
        if (isSyncingHealth || playerHealth == null || cloneHealth == null) return;

        int currentCloneHealth = cloneHealth.GetHealth();
        int delta = currentCloneHealth - lastCloneHealth;
        lastCloneHealth = currentCloneHealth;

        if (delta == 0) return;

        isSyncingHealth = true;
        if (delta > 0)
        {
            playerHealth.Restrain(delta);
        }
        else
        {
            playerHealth.Release(-delta);
        }

        // Re-sincronizamos en caso de que el Emotista del jugador haya cambiado de animo al llegar al limite
        if (playerHealth != null && cloneHealth != null)
        {
            cloneHealth.SyncHealthSilent(playerHealth.GetHealth(), playerHealth.GetMaxHealth());
            lastCloneHealth = cloneHealth.GetHealth();
        }
        isSyncingHealth = false;
    }

    private void BossMoveAction_OnStopMoving(object sender, EventArgs e)
    {
        SyncPositionFromEnemyBoss(immediate: false);
    }

    private void SyncPositionFromEnemyBoss(bool immediate)
    {
        if (bossUnitGrid1 == null || cloneUnitGrid2 == null || ToroidLevelGrid.ToroidInstance == null) return;

        GridPosition bossFinalGridPos = bossUnitGrid1.GetGridPosition();
        GridPosition mirrorTargetGridPos = ToroidLevelGrid.ToroidInstance.GetWrappedGridPosition(bossFinalGridPos);
        Vector3 mirrorWorldPosition = ToroidLevelGrid.ToroidInstance.GetWorldPosition(mirrorTargetGridPos);

        GridPosition cloneOldGridPos = cloneUnitGrid2.GetGridPosition();
        cloneUnitGrid2.transform.position = mirrorWorldPosition;

        if (cloneOldGridPos != mirrorTargetGridPos)
        {
            ToroidLevelGrid.ToroidInstance.UnitMovedGridPosition(cloneUnitGrid2, cloneOldGridPos, mirrorTargetGridPos);
        }

        if (!immediate && cloneUnitMotor != null)
        {
            List<Vector3> singleWorldPos = new List<Vector3> { mirrorWorldPosition };
            List<GridPosition> singleGridPos = new List<GridPosition> { mirrorTargetGridPos };
            cloneUnitMotor.StartMovement(singleWorldPos, singleGridPos, () => { });
        }

        cloneUnitGrid2.SetGridPosition(mirrorTargetGridPos);
    }

    private void OnDestroy()
    {
        if (bossMoveAction != null) bossMoveAction.OnStopMoving -= BossMoveAction_OnStopMoving;
        if (playerHealth != null) playerHealth.OnDamaged -= HandlePlayerHealthChanged;
        if (cloneHealth != null) cloneHealth.OnDamaged -= HandleCloneHealthChanged;
        if (RelationshipPoolManager.Instance != null)
        {
            RelationshipPoolManager.Instance.OnUnitMoodChanged -= HandleMoodChanged;
        }
    }
}
