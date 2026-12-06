using System;
using System.Collections;
using System.Runtime.InteropServices;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Controls all UI panels: main menu, create room, waiting room, game, and win screen.
// Bridges Canvas buttons to the local player's ActionPlayerManager.
public class LobbyUIManager : MonoBehaviour
{
#if UNITY_WEBGL && !UNITY_EDITOR
    // GUIUtility.systemCopyBuffer isn't wired to the real browser clipboard on WebGL —
    // it's a plain in-memory field there. Assets/Plugins/WebGL/ClipboardPlugin.jslib
    // bridges to navigator.clipboard.writeText, which actually reaches the OS clipboard.
    [DllImport("__Internal")]
    private static extern void CopyToClipboard(string text);
#endif

    public static LobbyUIManager Instance { get; private set; }

    [Header("Panels — assign all in Inspector")]
    [SerializeField] private GameObject menuPanel;
    [SerializeField] private GameObject createPanel;
    [SerializeField] private GameObject waitPanel;
    [SerializeField] private GameObject winPanel;
    [SerializeField] private GameObject namePanel;
    [SerializeField] private GameObject historyPanel;

    [Header("Name entry — shown once if no name is saved in PlayerPrefs")]
    [SerializeField] private TMP_InputField nameInput;

    private const string PlayerNameKey = "PlayerName";

    [Header("Wait Room")]
    [SerializeField] private TextMeshProUGUI joinCodeDisplay;
    [SerializeField] private Button copyCodeButton;
    [SerializeField] private TextMeshProUGUI waitStatusText;

    [Header("Create Room — player count selector (index 0→2 players, 1→3, 2→4)")]
    [SerializeField] private Button[] maxPlayerButtons;
    [SerializeField] private Button createRoomButton;

    [Header("Solo vs Bots")]
    [SerializeField] private Button playSoloButton;

    [Header("Join Room")]
    [SerializeField] private TMP_InputField joinCodeInput;
    [SerializeField] private Button joinRoomButton;

    [Header("Win Screen")]
    [SerializeField] private TextMeshProUGUI winnerText;
    [SerializeField] private Button backToMenuButton;
    [SerializeField] private Button playAgainButton;
    [SerializeField] private GameObject waitHostText;
    [SerializeField] private WinScreenFx winScreenFx; // optional: splat + headline, wired by SalpiconThemeSetup

    [Header("Match History")]
    [SerializeField] private TextMeshProUGUI historyStatsText;

    [Header("Error feedback")]
    [SerializeField] private GameObject errorToastRoot;
    [SerializeField] private TextMeshProUGUI errorText;

    private ActionPlayerManager localPlayer;
    private int selectedMaxPlayers = 2;
    private string _joinCode = string.Empty;
    private Coroutine _errorHideCoroutine;
    private bool _lastMatchWasSolo;
    private const float ErrorToastSeconds = 3f;

    private void Awake()
    {
        if (Instance != null) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        Debug.Log("[LobbyUI] Awake, DontDestroyOnLoad set");
    }

    private void Start()
    {
        bool hasName = !string.IsNullOrWhiteSpace(PlayerPrefs.GetString(PlayerNameKey, ""));
        ShowPanel(hasName ? menuPanel : namePanel);
        if (backToMenuButton != null) backToMenuButton.onClick.AddListener(OnBackToMenu);
        if (errorToastRoot != null) errorToastRoot.SetActive(false);
        if (AdsService.AdsApply)
            PrivacyConsentDialog.AddMenuButton(menuPanel.transform, () => AdsService.Instance?.AskPrivacyConsent());

        if (SessionNetworkManager.Instance == null)
        {
            Debug.LogError("[LobbyUI] SessionNetworkManager.Instance is null in Start!");
            return;
        }

        SessionNetworkManager.Instance.OnRoomCreated += code =>
        {
            _joinCode = code;
            joinCodeDisplay.text = $"Contraseña: {code}";
            if (copyCodeButton != null) copyCodeButton.gameObject.SetActive(true);
            ShowPanel(waitPanel);
            Debug.Log($"[LobbyUI] Room created, code={code}");
        };

        SessionNetworkManager.Instance.OnJoinedRoom += () =>
        {
            ShowPanel(waitPanel);
            Debug.Log("[LobbyUI] Joined room, showing waitPanel");
        };

        // Backup: host also receives player count via this event when OnClientConnected fires
        SessionNetworkManager.Instance.OnPlayerCountChanged += (cur, max) =>
        {
            Debug.Log($"[LobbyUI] OnPlayerCountChanged {cur}/{max}");
            UpdateWaitingRoom(cur, max);
        };

        SessionNetworkManager.Instance.OnHostLeft  += OnHostLeft;
        SessionNetworkManager.Instance.OnError     += msg =>
        {
            Debug.LogError($"[LobbyUI] Error: {msg}");
            ShowError(msg);
        };

        Debug.Log("[LobbyUI] Start: events subscribed");
    }

    // Android back button arrives as KeyCode.Escape (old Input Manager is active —
    // activeInputHandler 0). Same navigation on PC/WebGL, except quitting: Escape must
    // never close the desktop/browser game by accident.
    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape)) HandleBack();
    }

    private void HandleBack()
    {
        if (PrivacyConsentDialog.HandleBack()) return; // it covers the panels below

        if (createPanel.activeSelf || (historyPanel != null && historyPanel.activeSelf))
            ShowPanel(menuPanel);
        else if (waitPanel.activeSelf || winPanel.activeSelf)
            OnBackToMenu(); // leaves the room/match, same as the on-screen "back" button
        else if (namePanel.activeSelf && !string.IsNullOrWhiteSpace(PlayerPrefs.GetString(PlayerNameKey, "")))
            ShowPanel(menuPanel);
        else if (menuPanel.activeSelf || namePanel.activeSelf)
            QuitOnAndroid();
        // else: mid-match (no lobby panel open) — ignored on purpose, an accidental back
        // press must not throw the player out of a running online match.
    }

    private static void QuitOnAndroid()
    {
        if (Application.platform == RuntimePlatform.Android) Application.Quit();
    }

    // ─── Called by ActionPlayerManager when local player spawns ──────────────

    public void SetLocalPlayer(ActionPlayerManager player)
    {
        localPlayer = player;
    }

    // ─── Canvas button callbacks ──────────────────────────────────────────────

    public void OnBodyColorButton(int colorIndex)   => localPlayer?.ChangeColor(colorIndex);
    public void OnWeaponColorButton(int colorIndex) => localPlayer?.AttackColor(colorIndex);

    // ─── Lobby UI buttons ─────────────────────────────────────────────────────

    public void OnCopyCodeButton()
    {
        Debug.Log($"[LobbyUI] OnCopyCodeButton joinCode={_joinCode}");
        if (string.IsNullOrEmpty(_joinCode)) return;
#if UNITY_WEBGL && !UNITY_EDITOR
        Debug.Log("[LobbyUI] Calling CopyToClipboard (WebGL)");
        CopyToClipboard(_joinCode);
#else
        GUIUtility.systemCopyBuffer = _joinCode;
#endif
        StartCoroutine(CopyFeedback());
    }

    private IEnumerator CopyFeedback()
    {
        var label = copyCodeButton?.GetComponentInChildren<TextMeshProUGUI>();
        if (label == null) yield break;
        string original = label.text;
        label.text = "¡Copiado!";
        yield return new WaitForSeconds(1.5f);
        label.text = original;
    }

    public void ShowMenuPanel()   => ShowPanel(menuPanel);

    // Called by GameManager.MatchStartedClientRpc (fires exactly once per match/restart).
    public void RecordMatchStarted(bool isSolo)
    {
        _lastMatchWasSolo = isSolo;
        MatchStats.RecordMatchStarted(isSolo);
    }

    public void ShowHistoryPanel()
    {
        ShowPanel(historyPanel);
        if (historyStatsText != null)
        {
            historyStatsText.text =
                $"MODO SOLO\nJugadas: {MatchStats.OfflinePlayed}    Ganadas: {MatchStats.OfflineWon}\n\n" +
                $"MODO ONLINE\nJugadas: {MatchStats.OnlinePlayed}    Ganadas: {MatchStats.OnlineWon}";
        }
    }

    public void ShowCreatePanel()
    {
        ShowPanel(createPanel);
        UpdateMaxPlayersHighlight(); // reflect the default (2) the first time the panel opens
    }

    // Called by the name panel's "Confirmar" button — only shown once, when
    // PlayerPrefs has no saved name yet.
    public void OnConfirmNameButton()
    {
        string name = nameInput != null ? nameInput.text.Trim() : string.Empty;
        if (string.IsNullOrWhiteSpace(name))
        {
            ShowError("Ingresa un nombre.");
            return;
        }
        // Must match the clamp in ActionPlayerManager (FixedString32Bytes only holds
        // ~28 UTF-8 bytes) so the saved name and the one actually shown in-game match.
        if (name.Length > 16) name = name.Substring(0, 16);
        PlayerPrefs.SetString(PlayerNameKey, name);
        PlayerPrefs.Save();
        ShowPanel(menuPanel);
    }

    public void SelectMaxPlayers(int count)
    {
        selectedMaxPlayers = count;
        Debug.Log($"[LobbyUI] Selected max players: {count}");
        UpdateMaxPlayersHighlight();
    }

    // Colors of the 2/3/4-player buttons — default matches the neutral button fill set by
    // SalpiconThemeSetup, Selected is the theme yellow so the current pick reads clearly at
    // any scale (an Outline effect was tried first but was too subtle to notice).
    private static readonly Color32 MaxPlayersDefaultColor  = SalpiconTheme.White;
    private static readonly Color32 MaxPlayersSelectedColor = SalpiconTheme.Yellow;

    // Highlights the currently-selected player-count button — buttons are ordered 2/3/4
    // players, matching maxPlayerButtons[0..2].
    private void UpdateMaxPlayersHighlight()
    {
        if (maxPlayerButtons == null) return;
        for (int i = 0; i < maxPlayerButtons.Length; i++)
        {
            int count = i + 2;
            var image = maxPlayerButtons[i] != null ? maxPlayerButtons[i].GetComponent<Image>() : null;
            if (image != null) image.color = count == selectedMaxPlayers ? MaxPlayersSelectedColor : MaxPlayersDefaultColor;
        }
    }

    public async void OnCreateRoomButton()
    {
        Debug.Log($"[LobbyUI] OnCreateRoomButton selectedMaxPlayers={selectedMaxPlayers}");
        string original = BeginLoading(createRoomButton, "Conectando...");
        try
        {
            await SessionNetworkManager.Instance.CreateRoomAsync(selectedMaxPlayers);
        }
        catch (Exception e)
        {
            // SessionNetworkManager already catches and reports its own failures via
            // OnError — reaching here means something unexpected slipped through.
            Debug.LogError($"[LobbyUI] OnCreateRoomButton: {e}");
            ShowError("No se pudo crear la sala. Probá de nuevo.");
        }
        finally
        {
            EndLoading(createRoomButton, original);
        }
    }

    public async void OnPlaySoloButton()
    {
        Debug.Log("[LobbyUI] OnPlaySoloButton");
        string original = BeginLoading(playSoloButton, "Conectando...");

        // Unlike CreateRoomAsync/JoinRoomAsync, CreateSoloRoomAsync loads the Arena scene
        // immediately (there's no one else to wait for) — without switching off MenuPanel
        // here first, it stays on screen, on top of the 3D Arena, for the whole scene-load
        // + 3s pre-round countdown, until GameManager's StartGameClientRpc hides it. Same
        // waitPanel the multiplayer flow already shows during that same window.
        ShowPanel(waitPanel);
        if (waitStatusText != null) waitStatusText.text = "Cargando partida...";
        if (joinCodeDisplay != null) joinCodeDisplay.text = string.Empty; // no code to show in solo mode
        if (copyCodeButton != null) copyCodeButton.gameObject.SetActive(false);

        try
        {
            await SessionNetworkManager.Instance.CreateSoloRoomAsync();
        }
        catch (Exception e)
        {
            Debug.LogError($"[LobbyUI] OnPlaySoloButton: {e}");
            ShowError("No se pudo iniciar el modo solo. Probá de nuevo.");
        }
        finally
        {
            EndLoading(playSoloButton, original);
            // CreateSoloRoomAsync reports failures via OnError and returns without a
            // running host — without this, the player was stuck on "Cargando partida...".
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening) ShowPanel(menuPanel, keepError: true);
        }
    }

    public async void OnJoinRoomButton()
    {
        string code = joinCodeInput != null ? joinCodeInput.text.Trim() : string.Empty;
        Debug.Log($"[LobbyUI] OnJoinRoomButton code='{code}'");

        if (string.IsNullOrWhiteSpace(code))
        {
            ShowError("Ingresa un código de sala.");
            return;
        }
        string original = BeginLoading(joinRoomButton, "Conectando...");
        try
        {
            await SessionNetworkManager.Instance.JoinRoomAsync(code);
        }
        catch (Exception e)
        {
            Debug.LogError($"[LobbyUI] OnJoinRoomButton: {e}");
            ShowError("Sala no encontrada o llena. Revisá el código.");
        }
        finally
        {
            EndLoading(joinRoomButton, original);
        }
    }

    // Disables the button (doubles as a double-click guard) and swaps its label to a
    // loading message — CreateRoomAsync/JoinRoomAsync take a few seconds (UGS auth +
    // Relay allocation) with no other visual feedback otherwise. Returns the label's
    // original text so EndLoading can put it back.
    private static string BeginLoading(Button button, string loadingText)
    {
        if (button == null) return null;
        button.interactable = false;
        var label = button.GetComponentInChildren<TextMeshProUGUI>();
        if (label == null) return null;
        string original = label.text;
        label.text = loadingText;
        return original;
    }

    private static void EndLoading(Button button, string originalText)
    {
        if (button == null) return;
        button.interactable = true;
        if (originalText == null) return;
        var label = button.GetComponentInChildren<TextMeshProUGUI>();
        if (label != null) label.text = originalText;
    }

    // ─── Called by LobbyNetwork.PushCountClientRpc (and OnPlayerCountChanged fallback) ──

    public void UpdateWaitingRoom(int current, int max)
    {
        Debug.Log($"[LobbyUI] UpdateWaitingRoom {current}/{max} — waitStatusText={waitStatusText != null}");
        if (waitStatusText != null)
            waitStatusText.text = $"Jugadores: {current}/{max}";
    }

    // ─── Called by GameManager via ClientRpc after scene loads ───────────────

    public void ShowGamePanel()
    {
        menuPanel.SetActive(false);
        createPanel.SetActive(false);
        waitPanel.SetActive(false);
        winPanel.SetActive(false);
        namePanel.SetActive(false);
        if (historyPanel != null) historyPanel.SetActive(false);

        // Arena's own Canvas (color buttons + timer) starts disabled — see
        // TintedShowdownSetup.EnsureCanvasInScene — so it doesn't sit visible (and
        // clickable) behind these lobby panels during the scene-load + pre-round
        // countdown. This is the moment the round actually begins, so it comes back now.
        // FindObjectsInactive.Include since it's inactive right up until this call.
        UnityEngine.Object.FindFirstObjectByType<ColorButtonProxy>(FindObjectsInactive.Include)?.gameObject.SetActive(true);
    }

    // message comes fully formatted from GameManager (e.g. "¡Ana y Luis ganaron!") —
    // NGO RPCs can't serialize string[], so the pluralization happens server-side.
    public void ShowWinners(string message)
    {
        winPanel.SetActive(true);
        winnerText.text = message;

        // Who won is read off the synced scores (more robust than parsing our own name
        // out of the formatted message); the message only tells if there IS a winner.
        // GameManager's winner messages are "¡X ganó!" / "¡X y Y ganaron!"; the only other
        // one ("Los demás jugadores se desconectaron.") has no winner. Keep in sync.
        bool hasWinner = message.StartsWith("¡");
        ActionPlayerManager top = hasWinner ? FindTopScorer() : null;
        // Compared against the top score, not ">= 10": the RPC can arrive a tick before
        // the winning score's NetworkVariable update, which made wins go unrecorded.
        bool localWon = hasWinner && localPlayer != null && top != null
                        && localPlayer.score.Value >= top.score.Value;
        if (localWon)
            MatchStats.RecordWin(_lastMatchWasSolo);

        Color32? winnerColor = top != null ? BodyColorOf(top) : null;
        string title = localWon ? "¡Ganaste!" : hasWinner ? "¡Casi!" : "Fin de la partida";
        if (winScreenFx != null) winScreenFx.Present(title, winnerColor);

        // Only counts toward the ad cap — the ad itself waits for OnBackToMenu (session
        // closed). Showing it here would pause Unity and drop the Relay connection.
        AdFrequencyPolicy.RecordMatchFinished();

        // Only the host can restart — same connected roster, no reconnection needed
        bool isHost = NetworkManager.Singleton != null && NetworkManager.Singleton.IsHost;
        if (playAgainButton != null) playAgainButton.gameObject.SetActive(isHost);
        if (waitHostText != null) waitHostText.SetActive(!isHost);
    }

    // Called by the "Jugar de nuevo" button — host only (button is hidden for guests)
    public void OnPlayAgainButton()
    {
        UnityEngine.Object.FindFirstObjectByType<GameManager>()?.RestartGame();
    }

    // ─── Internal helpers ─────────────────────────────────────────────────────

    // Highest score among spawned players (ties: first found — the splat needs one color).
    private static ActionPlayerManager FindTopScorer()
    {
        ActionPlayerManager best = null;
        foreach (var player in FindObjectsByType<ActionPlayerManager>(FindObjectsSortMode.None))
            if (best == null || player.score.Value > best.score.Value) best = player;
        return best;
    }

    private static Color32? BodyColorOf(ActionPlayerManager player)
    {
        int index = player.bodyColor.Value;
        return index >= 0 && index < SalpiconTheme.GameColors.Length ? SalpiconTheme.GameColors[index] : null;
    }

    private void OnHostLeft()
    {
        winnerText.text = "El host se desconectó.";
        winPanel.SetActive(true);
        if (winScreenFx != null) winScreenFx.Present("Fin de la partida", null);
    }

    public void OnBackToMenuPublic() => OnBackToMenu();

    private void OnBackToMenu()
    {
        SessionNetworkManager.Instance.Disconnect();
        localPlayer = null;
        ShowPanel(menuPanel);
        SceneManager.LoadScene("GameMenu");

        // Safe point for an interstitial: Disconnect() above already closed the session.
        // AdsService applies the frequency cap and is a no-op off Android.
        AdsService.Instance?.TryShowInterstitial();
    }

    // keepError: for switching panels right after a failure was reported, so the toast
    // explaining it isn't wiped in the same frame.
    private void ShowPanel(GameObject target, bool keepError = false)
    {
        menuPanel.SetActive(target == menuPanel);
        createPanel.SetActive(target == createPanel);
        waitPanel.SetActive(target == waitPanel);
        winPanel.SetActive(target == winPanel);
        namePanel.SetActive(target == namePanel);
        if (historyPanel != null) historyPanel.SetActive(target == historyPanel);
        if (!keepError) HideError();
    }

    // Toast lives outside any panel (see TintedShowdownSetup.EnsureErrorToast) so it's
    // visible regardless of which panel is active, and disappears on its own instead of
    // sitting there looking like a leftover console.log.
    private void ShowError(string msg)
    {
        if (errorText == null || errorToastRoot == null) return;
        errorText.text = msg;
        errorToastRoot.SetActive(true);

        if (_errorHideCoroutine != null) StopCoroutine(_errorHideCoroutine);
        _errorHideCoroutine = StartCoroutine(HideErrorAfterDelay());
    }

    private void HideError()
    {
        if (_errorHideCoroutine != null) StopCoroutine(_errorHideCoroutine);
        _errorHideCoroutine = null;
        if (errorToastRoot != null) errorToastRoot.SetActive(false);
    }

    private IEnumerator HideErrorAfterDelay()
    {
        yield return new WaitForSeconds(ErrorToastSeconds);
        errorToastRoot.SetActive(false);
        _errorHideCoroutine = null;
    }
}
