using System;
using System.Collections.Generic;
using UnityEngine;
#if CRAZYGAMES_SDK && (UNITY_WEBGL || UNITY_EDITOR)
using CrazyGames;
#endif

/// <summary>
/// Bridge to the CrazyGames web portal (2026-12-22, same approach as Cannons' PortalSdk).
///
/// One WebGL build serves GitHub Pages AND CrazyGames: the SDK only compiles for WebGL
/// (define CRAZYGAMES_SDK, WebGL only — its Init throws elsewhere) and is detected at
/// runtime. Our github.io domain is whitelisted in CrazyGamesSettings, so there
/// <c>CrazySDK.IsAvailable</c> is false and every call here is a no-op. PC/Android: no-op.
///
/// What CrazyGames requires from a multiplayer game (docs.crazygames.com/requirements/multiplayer):
///   - report the room (UpdateRoom: id, joinable, invite params) so friends can Join/Invite;
///   - open from an invite straight into that room; "instant multiplayer" straight into a
///     new private room; join requests while already in-game via the join-room listener;
///   - show CrazyGames usernames; GameplayStart/Stop around real play.
/// Invite param key is "roomCode" = our Relay join code (the room id players already type).
/// </summary>
public static class CrazyPortal
{
    private const string RoomCodeParam = "roomCode";

    // Room reported to the portal, or null. Solo mode never opens one (nothing to join).
    private static string _openRoom;
    private static bool _initStarted;
    private static bool _adRunning;

    /// <summary>True only inside CrazyGames (also localhost/Editor, where the SDK simulates it).</summary>
    public static bool IsPortal
    {
        get
        {
#if CRAZYGAMES_SDK && (UNITY_WEBGL || UNITY_EDITOR)
            return CrazySDK.IsAvailable;
#else
            return false;
#endif
        }
    }

    private static bool Ready
    {
        get
        {
#if CRAZYGAMES_SDK && (UNITY_WEBGL || UNITY_EDITOR)
            return CrazySDK.IsAvailable && CrazySDK.IsInitialized;
#else
            return false;
#endif
        }
    }

    /// <summary>
    /// Starts the SDK once. <paramref name="onReady"/> runs only on the portal, after init
    /// (outside it there is nothing to do, so it is never called).
    /// </summary>
    public static void Init(Action onReady)
    {
#if CRAZYGAMES_SDK && (UNITY_WEBGL || UNITY_EDITOR)
        if (!CrazySDK.IsAvailable || _initStarted) return;
        _initStarted = true;
        CrazySDK.Init(() =>
        {
            Debug.Log("[CrazyPortal] SDK ready");
            onReady?.Invoke();
        });
#endif
    }

    /// <summary>Room code from the invite link the game was opened with, or null.</summary>
    public static string InviteRoomCode
    {
        get
        {
#if CRAZYGAMES_SDK && (UNITY_WEBGL || UNITY_EDITOR)
            if (!Ready) return null;
            var invite = CrazySDK.Game.InviteParams;
            if (invite != null && invite.TryGetValue(RoomCodeParam, out string code) && !string.IsNullOrWhiteSpace(code))
                return code;
            // Fallback: the param straight from the page URL (?roomCode=...). InviteParams can be
            // empty (seen in the SDK's localhost mode, 2026-12-23) while the link still carries it.
            string fromUrl = CrazySDK.Game.GetInviteLinkParameter(RoomCodeParam);
            if (!string.IsNullOrWhiteSpace(fromUrl)) return fromUrl;
#endif
            return null;
        }
    }

    /// <summary>Opened from the portal's "play with friends" button: go straight into a new private room.</summary>
    public static bool IsInstantMultiplayer
    {
        get
        {
#if CRAZYGAMES_SDK && (UNITY_WEBGL || UNITY_EDITOR)
            return Ready && CrazySDK.Game.IsInstantMultiplayer;
#else
            return false;
#endif
        }
    }

    /// <summary>
    /// CrazyGames invite link to <paramref name="roomCode"/>'s room, or null outside the portal.
    /// On the portal our own link must not be shown (it would take players off CrazyGames).
    /// </summary>
    public static string InviteLink(string roomCode)
    {
#if CRAZYGAMES_SDK && (UNITY_WEBGL || UNITY_EDITOR)
        if (!Ready || string.IsNullOrEmpty(roomCode)) return null;
        return CrazySDK.Game.InviteLink(new Dictionary<string, string> { { RoomCodeParam, roomCode } });
#else
        return null;
#endif
    }

    /// <summary>A friend's room was picked in the portal while the game is already running.</summary>
    public static void ListenForJoinRequests(Action<string> onRoomCode)
    {
#if CRAZYGAMES_SDK && (UNITY_WEBGL || UNITY_EDITOR)
        if (!Ready) return;
        CrazySDK.Game.AddJoinRoomListener(invite =>
        {
            if (invite != null && invite.TryGetValue(RoomCodeParam, out string code) && !string.IsNullOrWhiteSpace(code))
                onRoomCode?.Invoke(code);
            else
                Debug.LogWarning("[CrazyPortal] Join request without a room code — ignored");
        });
#endif
    }

    /// <summary>
    /// Logged-in CrazyGames username, or null (guest / not on portal). CrazyGames requires
    /// showing it so friends recognize each other.
    /// </summary>
    public static void GetUsername(Action<string> onResult)
    {
#if CRAZYGAMES_SDK && (UNITY_WEBGL || UNITY_EDITOR)
        if (Ready && CrazySDK.User.IsUserAccountAvailable)
        {
            CrazySDK.User.GetUser(user => onResult?.Invoke(user?.username));
            return;
        }
#endif
        onResult?.Invoke(null);
    }

    /// <summary>Player is in a waiting room that still has free seats (host or guest).</summary>
    public static void RoomOpened(string roomCode)
    {
        if (string.IsNullOrEmpty(roomCode)) return;
        _openRoom = roomCode;
#if CRAZYGAMES_SDK && (UNITY_WEBGL || UNITY_EDITOR)
        if (!Ready) return;
        CrazySDK.Game.UpdateRoom(new UpdateRoomInput
        {
            RoomId = roomCode,
            IsJoinable = true,
            InviteParams = new Dictionary<string, string> { { RoomCodeParam, roomCode } }
        });
#endif
    }

    /// <summary>Match (or "Jugar de nuevo") started: room is closed to joins, real play begins.</summary>
    public static void MatchStarted()
    {
#if CRAZYGAMES_SDK && (UNITY_WEBGL || UNITY_EDITOR)
        if (!Ready) return;
        // A started match refuses guests (SessionNetworkManager.ApproveConnection), so the
        // portal must stop offering "Join".
        if (_openRoom != null) CrazySDK.Game.UpdateRoom(new UpdateRoomInput { IsJoinable = false });
        CrazySDK.Game.GameplayStart();
#endif
    }

    /// <summary>Win screen: play paused. A local win gets the portal's celebration (rare moments only).</summary>
    public static void MatchEnded(bool localWon)
    {
#if CRAZYGAMES_SDK && (UNITY_WEBGL || UNITY_EDITOR)
        if (!Ready) return;
        CrazySDK.Game.GameplayStop();
        if (localWon) CrazySDK.Game.HappyTime();
#endif
    }

    /// <summary>Player left the room/match (back to menu, kicked, host gone).</summary>
    public static void LeftRoom()
    {
        bool hadRoom = _openRoom != null;
        _openRoom = null;
#if CRAZYGAMES_SDK && (UNITY_WEBGL || UNITY_EDITOR)
        if (!Ready) return;
        if (hadRoom) CrazySDK.Game.LeftRoom();
        CrazySDK.Game.GameplayStop();
#endif
    }

    /// <summary>
    /// Midgame ad if the portal has one. Same safety rule as Android (AdsService): only
    /// call AFTER the network session is closed — the SDK sets timeScale 0 during the ad.
    /// <paramref name="onDone"/> always runs (shown, failed or no portal): never blocks.
    /// </summary>
    public static void ShowMidgame(Action onDone)
    {
#if CRAZYGAMES_SDK && (UNITY_WEBGL || UNITY_EDITOR)
        if (Ready && !_adRunning && CrazySDK.Ad.AdblockStatus != AdblockStatus.Present)
        {
            _adRunning = true;
            CrazySDK.Ad.RequestAd(CrazyAdType.Midgame,
                () => AdFrequencyPolicy.RecordInterstitialShown(),
                error =>
                {
                    Debug.Log($"[CrazyPortal] No midgame ad: {error?.code} {error?.message}");
                    _adRunning = false;
                    onDone?.Invoke();
                },
                () =>
                {
                    _adRunning = false;
                    onDone?.Invoke();
                });
            return;
        }
#endif
        onDone?.Invoke();
    }
}
