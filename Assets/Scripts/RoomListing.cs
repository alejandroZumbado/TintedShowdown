using System;
using System.Threading.Tasks;
using Unity.Services.Lobbies;
using UnityEngine;

/// <summary>
/// Keeps ONE hosted room posted in <see cref="RoomDirectory"/> until <see cref="Close"/>.
/// A single loop owns every create/update/heartbeat call, so player joins, cancellations and
/// network hiccups can't overlap and leave a ghost room behind. If the host crashes, the
/// heartbeat stops and Unity hides the room by itself after ~30 s.
/// </summary>
public sealed class RoomListing
{
    private const float HeartbeatSeconds = 15f; // Unity hides a lobby after 30 s without one
    private const float RetrySeconds = 4f;
    private const float MinSecondsBetweenCalls = 1.1f; // Lobby rate limits are about 1 call/s

    private readonly string _hostName;
    private readonly string _joinCode;
    private readonly int _maxPlayers;
    private readonly Action _onFirstFailure;

    private string _lobbyId;
    private int _players;
    private int _publishedPlayers;
    private float _nextHeartbeat;
    private bool _failureReported;
    private bool _closed;

    /// <param name="onFirstFailure">Called at most once, if the room couldn't be posted; it keeps retrying.</param>
    public RoomListing(string hostName, string joinCode, int players, int maxPlayers, Action onFirstFailure)
    {
        _hostName = hostName;
        _joinCode = joinCode;
        _players = players;
        _maxPlayers = maxPlayers;
        _onFirstFailure = onFirstFailure;
        _ = RunAsync();
    }

    public void SetPlayers(int players) => _players = players;

    /// <summary>Takes the room off the list right away (match started, host left, app quitting).</summary>
    public void Close()
    {
        if (_closed) return;
        _closed = true;
        // Null while the create call is still in flight: PostAsync deletes it when it returns.
        if (_lobbyId != null) _ = DeleteAsync(_lobbyId);
        _lobbyId = null;
    }

    private async Task RunAsync()
    {
        try
        {
            while (!_closed)
            {
                float wait = MinSecondsBetweenCalls;
                try
                {
                    await SyncOnceAsync();
                }
                catch (LobbyServiceException e)
                {
                    if (_closed) return; // expected: the room was deleted while a call was in flight
                    HandleFailure(e);
                    wait = RetrySeconds;
                }
                await WaitWhileOpenAsync(wait);
            }
        }
        catch (OperationCanceledException) { } // app closing / leaving Play Mode
        catch (Exception e)
        {
            Debug.LogError($"[Rooms] Listing loop stopped: {e}");
            ReportFailureOnce();
        }
    }

    // At most one service call per pass: post the room, or update its seats, or keep it alive.
    private async Task SyncOnceAsync()
    {
        if (_lobbyId == null)
        {
            await PostAsync();
        }
        else if (_players != _publishedPlayers)
        {
            int players = _players;
            await RoomDirectory.UpdatePlayersAsync(_lobbyId, players, _maxPlayers);
            _publishedPlayers = players;
        }
        else if (Time.realtimeSinceStartup >= _nextHeartbeat)
        {
            _nextHeartbeat = Time.realtimeSinceStartup + HeartbeatSeconds;
            await LobbyService.Instance.SendHeartbeatPingAsync(_lobbyId);
        }
    }

    private async Task PostAsync()
    {
        int players = _players;
        string id = await RoomDirectory.CreateAsync(_hostName, _joinCode, players, _maxPlayers);
        if (_closed) // the host left while this was in flight
        {
            await DeleteAsync(id);
            return;
        }
        _lobbyId = id;
        _publishedPlayers = players;
        _nextHeartbeat = Time.realtimeSinceStartup + HeartbeatSeconds;
        Debug.Log($"[Rooms] Room posted ({players}/{_maxPlayers})");
    }

    private void HandleFailure(LobbyServiceException e)
    {
        Debug.LogWarning($"[Rooms] Listing call failed ({e.Reason}): {e.Message}");
        // Expired while the phone was asleep: the next pass posts it again from scratch.
        if (e.Reason == LobbyExceptionReason.LobbyNotFound || e.Reason == LobbyExceptionReason.EntityNotFound)
            _lobbyId = null;
        else if (_lobbyId == null)
            ReportFailureOnce();
    }

    private void ReportFailureOnce()
    {
        if (_failureReported) return;
        _failureReported = true;
        _onFirstFailure?.Invoke();
    }

    // Frame loop instead of Task.Delay: WebGL has no threads, so Task.Delay never finishes there.
    private async Task WaitWhileOpenAsync(float seconds)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (!_closed && Time.realtimeSinceStartup < until)
            await Awaitable.NextFrameAsync(Application.exitCancellationToken);
    }

    private static async Task DeleteAsync(string lobbyId)
    {
        try
        {
            await LobbyService.Instance.DeleteLobbyAsync(lobbyId);
            Debug.Log("[Rooms] Room removed from the list");
        }
        catch (Exception e)
        {
            // Not shown to the player: without heartbeats it disappears by itself in ~30 s.
            Debug.LogWarning($"[Rooms] Could not delete the room, it will expire: {e.Message}");
        }
    }
}
