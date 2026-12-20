using System;
using System.Text;
using UnityEngine;

/// <summary>A guest in the waiting room, as the host sees it.</summary>
public readonly struct RoomGuest
{
    public readonly ulong ClientId;
    public readonly string Name;
    /// <summary>Recognizes the same player if they come back to this room. See <see cref="JoinRequest"/>.</summary>
    public readonly string RoomKey;

    public RoomGuest(ulong clientId, string name, string roomKey)
    {
        ClientId = clientId;
        Name = name;
        RoomKey = roomKey;
    }
}

/// <summary>
/// What a guest sends when asking to enter a room (NGO ConnectionData): version, room key and
/// name, one per line. The version goes first and alone so any future format can still be told
/// apart. Changing the format needs a new <see cref="RoomDirectory.NetVersion"/>.
/// </summary>
public readonly struct JoinRequest
{
    public readonly string Version;
    public readonly string RoomKey;
    public readonly string PlayerName;

    private JoinRequest(string version, string roomKey, string playerName)
    {
        Version = version;
        RoomKey = roomKey;
        PlayerName = playerName;
    }

    /// <param name="playerId">UGS player id. Only a hash mixed with the room code leaves the device,
    /// so hosts can't follow a player from room to room.</param>
    public static byte[] Encode(string playerId, string joinCode, string playerName)
        => Encoding.UTF8.GetBytes($"{RoomDirectory.NetVersion}\n{Hash128.Compute(playerId + joinCode)}\n{playerName}");

    /// <summary>Never throws: missing parts come back empty. The name is already cleaned.</summary>
    public static JoinRequest Decode(byte[] payload)
    {
        string[] parts = Encoding.UTF8.GetString(payload ?? Array.Empty<byte>()).Split('\n');
        return new JoinRequest(parts[0],
                               parts.Length > 1 ? parts[1] : string.Empty,
                               PlayerNameRules.CleanOrFallback(parts.Length > 2 ? parts[2] : null));
    }
}
