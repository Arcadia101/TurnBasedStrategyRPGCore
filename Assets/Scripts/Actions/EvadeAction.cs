using System;
using System.Collections.Generic;
using UnityEngine;

public class EvadeAction : BaseAction
{
    private Unit targetUnit;

    public override void TakeAction(GridPosition gridPosition, Action onActionComplete)
    {
        // Modo 1: En Plano Normal (Iniciativa) -> subir a Introspeccion (Grid Toroidal)
        if (unit.GetCurrentGridType() == GridType.Normal)
        {
            ActionStart(onActionComplete);
            CameraManager.Instance.SwitchToMentalPlane(() =>
            {
                ActionComplete();
            });
            return;
        }

        // Modo 2: En Plano Toroidal (Introspeccion) -> Evitar (Atar / transferir nudos al espejo del Emotista)
        targetUnit = null;
        foreach (Unit candidate in GetGridContext().GetUnitListAtGridPosition(gridPosition))
        {
            if (candidate != null && candidate != unit && candidate.IsEnemy() != unit.IsEnemy())
            {
                targetUnit = candidate;
                break;
            }
        }

        if (targetUnit == null)
        {
            Debug.LogWarning($"[EvadeAction] No se encontro objetivo en Introspeccion en {gridPosition}");
            onActionComplete?.Invoke();
            return;
        }

        targetsInTile.Clear();
        targetsInTile.Add(targetUnit);
        currentTargetIndex = 0;

        ActionStart(onActionComplete);

        CombatDuelSession.Instance.OnDuelEnded += HandleDuelEnded;
        CombatDuelSession.Instance.StartDuel(unit, targetUnit, CombatInteractionType.Evade);
    }

    private void HandleDuelEnded()
    {
        if (CombatDuelSession.Instance != null)
        {
            CombatDuelSession.Instance.OnDuelEnded -= HandleDuelEnded;
        }
        ActionComplete();
    }

    public override List<GridPosition> GetValidActionGridPositionList()
    {
        List<GridPosition> validGridPositionList = new List<GridPosition>();

        if (unit.GetCurrentGridType() == GridType.Normal)
        {
            if (CombatContextValidator.CanEnterToroidGrid(unit, UnitManager.Instance.GetUnitList()))
            {
                validGridPositionList.Add(unit.GetGridPosition());
            }
        }
        else
        {
            foreach (Unit otherUnit in UnitManager.Instance.GetUnitList())
            {
                if (otherUnit == null || otherUnit == unit) continue;
                if (CombatContextValidator.CanEvadeInToroid(unit, otherUnit))
                {
                    validGridPositionList.Add(otherUnit.GetGridPosition());
                }
            }
        }

        return validGridPositionList;
    }

    public override EnemyAIAction GetEnemyAIAction(GridPosition gridPosition)
    {
        return new EnemyAIAction
        {
            gridPosition = gridPosition,
            actionValue = 0
        };
    }

    public override string GetActionName() => "Evade";
}
