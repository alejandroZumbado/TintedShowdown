using System;
using System.Text.RegularExpressions;
using UnityEngine;

/// <summary>
/// Room invite links: builds the link a host shares, and reads the room code back when
/// the game is opened from one (Android App Link / custom scheme, or the web build URL).
///
/// One https link for everybody: on a phone with the app it opens the app (App Link,
/// verified by .well-known/assetlinks.json); otherwise the landing page offers "play in
/// the browser" (web build with ?sala=) or the store. Landing + assetlinks live in the
/// alejandrozumbado.github.io repo (not published until Alejandro approves).
/// </summary>
public static class InviteLink
{
    // Don't change after release: links already shared would stop opening the app.
    // Must match the intent filters in Assets/Plugins/Android/AndroidManifest.xml.
    public const string LandingUrl = "https://alejandrozumbado.github.io/tinted-showdown/sala/";
    public const string CustomScheme = "drixwave-tintedshowdown";

    /// <summary>Game link without a room ("Compartir juego"): the web build, playable today.</summary>
    public const string GameUrl = "https://alejandrozumbado.github.io/tinted-showdown-build/";

    // Relay join codes are 6 uppercase letters/digits; 4-12 accepted in case Unity changes it.
    // Anything else in a link is ignored: a crafted link must not reach the join code path.
    private static readonly Regex CodePattern = new Regex("^[A-Z0-9]{4,12}$");

    private static string _pending;

    /// <summary>Raised when a link arrives while the game is already running (Android).</summary>
    public static event Action<string> OnCodeReceived;

    /// <summary>https link to <paramref name="code"/>'s room.</summary>
    public static string ForRoom(string code) => $"{LandingUrl}?c={Uri.EscapeDataString(code)}";

    /// <summary>Text for the native share sheet (ES, the game's only language for now).</summary>
    public static string ShareText(string code, string link) =>
        $"¡Jugá conmigo a Tinted Showdown! Sala {code}: {link}";

    public static string GameShareText => $"¡Jugá conmigo a Tinted Showdown! {GameUrl}";

    /// <summary>
    /// Room code the game was launched with, or null. Read once: the second call returns
    /// null, so a later return to the menu never re-joins the same room.
    /// </summary>
    public static string TakePendingCode()
    {
        string code = _pending;
        _pending = null;
        return code;
    }

    // Runs before any scene: Application.absoluteURL holds the launch deep link on Android
    // and the page URL on WebGL. Later links (app already open) come via deepLinkActivated.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Init()
    {
        _pending = TryParse(Application.absoluteURL);
        if (_pending != null) Debug.Log($"[Invite] Launched with room link {_pending}");
        Application.deepLinkActivated -= OnDeepLink;
        Application.deepLinkActivated += OnDeepLink;
    }

    private static void OnDeepLink(string url)
    {
        string code = TryParse(url);
        Debug.Log($"[Invite] Deep link while running: {(code ?? "no room code")}");
        if (code == null) return;
        if (OnCodeReceived != null) OnCodeReceived(code);
        else _pending = code; // lobby not up yet: pick it up from TakePendingCode
    }

    /// <summary>
    /// Room code in a link, or null. Accepts <c>…/sala/?c=CODE</c> (also <c>?sala=CODE</c>,
    /// the web build's parameter) and <c>drixwave-tintedshowdown://sala/CODE</c>.
    /// </summary>
    public static string TryParse(string url)
    {
        if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out Uri uri)) return null;

        string raw = null;
        if (uri.Scheme == CustomScheme)
            raw = uri.AbsolutePath.Trim('/'); // host is "sala", path is "/CODE"
        raw ??= QueryValue(uri.Query, "c") ?? QueryValue(uri.Query, "sala");

        string code = raw?.Trim().ToUpperInvariant();
        return code != null && CodePattern.IsMatch(code) ? code : null;
    }

    private static string QueryValue(string query, string key)
    {
        foreach (string pair in query.TrimStart('?').Split('&'))
        {
            int eq = pair.IndexOf('=');
            if (eq > 0 && pair.Substring(0, eq) == key) return Uri.UnescapeDataString(pair.Substring(eq + 1));
        }
        return null;
    }
}
