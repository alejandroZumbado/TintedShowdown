# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Read these first

Detailed reference docs live in `docs/` (written 2026-08-18 after the local checkout
at `C:\Users\User\Desktop\juegos unity\Tinted Showdown` lost its `.git`/`Assets` —
this `E:\Users\Alejandro\Opal\Tinted Showdown` copy is now the active working copy):

- `docs/PROJECT_OVERVIEW.md` — architecture, stack, 8 real production gotchas found
  in this codebase (Relay endpoint selection, WebGL decompression fallback, MPPM
  safety, RPC serialization limits, etc.), functional status, open items.
- `docs/QUICKLOBBY_PACKAGE.md` — a **separate side-project**: the networking stack
  of this game (NGO + Relay), extracted and sold independently as a Unity asset.
  Lives in the sibling folder `E:\Users\Alejandro\Opal\QuickLobby-NetcodeRelayKit`
  (own git repo, own README/manual — not part of this repo). Read this doc for
  pricing, marketplace decisions, and pending fixes before touching that folder.
- `docs/STATUS.md` — where everything currently lives on disk, and what's stashed/pending.

## Project

**Tinted Showdown** — Unity 6000.3.29f1, online 2–4 player FFA color-matching game.
Platforms: PC, Android, WebGL. Published build: https://alejandrozumbado.github.io/tinted-showdown-build/
Studio/brand: `companyName` **Drixwave**, Android package **`com.drixwave.tintedshowdown`** (set 2026-09-23; was `DefaultCompany` / placeholder `com.tintedshowdown.game`). Don't change either after a store release: the package is permanent on Google Play and `companyName` is part of the PlayerPrefs save location.

## Game Rules

- Each player has a **body color** and a **weapon color** (8 buttons on their UI).
- Each round (~3s), you score 1 point per enemy whose body color matches your weapon color.
- First player(s) to reach **10 points** win. Multiple simultaneous winners possible.
- No ranking — just a winner announcement screen.

## Commands

There is no CLI build/lint/test workflow — this is a Unity project, driven from the Editor
(`E:\versionesUnity\6000.3.29f1\Editor\Unity.exe`) or via `-executeMethod` for headless runs.
No test framework is set up in `Assets/` (no `asmdef`, no `Tests/` folder).

- **Setup wiring** (menu, run once per fresh scene state): `Tinted Showdown → Setup All (run once)`
  → `TintedShowdownSetup.SetupAll()` in `Assets/Scripts/Editor/TintedShowdownSetup.cs`.
  Idempotent — safe to re-run after adding scene/prefab content (see philosophy note below).
  Headless equivalent (no dialogs): `-executeMethod TintedShowdownSetup.SetupAllHeadless`
- **Build WebGL** (menu): `Tinted Showdown → Build WebGL` → `WebGLBuildScript.Build()`.
  Headless:
  ```
  Unity.exe -batchmode -quit -projectPath "<repo>" -executeMethod WebGLBuildScript.Build
  ```
  Outputs to `E:\Users\Alejandro\Opal\Builds\Tinten Showdown` (separate git repo, deploys to
  GitHub Pages — not part of this repo). Full deploy flow in `docs/PROJECT_OVERVIEW.md`.

- **Build WebGL for CrazyGames** (own folder + zip, never the Pages repo):
  `-executeMethod WebGLBuildScript.BuildCrazyGames` → `Builds/TintedShowdown_CrazyGames.zip` (Alejandro uploads).
  Same build works on Pages: CrazyGames SDK (`Assets/CrazySDK`, define `CRAZYGAMES_SDK` WebGL only) is
  detected at runtime by `Portal/CrazyPortal.cs`; github.io is whitelisted so it's a no-op there.
- **Ad test APK** (no frequency cap, LevelPlay Test Suite button): `PlatformBuilds.BuildAndroidAdTest`. Never upload.

- **Build Android for Play Store** (.aab, upload key, target SDK 36, auto versionCode++):
  `-buildTarget Android -executeMethod PlatformBuilds.BuildAndroidPlayStore` — needs env
  `TS_KEYSTORE_PASS`; full flow in `docs/PLAY_STORE.md`. Debug APK: `PlatformBuilds.BuildAndroid`.

## Network Stack

| Package | Role |
|---|---|
| `com.unity.netcode.gameobjects` 2.14.0 | State sync, NetworkVariable, ClientRpc |
| `com.unity.services.multiplayer` 2.4.1 | Relay allocation, join codes (Relay SDK now bundled here; no standalone `services.relay` in manifest — `Unity.Services.Relay` namespace still used) |
| `com.unity.services.authentication` 3.8.1 | Anonymous UGS login (required by Relay) |
| `com.unity.services.core` 1.18.0 | UGS base |
| `com.unity.multiplayer.playmode` 2.0.2 | MPPM (virtual players for local multi-client testing) |

Architecture: **1 Host + up to 3 Clients**. Host is always player 1. No dedicated server, no matchmaking. Players join from a **public room list** (Unity Lobby, used only as a notice board), with "¡Jugar ya!", or via a **6-char join code**. The connection itself is always plain Relay.

## Scene Flow

```
GameMenu.unity  →  (all players joined)  →  server loads Arena.unity
  LobbyUIManager panels:                      GameManager.OnNetworkSpawn
  menu → rooms → create / wait room            spawns one Player per client
```

## Scripts (`Assets/Scripts/`)

### `SessionNetworkManager.cs` (MonoBehaviour, DontDestroyOnLoad)
- `CreateRoomAsync(int maxPlayers, bool isPublic)` → UGS login + Relay alloc + `StartHost()`; public
  rooms also get a `RoomListing`. The allocation has 1 spare connection so a guest who loses the race
  for the last seat gets a clear "full" answer from `ApproveConnection` instead of a timeout.
- `ApproveConnection` (host) is the only gate into a room: rejects wrong `RoomDirectory.NetVersion`,
  full rooms and started matches, with a reason the guest maps to a `JoinOutcome`.
- `QuickPlayAsync()` → joins the open room closest to starting (3 tries) or creates a public one for 2.
- `CreateSoloRoomAsync()` → same Relay/host path as `CreateRoomAsync`, but for exactly 1
  real player (the host) + 3 bots — sets `GameManager.BotCountToSpawn`/`MaxPlayersTarget`
  before `StartHost()`, then skips the wait-room and calls `LoadGameScene()` immediately
  (no other real client to wait for). Resets `GameManager.BotCountToSpawn = 0` on every
  `CreateRoomAsync` call so a prior solo session never leaks bots into a real room.
- `JoinRoomAsync(string code)` → UGS login + Relay join + `StartClient()`, returns once really connected
- `LoadGameScene()` → `NetworkManager.SceneManager.LoadScene("Arena", Single)` (server only)
- Fires events: `OnRoomCreated(code, isPublic)`, `OnJoinedRoom`, `OnSessionLost(msg)`, `OnError(msg)`
- WebGL protocol: `"wss"` instead of `"dtls"` — handled automatically via `Application.platform`

### `RoomDirectory.cs` / `RoomListing.cs` (plain C#) — public room list
- `RoomDirectory`: queries/creates Unity Lobby entries (host name, Relay code, free seats, version).
  **Bump `NetVersion` whenever old and new builds can't play together** (RPCs, NetworkVariables, rules).
- `RoomListing`: keeps one hosted room posted (create, seat updates, 15 s heartbeat, delete) from a
  single loop. Private and solo rooms never create one, so they can't appear in the list.

### `PlayerNameRules.cs` (static)
- The only place that decides what a name may contain (16 chars, 29 UTF-8 bytes, no rich-text tags).
  Clean names when saved AND when received from another client.

### `UI/RoomBrowserUI.cs`, `UI/RoomCard.cs`, `UI/PaintSeats.cs`
- Room list on `RoomsPanel` (auto-refresh 5 s), one card per room, painted seats for "players X/Y".
  Built, wired and laid out by `Editor/RoomsScreenSetup.cs` (called from Setup All).

### `ActionPlayerManager.cs` (NetworkBehaviour)
- `NetworkVariable<int> bodyColor` — Owner write
- `NetworkVariable<int> weaponColor` — Owner write
- `NetworkVariable<int> score` — Server write
- `NetworkVariable<int> playerSlot` — Server write (1–4)
- `OnNetworkSpawn`: owner picks random starting colors; server calls `GameManager.RegisterPlayer`
- `ChangeColor(int)` / `AttackColor(int)` — guard-checked `if (!IsOwner) return`
- `MarkAsBot(string displayName)` — must be called by `GameManager` BEFORE
  `NetworkObject.Spawn()`. Bots have no real owning client, so on the host process
  `IsOwner` is `true` for them too (host is both server and default owner) — this flag is
  what keeps a bot from stealing `SetLocalPlayer`/camera control from the real player
  inside the `IsOwner` block of `OnNetworkSpawn`. Sets `playerName` to `displayName`
  (picked from `GameManager.BotNamePool`, not `"Bot {n}"`) instead of reading `PlayerPrefs`.

### `BotController.cs` (plain C# class, not a Component)
- Created and driven entirely by `GameManager`, server-side only — one instance per bot.
- `DecideWeapon(allPlayers)` / `DecideBody(allPlayers)`: independent — weapon = the body
  color most common among opponents (maximize hits), body = the weapon color least common
  among opponents (dodge), ties broken randomly. Split into two methods (instead of one
  combined `Decide`) so `GameManager` can put each on its own timer — a shared timer made
  every bot flip both colors in the same instant, which read as robotic/synced.
- `Decide(allPlayers)`: convenience wrapper calling both — used for a bot's initial spawn
  colors and for a "sniper" bot's single last-instant reveal (see `GameManager.RunBotsForRound`).

### `GameManager.cs` (NetworkBehaviour, scene-placed in `Arena.unity`)
- `static int MaxPlayersTarget` — set by `SessionNetworkManager` before `StartHost()`
- `static int BotCountToSpawn` — set by `SessionNetworkManager.CreateSoloRoomAsync()`
  before `StartHost()`; reset to 0 in `OnNetworkDespawn` and defensively at the top of
  `CreateRoomAsync`. How many bot players `OnNetworkSpawn` spawns itself, in addition to
  one `playerPrefab` per real connected client.
- `static GameManager Instance` — **do not read this from player/client code** (MPPM
  unsafe, see `docs/PROJECT_OVERVIEW.md` gotcha #3); this `static` is tolerated here
  because `GameManager` is server-only singleton logic, not per-player state.
- `BotNamePool` / `PickBotNames(count)` — ~50 names, sampled without repeats per match so
  bots never show up as "Bot 1/2/3" on the win screen.
- `OnNetworkSpawn` (server): spawns one `playerPrefab` per connected client at `spawnPoints`,
  then `BotCountToSpawn` more, each marked via `ActionPlayerManager.MarkAsBot(name)` (solo mode)
- `RunBotsForRound(float duration)` / `BotStatLoop(bot, duration, isWeapon)`: started once
  per round (round 1 in `StartGameDelayed`, every later round at the top of `RoundLoop`).
  Each bot's weapon and body color each run on their OWN `BotStatLoop` coroutine — random
  starting phase (0-0.9s) + random re-decide interval (0.7-1.3s) per loop, so nothing lines
  up between bots or between one bot's own weapon/body. A random ~15% of bots per round
  (`SnipeChance`) skip this entirely and instead call `BotController.Decide` once, in the
  last instant before `EvaluateRound` scores the round (a "sniped" late change).
- `RegisterPlayer` → assigns playerSlot, triggers `UpdateWaitingRoomClientRpc`, starts game when full
- `UnregisterPlayer` → also ends the match immediately (reusing `ShowWinnersClientRpc` with
  a "los demás jugadores se desconectaron" message) once `players.Count <= 1` mid-match —
  previously a match with 0-1 players left just softlocked (nobody left to ever reach 10).
- `MatchStartedClientRpc(bool isSolo)` — fired once from `StartGameDelayed` (guarded to run
  exactly once per match/restart, unlike `StartGameClientRpc` which fires twice on "Jugar de
  nuevo"). Feeds `LobbyUIManager.RecordMatchStarted` → `MatchStats`.
- `EvaluateRound()`: server scores all players, checks ≥10 → builds the winner
  announcement as a single formatted string server-side, sends via `ShowWinnersClientRpc(string message)`
  (NGO RPCs can't serialize `string[]` — see `docs/PROJECT_OVERVIEW.md` gotcha #7)
- ClientRpcs: `MatchStartedClientRpc(bool)`, `StartGameClientRpc`, `BeginTimerClientRpc`, `ShowWinnersClientRpc(string)`

### `MatchStats.cs` (plain static class)
- PlayerPrefs-backed local counters: `OfflinePlayed/Won` (solo vs bots) and
  `OnlinePlayed/Won` (real multiplayer), tracked separately since they answer different
  questions. `RecordMatchStarted(isSolo)` / `RecordWin(isSolo)` — written from
  `LobbyUIManager` (see below), read by `LobbyUIManager.ShowHistoryPanel()`.

### `LobbyUIManager.cs` (MonoBehaviour, in GameMenu scene)
- `SetLocalPlayer(ActionPlayerManager)` — called by `ActionPlayerManager.OnNetworkSpawn` on owner
- `OnBodyColorButton(int)` / `OnWeaponColorButton(int)` — delegate to `localPlayer`
- `OnPlaySoloButton()` — calls `SessionNetworkManager.CreateSoloRoomAsync()`; entry point
  for "Jugar Solo (vs 3 Bots)", wired directly on `menuPanel` (`playSoloButton`), no
  intermediate confirmation panel. Switches to `waitPanel` immediately (not just on scene
  load) — without it, `menuPanel` stayed on screen through the scene-load + 3s pre-round
  countdown, on top of the already-loaded Arena.
- `RecordMatchStarted(bool isSolo)` — called by `GameManager.MatchStartedClientRpc`, writes
  through to `MatchStats`. `ShowHistoryPanel()` — formats `MatchStats` into `historyStatsText`.
- `ShowWinners(string message)` — also records a win in `MatchStats` when
  `localPlayer.score.Value >= 10` (more robust than parsing the formatted message string).
- `UpdateWaitingRoom(int, int)` / `ShowGamePanel()` — called by GameManager ClientRpcs.
  `ShowGamePanel()` also re-enables Arena's own Canvas (color buttons + timer), which
  `TintedShowdownSetup.EnsureCanvasInScene` now leaves disabled by default — otherwise it
  sat visible/clickable behind the lobby panels during the scene-load + countdown window.
- Panels: `menuPanel`, `roomsPanel`, `createPanel`, `waitPanel`, `winPanel`, `namePanel`, `historyPanel`

### `LobbyNetwork.cs` (NetworkBehaviour, scene-placed in `GameMenu.unity`)
- `NetworkVariable<int> PlayerCount` / `MaxPlayers` — server write, synced lobby headcount
- `Initialize(count, max)` / `SetPlayerCount(count)` — server-only, push via `PushCountClientRpc`
  rather than relying on `OnValueChanged` (see `docs/PROJECT_OVERVIEW.md` gotcha #4)
- Has a `static Instance` kept only for compatibility — do not read it from player/client code
  (same MPPM hazard as `GameManager.Instance`); use `FindFirstObjectByType<LobbyNetwork>()`

### `ColorButtonProxy.cs` (MonoBehaviour, on `Canvas.prefab` root)
- Routes body/weapon color button clicks to `LobbyUIManager` via `FindFirstObjectByType`
  (MPPM-safe indirection layer between UI buttons and the lobby singleton-ish manager)

### `EnvironmentPresetManager.cs` (NetworkBehaviour, in `Arena.unity`)
- Picks one of 3 `EnvironmentPreset` entries (Day/Night/Blend: skybox, fog, sun light,
  `environment` rig rotation) via server-rolled `NetworkVariable<int>` in `OnNetworkSpawn`,
  replicated to all clients — see `## EnvironmentManager` section below for setup status

### `IntroVideo.cs` (MonoBehaviour, self-created at runtime)
- Drixwave brand intro (2026-12-05): plays `StreamingAssets/Intro/drixwave_intro.mp4` (720p
  H.264 baseline, 8 s) full-screen once per launch over `GameMenu`, by URL (WebGL-compatible).
  Skippable; auto-skips on error / 6 s without a frame; muted on WebGL. Builds its Canvas in
  `Start` so `SafeAreaRoot` doesn't wrap it. Master + Blender/audio sources live outside the repo
  in `E:\Users\Alejandro\Opal\Builds\Tinted Showdown Intro\` (README there).

### `SafeAreaRoot.cs` (MonoBehaviour, auto-attached at runtime)
- Added by itself to every root screen-space Canvas on each scene load (not wired in
  scenes/prefabs); wraps the canvas children in a "SafeArea" child fitted to
  `Screen.safeArea` (phone notch). Don't rely on canvas child paths/indices.

### `Assets/Scripts/Editor/TintedShowdownSetup.cs` and `WebGLBuildScript.cs`
- Editor-only automation — see `## Commands` above. `TintedShowdownSetup` is idempotent
  (adding a feature that needs new scene/prefab wiring: use the "Ensure" pattern — check
  if it exists, create if not — never gate it behind an unrelated "if X is missing" block);
  full philosophy in `docs/PROJECT_OVERVIEW.md`.

## Manual Unity Setup Required

### Unity Dashboard (do this first)
1. `dashboard.unity3d.com` → create project
2. `Edit → Project Settings → Services` → link org + project

### `GameMenu.unity`
- GO `NetworkRoot`: `NetworkManager` + `UnityTransport`
  - Enable **"Scene Management"** in NetworkManager
  - Add `Arena` to **"Registered Scene Names"**
- GO `SessionManager`: `SessionNetworkManager` script
- Canvas with `LobbyUIManager` script + 4 panels wired in Inspector

### `Player.prefab`
- Add `NetworkObject` to root GO

### `Arena.unity`
- GO `GameManager`: `NetworkObject` + `GameManager` script
  - Assign: `timerImage`, `playerPrefab` (Player.prefab), `spawnPoints` (4 empty GOs)
- 4 empty GOs positioned as spawn points, assigned to `GameManager.spawnPoints[]`

### Canvas.prefab (rewire buttons)
- Body color buttons (4): target → `LobbyUIManager`, method → `OnBodyColorButton(int)`, args 0/1/2/3
- Weapon color buttons (4): target → `LobbyUIManager`, method → `OnWeaponColorButton(int)`, args 0/1/2/3

### Build Settings
- Scene 0: `GameMenu`
- Scene 1: `Arena`

### `EnvironmentManager` (Arena.unity)
`EnvironmentPresetManager` ya está creado. Setup All ahora rellena todo automáticamente:
- Los 3 presets (Day/Night/Blend) con material de skybox + luz + fog (de las escenas demo de BOXOPHOBIC).
- El rig `environment` (copiado de la escena demo `Demo Day.unity`, GameObject `ENVIRONMENT`) y asignado al campo `environment` del Inspector — decoración sin filtrar, el usuario la reacomoda a mano en el Editor.

El preset se elige **una sola vez por sesión**, en `OnNetworkSpawn` (server-authoritative, sincronizado a los 4 jugadores vía NetworkVariable) — se mantiene fijo toda la partida, incluyendo "Jugar de nuevo", hasta que todos salgan del lobby y se cargue una escena Arena nueva.

**PENDIENTE (a ojo, no se puede scriptear):**
1. Reacomodar a mano la decoración del rig `environment` en `Arena.unity` (en curso).
2. Ajustar `environmentRotationEuler` de cada uno de los 3 presets en el Inspector — hoy están en `(0,0,0)`.

## Color Enum

`Red=0, Blue=1, Green=2, Yellow=3` — used as int everywhere in NetworkVariables.
