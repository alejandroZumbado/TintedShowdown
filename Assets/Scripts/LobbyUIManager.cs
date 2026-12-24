using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Controls all UI panels: main menu, room list, create room, waiting room, game, and win screen.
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
    [SerializeField] private GameObject roomsPanel;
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
    [SerializeField] private TextMeshProUGUI waitHintText;
    [SerializeField] private PaintSeats waitSeats;
    // Host only, one per guest. 2 are enough: in the biggest room (4) the third guest starts the match.
    [SerializeField] private Button[] kickButtons;

    [Header("Room list")]
    [SerializeField] private RoomBrowserUI roomBrowser;
    [SerializeField] private Button quickPlayButton;

    [Header("Create Room — player count selector (index 0→2 players, 1→3, 2→4)")]
    [SerializeField] private Button[] maxPlayerButtons;
    [SerializeField] private Button createRoomButton;
    [SerializeField] private Button publicRoomButton;
    [SerializeField] private Button privateRoomButton;
    [SerializeField] private TextMeshProUGUI roomVisibilityHint;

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

    private IReadOnlyList<RoomGuest> _guests = Array.Empty<RoomGuest>();
    private ActionPlayerManager localPlayer;
    private int selectedMaxPlayers = 2;
    private bool _createPublic = true;
    private bool _busy; // an online request is running: ignore other buttons and "back"
    private string _joinCode = string.Empty;
    private Coroutine _errorHideCoroutine;
    private bool _lastMatchWasSolo;
    private const float ErrorToastSeconds = 3f;
    private Button _noAdsButton; // menu corner, built by code (CreateNoAdsButton)
    private Button _inviteButton; // host only, next to "Copiar"; built by code (CreateInviteButtons)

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
        if (AdsService.AdsApply && AdsTestMode.On) // ad test APK only, never in Play builds
            PrivacyConsentDialog.AddCornerButton(menuPanel.transform, "Test anuncios", rightCorner: false,
                () => AdsService.Instance?.LaunchTestSuite());
        CreateNoAdsButton();
        CreateInviteButtons();

        if (SessionNetworkManager.Instance == null)
        {
            Debug.LogError("[LobbyUI] SessionNetworkManager.Instance is null in Start!");
            return;
        }

        SessionNetworkManager.Instance.OnRoomCreated += (code, isPublic) =>
        {
            ShowPanel(waitPanel);
            ShowRoomCode(code);
            ShowGuests(Array.Empty<RoomGuest>());
            SetWaitHint(isPublic ? "Tu sala ya está abierta para todos" : "Sala privada: pasales el código a tus amigos");
            CrazyPortal.RoomOpened(code);
            Debug.Log($"[LobbyUI] Room created, public={isPublic}");
        };

        SessionNetworkManager.Instance.OnJoinedRoom += () =>
        {
            ShowPanel(waitPanel);
            ShowRoomCode(null); // only the host shares the code
            ShowGuests(Array.Empty<RoomGuest>()); // ...and takes people out
            SetWaitHint("La partida empieza cuando se llene la sala");
            CrazyPortal.RoomOpened(SessionNetworkManager.Instance.CurrentRoomCode);
            Debug.Log("[LobbyUI] Joined room, showing waitPanel");
        };

        if (roomBrowser != null) roomBrowser.OnRoomPicked += OnRoomPicked;

        // Backup: host also receives player count via this event when OnClientConnected fires
        SessionNetworkManager.Instance.OnPlayerCountChanged += (cur, max) =>
        {
            Debug.Log($"[LobbyUI] OnPlayerCountChanged {cur}/{max}");
            UpdateWaitingRoom(cur, max);
        };

        SessionNetworkManager.Instance.OnGuestsChanged += ShowGuests;
        SessionNetworkManager.Instance.OnSessionLost += OnSessionLost;
        SessionNetworkManager.Instance.OnError       += msg =>
        {
            Debug.LogError($"[LobbyUI] Error: {msg}");
            ShowError(msg);
        };

        Debug.Log("[LobbyUI] Start: events subscribed");

        CrazyPortal.Init(OnPortalReady); // no-op outside CrazyGames

        // Opened from an invite link (Android App Link / ?sala= on web). CrazyGames has its
        // own invites (StartPortalEntry): ours would send players off the portal.
        if (!CrazyPortal.IsPortal)
        {
            InviteLink.OnCodeReceived += JoinFromInvite;
            string inviteCode = InviteLink.TakePendingCode();
            if (inviteCode != null) JoinFromInvite(inviteCode);
        }
    }

    private void OnDestroy()
    {
        InviteLink.OnCodeReceived -= JoinFromInvite;
        if (PurchaseService.Instance != null) PurchaseService.Instance.OnStateChanged -= RefreshNoAdsButton;
    }

    // ─── Quitar anuncios (IAP) ─────────────────────────────────────────────────

    /// <summary>
    /// "Quitar anuncios" corner button above "Privacidad" (Android builds with ads only).
    /// Hidden once bought, also when a reinstall re-grants it from the store at launch.
    /// </summary>
    private void CreateNoAdsButton()
    {
        if (!PurchaseService.PurchasesApply || !AdsService.AdsApply || menuPanel == null) return;
        _noAdsButton = PrivacyConsentDialog.AddCornerButton(menuPanel.transform, "Quitar anuncios",
                                                            rightCorner: true, NoAdsPanel.Show, row: 1);
        if (PurchaseService.Instance != null) PurchaseService.Instance.OnStateChanged += RefreshNoAdsButton;
    }

    private void RefreshNoAdsButton()
    {
        if (_noAdsButton != null) _noAdsButton.gameObject.SetActive(!NoAdsEntitlement.IsOwned);
    }

    // ─── Invite (link + QR + share) ────────────────────────────────────────────

    // "Invitar" in the waiting room (shown by ShowRoomCode, host only) and "Compartir" next to
    // "Historial" in the menu. By code so no scene/Setup All change is needed.
    private void CreateInviteButtons()
    {
        if (waitPanel != null)
        {
            // Right of "Copiar" (RoomsScreenSetup.LayoutWait puts it at (300,-110), 300x124).
            _inviteButton = RuntimeUi.MakeButton(waitPanel.transform, "Invitar", new Vector2(640, -110),
                                                 new Vector2(300, 124), 42, SalpiconTheme.Yellow, OnInviteButton);
            _inviteButton.gameObject.SetActive(false);
        }

        // The portal forbids links that lead players away from CrazyGames.
        Transform rowJoin = menuPanel != null ? menuPanel.transform.Find("MenuContent/RowJoin") : null;
        if (rowJoin != null && !CrazyPortal.IsPortal)
            RuntimeUi.MakeButton(rowJoin, "Compartir", Vector2.zero, new Vector2(360, 110), 40,
                                 SalpiconTheme.White, InvitePanel.ShowForGame);
    }

    private void OnInviteButton()
    {
        if (string.IsNullOrEmpty(_joinCode)) return;
        InvitePanel.ShowForRoom(_joinCode);
    }

    // ─── CrazyGames portal (web) ───────────────────────────────────────────────

    // Runs once, only inside CrazyGames, after its SDK started.
    private void OnPortalReady()
    {
        CrazyPortal.ListenForJoinRequests(JoinFromInvite);
        CrazyPortal.GetUsername(username =>
        {
            // CrazyGames requires showing its username: it replaces the typed name (cleaned
            // with the same rules as any name, so a bad one can't slip in through here).
            string name = PlayerNameRules.Clean(username ?? string.Empty);
            if (name.Length > 0)
            {
                PlayerPrefs.SetString(PlayerNameKey, name);
                PlayerPrefs.Save();
                if (namePanel.activeSelf) ShowPanel(menuPanel);
            }
            StartPortalEntry();
        });
    }

    // Invite link → that room; "instant multiplayer" → new private room with defaults.
    // Both skip the name panel when the player has none yet: friends must be joinable
    // right after launch (CrazyGames rule), the name can be set later from the menu.
    private async void StartPortalEntry()
    {
        string inviteCode = CrazyPortal.InviteRoomCode;
        if (inviteCode != null)
        {
            Debug.Log("[LobbyUI] Opened from a CrazyGames invite");
            await RunOnlineAsync(joinRoomButton, "Entrando...", () => SessionNetworkManager.Instance.JoinRoomAsync(inviteCode));
        }
        else if (CrazyPortal.IsInstantMultiplayer)
        {
            Debug.Log("[LobbyUI] CrazyGames instant multiplayer: private room");
            _createPublic = false;
            await RunOnlineAsync(createRoomButton, "Creando...",
                                 () => SessionNetworkManager.Instance.CreateRoomAsync(selectedMaxPlayers, false));
        }
    }

    // Friend's room from an invite (portal or link) while the game runs. Only from the lobby
    // menus: leaving a waiting room or a running match on our own would surprise the player.
    private async void JoinFromInvite(string roomCode)
    {
        bool inRoom = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        if (inRoom || _busy)
        {
            ShowError("Salí de la sala para unirte a tu amigo.");
            return;
        }
        Debug.Log($"[LobbyUI] Joining from invite {roomCode}");
        if (namePanel.activeSelf) ShowPanel(menuPanel); // friend first, the name can be set later
        await RunOnlineAsync(joinRoomButton, "Entrando...", () => SessionNetworkManager.Instance.JoinRoomAsync(roomCode));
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
        if (InvitePanel.HandleBack()) return;          // same
        if (NoAdsPanel.HandleBack()) return;           // same

        if (_busy) return; // leaving mid-request would drop the player into a room from another screen

        if (createPanel.activeSelf)
            ShowRoomsPanel();
        else if (IsOpen(roomsPanel) || IsOpen(historyPanel))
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

    private static bool IsOpen(GameObject panel) => panel != null && panel.activeSelf;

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

    /// <summary>Main online screen: open rooms, "jugar ya", create, and join by code.</summary>
    public void ShowRoomsPanel()
    {
        if (_busy) return;
        ShowPanel(roomsPanel);
    }

    public void ShowCreatePanel()
    {
        if (_busy) return;
        ShowPanel(createPanel);
        UpdateMaxPlayersHighlight(); // reflect the default (2) the first time the panel opens
        UpdateVisibilityHighlight();
    }

    // Called by the name panel's "Confirmar" button — only shown once, when
    // PlayerPrefs has no saved name yet.
    public void OnConfirmNameButton()
    {
        // Cleaned here so the saved name is exactly the one other players will see.
        string name = PlayerNameRules.Clean(nameInput != null ? nameInput.text : string.Empty);
        if (name.Length == 0)
        {
            ShowError("Ingresa un nombre con letras o números.");
            return;
        }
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

    // Colors of the option buttons (2/3/4 players, public/private) — default matches the neutral button fill set by
    // SalpiconThemeSetup, Selected is the theme yellow so the current pick reads clearly at
    // any scale (an Outline effect was tried first but was too subtle to notice).
    private static readonly Color32 OptionDefaultColor  = SalpiconTheme.White;
    private static readonly Color32 OptionSelectedColor = SalpiconTheme.Yellow;

    // Highlights the currently-selected player-count button — buttons are ordered 2/3/4
    // players, matching maxPlayerButtons[0..2].
    private void UpdateMaxPlayersHighlight()
    {
        if (maxPlayerButtons == null) return;
        for (int i = 0; i < maxPlayerButtons.Length; i++)
        {
            int count = i + 2;
            SetSelected(maxPlayerButtons[i], count == selectedMaxPlayers);
        }
    }

    private static void SetSelected(Button button, bool selected)
    {
        var image = button != null ? button.GetComponent<Image>() : null;
        if (image != null) image.color = selected ? OptionSelectedColor : OptionDefaultColor;
    }

    // Called by the "Pública" (1) / "Privada" (0) buttons. int because UnityEvents wired
    // from the editor setup only support a single int argument.
    public void SelectRoomVisibility(int isPublic)
    {
        _createPublic = isPublic != 0;
        UpdateVisibilityHighlight();
    }

    private void UpdateVisibilityHighlight()
    {
        SetSelected(publicRoomButton, _createPublic);
        SetSelected(privateRoomButton, !_createPublic);
        if (roomVisibilityHint != null)
            roomVisibilityHint.text = _createPublic ? "Aparece en la lista y entra cualquiera"
                                                    : "No aparece en la lista: se entra con código";
    }

    public async void OnCreateRoomButton()
        => await RunOnlineAsync(createRoomButton, "Creando...",
                                () => SessionNetworkManager.Instance.CreateRoomAsync(selectedMaxPlayers, _createPublic));

    /// <summary>"¡Jugar ya!": joins any open room, or opens a public one if there is none.</summary>
    public async void OnQuickPlayButton()
        => await RunOnlineAsync(quickPlayButton, "Buscando...", () => SessionNetworkManager.Instance.QuickPlayAsync());

    private async void OnRoomPicked(RoomInfo room)
        => await RunOnlineAsync(quickPlayButton, "Entrando...", () => SessionNetworkManager.Instance.JoinRoomAsync(room.JoinCode));

    // Shared wrapper for every online request: one at a time, with a loading label on
    // `button` and the room list frozen meanwhile. SessionNetworkManager reports its own
    // failures through OnError; the catch only covers what slips through.
    private async Task RunOnlineAsync(Button button, string loadingText, Func<Task> request)
    {
        if (_busy) return;
        _busy = true;
        if (roomBrowser != null) roomBrowser.Paused = true;
        string original = BeginLoading(button, loadingText);
        try
        {
            await request();
        }
        catch (Exception e)
        {
            Debug.LogError($"[LobbyUI] Online request failed: {e}");
            ShowError("No se pudo conectar. Probá de nuevo.");
        }
        finally
        {
            _busy = false;
            EndLoading(button, original);
            if (roomBrowser != null)
            {
                roomBrowser.Paused = false;
                roomBrowser.RequestRefresh(); // after a failed join the list is outdated
            }
        }
    }

    public async void OnPlaySoloButton()
    {
        if (_busy) return;
        _busy = true;
        Debug.Log("[LobbyUI] OnPlaySoloButton");
        string original = BeginLoading(playSoloButton, "Conectando...");

        // Unlike CreateRoomAsync/JoinRoomAsync, CreateSoloRoomAsync loads the Arena scene
        // immediately (there's no one else to wait for) — without switching off MenuPanel
        // here first, it stays on screen, on top of the 3D Arena, for the whole scene-load
        // + 3s pre-round countdown, until GameManager's StartGameClientRpc hides it. Same
        // waitPanel the multiplayer flow already shows during that same window.
        ShowPanel(waitPanel);
        if (waitStatusText != null) waitStatusText.text = "Cargando partida...";
        ShowRoomCode(null); // no code, seats, guests or "waiting" hint in solo mode
        ShowGuests(Array.Empty<RoomGuest>());
        SetWaitHint(string.Empty);
        if (waitSeats != null) waitSeats.Show(0, 0);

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
            _busy = false;
            EndLoading(playSoloButton, original);
            // CreateSoloRoomAsync reports failures via OnError and returns without a
            // running host — without this, the player was stuck on "Cargando partida...".
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening) ShowPanel(menuPanel, keepError: true);
        }
    }

    public async void OnJoinRoomButton()
    {
        string code = joinCodeInput != null ? joinCodeInput.text.Trim() : string.Empty;
        code = InviteLink.TryParse(code) ?? code; // a pasted invite link works like its code
        Debug.Log($"[LobbyUI] OnJoinRoomButton code='{code}'");

        if (string.IsNullOrWhiteSpace(code))
        {
            ShowError("Ingresa un código de sala.");
            return;
        }
        await RunOnlineAsync(joinRoomButton, "Entrando...", () => SessionNetworkManager.Instance.JoinRoomAsync(code));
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
        bool full = current >= max;
        if (waitStatusText != null)
            waitStatusText.text = full ? "¡Sala llena! Empezando..." : $"Jugadores: {current}/{max}";
        if (waitSeats != null) waitSeats.Show(current, max);
    }

    // Null/empty hides the code row (guests and solo mode).
    private void ShowRoomCode(string code)
    {
        _joinCode = code ?? string.Empty;
        bool hasCode = _joinCode.Length > 0;
        if (joinCodeDisplay != null) joinCodeDisplay.text = hasCode ? $"Código: {_joinCode}" : string.Empty;
        if (copyCodeButton != null) copyCodeButton.gameObject.SetActive(hasCode);
        if (_inviteButton != null) _inviteButton.gameObject.SetActive(hasCode);
        if (!hasCode) InvitePanel.Close();
    }

    private void ShowGuests(IReadOnlyList<RoomGuest> guests)
    {
        _guests = guests;
        if (kickButtons == null) return;
        for (int i = 0; i < kickButtons.Length; i++)
        {
            bool used = i < guests.Count;
            kickButtons[i].gameObject.SetActive(used);
            if (used) kickButtons[i].GetComponentInChildren<TMP_Text>(true).text = $"Sacar a {guests[i].Name}";
        }
    }

    // Called by the "Sacar a ..." buttons of the waiting room with their position.
    public void OnKickGuestButton(int index)
    {
        if (index < _guests.Count) SessionNetworkManager.Instance.KickGuest(_guests[index].ClientId);
    }

    private void SetWaitHint(string hint)
    {
        if (waitHintText != null) waitHintText.text = hint;
    }

    // ─── Called by GameManager via ClientRpc after scene loads ───────────────

    public void ShowGamePanel()
    {
        InvitePanel.Close(); // match started: nobody else can join
        menuPanel.SetActive(false);
        if (roomsPanel != null) roomsPanel.SetActive(false);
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
        CrazyPortal.MatchStarted();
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
        CrazyPortal.MatchEnded(localWon);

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

    // SessionNetworkManager already closed the connection when this arrives.
    private void OnSessionLost(string message)
    {
        CrazyPortal.LeftRoom();
        // Still waiting for the match: back to the room list to pick another one.
        if (waitPanel.activeSelf)
        {
            ReturnToLobby(roomsPanel != null ? roomsPanel : menuPanel);
            ShowError(message);
            return;
        }
        winnerText.text = message;
        ShowPanel(winPanel);
        if (playAgainButton != null) playAgainButton.gameObject.SetActive(false); // there is no host to restart
        if (waitHostText != null) waitHostText.SetActive(false);
        if (winScreenFx != null) winScreenFx.Present("Fin de la partida", null);
    }

    public void OnBackToMenuPublic() => OnBackToMenu();

    private void OnBackToMenu()
    {
        ReturnToLobby(menuPanel);

        // Safe point for an interstitial: the session was just closed.
        // AdsService applies the frequency cap (Android: LevelPlay; web: CrazyGames midgame).
        AdsService.Instance?.TryShowInterstitial();
    }

    // Reloading GameMenu is needed even if we never left it: it brings back a fresh
    // scene-placed LobbyNetwork, which NGO can't reuse after a session ends.
    private void ReturnToLobby(GameObject panel)
    {
        SessionNetworkManager.Instance.Disconnect();
        CrazyPortal.LeftRoom();
        localPlayer = null;
        ShowPanel(panel);
        SceneManager.LoadScene("GameMenu");
    }

    // keepError: for switching panels right after a failure was reported, so the toast
    // explaining it isn't wiped in the same frame.
    private void ShowPanel(GameObject target, bool keepError = false)
    {
        menuPanel.SetActive(target == menuPanel);
        if (roomsPanel != null) roomsPanel.SetActive(target == roomsPanel);
        createPanel.SetActive(target == createPanel);
        waitPanel.SetActive(target == waitPanel);
        winPanel.SetActive(target == winPanel);
        namePanel.SetActive(target == namePanel);
        if (historyPanel != null) historyPanel.SetActive(target == historyPanel);
        if (target != waitPanel) InvitePanel.Close(); // left the room
        if (target != menuPanel) NoAdsPanel.Close();  // opened from the menu only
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
