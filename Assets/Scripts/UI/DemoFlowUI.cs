using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class DemoFlowUI : MonoBehaviour
{
    [Header("Indicador de Pool y Victoria")]
    [SerializeField] private TextMeshProUGUI poolCounterText;
    [SerializeField] private TextMeshProUGUI victoryCounterText;

    [Header("Banner de Cambio de Animo / Defigia (Toast)")]
    [SerializeField] private GameObject moodToastRoot;
    [SerializeField] private TextMeshProUGUI moodToastText;
    [SerializeField] private float toastDuration = 3.0f;

    [Header("Prompt Contextual (Rotar / Apuntar)")]
    [SerializeField] private GameObject contextPromptRoot;
    [SerializeField] private TextMeshProUGUI contextPromptText;

    [Header("Panel de Pausa / Victoria / Derrota")]
    [SerializeField] private GameObject pauseOverlayRoot;
    [SerializeField] private TextMeshProUGUI pauseTitleText;
    [SerializeField] private Button resumeButton;
    [SerializeField] private Button restartButton;

    private Coroutine toastRoutine;
    private bool isPaused;
    private bool isDemoEnded;

    private void Awake()
    {
        if (moodToastRoot != null) moodToastRoot.SetActive(false);
        if (contextPromptRoot != null) contextPromptRoot.SetActive(false);
        if (pauseOverlayRoot != null) pauseOverlayRoot.SetActive(false);

        if (resumeButton != null)
            resumeButton.onClick.AddListener(ResumeGame);

        if (restartButton != null)
            restartButton.onClick.AddListener(RestartScene);
    }

    private void Start()
    {
        if (RelationshipPoolManager.Instance != null)
        {
            RelationshipPoolManager.Instance.OnPoolUpdated += HandlePoolUpdated;
            RelationshipPoolManager.Instance.OnUnitMoodChanged += HandleUnitMoodChanged;
            RelationshipPoolManager.Instance.OnVictoryCountersUpdated += HandleVictoryCountersUpdated;
            RelationshipPoolManager.Instance.OnMatchEnded += HandleMatchEnded;

            HandlePoolUpdated(
                RelationshipPoolManager.Instance.GetRemainingPoolCount(),
                RelationshipPoolManager.Instance.GetInitialPoolSize()
            );
            HandleVictoryCountersUpdated(RelationshipPoolManager.Instance.GetVictoryCounters());
        }

        TalismoriaUnit.OnAnyTalismoriaConvertedToDefigia += HandleDefigiaCreated;
        TalismoriaUnit.OnAnyTalismoriaSentToArquetopia += HandleTalismoriaReturnedToPool;
    }

    private void OnDestroy()
    {
        Time.timeScale = 1f;
        TalismoriaUnit.OnAnyTalismoriaConvertedToDefigia -= HandleDefigiaCreated;
        TalismoriaUnit.OnAnyTalismoriaSentToArquetopia -= HandleTalismoriaReturnedToPool;

        if (RelationshipPoolManager.Instance != null)
        {
            RelationshipPoolManager.Instance.OnPoolUpdated -= HandlePoolUpdated;
            RelationshipPoolManager.Instance.OnUnitMoodChanged -= HandleUnitMoodChanged;
            RelationshipPoolManager.Instance.OnVictoryCountersUpdated -= HandleVictoryCountersUpdated;
            RelationshipPoolManager.Instance.OnMatchEnded -= HandleMatchEnded;
        }
    }

    private void Update()
    {
        if (!isDemoEnded && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            if (isPaused) ResumeGame();
            else PauseGame("PAUSA");
        }

        UpdateContextPrompt();
    }

    private void UpdateContextPrompt()
    {
        if (contextPromptRoot == null || UnitActionSystem.Instance == null) return;

        BaseAction activeAction = UnitActionSystem.Instance.GetSelectedAction();
        bool awaiting = activeAction != null && activeAction.IsAwaitingTargetSelection();

        if (!awaiting)
        {
            if (contextPromptRoot.activeSelf) contextPromptRoot.SetActive(false);
            return;
        }

        if (!contextPromptRoot.activeSelf) contextPromptRoot.SetActive(true);

        if (contextPromptText != null)
        {
            if (activeAction is RotateEnergyAction)
            {
                contextPromptText.text = "ROTAR ENERGIA: L1 / R1 para girar 45°  |  Confirmar para fijar";
            }
            else
            {
                contextPromptText.text = "SELECCIONAR OBJETIVO: L1 / R1 para cambiar  |  Confirmar para ejecutar";
            }
        }
    }

    private void HandlePoolUpdated(int remaining, int total)
    {
        if (poolCounterText != null)
        {
            poolCounterText.text = $"Pool Relacion: {remaining}/{total}";
        }
    }

    private void HandleVictoryCountersUpdated(RelationshipPoolManager.VictoryCounters c)
    {
        if (victoryCounterText != null)
        {
            victoryCounterText.text =
                $"Arquetopia P1: {c.playerArquetopia}/{c.winThreshold}  |  Defigias P1: {c.playerDefigias}/{c.winThreshold}";
        }
    }

    private void HandleDefigiaCreated(TalismoriaUnit talismoria)
    {
        string side = talismoria.IsEnemy() ? "Rival" : "P1";
        string emo = talismoria.MaterializedEmotype != null ? talismoria.MaterializedEmotype.name : "Talismoria";
        ShowToast($"DEFIGIA ({side})\n{emo} se convirtio en estatua");
    }

    private void HandleTalismoriaReturnedToPool(TalismoriaUnit talismoria)
    {
        string side = talismoria.IsEnemy() ? "Rival" : "P1";
        string emo = talismoria.MaterializedEmotype != null ? talismoria.MaterializedEmotype.name : "Talismoria";
        ShowToast($"TALISMORIA DESATADA ({side})\n{emo} regresa a la Relacion");
    }

    private void HandleUnitMoodChanged(RelationshipPoolManager.MoodChangeInfo info)
    {
        string stateLabel = info.wasMaterialized ? "MATERIALIZACION (Talismoria)" : "ARQUETOPIA";
        string prevName = info.previousEmotype != null ? info.previousEmotype.name : info.unit.name;
        string msg = info.newEmotype != null
            ? $"{stateLabel} ({prevName})\nCambio de animo -> {info.newEmotype.name}"
            : $"{stateLabel} ({prevName})\nSin mas genitos en la pool";

        ShowToast(msg);
    }

    private void HandleMatchEnded(bool playerWon, string reason)
    {
        isDemoEnded = true;
        string header = playerWon ? "VICTORIA" : "DERROTA";
        PauseGame($"{header}\n{reason}");
        if (resumeButton != null) resumeButton.gameObject.SetActive(false);
    }

    private void ShowToast(string message)
    {
        if (moodToastRoot == null || moodToastText == null) return;

        moodToastText.text = message;
        moodToastRoot.SetActive(true);

        if (toastRoutine != null) StopCoroutine(toastRoutine);
        toastRoutine = StartCoroutine(HideToastRoutine());
    }

    private IEnumerator HideToastRoutine()
    {
        yield return new WaitForSecondsRealtime(toastDuration);
        if (moodToastRoot != null) moodToastRoot.SetActive(false);
    }

    private void PauseGame(string title)
    {
        isPaused = true;
        Time.timeScale = 0f;

        if (pauseTitleText != null) pauseTitleText.text = title;
        if (pauseOverlayRoot != null) pauseOverlayRoot.SetActive(true);
        if (InputManager.Instance != null) InputManager.Instance.SwitchToMenuMap();
    }

    public void ResumeGame()
    {
        isPaused = false;
        Time.timeScale = 1f;

        if (pauseOverlayRoot != null) pauseOverlayRoot.SetActive(false);
        if (InputManager.Instance != null) InputManager.Instance.SwitchToGameplayMap();
    }

    public void RestartScene()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }
}
