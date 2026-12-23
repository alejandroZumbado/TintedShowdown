using UnityEngine;
#if UNITY_ANDROID
using Unity.Services.LevelPlay;
#endif

/// <summary>
/// LevelPlay interstitial ads (F2.1). Android only: on WebGL/PC every call is a no-op, so
/// callers never need platform checks.
///
/// Creates itself on startup (same auto-attach idea as SafeAreaRoot) — no scene wiring.
///
/// WHERE ads may show — read before adding a call site:
///   Only via <see cref="TryShowInterstitial"/> AFTER the network session is shut down
///   (LobbyUIManager.OnBackToMenu). A fullscreen ad pauses the Unity player on Android;
///   NGO/Relay stop sending keep-alives and the connection drops. That applies to SOLO
///   too: solo mode is a real Relay host (SessionNetworkManager.CreateSoloRoomAsync).
///   So: never during a match, never on the win screen, never before "Jugar de nuevo".
/// </summary>
public class AdsService : MonoBehaviour
{
    // LevelPlay dashboard (platform.ironsrc.com) values. Not secrets: they ship inside the
    // APK anyway. Empty = ads disabled (logged once), the game runs normally.
    private const string AndroidAppKey             = "2a305e585";
    private const string AndroidInterstitialUnitId = "y7jedhi6bp7xyvbz";

    // Retry delay after a failed load (no fill / no network). Fixed, not exponential:
    // there is at most one show per several minutes, so a 30s retry never spams.
    private const float LoadRetrySeconds = 30f;

    public static AdsService Instance { get; private set; }

#if UNITY_ANDROID
    private LevelPlayInterstitialAd _interstitial;
    private bool _initStarted;
#endif

    /// <summary>
    /// True when this player can get ads at all (Android, keys set, "Quitar anuncios" not
    /// bought). If false there is nothing to ask consent for, so no privacy UI is shown.
    /// </summary>
    public static bool AdsApply =>
#if UNITY_ANDROID
        !string.IsNullOrEmpty(AndroidAppKey) && !string.IsNullOrEmpty(AndroidInterstitialUnitId)
        && !NoAdsEntitlement.IsOwned;
#else
        false;
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null) return;
        var go = new GameObject(nameof(AdsService));
        DontDestroyOnLoad(go);
        go.AddComponent<AdsService>();
    }

    private void Awake()
    {
        Instance = this;
        AdFrequencyPolicy.RecordSessionStart();
    }

#if UNITY_ANDROID
    private void Start()
    {
        if (string.IsNullOrEmpty(AndroidAppKey) || string.IsNullOrEmpty(AndroidInterstitialUnitId))
        {
            Debug.LogWarning("[Ads] LevelPlay App Key / ad unit not set in AdsService — ads disabled.");
            return;
        }

        // No ads in the first session (AdFrequencyPolicy), so don't greet a new player with
        // a privacy question nor start an SDK that won't be used.
        // Ad test build: skip the first-session wait so one launch is enough to test.
        if (!AdsApply || (AdFrequencyPolicy.IsFirstSession && !AdsTestMode.On)) return;

        if (PrivacyConsent.HasAnswered) ApplyConsentAndInit();
        else AskPrivacyConsent();
    }

    // The SDK must never start before the player's answer is set. Called again when the
    // answer changes from the menu: then it only updates the running SDK.
    private void ApplyConsentAndInit()
    {
        PrivacyConsent.ApplyToSdk();
        if (_initStarted) return;
        _initStarted = true;

        if (AdsTestMode.On)
        {
            // Both must be set BEFORE Init (LevelPlay docs): adapter logs in logcat, and
            // permission to open the Test Suite later.
            LevelPlay.SetAdaptersDebug(true);
            LevelPlay.SetMetaData("is_test_suite", "enable");
            Debug.Log("[Ads] TEST BUILD: frequency cap off, adapter debug on, Test Suite enabled");
        }

        LevelPlay.OnInitSuccess += OnInitSuccess;
        LevelPlay.OnInitFailed  += OnInitFailed;
        Debug.Log($"[Ads] LevelPlay init (consent granted={PrivacyConsent.IsGranted})");
        LevelPlay.Init(AndroidAppKey);
    }

    private void OnInitSuccess(LevelPlayConfiguration config)
    {
        Debug.Log("[Ads] LevelPlay SDK initialized successfully");
        // Logs which adapters/networks are integrated and missing pieces (test build only:
        // it's noisy and useless to players).
        if (AdsTestMode.On) LevelPlay.ValidateIntegration();
        // Ad objects must be created only after init succeeded.
        _interstitial = new LevelPlayInterstitialAd(AndroidInterstitialUnitId);
        _interstitial.OnAdLoaded        += OnAdLoaded;
        _interstitial.OnAdLoadFailed    += OnAdLoadFailed;
        _interstitial.OnAdDisplayed     += OnAdDisplayed;
        _interstitial.OnAdDisplayFailed += OnAdDisplayFailed;
        _interstitial.OnAdClosed        += OnAdClosed;
        LoadInterstitial();
    }

    private void OnInitFailed(LevelPlayInitError error)
    {
        // No retry here: init failures are config/network problems for this launch;
        // the game simply runs without ads until next app start.
        Debug.LogError($"[Ads] LevelPlay init failed: {error.ErrorMessage}");
    }

    private void LoadInterstitial() => _interstitial?.LoadAd();

    // Network name shows which source filled (expected: UnityAds; ironSource demand ended 2026-04-30).
    private void OnAdLoaded(LevelPlayAdInfo info) => Debug.Log($"[Ads] Interstitial loaded from {info.AdNetwork}");

    private void OnAdLoadFailed(LevelPlayAdError error)
    {
        Debug.LogWarning($"[Ads] Interstitial load failed: {error.ErrorMessage} — retry in {LoadRetrySeconds}s");
        Invoke(nameof(LoadInterstitial), LoadRetrySeconds);
    }

    // Count only real impressions, so a failed show doesn't consume the player's "quota".
    private void OnAdDisplayed(LevelPlayAdInfo info)
    {
        Debug.Log($"[Ads] Interstitial displayed ({info.AdNetwork})");
        AdFrequencyPolicy.RecordInterstitialShown();
    }

    private void OnAdDisplayFailed(LevelPlayAdInfo info, LevelPlayAdError error)
    {
        Debug.LogWarning($"[Ads] Interstitial display failed: {error.ErrorMessage}");
        LoadInterstitial();
    }

    private void OnAdClosed(LevelPlayAdInfo info) => LoadInterstitial();

    private void OnDestroy()
    {
        LevelPlay.OnInitSuccess -= OnInitSuccess;
        LevelPlay.OnInitFailed  -= OnInitFailed;
        if (_interstitial != null)
        {
            _interstitial.OnAdLoaded        -= OnAdLoaded;
            _interstitial.OnAdLoadFailed    -= OnAdLoadFailed;
            _interstitial.OnAdDisplayed     -= OnAdDisplayed;
            _interstitial.OnAdDisplayFailed -= OnAdDisplayFailed;
            _interstitial.OnAdClosed        -= OnAdClosed;
            _interstitial.DestroyAd();
        }
        if (Instance == this) Instance = null;
    }
#endif

    /// <summary>Opens the privacy question (first time, or from the menu's "Privacidad" button).</summary>
    public void AskPrivacyConsent()
    {
#if UNITY_ANDROID
        PrivacyConsentDialog.Show(granted =>
        {
            PrivacyConsent.Save(granted);
            ApplyConsentAndInit();
        });
#endif
    }

    /// <summary>
    /// Opens LevelPlay's Test Suite (ad test build only; no-op otherwise or before init,
    /// since the SDK ignores it without the "is_test_suite" metadata set before Init).
    /// </summary>
    public void LaunchTestSuite()
    {
#if UNITY_ANDROID
        if (!AdsTestMode.On) return;
        if (!_initStarted)
        {
            Debug.LogWarning("[Ads] Test Suite: SDK not started (privacy answer pending or ads disabled)");
            return;
        }
        LevelPlay.LaunchTestSuite();
#endif
    }

    /// <summary>
    /// Shows an interstitial (Android: LevelPlay; WebGL: CrazyGames midgame, portal only)
    /// if the frequency rules allow it and one is loaded; otherwise
    /// does nothing (never blocks the game waiting for an ad). Only call when no network
    /// session is active — see class comment.
    /// </summary>
    public void TryShowInterstitial()
    {
#if UNITY_ANDROID
        bool allowed = AdsTestMode.On
            ? !NoAdsEntitlement.IsOwned // test build: every return to menu, cap ignored
            : AdFrequencyPolicy.CanShowInterstitial(NoAdsEntitlement.IsOwned);
        if (!allowed)
        {
            Debug.Log("[Ads] Interstitial not allowed yet by frequency rules");
            return;
        }
        if (_interstitial == null || !_interstitial.IsAdReady())
        {
            Debug.Log("[Ads] Interstitial allowed but not ready — skipped");
            return;
        }
        _interstitial.ShowAd();
#elif UNITY_WEBGL
        // Web: CrazyGames midgame ad (no-op on GitHub Pages / outside the portal).
        if (CrazyPortal.IsPortal && AdFrequencyPolicy.CanShowInterstitial(false, skipFirstSessionRule: true))
            CrazyPortal.ShowMidgame(null);
#endif
    }
}
