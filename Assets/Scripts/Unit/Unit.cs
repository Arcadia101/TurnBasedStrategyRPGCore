using System;
using UnityEngine;

public class Unit : MonoBehaviour
{
    [SerializeField] protected int maxActionPoints = 2;
    [SerializeField] protected int maxMovePoints = 3;
    [SerializeField] protected bool isEnemy;

    [Header("Grid Customization")]
    [SerializeField] protected GridType currentGridType = GridType.Normal;
    protected LevelGrid gridContext;

    protected GridPosition gridPosition;
    protected HealthSystem healthSystem;
    protected BaseAction[] baseActionArray;
    protected int actionPoints;
    protected int movePoints;

    public bool IsMirrorClone { get; set; }
    public bool IsDefigia { get; protected set; }
    public virtual bool IsTalismoria => false;

    public static event EventHandler OnAnyActionPointsChanged;
    public static event EventHandler OnAnyUnitSpawned;
    public static event EventHandler OnAnyUnitDead;

    protected virtual void Awake()
    {
        healthSystem = GetComponent<HealthSystem>();
        baseActionArray = GetComponents<BaseAction>();

        actionPoints = maxActionPoints;
        movePoints = maxMovePoints;
    }

    protected virtual void Start()
    {
        if (gridContext == null)
        {
            DetermineGridContext();
        }

        if (gridContext == null)
        {
            Debug.LogError($"[CEREBRO-GRID] La unidad {name} no pudo inicializarse en ninguna cuadricula valida. Deshabilitando GameObject.");
            gameObject.SetActive(false);
            return;
        }

        gridPosition = gridContext.GetGridPosition(transform.position);

        // #20: Aplicar stats del Emotipo inicial si la unidad ya tiene uno asignado en Inspector (ej. Arconte Cosmico)
        UnitEnergy energy = GetComponent<UnitEnergy>();
        if (energy != null && energy.GetCurrentAspect() != null)
        {
            EmotypeData initialAspect = energy.GetCurrentAspect();
            ApplyStatsFromEmotype(initialAspect);
            if (healthSystem != null && healthSystem.GetRuntimeGestures().Count == 0)
            {
                healthSystem.SetupFromEmotype(initialAspect);
            }
        }

        if (TurnSystem.Instance != null)
        {
            TurnSystem.Instance.OnTurnChanged += TurnSystem_OnTurnChanged;
        }

        OnAnyUnitSpawned?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// #20: Aplica Impulsos (maxMovePoints) y Gestos (maxActionPoints) desde el EmotypeData equipado.
    /// </summary>
    public void ApplyStatsFromEmotype(EmotypeData emotypeData)
    {
        if (emotypeData == null) return;

        int newImpulse = emotypeData.GetImpulse();
        int newGestures = emotypeData.GetGestures();

        if (newImpulse > 0) maxMovePoints = newImpulse;
        if (newGestures > 0) maxActionPoints = newGestures;

        movePoints = maxMovePoints;
        actionPoints = maxActionPoints;
        NotifyActionPointsChanged();
    }

    protected virtual void OnDestroy()
    {
        if (TurnSystem.Instance != null)
        {
            TurnSystem.Instance.OnTurnChanged -= TurnSystem_OnTurnChanged;
        }
    }

    protected virtual void Update()
    {
        if (gridContext == null) return;

        MoveAction moveAction = GetAction<MoveAction>();
        bool isMoving = moveAction != null && moveAction.IsActionActive();

        if (isMoving)
        {
            GridPosition newGridPosition = gridContext.GetGridPosition(transform.position);
            if (newGridPosition != gridPosition)
            {
                GridPosition oldGridPosition = gridPosition;
                gridPosition = newGridPosition;
                gridContext.UnitMovedGridPosition(this, oldGridPosition, newGridPosition);
            }
        }
        else
        {
            HandleFormationMovement();
        }
    }

    protected void HandleFormationMovement()
    {
        Vector3 targetPosition = gridContext.GetUnitWorldPosition(this);

        float stopDistance = 0.05f;
        if (Vector3.Distance(transform.position, targetPosition) > stopDistance)
        {
            Vector3 moveDir = (targetPosition - transform.position).normalized;
            float moveSpeed = 4f;
            transform.position += moveDir * (moveSpeed * Time.deltaTime);

            float rotateSpeed = 10f;
            transform.forward = Vector3.Lerp(transform.forward, moveDir, Time.deltaTime * rotateSpeed);
        }
    }

    public T GetAction<T>() where T : BaseAction
    {
        foreach (BaseAction baseAction in baseActionArray)
        {
            if (baseAction is T)
            {
                return (T)baseAction;
            }
        }
        return null;
    }

    public GridPosition GetGridPosition() => gridPosition;
    public void SetGridPosition(GridPosition newGridPosition) => gridPosition = newGridPosition;
    public Vector3 GetWorldPosition() => transform.position;
    public BaseAction[] GetBaseActionArray() => baseActionArray;

    public bool CanSpendActionPointsToTakeAction(BaseAction baseAction)
    {
        if (IsDefigia) return false;
        return actionPoints >= baseAction.GetActionPointsCost();
    }

    public bool TrySpendActionPointsOrMovePointsToTakeActionOrMove(BaseAction baseAction)
    {
        if (IsDefigia) return false;

        if (baseAction is MoveAction || baseAction is RotateEnergyAction)
        {
            if (CanSpendMovePointsToMove(baseAction))
            {
                SpendMovePoints(baseAction.GetActionPointsCost());
                return true;
            }
            return false;
        }
        else
        {
            if (CanSpendActionPointsToTakeAction(baseAction))
            {
                SpendActionPoints(baseAction.GetActionPointsCost());
                return true;
            }
            return false;
        }
    }

    public bool CanSpendMovePointsToMove(BaseAction baseAction)
    {
        if (IsDefigia) return false;
        return movePoints >= baseAction.GetActionPointsCost();
    }

    protected void SpendActionPoints(int amount)
    {
        actionPoints -= amount;
        NotifyActionPointsChanged();
    }

    protected void SpendMovePoints(int amount)
    {
        movePoints -= amount;
        NotifyActionPointsChanged();
    }

    protected void NotifyActionPointsChanged()
    {
        OnAnyActionPointsChanged?.Invoke(this, EventArgs.Empty);
    }

    protected void NotifyUnitDead()
    {
        OnAnyUnitDead?.Invoke(this, EventArgs.Empty);
    }

    public int GetActionPoints() => actionPoints;
    public int GetMovePoints() => movePoints;
    public int GetMaxActionPoints() => maxActionPoints;
    public int GetMaxMovePoints() => maxMovePoints;

    protected virtual void TurnSystem_OnTurnChanged(object sender, EventArgs e)
    {
        if (IsDefigia) return;

        if ((IsEnemy() && !TurnSystem.Instance.IsPlayerTurn()) || (!IsEnemy() && TurnSystem.Instance.IsPlayerTurn()))
        {
            actionPoints = maxActionPoints;
            movePoints = maxMovePoints;
            NotifyActionPointsChanged();
        }
    }

    protected void HealthSystem_OnDead(object sender, EventArgs e)
    {
        if (gridContext != null)
        {
            gridContext.RemoveUnitAtGridPosition(gridPosition, this);
        }
        Destroy(gameObject);
        NotifyUnitDead();
    }

    public bool IsEnemy() => isEnemy;
    public void SetIsEnemy(bool enemy) => isEnemy = enemy;

    public void Damage(int damageAmount) => healthSystem.Release(damageAmount);
    public void Heal(int healAmount) => healthSystem.Restrain(healAmount);
    public float GetHealthNormalized() => healthSystem.GetHealthNormalized();

    public GridType GetGridType() => currentGridType;
    public void SetGridType(GridType newGridType) => currentGridType = newGridType;

    protected void DetermineGridContext()
    {
        if (ToroidLevelGrid.ToroidInstance != null)
        {
            GridPosition toroidLocalPos = ToroidLevelGrid.ToroidInstance.GetGridPosition(transform.position);
            if (ToroidLevelGrid.ToroidInstance.IsValidGridPosition(toroidLocalPos))
            {
                gridContext = ToroidLevelGrid.ToroidInstance;
                currentGridType = GridType.Toroid;
                gridContext.AddUnitAtGridPosition(toroidLocalPos, this);
                return;
            }
        }

        if (LevelGrid.Instance != null)
        {
            GridPosition normalLocalPos = LevelGrid.Instance.GetGridPosition(transform.position);
            if (LevelGrid.Instance.IsValidGridPosition(normalLocalPos))
            {
                gridContext = LevelGrid.Instance;
                currentGridType = GridType.Normal;
                gridContext.AddUnitAtGridPosition(normalLocalPos, this);
                return;
            }
        }

        Debug.LogError($"[CEREBRO-GRID] {name} no pudo registrarse en ninguna cuadricula. Posicion mundial: {transform.position}");
    }

    public LevelGrid GetGridContext() => gridContext;
    public GridType GetCurrentGridType() => currentGridType;
}

public enum GridType
{
    Normal,
    Toroid
}
