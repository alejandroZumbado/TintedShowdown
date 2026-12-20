using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Open-room list on RoomsPanel: refreshes by itself while visible, and on demand. Only shows
/// rooms and reports which one was picked; joining is LobbyUIManager's job.
/// </summary>
public class RoomBrowserUI : MonoBehaviour
{
    [SerializeField] private RectTransform cardContainer;
    [SerializeField] private RoomCard cardTemplate; // inactive child of cardContainer
    [SerializeField] private TMP_Text stateText;    // loading / empty / error, shown when there are no cards
    [SerializeField] private Button refreshButton;

    /// <summary>The player tapped a room card.</summary>
    public event Action<RoomInfo> OnRoomPicked;

    private const float AutoRefreshSeconds = 5f;
    private const float MinSecondsBetweenQueries = 1.2f; // Lobby allows 1 query per second

    private readonly List<RoomCard> _cards = new List<RoomCard>();
    private float _nextRefresh;
    private float _lastQuery = float.NegativeInfinity;
    private bool _querying;

    /// <summary>Stops auto-refresh while a join/create is running, so cards don't move under it.</summary>
    public bool Paused { get; set; }

    private void Awake()
    {
        cardTemplate.gameObject.SetActive(false);
        if (refreshButton != null) refreshButton.onClick.AddListener(RequestRefresh);
    }

    private void OnEnable()
    {
        // Rooms from a previous visit are probably gone: start clean instead of offering them.
        ShowRooms(new List<RoomInfo>());
        ShowState("Buscando salas...");
        RequestRefresh();
    }

    /// <summary>Refreshes as soon as the service's rate limit allows it.</summary>
    public void RequestRefresh() => _nextRefresh = 0f;

    private void Update()
    {
        float now = Time.realtimeSinceStartup;
        if (Paused || _querying || now < _nextRefresh || now < _lastQuery + MinSecondsBetweenQueries) return;
        _ = RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        _querying = true;
        _lastQuery = Time.realtimeSinceStartup;
        if (refreshButton != null) refreshButton.interactable = false;
        try
        {
            List<RoomInfo> rooms = await SessionNetworkManager.Instance.FetchRoomsAsync();
            if (this == null) return; // app closing while the query was in flight
            if (Paused) return; // a join started meanwhile: leave the list as the player saw it
            ShowRooms(rooms);
            if (rooms.Count == 0) ShowState("No hay salas abiertas.\n¡Creá la primera!");
        }
        catch (Exception e)
        {
            if (this == null) return;
            Debug.LogWarning($"[RoomBrowser] Refresh failed: {e.Message}");
            // Not keeping the old cards: offering rooms we can't confirm only leads to failed joins.
            ShowRooms(new List<RoomInfo>());
            bool offline = Application.internetReachability == NetworkReachability.NotReachable;
            ShowState(offline ? "Sin conexión a internet.\nRevisá tu Wi-Fi o tus datos."
                              : "No se pudo cargar la lista.\nProbamos de nuevo en unos segundos.");
        }
        finally
        {
            _querying = false;
            _nextRefresh = Time.realtimeSinceStartup + AutoRefreshSeconds;
            if (this != null && refreshButton != null) refreshButton.interactable = true;
        }
    }

    private void ShowState(string message)
    {
        stateText.text = message;
        stateText.gameObject.SetActive(true);
    }

    // Reuses cards instead of recreating them: this runs every few seconds.
    private void ShowRooms(List<RoomInfo> rooms)
    {
        while (_cards.Count < rooms.Count) _cards.Add(Instantiate(cardTemplate, cardContainer));
        for (int i = 0; i < _cards.Count; i++)
        {
            bool used = i < rooms.Count;
            _cards[i].gameObject.SetActive(used);
            if (used) _cards[i].Bind(rooms[i], room => OnRoomPicked?.Invoke(room));
        }
        if (rooms.Count > 0) stateText.gameObject.SetActive(false);
    }
}
