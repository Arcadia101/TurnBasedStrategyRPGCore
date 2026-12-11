using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class RelationshipPoolManager : MonoBehaviour
{
    public static RelationshipPoolManager Instance { get; private set; }

    public struct MoodChangeInfo
    {
        public Unit unit;
        public EmotypeData previousEmotype;
        public EmotypeData newEmotype;
        public bool wasMaterialized; // true = Max (Materializacion + Talismoria), false = 0 (Arquetopia)
        public int remainingInPool;
    }

    public struct VictoryCounters
    {
        public int playerArquetopia;
        public int enemyArquetopia;
        public int playerDefigias;
        public int enemyDefigias;
        public int winThreshold;
    }

    public event Action<MoodChangeInfo> OnUnitMoodChanged;
    public event Action<int, int> OnPoolUpdated;
    public event Action<VictoryCounters> OnVictoryCountersUpdated;
    public event Action<bool, string> OnMatchEnded; // (playerWon, reason)
    public event Action OnPoolExhausted;

    [Header("Jugador 1 (3 Genitos + 1 Cosmico)")]
    [SerializeField] private List<EmotypeData> playerGenitoEmotypes = new List<EmotypeData>();
    [SerializeField] private EmotypeData playerCosmicEmotype;

    [Header("Jugador 2 / CPU (3 Genitos + 1 Cosmico)")]
    [SerializeField] private List<EmotypeData> enemyGenitoEmotypes = new List<EmotypeData>();
    [SerializeField] private EmotypeData enemyCosmicEmotype;

    [Header("Prefabs de Talismoria (Materializacion)")]
    [SerializeField] private TalismoriaUnit playerTalismoriaPrefab;
    [SerializeField] private TalismoriaUnit enemyTalismoriaPrefab;

    [Header("Reglas de Relacion y Victoria")]
    [SerializeField] private bool assignInitialFromPoolOnStart = true;
    [SerializeField] private bool recyclePoolWhenEmpty = false;
    [Tooltip("0 = automatico (mitad + 1 de los genitos en Iniciativa por jugador, ej: 3 -> 2).")]
    [SerializeField] private int winThresholdOverride = 0;

    private readonly Queue<EmotypeData> sharedGenitoPool = new Queue<EmotypeData>();
    private readonly List<EmotypeData> discardPile = new List<EmotypeData>();
    private readonly List<HealthSystem> subscribedHealthSystems = new List<HealthSystem>();

    private int initialPoolSize;
    private int playerArquetopiaCount;
    private int enemyArquetopiaCount;
    private int playerDefigiasCount;
    private int enemyDefigiasCount;
    private bool matchEnded;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void Start()
    {
        TalismoriaUnit.OnAnyTalismoriaConvertedToDefigia += HandleTalismoriaConvertedToDefigia;
        TalismoriaUnit.OnAnyTalismoriaSentToArquetopia += HandleTalismoriaUntiedToRelationship;

        StartCoroutine(InitializeRelationshipRoutine());
    }

    private void OnDestroy()
    {
        TalismoriaUnit.OnAnyTalismoriaConvertedToDefigia -= HandleTalismoriaConvertedToDefigia;
        TalismoriaUnit.OnAnyTalismoriaSentToArquetopia -= HandleTalismoriaUntiedToRelationship;

        foreach (HealthSystem hs in subscribedHealthSystems)
        {
            if (hs != null)
            {
                hs.OnMoodDepleted -= HandleMoodDepleted;
                hs.OnMoodMaximized -= HandleMoodMaximized;
            }
        }
        subscribedHealthSystems.Clear();
    }

    private IEnumerator InitializeRelationshipRoutine()
    {
        yield return null;

        BuildAndShufflePool();
        SubscribeAndAssignInitiativeUnits();
        BroadcastVictoryCounters();
    }

    public int GetWinThreshold()
    {
        if (winThresholdOverride > 0) return winThresholdOverride;

        int perPlayer = playerGenitoEmotypes.Count;
        if (perPlayer <= 0) perPlayer = 3;
        return (perPlayer / 2) + 1;
    }

    public void BuildAndShufflePool()
    {
        sharedGenitoPool.Clear();
        discardPile.Clear();

        List<EmotypeData> combined = new List<EmotypeData>();
        foreach (EmotypeData e in playerGenitoEmotypes) if (e != null) combined.Add(e);
        foreach (EmotypeData e in enemyGenitoEmotypes) if (e != null) combined.Add(e);

        ShuffleList(combined);

        foreach (EmotypeData e in combined) sharedGenitoPool.Enqueue(e);

        initialPoolSize = sharedGenitoPool.Count;
        OnPoolUpdated?.Invoke(sharedGenitoPool.Count, initialPoolSize);
    }

    private void SubscribeAndAssignInitiativeUnits()
    {
        if (UnitManager.Instance == null) return;

        foreach (Unit unit in UnitManager.Instance.GetUnitList())
        {
            if (unit == null || unit.IsMirrorClone || unit.IsTalismoria) continue;
            if (unit.GetCurrentGridType() != GridType.Normal) continue;

            HealthSystem hs = unit.GetComponent<HealthSystem>();
            UnitEnergy energy = unit.GetComponent<UnitEnergy>();
            if (hs == null || energy == null) continue;

            hs.OnMoodDepleted += HandleMoodDepleted;
            hs.OnMoodMaximized += HandleMoodMaximized;
            subscribedHealthSystems.Add(hs);

            EmotypeData current = energy.GetCurrentAspect();
            bool isCosmicUnit = current != null && current.GetPrimaryClass() == EmotypePrimaryClass.Cosmico;

            if (assignInitialFromPoolOnStart && !isCosmicUnit)
            {
                if (TryDrawNextGenito(out EmotypeData drawn))
                {
                    ApplyEmotypeToUnit(unit, energy, hs, drawn);
                }
            }
            else if (current != null)
            {
                unit.ApplyStatsFromEmotype(current);
                if (hs.GetRuntimeGestures().Count == 0)
                {
                    hs.SetupFromEmotype(current);
                }
            }
        }

        GameGridEvents.TriggerEnergyChanged();
        OnPoolUpdated?.Invoke(sharedGenitoPool.Count, initialPoolSize);
    }

    private void HandleMoodDepleted(object sender, EventArgs e)
    {
        ProcessMoodBoundary(sender as HealthSystem, false);
    }

    private void HandleMoodMaximized(object sender, EventArgs e)
    {
        ProcessMoodBoundary(sender as HealthSystem, true);
    }

    private void ProcessMoodBoundary(HealthSystem hs, bool wasMaterialized)
    {
        if (hs == null || matchEnded) return;

        Unit unit = hs.GetComponent<Unit>();
        UnitEnergy energy = hs.GetComponent<UnitEnergy>();
        if (unit == null || energy == null || unit.IsTalismoria) return;

        EmotypeData previous = energy.GetCurrentAspect();

        if (wasMaterialized)
        {
            // MATERIALIZACION: la Talismoria pertenece y es controlada por quien la crea
            SpawnTalismoriaForUnit(unit, previous);
        }
        else
        {
            // ARQUETOPIA: suma al contador de Arquetopia del dueno de esta unidad
            if (unit.IsEnemy()) enemyArquetopiaCount++;
            else playerArquetopiaCount++;
            BroadcastVictoryCounters();

            if (previous != null && previous.GetPrimaryClass() != EmotypePrimaryClass.Cosmico)
            {
                discardPile.Add(previous);
            }
        }

        if (TryDrawNextGenito(out EmotypeData nextEmotype))
        {
            ApplyEmotypeToUnit(unit, energy, hs, nextEmotype);

            OnUnitMoodChanged?.Invoke(new MoodChangeInfo
            {
                unit = unit,
                previousEmotype = previous,
                newEmotype = nextEmotype,
                wasMaterialized = wasMaterialized,
                remainingInPool = sharedGenitoPool.Count
            });
        }
        else
        {
            OnUnitMoodChanged?.Invoke(new MoodChangeInfo
            {
                unit = unit,
                previousEmotype = previous,
                newEmotype = null,
                wasMaterialized = wasMaterialized,
                remainingInPool = 0
            });
        }

        // #10: Cortamos la confrontacion y terminamos el turno actual inmediatamente
        StartCoroutine(EndDuelAndTurnNextFrameRoutine());

        CheckVictoryConditions();
    }

    private void SpawnTalismoriaForUnit(Unit sourceUnit, EmotypeData materializedEmotype)
    {
        if (sourceUnit == null || materializedEmotype == null) return;

        LevelGrid grid = sourceUnit.GetGridContext();
        if (grid == null) return;

        // Quien crea la Talismoria (el atacante que materializo el emotipo, o el dueno de la unidad si fue fuera de duelo) es quien la controla para defenderla
        bool creatorIsEnemy = sourceUnit.IsEnemy();
        if (CombatDuelSession.Instance != null && CombatDuelSession.Instance.IsDuelActive())
        {
            Unit activeAttacker = CombatDuelSession.Instance.GetActiveAttacker();
            if (activeAttacker != null)
            {
                creatorIsEnemy = activeAttacker.IsEnemy();
            }
        }

        TalismoriaUnit prefab = creatorIsEnemy ? enemyTalismoriaPrefab : playerTalismoriaPrefab;
        if (prefab == null)
        {
            Debug.LogWarning("[MATERIALIZACION] Falta asignar playerTalismoriaPrefab o enemyTalismoriaPrefab en RelationshipPoolManager.");
            return;
        }

        if (!TryFindMaterializationSpawnPosition(grid, sourceUnit.GetGridPosition(), out GridPosition spawnPos))
        {
            Debug.LogWarning($"[MATERIALIZACION] No hubo casilla libre cerca de {sourceUnit.GetGridPosition()} para instanciar Talismoria.");
            return;
        }

        Vector3 spawnWorldPos = grid.GetWorldPosition(spawnPos);
        TalismoriaUnit spawned = Instantiate(prefab, spawnWorldPos, Quaternion.identity);
        spawned.InitializeAsTalismoria(materializedEmotype, creatorIsEnemy, spawnPos, grid);
        GameGridEvents.TriggerEnergyChanged();
    }

    private bool TryFindMaterializationSpawnPosition(LevelGrid grid, GridPosition originPos, out GridPosition spawnPos)
    {
        TileType originType = grid.GetTileTypeAtGridPosition(originPos);

        if (originType == TileType.Octagon && grid.CanAddUnitAtGridPosition(originPos))
        {
            spawnPos = originPos;
            return true;
        }

        GridPosition[] orthogonalOffsets = new GridPosition[]
        {
            new GridPosition(1, 0),
            new GridPosition(-1, 0),
            new GridPosition(0, 1),
            new GridPosition(0, -1),
        };

        foreach (GridPosition offset in orthogonalOffsets)
        {
            GridPosition candidate = originPos + offset;
            if (grid is ToroidLevelGrid toroid) candidate = toroid.GetWrappedGridPosition(candidate);

            if (grid.IsValidGridPosition(candidate) && grid.CanAddUnitAtGridPosition(candidate))
            {
                spawnPos = candidate;
                return true;
            }
        }

        GridPosition[] diagonalOffsets = new GridPosition[]
        {
            new GridPosition(1, 1),
            new GridPosition(1, -1),
            new GridPosition(-1, 1),
            new GridPosition(-1, -1),
        };

        foreach (GridPosition offset in diagonalOffsets)
        {
            GridPosition candidate = originPos + offset;
            if (grid is ToroidLevelGrid toroid) candidate = toroid.GetWrappedGridPosition(candidate);

            if (grid.IsValidGridPosition(candidate) && grid.CanAddUnitAtGridPosition(candidate))
            {
                spawnPos = candidate;
                return true;
            }
        }

        spawnPos = originPos;
        return false;
    }

    private void HandleTalismoriaConvertedToDefigia(TalismoriaUnit talismoria)
    {
        if (talismoria == null || matchEnded) return;

        // La Defigia pertenece a quien creo y defendio la Talismoria, sumando para SU propia victoria
        if (talismoria.IsEnemy()) enemyDefigiasCount++;
        else playerDefigiasCount++;

        BroadcastVictoryCounters();
        CheckVictoryConditions();
    }

    /// <summary>
    /// Cuando el contrincante desata una Talismoria hasta 0 nudos antes de que se vuelva Defigia,
    /// el Emotipo NO suma punto de Arquetopia: regresa a la Relacion (pool barajada) para reaparecer mas adelante.
    /// </summary>
    private void HandleTalismoriaUntiedToRelationship(TalismoriaUnit talismoria)
    {
        if (talismoria == null || matchEnded) return;

        EmotypeData returnedEmotype = talismoria.MaterializedEmotype;
        if (returnedEmotype != null && returnedEmotype.GetPrimaryClass() != EmotypePrimaryClass.Cosmico)
        {
            ReturnEmotypeToRelationshipPool(returnedEmotype);
        }

        StartCoroutine(EndDuelAndTurnNextFrameRoutine());
    }

    public void ReturnEmotypeToRelationshipPool(EmotypeData emotype)
    {
        if (emotype == null) return;

        List<EmotypeData> tempPool = new List<EmotypeData>(sharedGenitoPool);
        tempPool.Add(emotype);
        ShuffleList(tempPool);

        sharedGenitoPool.Clear();
        foreach (EmotypeData e in tempPool)
        {
            sharedGenitoPool.Enqueue(e);
        }

        Debug.Log($"[RELACION] {emotype.name} regreso a la Relacion (pool actual: {sharedGenitoPool.Count}/{initialPoolSize}).");
        OnPoolUpdated?.Invoke(sharedGenitoPool.Count, initialPoolSize);
    }

    private void CheckVictoryConditions()
    {
        if (matchEnded) return;

        int threshold = GetWinThreshold();

        // Victoria Jugador 1: mitad+1 Defigias propias defendidas O mitad+1 Arquetopia propia
        if (playerDefigiasCount >= threshold)
        {
            TriggerMatchEnded(true, $"Victoria: defendiste {playerDefigiasCount}/{threshold} Talismorias hasta convertirlas en Defigias");
            return;
        }
        if (playerArquetopiaCount >= threshold)
        {
            TriggerMatchEnded(true, $"Victoria: {playerArquetopiaCount}/{threshold} emotipos propios enviados a la Arquetopia");
            return;
        }

        // Victoria Jugador 2 / CPU: mitad+1 Defigias del rival defendidas O mitad+1 Arquetopia del rival
        if (enemyDefigiasCount >= threshold)
        {
            TriggerMatchEnded(false, $"Derrota: el rival defendio {enemyDefigiasCount}/{threshold} Talismorias hasta convertirlas en Defigias");
            return;
        }
        if (enemyArquetopiaCount >= threshold)
        {
            TriggerMatchEnded(false, $"Derrota: el rival envio {enemyArquetopiaCount}/{threshold} emotipos a la Arquetopia");
            return;
        }
    }

    private void TriggerMatchEnded(bool playerWon, string reason)
    {
        matchEnded = true;
        Debug.Log($"[FIN DE PARTIDA] {reason}");
        OnMatchEnded?.Invoke(playerWon, reason);
    }

    private void BroadcastVictoryCounters()
    {
        OnVictoryCountersUpdated?.Invoke(GetVictoryCounters());
    }

    public VictoryCounters GetVictoryCounters()
    {
        return new VictoryCounters
        {
            playerArquetopia = playerArquetopiaCount,
            enemyArquetopia = enemyArquetopiaCount,
            playerDefigias = playerDefigiasCount,
            enemyDefigias = enemyDefigiasCount,
            winThreshold = GetWinThreshold()
        };
    }

    // #10: Cualquier cambio de animo cierra el duelo y termina el turno actual inmediatamente
    private IEnumerator EndDuelAndTurnNextFrameRoutine()
    {
        yield return null;

        if (CombatDuelSession.Instance != null && CombatDuelSession.Instance.IsDuelActive())
        {
            CombatDuelSession.Instance.EndDuel();
            yield return null;
        }

        if (!matchEnded && TurnSystem.Instance != null)
        {
            TurnSystem.Instance.NextTurn();
        }
    }

    public bool TryDrawNextGenito(out EmotypeData emotype)
    {
        if (sharedGenitoPool.Count == 0 && recyclePoolWhenEmpty && discardPile.Count > 0)
        {
            ShuffleList(discardPile);
            foreach (EmotypeData e in discardPile) sharedGenitoPool.Enqueue(e);
            discardPile.Clear();
        }

        if (sharedGenitoPool.Count > 0)
        {
            emotype = sharedGenitoPool.Dequeue();
            OnPoolUpdated?.Invoke(sharedGenitoPool.Count, initialPoolSize);
            return true;
        }

        emotype = null;
        return false;
    }

    private void ApplyEmotypeToUnit(Unit unit, UnitEnergy energy, HealthSystem hs, EmotypeData newEmotype)
    {
        if (newEmotype == null) return;

        energy.SetEmotype(newEmotype);
        unit.ApplyStatsFromEmotype(newEmotype);
        hs.SetupFromEmotype(newEmotype);
        GameGridEvents.TriggerEnergyChanged();
    }

    private void ShuffleList<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            T temp = list[i];
            list[i] = list[j];
            list[j] = temp;
        }
    }

    public EmotypeData GetPlayerCosmicEmotype() => playerCosmicEmotype;
    public EmotypeData GetEnemyCosmicEmotype() => enemyCosmicEmotype;
    public int GetRemainingPoolCount() => sharedGenitoPool.Count;
    public int GetInitialPoolSize() => initialPoolSize;
}
