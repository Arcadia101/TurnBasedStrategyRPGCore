using System;
using UnityEngine;

public class TalismoriaUnit : Unit
{
    public static event Action<TalismoriaUnit> OnAnyTalismoriaConvertedToDefigia;
    public static event Action<TalismoriaUnit> OnAnyTalismoriaSentToArquetopia;
    public event Action<int> OnPermanencyChanged;

    [Header("Configuracion de Talismoria / Defigia")]
    [SerializeField] private Color defigiaStatueColor = new Color(0.45f, 0.47f, 0.50f, 1f);
    [SerializeField] private int fallbackPermanencyTurns = 2;

    private EmotypeData materializedEmotype;
    private int remainingPermanency;
    private bool initializedExternally;
    private bool resolvedOutcome;

    public override bool IsTalismoria => true;
    public int RemainingPermanency => remainingPermanency;
    public EmotypeData MaterializedEmotype => materializedEmotype;

    /// <summary>
    /// Inicializa la Talismoria justo al instanciarse tras una Materializacion.
    /// Pertenece y es controlada por quien la crea (enemyFaction = false -> Jugador 1, true -> CPU).
    /// </summary>
    public void InitializeAsTalismoria(EmotypeData emotype, bool enemyFaction, GridPosition spawnPos, LevelGrid targetGrid)
    {
        initializedExternally = true;
        isEnemy = enemyFaction;
        materializedEmotype = emotype;
        IsDefigia = false;
        resolvedOutcome = false;

        int emotypePermanency = emotype != null ? emotype.GetPermanency() : fallbackPermanencyTurns;
        remainingPermanency = emotypePermanency > 0 ? emotypePermanency : fallbackPermanencyTurns;

        if (emotype != null)
        {
            ApplyStatsFromEmotype(emotype);
        }
        else
        {
            actionPoints = maxActionPoints;
            movePoints = maxMovePoints;
        }

        if (targetGrid != null)
        {
            gridContext = targetGrid;
            currentGridType = (targetGrid is ToroidLevelGrid) ? GridType.Toroid : GridType.Normal;
            gridPosition = spawnPos;
            transform.position = targetGrid.GetWorldPosition(spawnPos);
            targetGrid.AddUnitAtGridPosition(spawnPos, this);
        }

        name = $"Talismoria_{(emotype != null ? emotype.name : "Emotipo")}_{(isEnemy ? "CPU" : "P1")}";

        UnitEnergy energy = GetComponent<UnitEnergy>();
        if (energy != null && emotype != null)
        {
            energy.SetEmotype(emotype);
        }

        if (healthSystem != null && emotype != null)
        {
            healthSystem.SetupFromEmotype(emotype);
            healthSystem.OnMoodDepleted += HandleTalismoriaDepleted;
        }

        NotifyActionPointsChanged();
        OnPermanencyChanged?.Invoke(remainingPermanency);

        Debug.Log($"[TALISMORIA] Instanciada {name} (controlada por {(isEnemy ? "CPU" : "P1")}) en {spawnPos} con Permanencia = {remainingPermanency} turnos.");
    }

    protected override void Start()
    {
        base.Start();

        if (!initializedExternally)
        {
            UnitEnergy energy = GetComponent<UnitEnergy>();
            EmotypeData aspect = energy != null ? energy.GetCurrentAspect() : null;
            materializedEmotype = aspect;
            int perm = aspect != null ? aspect.GetPermanency() : fallbackPermanencyTurns;
            remainingPermanency = perm > 0 ? perm : fallbackPermanencyTurns;

            if (healthSystem != null)
            {
                if (aspect != null && healthSystem.GetRuntimeGestures().Count == 0)
                    healthSystem.SetupFromEmotype(aspect);

                healthSystem.OnMoodDepleted += HandleTalismoriaDepleted;
            }
        }
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();
        if (healthSystem != null)
        {
            healthSystem.OnMoodDepleted -= HandleTalismoriaDepleted;
        }
    }

    protected override void TurnSystem_OnTurnChanged(object sender, EventArgs e)
    {
        if (IsDefigia || resolvedOutcome) return;

        bool isMyFactionTurn = (IsEnemy() && !TurnSystem.Instance.IsPlayerTurn()) ||
                               (!IsEnemy() && TurnSystem.Instance.IsPlayerTurn());

        if (!isMyFactionTurn) return;

        base.TurnSystem_OnTurnChanged(sender, e);

        remainingPermanency--;
        OnPermanencyChanged?.Invoke(remainingPermanency);

        Debug.Log($"[TALISMORIA] {name} permanencia restante: {remainingPermanency}");

        if (remainingPermanency <= 0)
        {
            ConvertToDefigia();
        }
    }

    public void ConvertToDefigia()
    {
        if (IsDefigia || resolvedOutcome) return;

        IsDefigia = true;
        resolvedOutcome = true;
        actionPoints = 0;
        movePoints = 0;
        NotifyActionPointsChanged();

        name = $"Defigia_{(materializedEmotype != null ? materializedEmotype.name : "Estatua")}_{(isEnemy ? "CPU" : "P1")}";

        Animator animator = GetComponentInChildren<Animator>();
        if (animator != null)
        {
            animator.enabled = false;
        }

        foreach (Renderer rend in GetComponentsInChildren<Renderer>())
        {
            if (rend.GetComponent<TMPro.TextMeshPro>() != null) continue;
            if (rend.material != null && rend.material.HasProperty("_BaseColor"))
            {
                rend.material.SetColor("_BaseColor", defigiaStatueColor);
            }
            if (rend.material != null && rend.material.HasProperty("_Color"))
            {
                rend.material.color = defigiaStatueColor;
            }
        }

        UnitEnergy energy = GetComponent<UnitEnergy>();
        if (energy != null)
        {
            energy.enabled = false;
        }
        GameGridEvents.TriggerEnergyChanged();

        Debug.Log($"[DEFIGIA] {name} se ha convertido en estatua (Defigia) para {(isEnemy ? "CPU" : "P1")}.");
        OnAnyTalismoriaConvertedToDefigia?.Invoke(this);
    }

    private void HandleTalismoriaDepleted(object sender, EventArgs e)
    {
        if (IsDefigia || resolvedOutcome) return;

        resolvedOutcome = true;

        if (gridContext != null)
        {
            gridContext.RemoveUnitAtGridPosition(gridPosition, this);
        }

        Debug.Log($"[RELACION] Talismoria {name} desatada a 0 nudos -> regresa a la Relacion.");
        OnAnyTalismoriaSentToArquetopia?.Invoke(this);

        NotifyUnitDead();
        GameGridEvents.TriggerEnergyChanged();
        Destroy(gameObject);
    }
}
