using System;
using System.Collections.Generic;
using UnityEngine;

public class UnitEnergy : MonoBehaviour
{
    [Header("Configuracion del Aspecto")] [SerializeField]
    private EmotypeData currentAspect;

    private Unit unit;

    [Header("Estados de Energia")] [SerializeField]
    private bool hasOverlappedEnergy;

    [Header("Rotacion de Energia")]
    [Tooltip("0 = Original, 1 = 45° Derecha, 2 = 90° Derecha... 7 = 315° Derecha")]
    [SerializeField]
    private int rotationOffset = 0;

    public bool HasOverlappedEnergy => hasOverlappedEnergy;

    private void Awake()
    {
        unit = GetComponent<Unit>();
    }

    public void RotateEnergy(int steps)
    {
        rotationOffset = (rotationOffset + steps) % 8;
        if (rotationOffset < 0) rotationOffset += 8;

        GameGridEvents.TriggerEnergyChanged();
    }

    public List<GridPosition> GetEnergizedPositions()
    {
        if (currentAspect == null)
        {
            return new List<GridPosition> { unit.GetGridPosition() };
        }

        GridPosition unitGridPos = unit.GetGridPosition();
        bool isToroid = unit.GetCurrentGridType() == GridType.Toroid;
        var activeGridSystem = unit.GetGridContext().GetGridSystem();

        List<GridPosition> validEnergyPositions = new List<GridPosition>();
        validEnergyPositions.Add(unitGridPos);

        bool isCosmic = currentAspect.GetPrimaryClass() == EmotypePrimaryClass.Cosmico;

        GridObject originNode = activeGridSystem.GetGridObject(unitGridPos) as GridObject;
        bool isStandingOnRhombus = (originNode != null && originNode.GetTileType() == TileType.Rhombus);

        foreach (EnergyDirection baseDirection in currentAspect.GetActiveDirections())
        {
            int baseDirIndex = (int)baseDirection;
            int rotatedDirIndex = (baseDirIndex + rotationOffset) % 8;
            EnergyDirection finalDirection = (EnergyDirection)rotatedDirIndex;

            GridPosition baseOffset = EnergyGridExtensions.GetDirectionOffset(finalDirection);
            bool isDiagonal = (Mathf.Abs(baseOffset.x) > 0 && Mathf.Abs(baseOffset.z) > 0);

            if (isStandingOnRhombus)
            {
                if (isDiagonal)
                {
                    if (isCosmic)
                    {
                        GridPosition cosmicRhombusPos = unitGridPos + baseOffset;

                        if (isToroid && ToroidLevelGrid.ToroidInstance != null)
                        {
                            cosmicRhombusPos = ToroidLevelGrid.ToroidInstance.GetWrappedGridPosition(cosmicRhombusPos);
                        }

                        if (activeGridSystem.IsValidGridPosition(cosmicRhombusPos))
                        {
                            if (!validEnergyPositions.Contains(cosmicRhombusPos))
                            {
                                validEnergyPositions.Add(cosmicRhombusPos);
                            }
                        }
                    }
                }
                else
                {
                    int maxStep = isCosmic ? 2 : 1;

                    for (int step = 1; step <= maxStep; step++)
                    {
                        GridPosition targetPos = unitGridPos + new GridPosition(baseOffset.x * step, baseOffset.z * step);

                        if (isToroid && ToroidLevelGrid.ToroidInstance != null)
                        {
                            targetPos = ToroidLevelGrid.ToroidInstance.GetWrappedGridPosition(targetPos);
                        }

                        if (activeGridSystem.IsValidGridPosition(targetPos))
                        {
                            if (!validEnergyPositions.Contains(targetPos))
                            {
                                validEnergyPositions.Add(targetPos);
                            }
                        }
                        else if (!isToroid)
                        {
                            break;
                        }
                    }
                }
            }
            else
            {
                int maxStep = isCosmic ? 2 : 1;

                for (int step = 1; step <= maxStep; step++)
                {
                    GridPosition targetPos = unitGridPos + new GridPosition(baseOffset.x * step, baseOffset.z * step);

                    if (isToroid && ToroidLevelGrid.ToroidInstance != null)
                    {
                        targetPos = ToroidLevelGrid.ToroidInstance.GetWrappedGridPosition(targetPos);
                    }

                    if (activeGridSystem.IsValidGridPosition(targetPos))
                    {
                        if (!validEnergyPositions.Contains(targetPos))
                        {
                            validEnergyPositions.Add(targetPos);
                        }
                    }
                    else if (!isToroid)
                    {
                        break;
                    }
                }
            }
        }

        return validEnergyPositions;
    }

    public List<GridPosition> GetEnergizedPositionsLegacy()
    {
        if (currentAspect == null)
        {
            return new List<GridPosition> { unit.GetGridPosition() };
        }

        GridPosition unitGridPos = unit.GetGridPosition();
        bool isToroid = unit.GetCurrentGridType() == GridType.Toroid;
        var activeGridSystem = unit.GetGridContext().GetGridSystem();

        List<GridPosition> validEnergyPositions = new List<GridPosition>();
        validEnergyPositions.Add(unitGridPos);

        foreach (EnergyDirection baseDirection in currentAspect.GetActiveDirections())
        {
            int baseDirIndex = (int)baseDirection;
            int rotatedDirIndex = (baseDirIndex + rotationOffset) % 8;
            EnergyDirection finalDirection = (EnergyDirection)rotatedDirIndex;

            GridPosition offset = EnergyGridExtensions.GetDirectionOffset(finalDirection);
            GridPosition targetPos = unitGridPos + offset;

            if (isToroid && ToroidLevelGrid.ToroidInstance != null)
            {
                targetPos = ToroidLevelGrid.ToroidInstance.GetWrappedGridPosition(targetPos);
            }

            if (activeGridSystem.IsValidGridPosition(targetPos))
            {
                GridObject originNode = activeGridSystem.GetGridObject(unitGridPos) as GridObject;
                if (originNode != null && originNode.GetTileType() == TileType.Rhombus)
                {
                    if (Mathf.Abs(offset.x) > 0 && Mathf.Abs(offset.z) > 0)
                    {
                        continue;
                    }
                }
                validEnergyPositions.Add(targetPos);
            }
        }

        return validEnergyPositions;
    }

    public void CheckForOverlap()
    {
        bool currentlyOverlapped = false;

        List<GridPosition> myEnergizedCells = GetEnergizedPositions();
        var globalEnergyMap = unit.GetGridContext().GetGlobalEnergyMap();

        foreach (GridPosition cell in myEnergizedCells)
        {
            if (globalEnergyMap.ContainsKey(cell))
            {
                List<Unit> unitsOnThisCell = globalEnergyMap[cell];

                foreach (Unit otherUnit in unitsOnThisCell)
                {
                    if (otherUnit == this.unit) continue;
                    currentlyOverlapped = true;
                }
            }
        }

        this.hasOverlappedEnergy = currentlyOverlapped;
    }

    public EmotypeData GetCurrentAspect()
    {
        return currentAspect;
    }

    public void SetEmotype(EmotypeData newEmotype)
    {
        currentAspect = newEmotype;

        // #20: Sincronizar Impulsos y Gestos de la unidad cuando cambia el Emotipo
        if (unit != null && newEmotype != null)
        {
            unit.ApplyStatsFromEmotype(newEmotype);
        }

        if (unit != null && unit.GetGridContext() != null)
        {
            unit.GetGridContext().TriggerEnergyRefresh();
        }
    }

    private void OnDrawGizmos()
    {
        if (!Application.isPlaying) return;

        List<GridPosition> energizedPositions = GetEnergizedPositions();
        if (energizedPositions == null) return;

        Gizmos.color = Color.cyan;

        foreach (GridPosition gridPos in energizedPositions)
        {
            Vector3 worldPos;

            if (unit.GetCurrentGridType() == GridType.Toroid)
            {
                worldPos = ToroidLevelGrid.ToroidInstance.GetWorldPosition(gridPos);
            }
            else
            {
                worldPos = LevelGrid.Instance.GetWorldPosition(gridPos);
            }

            Gizmos.DrawWireSphere(worldPos + new Vector3(0f, 0.2f, 0f), 0.4f);
        }
    }
}
