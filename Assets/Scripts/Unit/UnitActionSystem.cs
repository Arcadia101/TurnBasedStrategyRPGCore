using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;

public class UnitActionSystem : MonoBehaviour
{
    public static UnitActionSystem Instance { get; private set; }

    public event EventHandler OnSelectedUnitChanged;
    public event EventHandler OnInspectedUnitChanged;
    public event EventHandler OnSelectedActionChanged;
    public event EventHandler<bool> OnBusyChanged;
    public event EventHandler OnActionStarted;
    public event Action<LevelGrid> OnActiveGridChanged;

    [SerializeField] private Unit selectedUnit;
    [SerializeField] private LayerMask unitLayer;

    private Unit inspectedEnemyUnit;
    private BaseAction selectedAction;
    private int currentActionIndex = 0;
    private bool isBusy;

    [Header("Grid Context Warp")]
    private LevelGrid currentActiveGrid;

    public LevelGrid GetCurrentActiveGrid() => currentActiveGrid;

    private void Awake()
    {
        if (Instance != null)
        {
            Debug.LogError("There is already a UnitActionSystem in the scene!");
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void Start()
    {
        currentActiveGrid = LevelGrid.Instance;

        if (selectedUnit == null)
        {
            selectedUnit = FindDefaultFriendlyUnitOnPlane(GridType.Normal);
        }
        SetSelectedUnit(selectedUnit);

        if (selectedUnit == null)
        {
            // Respaldo de 1 frame por si UnitManager registra unidades despues de Start()
            StartCoroutine(EnsureInitialSelectionRoutine());
        }

        if (CameraManager.Instance != null)
        {
            CameraManager.Instance.OnPlaneChanged += HandlePlaneChanged;
        }
    }

    private IEnumerator EnsureInitialSelectionRoutine()
    {
        yield return null;
        if (selectedUnit == null)
        {
            GridType plane = currentActiveGrid is ToroidLevelGrid ? GridType.Toroid : GridType.Normal;
            Unit defaultUnit = FindDefaultFriendlyUnitOnPlane(plane);
            if (defaultUnit != null)
            {
                SetSelectedUnit(defaultUnit);
            }
        }
    }

    private void Update()
    {
        if (!TurnSystem.Instance.IsPlayerTurn()) return;
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;

        if (isBusy)
        {
            if (selectedAction != null && selectedAction.IsAwaitingTargetSelection())
            {
                if (HandleTargetOrUnitCycling()) return;
                if (TryHandleSelectedAction()) return;
            }
            return;
        }

        if (HandleActionCycling()) return;
        if (HandleTargetOrUnitCycling()) return;
        if (TryHandleSelectedAction()) return;
        if (TryHandleUnitSelection()) return;

        // #8 y #21: Click en espacio vacio quita la inspeccion del enemigo y mantiene siempre seleccionado al Emotista/Arconte propio
        if (InputManager.Instance.WasConfirmPressedThisFrame())
        {
            ClearInspectedEnemyUnit();

            GridType plane = currentActiveGrid is ToroidLevelGrid ? GridType.Toroid : GridType.Normal;
            Unit defaultUnit = FindDefaultFriendlyUnitOnPlane(plane);
            if (defaultUnit != null && defaultUnit != selectedUnit)
            {
                SetSelectedUnit(defaultUnit);
            }
            else if (selectedUnit != null && selectedAction != null)
            {
                SetSelectedAction(null);
            }
        }
    }

    private void HandlePlaneChanged(GridType targetPlane)
    {
        LevelGrid targetGrid = (targetPlane == GridType.Normal)
            ? LevelGrid.Instance
            : (LevelGrid)ToroidLevelGrid.ToroidInstance;

        SetCurrentActiveGrid(targetGrid);
    }

    public void SetCurrentActiveGrid(LevelGrid newGrid)
    {
        if (newGrid == null) return;

        currentActiveGrid = newGrid;
        ClearInspectedEnemyUnit();
        OnActiveGridChanged?.Invoke(currentActiveGrid);

        GridType plane = (currentActiveGrid is ToroidLevelGrid) ? GridType.Toroid : GridType.Normal;
        Unit autoUnit = FindDefaultFriendlyUnitOnPlane(plane);
        SetSelectedUnit(autoUnit);

        if (autoUnit != null && GridPointer.Instance != null)
        {
            GridPointer.Instance.SnapToGridPosition(autoUnit.GetGridPosition());
        }
    }

    public Unit FindDefaultFriendlyUnitOnPlane(GridType plane)
    {
        if (UnitManager.Instance == null) return null;

        // Prioridad 1: unidad principal (no Talismoria, no Defigia) del jugador en ese plano
        foreach (Unit u in UnitManager.Instance.GetFriendlyUnitList())
        {
            if (u != null && !u.IsDefigia && !u.IsTalismoria && u.GetCurrentGridType() == plane)
                return u;
        }

        // Prioridad 2: cualquier unidad aliada viva en ese plano
        foreach (Unit u in UnitManager.Instance.GetFriendlyUnitList())
        {
            if (u != null && !u.IsDefigia && u.GetCurrentGridType() == plane)
                return u;
        }

        return null;
    }

    private bool HandleActionCycling()
    {
        int direction = 0;

        if (InputManager.Instance.WasCycleUpPressed()) direction = -1;
        if (InputManager.Instance.WasCycleDownPressed()) direction = 1;

        if (direction == 0 || selectedUnit == null) return false;

        BaseAction[] unitActionArray = selectedUnit.GetBaseActionArray();
        if (unitActionArray == null || unitActionArray.Length == 0) return false;

        currentActionIndex = (currentActionIndex + direction + unitActionArray.Length) % unitActionArray.Length;
        SetSelectedAction(unitActionArray[currentActionIndex]);
        return true;
    }

    private bool HandleTargetOrUnitCycling()
    {
        int cycleDirection = 0;

        if (InputManager.Instance.WasCycleRightPressed()) cycleDirection = 1;
        else if (InputManager.Instance.WasCycleLeftPressed()) cycleDirection = -1;

        if (cycleDirection == 0) return false;

        if (selectedAction != null && selectedAction.IsAwaitingTargetSelection())
        {
            selectedAction.CycleTarget(cycleDirection);
            return true;
        }

        return CycleFriendlyUnitsGlobal(cycleDirection);
    }

    private bool CycleFriendlyUnitsGlobal(int direction)
    {
        GridType activePlane = (currentActiveGrid is ToroidLevelGrid) ? GridType.Toroid : GridType.Normal;
        List<Unit> friendlyUnits = UnitManager.Instance.GetFriendlyUnitList()
            .Where(u => u != null && !u.IsDefigia && u.GetCurrentGridType() == activePlane)
            .ToList();

        if (friendlyUnits.Count == 0) return false;

        int currentIndex = friendlyUnits.IndexOf(selectedUnit);
        currentIndex = (currentIndex + direction + friendlyUnits.Count) % friendlyUnits.Count;

        Unit nextUnit = friendlyUnits[currentIndex];
        SetSelectedUnit(nextUnit);

        if (GridPointer.Instance != null)
        {
            GridPointer.Instance.SnapToGridPosition(nextUnit.GetGridPosition());
        }

        return true;
    }

    private bool TryHandleSelectedAction()
    {
        if (!InputManager.Instance.WasConfirmPressedThisFrame()) return false;

        GridPosition pointerGridPosition = GridPointer.Instance.GetGridPosition();

        if (selectedAction != null && selectedAction.IsAwaitingTargetSelection())
        {
            if (TryConfirmAwaitingAction(selectedAction))
            {
                return true;
            }
        }

        if (selectedUnit != null && selectedAction != null && !selectedAction.IsActionActive())
        {
            if (selectedAction.IsValidActionGridPosition(pointerGridPosition))
            {
                if (selectedUnit.TrySpendActionPointsOrMovePointsToTakeActionOrMove(selectedAction))
                {
                    ClearInspectedEnemyUnit();
                    SetBusy();
                    selectedAction.TakeAction(pointerGridPosition, UnsetBusy);
                    OnActionStarted?.Invoke(this, EventArgs.Empty);
                    return true;
                }
            }
        }

        return false;
    }

    private bool TryConfirmAwaitingAction(BaseAction action)
    {
        switch (action)
        {
            case ShootAction shootAction when shootAction.ConfirmSelectedTarget():
            case HealAction healAction when healAction.ConfirmSelectedTarget():
            case RotateEnergyAction rotateEnergyAction when rotateEnergyAction.ConfirmRotation():
                return true;
            default:
                return false;
        }
    }

    public bool TryHandleUnitSelection()
    {
        if (!InputManager.Instance.WasConfirmPressedThisFrame()) return false;

        GridPosition targetGridPosition = GridPointer.Instance.GetGridPosition();
        List<Unit> unitsOnTile = currentActiveGrid.GetUnitListAtGridPosition(targetGridPosition);

        if (unitsOnTile == null || unitsOnTile.Count == 0)
        {
            return false;
        }

        List<Unit> friendlyUnits = unitsOnTile.Where(u => u != null && !u.IsEnemy() && !u.IsDefigia).ToList();

        if (friendlyUnits.Count > 0)
        {
            ClearInspectedEnemyUnit();

            if (selectedUnit != null && friendlyUnits.Contains(selectedUnit))
            {
                int currentIndex = friendlyUnits.IndexOf(selectedUnit);
                int nextIndex = (currentIndex + 1) % friendlyUnits.Count;
                SetSelectedUnit(friendlyUnits[nextIndex]);
            }
            else
            {
                SetSelectedUnit(friendlyUnits[0]);
            }
            return true;
        }

        // #8: Click en una unidad enemiga la inspecciona en el Infobox superior derecho sin perder la seleccion propia
        List<Unit> enemyUnits = unitsOnTile.Where(u => u != null && u.IsEnemy()).ToList();
        if (enemyUnits.Count > 0)
        {
            if (inspectedEnemyUnit != null && enemyUnits.Contains(inspectedEnemyUnit) && enemyUnits.Count > 1)
            {
                int currentIndex = enemyUnits.IndexOf(inspectedEnemyUnit);
                int nextIndex = (currentIndex + 1) % enemyUnits.Count;
                SetInspectedEnemyUnit(enemyUnits[nextIndex]);
            }
            else
            {
                SetInspectedEnemyUnit(enemyUnits[0]);
            }
            return true;
        }

        return false;
    }

    private void SetBusy()
    {
        isBusy = true;
        OnBusyChanged?.Invoke(this, isBusy);
    }

    private void UnsetBusy()
    {
        isBusy = false;
        OnBusyChanged?.Invoke(this, isBusy);
    }

    public void SetSelectedUnit(Unit unit)
    {
        selectedUnit = unit;
        ClearInspectedEnemyUnit();
        SetSelectedAction(null);
        OnSelectedUnitChanged?.Invoke(this, EventArgs.Empty);
    }

    public Unit GetSelectedUnit() => selectedUnit;

    public void SetInspectedEnemyUnit(Unit enemyUnit)
    {
        if (inspectedEnemyUnit == enemyUnit) return;
        inspectedEnemyUnit = enemyUnit;
        OnInspectedUnitChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ClearInspectedEnemyUnit()
    {
        if (inspectedEnemyUnit == null) return;
        inspectedEnemyUnit = null;
        OnInspectedUnitChanged?.Invoke(this, EventArgs.Empty);
    }

    public Unit GetInspectedEnemyUnit() => inspectedEnemyUnit;

    public void SetSelectedAction(BaseAction action)
    {
        selectedAction = action;
        if (action != null)
        {
            ClearInspectedEnemyUnit();
        }
        OnSelectedActionChanged?.Invoke(this, EventArgs.Empty);
    }

    public BaseAction GetSelectedAction() => selectedAction;

    private void OnDestroy()
    {
        if (CameraManager.Instance != null)
        {
            CameraManager.Instance.OnPlaneChanged -= HandlePlaneChanged;
        }
    }
}
