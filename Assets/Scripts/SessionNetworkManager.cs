using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport.Relay;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models; // Allocation, JoinAllocation, RelayServerEndpoint, AllocationUtils.ToRelayServerData
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>How an attempt to enter a room ended.</summary>
public enum JoinOutcome { Joined, Full, AlreadyStarted, VersionMismatch, Kicked, NotFound, ConnectionFailed, Offline }

// Handles UGS login, Relay room creation/joining, and scene transition to game.
// Public rooms are additionally posted in RoomDirectory; the connection itself is always Relay.
// Persists across scenes (DontDestroyOnLoad).
public class SessionNetworkManager : MonoBehaviour
{
    public static SessionNetworkManager Instance { get; private set; }

    /// <summary>Relay join code of the room this player is in (host or guest), or null.
    /// Reported to the CrazyGames portal so friends can join (CrazyPortal.RoomOpened).</summary>
    public string CurrentRoomCode { get; private set; }

    /// <summary>(join code, is public)</summary>
    public event Action<string, bool> OnRoomCreated;
    public event Action OnJoinedRoom;
    /// <summary>The session ended without the local player asking for it; carries the text to show.</summary>
    public event Action<string> OnSessionLost;
    public event Action<string> OnError;
    public event Action<int, int> OnPlayerCountChanged;
    /// <summary>Host only: who is in the waiting room, in order of arrival (the host not included).</summary>
    public event Action<IReadOnlyList<RoomGuest>> OnGuestsChanged;

    private const int QuickPlayRoomSize = 2; // room "jugar ya" creates when none is open: 2 starts the soonest
    private const int QuickPlayMaxAttempts = 3;
    private const float JoinTimeoutSeconds = 12f;
    private const float ShutdownTimeoutSeconds = 3f;

    // Sent by the host as NGO disconnect reasons. Protocol, not UI text: don't translate.
    private const string ReasonFull = "ROOM_FULL";
    private const string ReasonStarted = "ROOM_STARTED";
    private const string ReasonVersion = "ROOM_VERSION";
    private const string ReasonKicked = "ROOM_KICKED";

    private int _maxPlayers;
    private bool _matchStarted;
    private bool _joining; // a failed join is reported by its JoinOutcome, not by OnSessionLost
    private Task _initTask;
    private RoomListing _listing; // null unless hosting a public room that is still open

    // Frame in which each guest was approved. NGO adds approved guests a bit later, so two
    // requests arriving together would otherwise both see the last seat as free.
    private readonly Dictionary<ulong, int> _recentApprovals = new Dictionary<ulong, int>();
    private const int ApprovalGraceFrames = 10;

    // Host side, for the current room only. _approvedGuests can briefly hold someone who was
    // let in but is still connecting; ConnectedGuests filters those out.
    private readonly List<RoomGuest> _approvedGuests = new List<RoomGuest>();
    private readonly HashSet<string> _kickedKeys = new HashSet<string>();

    private void Awake()
    {
        if (Instance != null) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        Debug.Log("[SNM] Awake");
    }

    // Without this, having no connection surfaced as the generic per-action message
    // (e.g. "Sala no encontrada o llena" on join), sending players to check the wrong thing.
    // Gotcha: internetReachability only says a network interface is up, not that the
    // internet actually works — a real outage still falls through to those catch blocks.
    private bool EnsureOnline()
    {
        if (Application.internetReachability != NetworkReachability.NotReachable) return true;
        OnError?.Invoke("Sin conexión a internet. Revisá tu Wi-Fi o datos.");
        return false;
    }

    private void OnApplicationQuit() => CloseListing(); // best effort; otherwise the room expires in ~30 s

    // Shared task: the room list refresh and a button press can ask for sign-in at the same
    // time, and UGS throws if a second sign-in starts while the first is running.
    private async Task InitServicesAsync()
    {
        if (_initTask == null || _initTask.IsFaulted || _initTask.IsCanceled) _initTask = SignInAsync();
        await _initTask;
    }

    private static async Task SignInAsync()
    {
        if (UnityServices.State != ServicesInitializationState.Initialized)
            await UnityServices.InitializeAsync();

        if (!AuthenticationService.Instance.IsSignedIn)
            await AuthenticationService.Instance.SignInAnonymouslyAsync();

        Debug.Log($"[SNM] UGS ready. PlayerId={AuthenticationService.Instance.PlayerId}");
    }

    // Vs 3 bots, no other real players needed — reuses the exact same Relay/host path as
    // a normal room so it keeps working on every platform (WebGL included, since the
    // host never has to listen on a local socket — Relay is the actual listener). Skips
    // the wait-room entirely: the only real client (the host itself) is already
    // connected, so there's nothing to wait for.
    private const int SoloBotCount = 3;

    public async Task CreateSoloRoomAsync()
    {
        if (!EnsureOnline()) return;
        try
        {
            await InitServicesAsync();

            // 1 extra connection slot even though nobody else will ever join — mirrors
            // the working CreateRoomAsync(2) path instead of trying an untested 0.
            Allocation allocation = await RelayService.Instance.CreateAllocationAsync(1);
            Debug.Log("[SNM] Solo relay allocation created.");
            LogEndpoints(allocation.ServerEndpoints);

            await WaitForShutdownAsync();
            var transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
            if (transport == null) { OnError?.Invoke("UnityTransport no encontrado."); return; }

            transport.UseWebSockets = Application.platform == RuntimePlatform.WebGLPlayer;
            transport.SetRelayServerData(BuildHostRelayData(allocation));

            // Nobody can join a solo match (its join code is never requested): no approval needed.
            NetworkManager.Singleton.NetworkConfig.ConnectionApproval = false;
            NetworkManager.Singleton.ConnectionApprovalCallback = null;
            _maxPlayers = 1;

            GameManager.BotCountToSpawn = SoloBotCount;
            GameManager.MaxPlayersTarget = 1 + SoloBotCount;

            // Same disconnect handling as a real room — if Relay drops the host's own
            // connection mid-game, OnSessionLost still surfaces it
            // instead of leaving the player stuck with no feedback.
            SubscribeNetworkEvents();

            bool started = NetworkManager.Singleton.StartHost();
            Debug.Log($"[SNM] StartHost (solo) returned: {started}");
            if (!started) { OnError?.Invoke("No se pudo iniciar el host."); return; }

            LoadGameScene(); // no other real player to wait for
        }
        catch (Exception e)
        {
            Debug.LogError($"[SNM] CreateSoloRoomAsync: {e}");
            OnError?.Invoke("No se pudo iniciar el modo solo. Probá de nuevo.");
        }
    }

    /// <summary>Creates a room and waits in it. Public rooms also show up in the room list.</summary>
    public async Task CreateRoomAsync(int maxPlayers, bool isPublic)
    {
        if (!EnsureOnline()) return;
        try
        {
            await InitServicesAsync();

            // Defensive: clears any bot-mode flag left set by a prior solo session in
            // this same app run, so a real room never spawns leftover bots.
            GameManager.BotCountToSpawn = 0;

            // One connection more than the guests that fit (maxPlayers - 1): whoever loses the
            // race for the last seat still reaches the host and gets a clear "room full"
            // answer from ApproveConnection, instead of a silent Relay timeout.
            Allocation allocation = await RelayService.Instance.CreateAllocationAsync(maxPlayers);
            string joinCode = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);
            Debug.Log("[SNM] Relay allocation created.");
            LogEndpoints(allocation.ServerEndpoints);

            await WaitForShutdownAsync();
            var transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
            if (transport == null) { OnError?.Invoke("UnityTransport no encontrado."); return; }

            // Must match PreferredConnectionType() below — UTP logs an error and silently
            // forces WebSocket mode anyway if this flag disagrees with the relay data, but
            // leaving it out of sync is undefined behavior we shouldn't rely on.
            transport.UseWebSockets = Application.platform == RuntimePlatform.WebGLPlayer;
            transport.SetRelayServerData(BuildHostRelayData(allocation));

            _maxPlayers = maxPlayers;
            _matchStarted = false;
            _recentApprovals.Clear();
            _approvedGuests.Clear();
            _kickedKeys.Clear();
            GameManager.MaxPlayersTarget = maxPlayers;

            NetworkManager.Singleton.NetworkConfig.ConnectionApproval = true;
            NetworkManager.Singleton.ConnectionApprovalCallback = ApproveConnection;
            SubscribeNetworkEvents();

            bool started = NetworkManager.Singleton.StartHost();
            Debug.Log($"[SNM] StartHost returned: {started}");
            if (!started) { Disconnect(); OnError?.Invoke("No se pudo iniciar el host."); return; }

            FindLobbyNetwork()?.Initialize(1, maxPlayers);
            if (isPublic)
                _listing = new RoomListing(LocalPlayerName(), joinCode, 1, maxPlayers, OnListingFailed);
            CurrentRoomCode = joinCode;
            OnRoomCreated?.Invoke(joinCode, isPublic);
        }
        catch (Exception e)
        {
            // Full exception goes to the console for debugging — the player only needs
            // a short, friendly message, not a wall of stack-trace-looking text.
            Debug.LogError($"[SNM] CreateRoomAsync: {e}");
            Disconnect(); // never leave a half-created host running behind the menu
            OnError?.Invoke("No se pudo crear la sala. Probá de nuevo.");
        }
    }

    private void OnListingFailed()
        => OnError?.Invoke("Tu sala todavía no aparece en la lista. Podés compartir el código.");

    /// <summary>Open public rooms. Throws when offline or when the service fails.</summary>
    public async Task<List<RoomInfo>> FetchRoomsAsync()
    {
        if (Application.internetReachability == NetworkReachability.NotReachable)
            throw new InvalidOperationException("No network");
        await InitServicesAsync();
        return await RoomDirectory.FetchOpenRoomsAsync();
    }

    /// <summary>"Jugar ya": enters the open room closest to starting, or creates a public one.</summary>
    public async Task QuickPlayAsync()
    {
        if (!EnsureOnline()) return;

        List<RoomInfo> rooms;
        try
        {
            rooms = await FetchRoomsAsync();
        }
        catch (Exception e)
        {
            Debug.LogError($"[SNM] QuickPlayAsync: {e}");
            OnError?.Invoke("No se pudo buscar salas. Probá de nuevo.");
            return;
        }

        // Rooms can fill up or close between the query and the join: just try the next one.
        for (int i = 0; i < rooms.Count && i < QuickPlayMaxAttempts; i++)
        {
            JoinOutcome outcome = await TryJoinAsync(rooms[i].JoinCode);
            if (outcome == JoinOutcome.Joined)
            {
                OnJoinedRoom?.Invoke();
                return;
            }
            Debug.Log($"[SNM] Quick play: room {i + 1} failed with {outcome}");
        }
        await CreateRoomAsync(QuickPlayRoomSize, isPublic: true);
    }

    /// <summary>
    /// Joins a room by its Relay code (typed by the player or taken from the room list).
    /// Returns once really connected; failures are also reported through OnError.
    /// </summary>
    public async Task<JoinOutcome> JoinRoomAsync(string joinCode)
    {
        JoinOutcome outcome = await TryJoinAsync(joinCode);
        if (outcome == JoinOutcome.Joined) OnJoinedRoom?.Invoke();
        else OnError?.Invoke(MessageFor(outcome));
        return outcome;
    }

    private static string MessageFor(JoinOutcome outcome) => outcome switch
    {
        JoinOutcome.Full            => "La sala se llenó justo antes. Probá con otra.",
        JoinOutcome.AlreadyStarted  => "Esa partida ya empezó. Probá con otra.",
        JoinOutcome.VersionMismatch => "Esa sala usa otra versión del juego. Actualizá la app.",
        JoinOutcome.Kicked          => "El anfitrión te sacó de esa sala. Probá con otra.",
        JoinOutcome.NotFound        => "Esa sala ya no existe. Revisá el código.",
        JoinOutcome.Offline         => "Sin conexión a internet. Revisá tu Wi-Fi o datos.",
        _                           => "No se pudo entrar a la sala. Probá de nuevo.",
    };

    private async Task<JoinOutcome> TryJoinAsync(string joinCode)
    {
        if (Application.internetReachability == NetworkReachability.NotReachable) return JoinOutcome.Offline;
        try
        {
            await InitServicesAsync();

            joinCode = joinCode.Trim().ToUpperInvariant();
            JoinAllocation allocation = await RelayService.Instance.JoinAllocationAsync(joinCode);
            Debug.Log("[SNM] Relay join succeeded");
            LogEndpoints(allocation.ServerEndpoints);

            await WaitForShutdownAsync(); // a previous failed attempt may still be closing
            var transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
            if (transport == null)
            {
                Debug.LogError("[SNM] UnityTransport missing");
                return JoinOutcome.ConnectionFailed;
            }

            transport.UseWebSockets = Application.platform == RuntimePlatform.WebGLPlayer;
            transport.SetRelayServerData(BuildClientRelayData(allocation));

            // ConnectionApproval is part of NGO's config check: must equal the host's value.
            NetworkManager.Singleton.NetworkConfig.ConnectionApproval = true;
            NetworkManager.Singleton.ConnectionApprovalCallback = null;
            NetworkManager.Singleton.NetworkConfig.ConnectionData =
                JoinRequest.Encode(AuthenticationService.Instance.PlayerId, joinCode, LocalPlayerName());

            _joining = true;
            SubscribeNetworkEvents();
            bool started = NetworkManager.Singleton.StartClient();
            Debug.Log($"[SNM] StartClient returned: {started}");

            JoinOutcome outcome = started ? await WaitForConnectionAsync() : JoinOutcome.ConnectionFailed;
            if (outcome != JoinOutcome.Joined) Disconnect();
            else CurrentRoomCode = joinCode;
            return outcome;
        }
        catch (RelayServiceException e)
        {
            Debug.LogWarning($"[SNM] TryJoinAsync relay error ({e.Reason}): {e.Message}");
            return IsUnknownCode(e.Reason) ? JoinOutcome.NotFound : JoinOutcome.ConnectionFailed;
        }
        catch (Exception e)
        {
            Debug.LogError($"[SNM] TryJoinAsync: {e}");
            Disconnect();
            return JoinOutcome.ConnectionFailed;
        }
        finally
        {
            _joining = false;
        }
    }

    private static bool IsUnknownCode(RelayExceptionReason reason)
        => reason == RelayExceptionReason.JoinCodeNotFound
           || reason == RelayExceptionReason.AllocationNotFound
           || reason == RelayExceptionReason.EntityNotFound
           || reason == RelayExceptionReason.InvalidRequest // badly typed code
           || reason == RelayExceptionReason.InvalidArgument;

    // Polled per frame instead of completed from the NGO callbacks, so nothing here runs
    // (and possibly shuts the network down) in the middle of NGO's own event handling.
    private async Task<JoinOutcome> WaitForConnectionAsync()
    {
        NetworkManager network = NetworkManager.Singleton;
        float deadline = Time.realtimeSinceStartup + JoinTimeoutSeconds;
        while (Time.realtimeSinceStartup < deadline)
        {
            if (network.IsConnectedClient) return JoinOutcome.Joined;
            if (!network.IsListening || network.ShutdownInProgress)
            {
                Debug.LogWarning($"[SNM] Join rejected: {network.DisconnectReason}");
                return OutcomeFromReason(network.DisconnectReason);
            }
            await Awaitable.NextFrameAsync(Application.exitCancellationToken);
        }
        Debug.LogWarning("[SNM] Join timed out");
        return JoinOutcome.ConnectionFailed;
    }

    private static JoinOutcome OutcomeFromReason(string reason) => reason switch
    {
        ReasonFull    => JoinOutcome.Full,
        ReasonStarted => JoinOutcome.AlreadyStarted,
        ReasonVersion => JoinOutcome.VersionMismatch,
        ReasonKicked  => JoinOutcome.Kicked,
        _             => JoinOutcome.ConnectionFailed,
    };

    // NGO finishes shutting down on a later frame; starting again before that fails.
    private static async Task WaitForShutdownAsync()
    {
        float deadline = Time.realtimeSinceStartup + ShutdownTimeoutSeconds;
        while (NetworkManager.Singleton.ShutdownInProgress && Time.realtimeSinceStartup < deadline)
            await Awaitable.NextFrameAsync(Application.exitCancellationToken);
    }

    // Host side: the only gate into a room, whether the guest used the list or the code.
    private void ApproveConnection(NetworkManager.ConnectionApprovalRequest request,
                                   NetworkManager.ConnectionApprovalResponse response)
    {
        bool isHost = request.ClientNetworkId == NetworkManager.ServerClientId;
        JoinRequest guest = JoinRequest.Decode(request.Payload);
        string rejection = isHost ? null : RejectionFor(guest);
        response.CreatePlayerObject = false; // GameManager spawns every player itself
        response.Approved = rejection == null;
        response.Reason = rejection;

        if (rejection != null) Debug.Log($"[SNM] Guest rejected: {rejection}");
        else if (!isHost)
        {
            _recentApprovals[request.ClientNetworkId] = Time.frameCount;
            _approvedGuests.Add(new RoomGuest(request.ClientNetworkId, guest.PlayerName, guest.RoomKey));
        }
    }

    private string RejectionFor(JoinRequest guest)
    {
        if (guest.Version != RoomDirectory.NetVersion) return ReasonVersion;
        if (_kickedKeys.Contains(guest.RoomKey)) return ReasonKicked;
        if (_matchStarted) return ReasonStarted;

        var connected = NetworkManager.Singleton.ConnectedClients;
        int taken = connected.Count;
        foreach (var approval in _recentApprovals)
            if (Time.frameCount - approval.Value <= ApprovalGraceFrames && !connected.ContainsKey(approval.Key))
                taken++;
        return taken >= _maxPlayers ? ReasonFull : null;
    }

    /// <summary>
    /// Host only: takes a guest out of the waiting room and keeps them out of this room.
    /// Does nothing once the match started. Only rooms for 3 or 4 ever get to use it: a room
    /// for 2 starts the moment its only guest arrives.
    /// </summary>
    public void KickGuest(ulong clientId)
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer || _matchStarted) return;
        int index = _approvedGuests.FindIndex(guest => guest.ClientId == clientId);
        if (index < 0) return; // already left

        // An empty key would lock out everyone who sends none, so it only kicks.
        string key = _approvedGuests[index].RoomKey;
        if (key.Length > 0) _kickedKeys.Add(key);
        Debug.Log($"[SNM] Kicking guest {clientId}");
        NetworkManager.Singleton.DisconnectClient(clientId, ReasonKicked); // HandleDisconnect updates the rest
    }

    private void NotifyGuestsChanged()
    {
        var connected = NetworkManager.Singleton.ConnectedClients;
        OnGuestsChanged?.Invoke(_approvedGuests.FindAll(guest => connected.ContainsKey(guest.ClientId)));
    }

    private static string LocalPlayerName()
        => PlayerNameRules.CleanOrFallback(PlayerPrefs.GetString("PlayerName", ""));

    private void OnClientConnected(ulong clientId)
    {
        Debug.Log($"[SNM] OnClientConnected clientId={clientId} IsServer={NetworkManager.Singleton.IsServer} count={NetworkManager.Singleton.ConnectedClients.Count}");

        if (!NetworkManager.Singleton.IsServer) return;
        if (_maxPlayers <= 1) return; // solo: CreateSoloRoomAsync loads the Arena itself

        int current = NetworkManager.Singleton.ConnectedClients.Count;
        FindLobbyNetwork()?.SetPlayerCount(current);
        OnPlayerCountChanged?.Invoke(current, _maxPlayers);
        _listing?.SetPlayers(current);
        NotifyGuestsChanged();

        if (current >= _maxPlayers)
        {
            _matchStarted = true; // from here on ApproveConnection turns everyone away
            CloseListing();
            NetworkManager.Singleton.OnClientConnectedCallback -= OnClientConnected;
            LoadGameScene();
        }
    }

    public void LoadGameScene()
    {
        if (!NetworkManager.Singleton.IsServer) return;
        Debug.Log("[SNM] Loading 1v1...");
        NetworkManager.Singleton.SceneManager.LoadScene("Arena", LoadSceneMode.Single);
    }

    private void HandleDisconnect(ulong clientId)
    {
        Debug.Log($"[SNM] HandleDisconnect clientId={clientId}");

        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
        {
            int current = NetworkManager.Singleton.ConnectedClients.Count;
            FindLobbyNetwork()?.SetPlayerCount(current);
            OnPlayerCountChanged?.Invoke(current, _maxPlayers);
            _listing?.SetPlayers(current);
            _approvedGuests.RemoveAll(guest => guest.ClientId == clientId);
            NotifyGuestsChanged();
        }
        else if (!_joining)
        {
            // On a guest this callback only ever means "I lost the host" (or was kicked). Don't compare
            // clientId with ServerClientId: NGO passes the guest's OWN id here, so that
            // check never matched and guests got stuck when the host left.
            bool kicked = NetworkManager.Singleton != null && NetworkManager.Singleton.DisconnectReason == ReasonKicked;
            EndLostSession(kicked ? MessageFor(JoinOutcome.Kicked) : "El anfitrión se fue o se cortó la conexión.");
        }
    }

    // Relay dropped us (e.g. the phone slept in the waiting room). NGO shuts itself down
    // right after this; without it a host stayed in a dead room that was still listed.
    private void HandleTransportFailure()
    {
        Debug.LogWarning("[SNM] Transport failure");
        if (!_joining) EndLostSession("Se perdió la conexión.");
    }

    private void EndLostSession(string message)
    {
        Disconnect();
        OnSessionLost?.Invoke(message);
    }

    public void Disconnect()
    {
        CurrentRoomCode = null;
        CloseListing();
        if (NetworkManager.Singleton == null) return;
        UnsubscribeNetworkEvents();
        if (NetworkManager.Singleton.IsListening)
            NetworkManager.Singleton.Shutdown();
        Debug.Log("[SNM] Disconnected");
    }

    private void CloseListing()
    {
        _listing?.Close();
        _listing = null;
    }

    // Unsubscribes first so a session that ended abruptly can't leave duplicate handlers.
    private void SubscribeNetworkEvents()
    {
        UnsubscribeNetworkEvents();
        NetworkManager.Singleton.OnClientDisconnectCallback += HandleDisconnect;
        NetworkManager.Singleton.OnClientConnectedCallback  += OnClientConnected;
        NetworkManager.Singleton.OnTransportFailure         += HandleTransportFailure;
    }

    private void UnsubscribeNetworkEvents()
    {
        NetworkManager.Singleton.OnClientDisconnectCallback -= HandleDisconnect;
        NetworkManager.Singleton.OnClientConnectedCallback  -= OnClientConnected;
        NetworkManager.Singleton.OnTransportFailure         -= HandleTransportFailure;
    }

    // ─── Relay protocol selection ─────────────────────────────────────────────

    // Picks the connectionType string ("udp"/"dtls"/"wss") — the ONLY stable way to select
    // a Relay endpoint. Two things that look tempting instead both broke in production:
    //   - ep.Network (RelayServerEndpoint.NetworkOptions = Udp/Tcp) is the IP transport
    //     layer, not the secure/WebSocket distinction — a "Tcp" entry can BE the wss
    //     endpoint, so you can't tell wss from plain tcp by comparing this enum.
    //   - ep.Port used to reliably be 7777 (udp) / 443 (wss/dtls) — real allocations now
    //     hand out dynamic ports per endpoint, so matching by port silently falls through
    //     to "first available" (which picked a raw UDP endpoint on WebGL — browsers can't
    //     open a socket to that at all, only WebSocket — see [[tech_webgl_github_pages]]).
    private static string PreferredConnectionType()
    {
        if (Application.platform == RuntimePlatform.WebGLPlayer)
            return RelayServerEndpoint.ConnectionTypeWss; // browsers can only open WebSocket connections
        if (Application.isEditor)
            return RelayServerEndpoint.ConnectionTypeUdp; // DTLS handshake is unreliable in the Editor — see [[tech_relay_endpoint]]
        return RelayServerEndpoint.ConnectionTypeDtls;    // standalone builds: encrypted UDP
    }

    // ─── Relay data builders ──────────────────────────────────────────────────

    // AllocationUtils.ToRelayServerData (official Unity Services helper) builds the
    // RelayServerData directly from the connectionType string, including setting the
    // IsWebSocket flag — the manual NetworkEndpoint.Parse(host, port) approach used before
    // silently failed for wss endpoints anyway, since Parse expects a raw IP, not the
    // hostname (e.g. "...relay.uf.unity3d.com") wss endpoints are actually served from.
    private static RelayServerData BuildHostRelayData(Allocation a)
    {
        string connType = PreferredConnectionType();
        Debug.Log($"[SNM] Using connectionType={connType}");
        return a.ToRelayServerData(connType);
    }

    private static RelayServerData BuildClientRelayData(JoinAllocation a)
    {
        string connType = PreferredConnectionType();
        Debug.Log($"[SNM] Using connectionType={connType}");
        return a.ToRelayServerData(connType);
    }

    // ─── Internal helpers ─────────────────────────────────────────────────────

    // Finds LobbyNetwork via SpawnManager — scoped to THIS NetworkManager in MPPM
    private LobbyNetwork FindLobbyNetwork()
    {
        if (NetworkManager.Singleton?.SpawnManager == null)
        {
            Debug.LogWarning("[SNM] SpawnManager is null");
            return null;
        }
        foreach (var kvp in NetworkManager.Singleton.SpawnManager.SpawnedObjects)
        {
            if (kvp.Value.TryGetComponent<LobbyNetwork>(out var ln)) return ln;
        }
        Debug.LogWarning("[SNM] LobbyNetwork not found in SpawnedObjects");
        return null;
    }

    private static void LogEndpoints(IReadOnlyList<RelayServerEndpoint> endpoints)
    {
        foreach (var ep in endpoints)
            Debug.Log($"[SNM]   endpoint: connectionType={ep.ConnectionType} secure={ep.Secure} {ep.Host}:{ep.Port}");
    }
}
