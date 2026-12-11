using System;
using UnityEngine;

public enum CombatInteractionType
{
    Confrontation, // Desatar / Disminuir nudos hacia 0 (Arquetopia)
    Evade          // Atar / Aumentar nudos hacia Max (Materializacion)
}

public class CombatDuelSession : MonoBehaviour
{
    public static CombatDuelSession Instance { get; private set; }

    public event Action<Unit, Unit, CombatInteractionType> OnDuelStarted;
    public event Action<Unit, Unit> OnRoundPrepared;
    public event Action<CombatClashResult> OnClashResolved;
    public event Action OnDuelEnded;

    private Unit activeAttacker;
    private Unit activeDefender;
    private CombatInteractionType currentInteractionType;
    private bool isDuelActive;
    private int currentRoundCount;

    public struct CombatClashResult
    {
        public GestureData attackerGesture;
        public GestureData defenderGesture;
        public int netAffectationValue;
        public bool wasMitigated;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    public void StartDuel(Unit attacker, Unit defender, CombatInteractionType interactionType)
    {
        activeAttacker = attacker;
        activeDefender = defender;
        currentInteractionType = interactionType;
        isDuelActive = true;
        currentRoundCount = 0;

        OnDuelStarted?.Invoke(activeAttacker, activeDefender, currentInteractionType);
        PrepareNextRound();
    }

    public void PrepareNextRound()
    {
        if (!isDuelActive) return;

        if (IsAnyCombatantAtBoundary())
        {
            EndDuel();
            return;
        }

        currentRoundCount++;
        OnRoundPrepared?.Invoke(activeAttacker, activeDefender);
    }

    public void ResolveGestureClash(RuntimeGesture attackerRuntimeGesture, RuntimeGesture defenderRuntimeGesture)
    {
        if (!isDuelActive || attackerRuntimeGesture == null || !attackerRuntimeGesture.HasUses())
        {
            EndDuel();
            return;
        }

        // 1. Consumir uso del atacante
        attackerRuntimeGesture.ConsumeUse();
        GestureData atkData = attackerRuntimeGesture.GetData();

        int atkPower = atkData.GetBaseAffectationValue();
        int defPower = 0;
        bool mitigated = false;

        // 2. Evaluar respuesta del defensor (si es null / Desamparo, recibe dano completo)
        if (defenderRuntimeGesture != null && defenderRuntimeGesture.HasUses())
        {
            defenderRuntimeGesture.ConsumeUse();
            defPower = defenderRuntimeGesture.GetData().GetBaseAffectationValue();
            mitigated = true;
        }

        // 3. Calculo de afectacion neta
        int netAffectation = Mathf.Max(0, atkPower - (defPower / 2));

        // #6: Confrontar = DESATAR (Release -> baja hacia 0). Evitar = ATAR (Restrain -> sube hacia Max).
        HealthSystem targetHealth = activeDefender.GetComponent<HealthSystem>();
        if (targetHealth != null)
        {
            if (currentInteractionType == CombatInteractionType.Confrontation)
            {
                targetHealth.Release(netAffectation);
            }
            else if (currentInteractionType == CombatInteractionType.Evade)
            {
                targetHealth.Restrain(netAffectation);
            }
        }

        // 4. Notificar resultado del choque
        CombatClashResult result = new CombatClashResult
        {
            attackerGesture = atkData,
            defenderGesture = defenderRuntimeGesture?.GetData(),
            netAffectationValue = netAffectation,
            wasMitigated = mitigated
        };
        OnClashResolved?.Invoke(result);

        // 5. Corte forzoso si llego a un limite o el atacante no tiene mas usos
        if (IsAnyCombatantAtBoundary() || !HasAnyAvailableGesture(activeAttacker))
        {
            EndDuel();
        }
    }

    // #17: Heuristica de la IA para decidir si continua o termina la confrontacion
    public bool ShouldEnemyContinueDuel()
    {
        if (!isDuelActive || activeAttacker == null || activeDefender == null) return false;
        if (!activeAttacker.IsEnemy()) return false;
        if (IsAnyCombatantAtBoundary()) return false;

        int aiTotalPV = GetTotalRemainingPV(activeAttacker);
        if (aiTotalPV <= 0) return false;

        int playerTotalPV = GetTotalRemainingPV(activeDefender);

        HealthSystem defHealth = activeDefender.GetComponent<HealthSystem>();
        float defKnotsRatio = defHealth != null && defHealth.GetMaxHealth() > 0
            ? (float)defHealth.GetHealth() / defHealth.GetMaxHealth()
            : 1f;

        // Si el jugador esta en Desamparo (0 PV), la IA aprovecha hasta 3 rondas seguidas
        if (playerTotalPV <= 0)
        {
            return currentRoundCount < 3;
        }

        // Si el objetivo esta cerca de desatarse por completo (<= 30% nudos), la IA presiona
        if (defKnotsRatio <= 0.30f && currentRoundCount < 4)
        {
            return true;
        }

        int turnNumber = TurnSystem.Instance != null ? TurnSystem.Instance.GetTurnNumber() : 1;
        bool isEvenTurnBeforeRecharge = (turnNumber % 2 == 0);

        // En turno par (justo antes de recargar PV) o con ventaja de PV, continua hasta 2-3 rondas
        int maxRounds = (isEvenTurnBeforeRecharge || aiTotalPV > playerTotalPV) ? 3 : 2;
        return currentRoundCount < maxRounds;
    }

    public static bool HasAnyAvailableGesture(Unit unit)
    {
        if (unit == null) return false;
        HealthSystem hs = unit.GetComponent<HealthSystem>();
        if (hs == null) return false;

        foreach (RuntimeGesture g in hs.GetRuntimeGestures())
        {
            if (g != null && g.HasUses()) return true;
        }
        return false;
    }

    public static int GetTotalRemainingPV(Unit unit)
    {
        if (unit == null) return 0;
        HealthSystem hs = unit.GetComponent<HealthSystem>();
        if (hs == null) return 0;

        int total = 0;
        foreach (RuntimeGesture g in hs.GetRuntimeGestures())
        {
            if (g != null) total += g.GetCurrentUses();
        }
        return total;
    }

    private bool IsAnyCombatantAtBoundary()
    {
        if (activeAttacker == null || activeDefender == null) return true;

        HealthSystem atkHealth = activeAttacker.GetComponent<HealthSystem>();
        HealthSystem defHealth = activeDefender.GetComponent<HealthSystem>();

        bool atkBoundary = atkHealth != null && atkHealth.IsAtBoundary();
        bool defBoundary = defHealth != null && defHealth.IsAtBoundary();

        return atkBoundary || defBoundary;
    }

    public void EndDuel()
    {
        if (!isDuelActive) return;

        isDuelActive = false;
        OnDuelEnded?.Invoke();

        activeAttacker = null;
        activeDefender = null;
        currentRoundCount = 0;
    }

    public bool IsDuelActive() => isDuelActive;
    public Unit GetActiveAttacker() => activeAttacker;
    public Unit GetActiveDefender() => activeDefender;
    public CombatInteractionType GetCurrentInteractionType() => currentInteractionType;
}
