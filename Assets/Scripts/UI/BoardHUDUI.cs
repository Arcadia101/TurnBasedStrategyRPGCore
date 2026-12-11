using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class BoardHUDUI : MonoBehaviour
{
    [Header("Contenedor Principal")]
    [SerializeField] private GameObject hudRoot;

    [Header("Barra Superior Izquierda (Plano y Turno)")]
    [SerializeField] private Image planeBadgeBg;
    [SerializeField] private Outline planeBadgeOutline;
    [SerializeField] private TextMeshProUGUI planeBadgeText;
    [SerializeField] private TextMeshProUGUI turnNumberText;
    [SerializeField] private Button endTurnButton;
    [SerializeField] private Button returnToRealPlaneButton;

    [Header("Banner Turno Enemigo (Arriba Centro)")]
    [SerializeField] private GameObject enemyTurnBanner;

    [Header("Infobox Unidad Seleccionada (Arriba Derecha)")]
    [SerializeField] private GameObject unitInfoBoxRoot;
    [SerializeField] private Image unitInfoBoxBg;
    [SerializeField] private Outline unitInfoBoxOutline;
    [SerializeField] private TextMeshProUGUI unitEmotypeNameText;
    [SerializeField] private TextMeshProUGUI unitKnotsText;
    [SerializeField] private Image unitKnotsBarFill;
    [SerializeField] private Image impulsesBoxBg;
    [SerializeField] private TextMeshProUGUI impulsesValueText;
    [SerializeField] private Image gesturesBoxBg;
    [SerializeField] private TextMeshProUGUI gesturesValueText;
    [SerializeField] private GameObject overlapBadgeRoot;

    private Unit trackedUnit;
    private HealthSystem trackedHealth;
    private bool isInspectingEnemy;

    private void Awake()
    {
        if (endTurnButton != null)
        {
            endTurnButton.onClick.AddListener(() =>
            {
                if (TurnSystem.Instance != null && TurnSystem.Instance.IsPlayerTurn())
                {
                    TurnSystem.Instance.NextTurn();
                }
            });
        }

        if (returnToRealPlaneButton != null)
        {
            returnToRealPlaneButton.onClick.AddListener(() =>
            {
                if (CameraManager.Instance != null)
                {
                    CameraManager.Instance.ReturnToRealPlane();
                }
            });
        }
    }

    private void Start()
    {
        if (UnitActionSystem.Instance != null)
        {
            UnitActionSystem.Instance.OnSelectedUnitChanged += HandleDisplayedUnitChanged;
            UnitActionSystem.Instance.OnInspectedUnitChanged += HandleDisplayedUnitChanged;
            UnitActionSystem.Instance.OnActionStarted += HandleAnyPointsChanged;
        }

        Unit.OnAnyActionPointsChanged += HandleAnyPointsChanged;
        GameGridEvents.OnAnyUnitMovementComplete += HandleEnergyUpdated;
        GameGridEvents.OnAnyUnitEnergyChanged += HandleEnergyUpdated;

        if (TurnSystem.Instance != null)
        {
            TurnSystem.Instance.OnTurnChanged += HandleTurnChanged;
        }

        if (CameraManager.Instance != null)
        {
            CameraManager.Instance.OnPlaneChanged += HandlePlaneChanged;
        }

        if (CombatDuelSession.Instance != null)
        {
            CombatDuelSession.Instance.OnDuelStarted += HandleDuelStarted;
            CombatDuelSession.Instance.OnDuelEnded += HandleDuelEnded;
        }

        if (RelationshipPoolManager.Instance != null)
        {
            RelationshipPoolManager.Instance.OnUnitMoodChanged += HandleUnitMoodChanged;
        }

        GridType initialPlane = CameraManager.Instance != null
            ? CameraManager.Instance.GetCurrentActivePlane()
            : GridType.Normal;

        ApplyPlaneTheme(initialPlane);
        RefreshTurnUI();
        BindDisplayedUnit();
    }

    private void OnDestroy()
    {
        if (UnitActionSystem.Instance != null)
        {
            UnitActionSystem.Instance.OnSelectedUnitChanged -= HandleDisplayedUnitChanged;
            UnitActionSystem.Instance.OnInspectedUnitChanged -= HandleDisplayedUnitChanged;
            UnitActionSystem.Instance.OnActionStarted -= HandleAnyPointsChanged;
        }

        Unit.OnAnyActionPointsChanged -= HandleAnyPointsChanged;
        GameGridEvents.OnAnyUnitMovementComplete -= HandleEnergyUpdated;
        GameGridEvents.OnAnyUnitEnergyChanged -= HandleEnergyUpdated;

        if (TurnSystem.Instance != null)
        {
            TurnSystem.Instance.OnTurnChanged -= HandleTurnChanged;
        }

        if (CameraManager.Instance != null)
        {
            CameraManager.Instance.OnPlaneChanged -= HandlePlaneChanged;
        }

        if (CombatDuelSession.Instance != null)
        {
            CombatDuelSession.Instance.OnDuelStarted -= HandleDuelStarted;
            CombatDuelSession.Instance.OnDuelEnded -= HandleDuelEnded;
        }

        if (RelationshipPoolManager.Instance != null)
        {
            RelationshipPoolManager.Instance.OnUnitMoodChanged -= HandleUnitMoodChanged;
        }

        UnsubscribeTrackedHealth();
    }

    private void HandleDisplayedUnitChanged(object sender, EventArgs e)
    {
        BindDisplayedUnit();
    }

    private void HandleUnitMoodChanged(RelationshipPoolManager.MoodChangeInfo info)
    {
        if (info.unit == trackedUnit)
        {
            RefreshUnitInfo();
        }
    }

    private void HandleAnyPointsChanged(object sender, EventArgs e)
    {
        RefreshUnitInfo();
    }

    private void HandleEnergyUpdated()
    {
        RefreshOverlapBadge();
    }

    private void HandleTurnChanged(object sender, EventArgs e)
    {
        RefreshTurnUI();
        RefreshUnitInfo();
    }

    private void HandlePlaneChanged(GridType activePlane)
    {
        ApplyPlaneTheme(activePlane);
        RefreshTurnUI(activePlane);
    }

    private void HandleDuelStarted(Unit attacker, Unit defender, CombatInteractionType type)
    {
        if (hudRoot != null) hudRoot.SetActive(false);
    }

    private void HandleDuelEnded()
    {
        if (hudRoot != null) hudRoot.SetActive(true);
        RefreshTurnUI();
        BindDisplayedUnit();
    }

    private void BindDisplayedUnit()
    {
        UnsubscribeTrackedHealth();

        Unit inspected = UnitActionSystem.Instance != null
            ? UnitActionSystem.Instance.GetInspectedEnemyUnit()
            : null;

        if (inspected != null)
        {
            isInspectingEnemy = true;
            trackedUnit = inspected;
        }
        else
        {
            isInspectingEnemy = false;
            trackedUnit = UnitActionSystem.Instance != null
                ? UnitActionSystem.Instance.GetSelectedUnit()
                : null;
        }

        if (trackedUnit != null)
        {
            trackedHealth = trackedUnit.GetComponent<HealthSystem>();
            if (trackedHealth != null)
            {
                trackedHealth.OnDamaged += HandleTrackedUnitDamaged;
            }
        }

        RefreshUnitInfo();
    }

    private void UnsubscribeTrackedHealth()
    {
        if (trackedHealth != null)
        {
            trackedHealth.OnDamaged -= HandleTrackedUnitDamaged;
            trackedHealth = null;
        }
    }

    private void HandleTrackedUnitDamaged(object sender, EventArgs e)
    {
        RefreshUnitInfo();
    }

    private void RefreshUnitInfo()
    {
        if (unitInfoBoxRoot == null) return;

        if (trackedUnit == null)
        {
            unitInfoBoxRoot.SetActive(false);
            return;
        }

        unitInfoBoxRoot.SetActive(true);

        UnitEnergy energy = trackedUnit.GetComponent<UnitEnergy>();
        EmotypeData aspect = energy != null ? energy.GetCurrentAspect() : null;

        if (unitEmotypeNameText != null)
        {
            string displayName = aspect != null ? aspect.name : trackedUnit.name;
            unitEmotypeNameText.text = isInspectingEnemy ? $"{displayName} (Rival)" : displayName;
        }

        if (trackedHealth != null)
        {
            if (unitKnotsText != null)
                unitKnotsText.text = $"Nudos: {trackedHealth.GetHealth()}/{trackedHealth.GetMaxHealth()}";

            if (unitKnotsBarFill != null)
                unitKnotsBarFill.fillAmount = trackedHealth.GetHealthNormalized();
        }

        // #8: Al inspeccionar un enemigo mostramos solo Emotipo y Nudos (ocultamos Impulsos, Gestos y Solapamiento)
        bool showFullStats = !isInspectingEnemy;

        if (impulsesBoxBg != null)
            impulsesBoxBg.gameObject.SetActive(showFullStats);
        else if (impulsesValueText != null)
            impulsesValueText.gameObject.SetActive(showFullStats);

        if (gesturesBoxBg != null)
            gesturesBoxBg.gameObject.SetActive(showFullStats);
        else if (gesturesValueText != null)
            gesturesValueText.gameObject.SetActive(showFullStats);

        if (showFullStats)
        {
            if (impulsesValueText != null)
                impulsesValueText.text = $"Impulsos: {trackedUnit.GetMovePoints()}";

            if (gesturesValueText != null)
                gesturesValueText.text = $"Gestos: {trackedUnit.GetActionPoints()}";
        }

        RefreshOverlapBadge();
    }

    private void RefreshOverlapBadge()
    {
        if (overlapBadgeRoot == null) return;

        if (trackedUnit == null || isInspectingEnemy)
        {
            overlapBadgeRoot.SetActive(false);
            return;
        }

        UnitEnergy energy = trackedUnit.GetComponent<UnitEnergy>();
        overlapBadgeRoot.SetActive(energy != null && energy.HasOverlappedEnergy);
    }

    private void RefreshTurnUI(GridType? planeOverride = null)
    {
        bool isPlayerTurn = TurnSystem.Instance == null || TurnSystem.Instance.IsPlayerTurn();
        int turnNumber = TurnSystem.Instance != null ? TurnSystem.Instance.GetTurnNumber() : 1;
        GridType currentPlane = planeOverride ?? (CameraManager.Instance != null
            ? CameraManager.Instance.GetCurrentActivePlane()
            : GridType.Normal);
        bool isToroid = currentPlane == GridType.Toroid;

        if (turnNumberText != null)
        {
            string refreshNote = (turnNumber > 1 && turnNumber % 2 != 0) ? " (Gestos recargados)" : "";
            turnNumberText.text = $"Turno {turnNumber}{refreshNote}";
        }

        if (enemyTurnBanner != null)
            enemyTurnBanner.SetActive(!isPlayerTurn);

        if (endTurnButton != null)
            endTurnButton.gameObject.SetActive(isPlayerTurn && !isToroid);

        if (returnToRealPlaneButton != null)
            returnToRealPlaneButton.gameObject.SetActive(isPlayerTurn && isToroid);
    }

    private void ApplyPlaneTheme(GridType activePlane)
    {
        bool isIntrospection = activePlane == GridType.Toroid;

        Color bg = isIntrospection ? Color.black : Color.white;
        Color fg = isIntrospection ? Color.white : Color.black;
        Color subBg = isIntrospection ? new Color(0.12f, 0.12f, 0.12f, 1f) : new Color(0.93f, 0.93f, 0.93f, 1f);

        if (planeBadgeBg != null) planeBadgeBg.color = bg;
        if (planeBadgeOutline != null) planeBadgeOutline.effectColor = fg;
        if (planeBadgeText != null)
        {
            planeBadgeText.color = fg;
            planeBadgeText.text = isIntrospection ? "INTROSPECCION" : "INICIATIVA";
        }
        if (turnNumberText != null) turnNumberText.color = fg;

        if (unitInfoBoxBg != null) unitInfoBoxBg.color = bg;
        if (unitInfoBoxOutline != null) unitInfoBoxOutline.effectColor = fg;
        if (unitEmotypeNameText != null) unitEmotypeNameText.color = fg;
        if (unitKnotsText != null) unitKnotsText.color = fg;

        if (impulsesBoxBg != null) impulsesBoxBg.color = subBg;
        if (impulsesValueText != null) impulsesValueText.color = fg;
        if (gesturesBoxBg != null) gesturesBoxBg.color = subBg;
        if (gesturesValueText != null) gesturesValueText.color = fg;
    }
}
