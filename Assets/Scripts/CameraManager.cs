using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

public class CameraManager : MonoBehaviour
{
    public static CameraManager Instance { get; private set; }

    public event Action<GridType> OnPlaneChanged;

    [Header("Camaras Cinemachine")]
    [SerializeField] private CinemachineCamera normalPlaneCamera;
    [SerializeField] private CinemachineCamera toroidPlaneCamera;
    [SerializeField] private CinemachineCamera actionCamera;

    [Header("Aislamiento de Capas")]
    [SerializeField] private string duelFocusLayerName = "CombatFocus";

    [Header("Configuracion de Transicion")]
    [SerializeField] private float transitionDuration = 0.8f;
    [SerializeField] private float elevationHeight = 8f;

    [Header("Rotacion en Duelo")]
    [SerializeField] private float duelRotateSpeed = 12f;

    private GridType currentActivePlane = GridType.Normal;
    private bool isTransitioning = false;

    private int originalAttackerLayer;
    private int originalDefenderLayer;
    private Unit currentAttacker;
    private Unit currentDefender;
    private bool isDuelCameraActive = false;

    private readonly List<Renderer> hiddenDuelRenderers = new List<Renderer>();
    private readonly List<Canvas> hiddenDuelCanvases = new List<Canvas>();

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
        if (CombatDuelSession.Instance != null)
        {
            CombatDuelSession.Instance.OnDuelStarted += HandleDuelStarted;
            CombatDuelSession.Instance.OnDuelEnded += HandleDuelEnded;
        }

        if (TurnSystem.Instance != null)
        {
            TurnSystem.Instance.OnTurnChanged += HandleTurnChanged;
        }

        SetPlanePriorities(GridType.Normal);
        HideActionCamera();
    }

    private void Update()
    {
        if (isDuelCameraActive && currentAttacker != null && currentDefender != null)
        {
            RotateUnitToward(currentAttacker, currentDefender.GetWorldPosition());
            RotateUnitToward(currentDefender, currentAttacker.GetWorldPosition());
        }
    }

    private void RotateUnitToward(Unit unitToRotate, Vector3 targetPos)
    {
        Vector3 dir = targetPos - unitToRotate.GetWorldPosition();
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) return;

        Quaternion targetRot = Quaternion.LookRotation(dir.normalized);
        unitToRotate.transform.rotation = Quaternion.Slerp(
            unitToRotate.transform.rotation,
            targetRot,
            Time.deltaTime * duelRotateSpeed
        );
    }

    // #15: Al empezar el turno del oponente, regresar a Iniciativa para ver que hace
    private void HandleTurnChanged(object sender, EventArgs e)
    {
        if (TurnSystem.Instance != null && !TurnSystem.Instance.IsPlayerTurn() && currentActivePlane == GridType.Toroid)
        {
            ReturnToRealPlane();
        }
    }

    // --- TRANSICIONES DE PLANO ---

    public void SwitchToMentalPlane(Action onComplete = null)
    {
        if (currentActivePlane == GridType.Toroid || isTransitioning)
        {
            onComplete?.Invoke();
            return;
        }
        StartCoroutine(PlaneTransitionRoutine(GridType.Toroid, onComplete));
    }

    public void ReturnToRealPlane(Action onComplete = null)
    {
        if (currentActivePlane == GridType.Normal || isTransitioning)
        {
            onComplete?.Invoke();
            return;
        }
        StartCoroutine(PlaneTransitionRoutine(GridType.Normal, onComplete));
    }

    private IEnumerator PlaneTransitionRoutine(GridType targetPlane, Action onComplete)
    {
        isTransitioning = true;

        CinemachineCamera originCam = (targetPlane == GridType.Toroid) ? normalPlaneCamera : toroidPlaneCamera;
        CinemachineCamera destCam = (targetPlane == GridType.Toroid) ? toroidPlaneCamera : normalPlaneCamera;

        CinemachineFollow originFollow = originCam.GetComponent<CinemachineFollow>();
        CinemachineFollow destFollow = destCam.GetComponent<CinemachineFollow>();

        Vector3 originBaseOffset = originFollow != null ? originFollow.FollowOffset : originCam.transform.position;
        Vector3 destBaseOffset = destFollow != null ? destFollow.FollowOffset : destCam.transform.position;

        float halfDuration = transitionDuration / 2f;
        float elapsed = 0f;

        while (elapsed < halfDuration)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / halfDuration;
            Vector3 elevatedPos = Vector3.Lerp(originBaseOffset, originBaseOffset + Vector3.up * elevationHeight, Mathf.SmoothStep(0f, 1f, t));

            if (originFollow != null) originFollow.FollowOffset = elevatedPos;
            else originCam.transform.position = elevatedPos;

            yield return null;
        }

        if (destFollow != null) destFollow.FollowOffset = destBaseOffset + Vector3.up * elevationHeight;
        else destCam.transform.position = destBaseOffset + Vector3.up * elevationHeight;

        SetPlanePriorities(targetPlane);

        elapsed = 0f;
        while (elapsed < halfDuration)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / halfDuration;
            Vector3 loweredPos = Vector3.Lerp(destBaseOffset + Vector3.up * elevationHeight, destBaseOffset, Mathf.SmoothStep(0f, 1f, t));

            if (destFollow != null) destFollow.FollowOffset = loweredPos;
            else destCam.transform.position = loweredPos;

            yield return null;
        }

        if (originFollow != null) originFollow.FollowOffset = originBaseOffset;
        else originCam.transform.position = originBaseOffset;

        if (destFollow != null) destFollow.FollowOffset = destBaseOffset;
        else destCam.transform.position = destBaseOffset;

        currentActivePlane = targetPlane;
        isTransitioning = false;

        onComplete?.Invoke();
    }

    private void SetPlanePriorities(GridType activeGrid)
    {
        // #14 & #16: Actualizar currentActivePlane ANTES de disparar OnPlaneChanged
        currentActivePlane = activeGrid;
        normalPlaneCamera.Priority = (activeGrid == GridType.Normal) ? 10 : 0;
        toroidPlaneCamera.Priority = (activeGrid == GridType.Toroid) ? 10 : 0;

        OnPlaneChanged?.Invoke(activeGrid);
    }

    // --- CAMARA DE ACCION Y DUELO (Aplica a Confrontar en Iniciativa y Evitar en Introspeccion) ---

    private void HandleDuelStarted(Unit attacker, Unit defender, CombatInteractionType interactionType)
    {
        if (attacker == null || defender == null) return;

        currentAttacker = attacker;
        currentDefender = defender;
        isDuelCameraActive = true;

        SetupActionCameraTransform(currentAttacker, currentDefender);
        ApplyFocusLayers(currentAttacker, currentDefender);
        IsolateDuelScene(currentAttacker, currentDefender);
        ShowActionCamera();
    }

    private void HandleDuelEnded()
    {
        isDuelCameraActive = false;
        RestoreDuelScene();
        RestoreFocusLayers();
        HideActionCamera();
    }

    private void SetupActionCameraTransform(Unit actor, Unit target)
    {
        Unit playerUnit = (!actor.IsEnemy()) ? actor : (!target.IsEnemy() ? target : actor);
        Unit opponentUnit = (playerUnit == actor) ? target : actor;

        Vector3 characterHeight = Vector3.up * 1.7f;
        Vector3 viewDir = (opponentUnit.GetWorldPosition() - playerUnit.GetWorldPosition()).normalized;
        if (viewDir.sqrMagnitude < 0.0001f) viewDir = playerUnit.transform.forward;

        float shoulderOffsetAmount = 0.55f;
        Vector3 shoulderOffset = Quaternion.Euler(0, 90, 0) * viewDir * shoulderOffsetAmount;

        Vector3 cameraPos = playerUnit.GetWorldPosition() + characterHeight + shoulderOffset + (viewDir * -1.35f);

        actionCamera.transform.position = cameraPos;
        actionCamera.transform.LookAt(opponentUnit.GetWorldPosition() + characterHeight);
    }

    private void IsolateDuelScene(Unit attacker, Unit defender)
    {
        hiddenDuelRenderers.Clear();
        hiddenDuelCanvases.Clear();

        if (UnitManager.Instance != null)
        {
            foreach (Unit u in UnitManager.Instance.GetUnitList())
            {
                if (u == null || u == attacker || u == defender) continue;
                HideObjectVisuals(u.gameObject);
            }
        }

        GridType duelPlane = attacker.GetCurrentGridType();

        if (duelPlane == GridType.Normal)
        {
            if (ToroidGridSystemVisual.ToroidInstance != null)
                HideObjectVisuals(ToroidGridSystemVisual.ToroidInstance.gameObject);
            if (ToroidLevelGrid.ToroidInstance != null)
                HideObjectVisuals(ToroidLevelGrid.ToroidInstance.gameObject);
        }
        else
        {
            if (GridSystemVisual.Instance != null)
                HideObjectVisuals(GridSystemVisual.Instance.gameObject);
            if (LevelGrid.Instance != null)
                HideObjectVisuals(LevelGrid.Instance.gameObject);
        }
    }

    private void HideObjectVisuals(GameObject targetGo)
    {
        if (targetGo == null) return;

        foreach (Renderer r in targetGo.GetComponentsInChildren<Renderer>(true))
        {
            if (r != null && r.enabled)
            {
                r.enabled = false;
                hiddenDuelRenderers.Add(r);
            }
        }

        foreach (Canvas c in targetGo.GetComponentsInChildren<Canvas>(true))
        {
            if (c != null && c.enabled)
            {
                c.enabled = false;
                hiddenDuelCanvases.Add(c);
            }
        }
    }

    private void RestoreDuelScene()
    {
        foreach (Renderer r in hiddenDuelRenderers)
        {
            if (r != null) r.enabled = true;
        }
        hiddenDuelRenderers.Clear();

        foreach (Canvas c in hiddenDuelCanvases)
        {
            if (c != null) c.enabled = true;
        }
        hiddenDuelCanvases.Clear();
    }

    private void ApplyFocusLayers(Unit attacker, Unit defender)
    {
        int focusLayer = LayerMask.NameToLayer(duelFocusLayerName);
        if (focusLayer < 0) return;

        originalAttackerLayer = attacker.gameObject.layer;
        originalDefenderLayer = defender.gameObject.layer;

        SetLayerRecursively(attacker.gameObject, focusLayer);
        SetLayerRecursively(defender.gameObject, focusLayer);
    }

    private void RestoreFocusLayers()
    {
        int focusLayer = LayerMask.NameToLayer(duelFocusLayerName);
        if (focusLayer >= 0)
        {
            if (currentAttacker != null) SetLayerRecursively(currentAttacker.gameObject, originalAttackerLayer);
            if (currentDefender != null) SetLayerRecursively(currentDefender.gameObject, originalDefenderLayer);
        }

        currentAttacker = null;
        currentDefender = null;
    }

    private void SetLayerRecursively(GameObject obj, int newLayer)
    {
        if (obj == null) return;
        obj.layer = newLayer;
        foreach (Transform child in obj.transform)
        {
            SetLayerRecursively(child.gameObject, newLayer);
        }
    }

    private void ShowActionCamera() => actionCamera.Priority = 20;
    private void HideActionCamera() => actionCamera.Priority = 0;

    public GridType GetCurrentActivePlane() => currentActivePlane;

    private void OnDestroy()
    {
        RestoreDuelScene();
        if (CombatDuelSession.Instance != null)
        {
            CombatDuelSession.Instance.OnDuelStarted -= HandleDuelStarted;
            CombatDuelSession.Instance.OnDuelEnded -= HandleDuelEnded;
        }
        if (TurnSystem.Instance != null)
        {
            TurnSystem.Instance.OnTurnChanged -= HandleTurnChanged;
        }
    }
}
