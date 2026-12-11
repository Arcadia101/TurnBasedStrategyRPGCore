using System.Collections.Generic;
using UnityEngine;

public static class CombatContextValidator
{
    public static bool CanConfront(Unit attacker, Unit target)
    {
        if (attacker == null || target == null || attacker == target) return false;
        if (attacker.IsDefigia || target.IsDefigia) return false;
        if (attacker.IsEnemy() == target.IsEnemy()) return false;
        if (attacker.GetCurrentGridType() != target.GetCurrentGridType()) return false;

        bool hasEnergyOverlap = CheckEnergyOverlap(attacker, target);
        bool isToroid = attacker.GetCurrentGridType() == GridType.Toroid;

        if (isToroid)
        {
            return hasEnergyOverlap;
        }
        else
        {
            bool isAdjacent = AreUnitsAdjacent(attacker, target);
            return isAdjacent && hasEnergyOverlap;
        }
    }

    public static bool CanEnterToroidGrid(Unit unit, List<Unit> allActiveUnits)
    {
        if (unit == null || unit.IsDefigia || unit.GetCurrentGridType() == GridType.Toroid) return false;

        var gridSystem = unit.GetGridContext().GetGridSystem();
        GridObject currentNode = gridSystem.GetGridObject(unit.GetGridPosition()) as GridObject;
        if (currentNode == null || currentNode.GetTileType() != TileType.Rhombus) return false;

        foreach (Unit otherUnit in allActiveUnits)
        {
            if (otherUnit == null || otherUnit == unit || otherUnit.IsDefigia) continue;
            if (otherUnit.GetCurrentGridType() != unit.GetCurrentGridType()) continue;

            if (otherUnit.IsEnemy() != unit.IsEnemy() && AreUnitsAdjacent(unit, otherUnit))
            {
                return false;
            }

            if (CheckEnergyOverlap(unit, otherUnit))
            {
                return false;
            }
        }

        return true;
    }

    // Regla 3: Evitar / Atar en Introspeccion (Grid Toroidal)
    // Requiere: Ambos en Toroidal + bando opuesto + NO solapar energia con el objetivo
    public static bool CanEvadeInToroid(Unit user, Unit target)
    {
        if (user == null || target == null || user == target) return false;
        if (user.IsDefigia || target.IsDefigia) return false;
        if (user.GetCurrentGridType() != GridType.Toroid || target.GetCurrentGridType() != GridType.Toroid) return false;
        if (user.IsEnemy() == target.IsEnemy()) return false;

        bool hasEnergyOverlap = CheckEnergyOverlap(user, target);
        return !hasEnergyOverlap;
    }

    public static bool AreUnitsAdjacent(Unit a, Unit b)
    {
        GridPosition posA = a.GetGridPosition();
        GridPosition posB = b.GetGridPosition();

        int deltaX = Mathf.Abs(posA.x - posB.x);
        int deltaZ = Mathf.Abs(posA.z - posB.z);

        return (deltaX <= 1 && deltaZ <= 1) && !(deltaX == 0 && deltaZ == 0);
    }

    public static bool CheckEnergyOverlap(Unit a, Unit b)
    {
        UnitEnergy energyA = a.GetComponent<UnitEnergy>();
        UnitEnergy energyB = b.GetComponent<UnitEnergy>();

        if (energyA == null || energyB == null || !energyA.enabled || !energyB.enabled) return false;

        List<GridPosition> positionsA = energyA.GetEnergizedPositions();
        List<GridPosition> positionsB = energyB.GetEnergizedPositions();

        foreach (GridPosition pos in positionsA)
        {
            if (positionsB.Contains(pos))
            {
                return true;
            }
        }

        return false;
    }
}
