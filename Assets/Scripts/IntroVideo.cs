using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

/// <summary>
/// Drixwave brand intro (2026-12-05, "Pintura viva"): full-screen video once per app launch,
/// on top of GameMenu. Same pattern as Cannons' IntroVideo.cs.
/// - Video lives in StreamingAssets and plays by URL: the only mode WebGL supports, and it
///   keeps the 1.3 MB clip out of the web's initial download.
///   Source/master + how it was made: Builds/Tinted Showdown Intro/README.md.
/// - Self-created (RuntimeInitializeOnLoadMethod): no scene/prefab wiring, Setup All untouched.
/// - Skippable by click/tap/key. If the video fails or takes too long to load it closes by
///   itself, so the menu is never blocked.
/// - The clip ends faded to the Salpicon paper color, so the cut to the menu is seamless.
/// </summary>
public class IntroVideo : MonoBehaviour
{
    const string VideoFile = "Intro/drixwave_intro.mp4";
    const string MenuScene = "GameMenu";    // only on real launch (not when pressing Play from Arena)
    const float PrepareTimeout = 6f;        // max seconds waiting for the first frame (slow web)
    const float SkipGrace = 0.3f;           // ignore the click that may have focused/opened the game
    const int SortingOrder = 32000;         // above every menu canvas
    const int RenderWidth = 1280, RenderHeight = 720; // native size of the web encode (16:9)

    VideoPlayer player;
    RenderTexture target;
    RawImage screenImage;
    AspectRatioFitter fitter;
    float startTime;
    bool finished;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void PlayOnStartup()
    {
        if (SceneManager.GetActiveScene().name != MenuScene) return;
        // CrazyGames measures load time up to the first playable screen and asks for a quick
        // start; the brand intro stays for GitHub Pages / PC / Android.
        if (CrazyPortal.IsPortal) return;
        new GameObject("IntroVideo").AddComponent<IntroVideo>();
    }

    // Built in Start, NOT Awake: SafeAreaRoot also attaches itself at AfterSceneLoad to every
    // root Canvas it finds (order between the two hooks is undefined). If our Canvas already
    // existed then, it would get shrunk to the notch-safe rect and the menu would peek
    // through the notch strip. Start still runs before the first frame is drawn, so no flash.
    void Start()
    {
        startTime = Time.unscaledTime;
        BuildOverlay();
        BuildPlayer();
        // Pause any menu audio; the video's AudioSource ignores this pause.
        AudioListener.pause = true;
        // Play directly (it prepares itself): on WebGL, Prepare() without Play() never downloads.
        player.Play();
    }

    // Black full-screen canvas (hides the menu and swallows its clicks) + the video image.
    void BuildOverlay()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = SortingOrder;
        gameObject.AddComponent<GraphicRaycaster>();

        var background = new GameObject("Background", typeof(Image));
        background.transform.SetParent(transform, false);
        Stretch(background.GetComponent<RectTransform>());
        background.GetComponent<Image>().color = Color.black;

        target = new RenderTexture(RenderWidth, RenderHeight, 0);
        var screen = new GameObject("Video", typeof(RawImage), typeof(AspectRatioFitter));
        screen.transform.SetParent(transform, false);
        Stretch(screen.GetComponent<RectTransform>());
        screenImage = screen.GetComponent<RawImage>();
        screenImage.texture = target;
        screenImage.raycastTarget = false;
        screenImage.enabled = false; // shown on the first decoded frame (avoids a gray frame)
        fitter = screen.GetComponent<AspectRatioFitter>();
        fitter.aspectRatio = (float)RenderWidth / RenderHeight;
        ApplyFitMode();
    }

    // Wider than 16:9 (20:9 phones): fill and crop a bit top/bottom (the word sits in the
    // middle band). Narrower (4:3 tablets): letterbox, because cropping the sides would cut
    // "DRIXWAVE".
    void ApplyFitMode()
    {
        float screenAspect = (float)Screen.width / Screen.height;
        fitter.aspectMode = screenAspect >= fitter.aspectRatio
            ? AspectRatioFitter.AspectMode.EnvelopeParent
            : AspectRatioFitter.AspectMode.FitInParent;
    }

    void BuildPlayer()
    {
        player = gameObject.AddComponent<VideoPlayer>();
        player.playOnAwake = false;
        player.isLooping = false;
        player.source = VideoSource.Url;
        player.url = System.IO.Path.Combine(Application.streamingAssetsPath, VideoFile);
        player.renderMode = VideoRenderMode.RenderTexture;
        player.targetTexture = target;
        player.skipOnDrop = true;
        ConfigureAudio();

        player.loopPointReached += _ => Finish();
        player.errorReceived += (_, message) =>
        {
            Debug.LogWarning($"[IntroVideo] Could not play the intro: {message}");
            Finish();
        };
    }

    void ConfigureAudio()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        // Browsers block autoplay with sound before a user gesture: muted on web so it always starts.
        player.audioOutputMode = VideoAudioOutputMode.None;
#else
        // Through an AudioSource so it respects the global volume (AudioListener.volume).
        var audioOut = gameObject.AddComponent<AudioSource>();
        audioOut.playOnAwake = false;
        audioOut.ignoreListenerPause = true;
        player.audioOutputMode = VideoAudioOutputMode.AudioSource;
        player.SetTargetAudioSource(0, audioOut);
#endif
    }

    void Update()
    {
        if (finished || player == null) return;
        ApplyFitMode(); // the window (PC/web) can be resized

        bool started = player.frame > 0; // the texture already has an image
        if (started) screenImage.enabled = true;

        float elapsed = Time.unscaledTime - startTime;
        if (!started && elapsed > PrepareTimeout)
        {
            Debug.LogWarning("[IntroVideo] Intro took too long to load; skipping.");
            Finish();
        }
        else if (elapsed > SkipGrace && (Input.GetMouseButtonDown(0) || Input.anyKeyDown))
        {
            Finish(); // manual skip (an Android tap arrives as a mouse click)
        }
    }

    // Closes the intro: resumes menu audio and frees the video.
    void Finish()
    {
        if (finished) return;
        finished = true;
        AudioListener.pause = false;
        player.Stop();
        Destroy(gameObject);
    }

    void OnDestroy()
    {
        AudioListener.pause = false; // in case the scene unloads mid-intro
        if (target != null) { target.Release(); Destroy(target); }
    }

    static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }
}
