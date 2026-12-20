using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Unity.Services.Lobbies;
using Unity.Services.Lobbies.Models;
using UnityEngine;

/// <summary>An open public room as shown in the room list.</summary>
public readonly struct RoomInfo
{
    public readonly string HostName;
    public readonly string JoinCode;
    public readonly int Players;
    public readonly int MaxPlayers;

    public RoomInfo(string hostName, string joinCode, int players, int maxPlayers)
    {
        HostName = hostName;
        JoinCode = joinCode;
        Players = players;
        MaxPlayers = maxPlayers;
    }
}

/// <summary>
/// Public room list, built on Unity Lobby used only as a notice board: the host posts
/// "name + Relay code + free seats" and nobody else joins the lobby object. The actual
/// connection is still the plain Relay code path in SessionNetworkManager, so the endpoint
/// selection that WebGL depends on stays untouched.
///
/// Private and solo rooms are never posted, so they can't leak into the list.
/// </summary>
public static class RoomDirectory
{
    // Bump whenever a change makes old and new builds unable to play together (RPCs,
    // NetworkVariables, scenes, rules). Rooms of other versions are filtered out of the
    // list, and the host rejects them on join by code too.
    public const string NetVersion = "2";

    private const string VersionKey = "v";
    private const string FreeSeatsKey = "free";
    private const string JoinCodeKey = "code";
    private const int MaxRoomsListed = 20;

    /// <summary>
    /// Open rooms of this version, the ones closest to starting first. Throws
    /// LobbyServiceException on network/service failure. Requires UGS sign-in.
    /// </summary>
    public static async Task<List<RoomInfo>> FetchOpenRoomsAsync()
    {
        QueryResponse response = await LobbyService.Instance.QueryLobbiesAsync(new QueryLobbiesOptions
        {
            Count = MaxRoomsListed,
            Filters = new List<QueryFilter>
            {
                new QueryFilter(QueryFilter.FieldOptions.S1, NetVersion, QueryFilter.OpOptions.EQ),
                new QueryFilter(QueryFilter.FieldOptions.N1, "0", QueryFilter.OpOptions.GT),
            },
            Order = new List<QueryOrder>
            {
                new QueryOrder(true, QueryOrder.FieldOptions.N1),
                new QueryOrder(true, QueryOrder.FieldOptions.Created),
            },
        });

        var rooms = new List<RoomInfo>();
        foreach (Lobby lobby in response.Results)
            if (TryParse(lobby, out RoomInfo room)) rooms.Add(room);
        return rooms;
    }

    /// <summary>Posts a room and returns its lobby id. Only RoomListing should call this.</summary>
    internal static async Task<string> CreateAsync(string hostName, string joinCode, int players, int maxPlayers)
    {
        Lobby lobby = await LobbyService.Instance.CreateLobbyAsync(hostName, maxPlayers, new CreateLobbyOptions
        {
            IsPrivate = false,
            Data = new Dictionary<string, DataObject>
            {
                { VersionKey,   new DataObject(DataObject.VisibilityOptions.Public, NetVersion, DataObject.IndexOptions.S1) },
                { FreeSeatsKey, FreeSeatsData(players, maxPlayers) },
                { JoinCodeKey,  new DataObject(DataObject.VisibilityOptions.Public, joinCode) },
            },
        });
        return lobby.Id;
    }

    internal static Task UpdatePlayersAsync(string lobbyId, int players, int maxPlayers)
        => LobbyService.Instance.UpdateLobbyAsync(lobbyId, new UpdateLobbyOptions
        {
            Data = new Dictionary<string, DataObject> { { FreeSeatsKey, FreeSeatsData(players, maxPlayers) } },
        });

    // The lobby's own AvailableSlots is useless here: only the host is ever a member.
    private static DataObject FreeSeatsData(int players, int maxPlayers)
        => new DataObject(DataObject.VisibilityOptions.Public,
                          (maxPlayers - players).ToString(CultureInfo.InvariantCulture), DataObject.IndexOptions.N1);

    private static bool TryParse(Lobby lobby, out RoomInfo room)
    {
        room = default;
        if (lobby.Data == null
            || !lobby.Data.TryGetValue(JoinCodeKey, out DataObject code) || string.IsNullOrEmpty(code.Value)
            || !lobby.Data.TryGetValue(FreeSeatsKey, out DataObject freeData)
            || !int.TryParse(freeData.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int free))
        {
            Debug.LogWarning($"[Rooms] Skipping malformed room {lobby.Id}");
            return false;
        }
        int players = Mathf.Clamp(lobby.MaxPlayers - free, 1, lobby.MaxPlayers);
        room = new RoomInfo(PlayerNameRules.CleanOrFallback(lobby.Name), code.Value, players, lobby.MaxPlayers);
        return true;
    }
}
