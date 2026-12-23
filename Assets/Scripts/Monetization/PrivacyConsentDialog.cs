using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Full-screen question about personalized ads, plus the menu button that reopens it
/// (taking consent back must be as easy as giving it).
///
/// Built by code instead of wired in GameMenu.unity (same idea as SafeAreaRoot): it only
/// exists on Android with ads enabled, so the other platforms carry nothing.
/// </summary>
public class PrivacyConsentDialog : MonoBehaviour
{
    // Public privacy policy page (Google Play requires a link inside the app too).
    // Empty = the link is hidden. Must be set before publishing.
    private const string PrivacyPolicyUrl = "https://alejandrozumbado.github.io/tinted-showdown-build/privacy.html";

    private const int SortingOrder = 200; // above LobbyCanvas (100)

    private const string Message =
        "Este juego es gratis gracias a los anuncios.\n\n" +
        "Si aceptás, Unity LevelPlay y sus redes de anuncios usan datos de tu dispositivo " +
        "(como el ID de publicidad) para mostrarte anuncios personalizados.\n\n" +
        "Si no aceptás, vas a ver anuncios sin personalizar y pedimos que no se vendan tus datos.\n\n" +
        "Podés cambiar tu elección cuando quieras con el botón Privacidad del menú.";

    // Salpicón theme (SalpiconTheme): paper backdrop like the lobby panels, ink text.
    // Buttons are all neutral white on purpose — see BuildContent.
    private static readonly Color32 BackdropColor = SalpiconTheme.Paper;
    private static readonly Color32 ButtonColor   = SalpiconTheme.White;

    private static PrivacyConsentDialog _open;

    private Action<bool> _onAnswered;

    /// <summary>Opens the dialog; does nothing if it's already open.</summary>
    /// <param name="onAnswered">Receives true if the player accepted personalized ads.</param>
    public static void Show(Action<bool> onAnswered)
    {
        if (_open != null) return;

        var go = new GameObject(nameof(PrivacyConsentDialog));
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode   = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = SortingOrder;

        // Same scaling as LobbyCanvas (TintedShowdownSetup.ApplyLandscapeScaler).
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode         = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight  = 1f;
        go.AddComponent<GraphicRaycaster>();

        _open = go.AddComponent<PrivacyConsentDialog>();
        _open._onAnswered = onAnswered;
        _open.BuildContent();
    }

    /// <summary>
    /// Android back button. Returns true if the dialog was open and consumed the press.
    /// Before the first answer it stays open: closing it would leave the question unanswered.
    /// </summary>
    public static bool HandleBack()
    {
        if (_open == null) return false;
        if (PrivacyConsent.HasAnswered) Destroy(_open.gameObject);
        return true;
    }

    /// <summary>Adds the small "Privacidad" button to the bottom-right corner of the main menu.</summary>
    public static void AddMenuButton(Transform menuPanel, Action onClick) =>
        AddCornerButton(menuPanel, "Privacidad", rightCorner: true, onClick);

    /// <summary>
    /// Small themed button pinned to a bottom corner of <paramref name="panel"/>. Also used
    /// for the ad test build's "Test anuncios" button (left corner, so it never covers
    /// "Privacidad").
    /// </summary>
    public static void AddCornerButton(Transform panel, string label, bool rightCorner, Action onClick)
    {
        // >= 76 px tall: the 9-slice sprite has 74 px of top+bottom border.
        Button button = MakeButton(panel, label, Vector2.zero, new Vector2(230, 76), 26, onClick);
        var rect = (RectTransform)button.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(rightCorner ? 1 : 0, 0);
        rect.anchoredPosition = new Vector2(rightCorner ? -36 : 36, 36);
    }

    private void BuildContent()
    {
        var backdrop = new GameObject("Backdrop").AddComponent<Image>(); // also blocks clicks on the menu
        backdrop.color = BackdropColor;
        Stretch(backdrop.rectTransform, transform);

        SalpiconTheme.StyleText(MakeText(transform, "Tu privacidad", new Vector2(0, 400), new Vector2(1200, 90), 56),
                                SalpiconTheme.Ink, 56);
        // Body text keeps TMP's default font: long paragraphs read better than in the display font.
        MakeText(transform, Message, new Vector2(0, 80), new Vector2(1200, 520), 30).fontStyle = FontStyles.Bold;

        // Same size and color on purpose: a highlighted "Aceptar" would not be a free choice.
        MakeButton(transform, "No aceptar", new Vector2(-220, -270), new Vector2(380, 90), 30, () => Answer(false));
        MakeButton(transform, "Aceptar",    new Vector2( 220, -270), new Vector2(380, 90), 30, () => Answer(true));

        if (!string.IsNullOrEmpty(PrivacyPolicyUrl))
            MakeButton(transform, "Política de privacidad", new Vector2(0, -400), new Vector2(420, 80), 26,
                () => Application.OpenURL(PrivacyPolicyUrl));
    }

    private void Answer(bool granted)
    {
        Destroy(gameObject);
        _onAnswered?.Invoke(granted);
    }

    private static Button MakeButton(Transform parent, string label, Vector2 position, Vector2 size, float fontSize, Action onClick)
    {
        var image = new GameObject(label).AddComponent<Image>();
        image.transform.SetParent(parent, false);
        image.rectTransform.sizeDelta        = size;
        image.rectTransform.anchoredPosition = position;

        TextMeshProUGUI text = MakeText(image.transform, label, Vector2.zero, size, fontSize);
        SalpiconTheme.StyleButton(image, ButtonColor, text, fontSize);

        var button = image.gameObject.AddComponent<Button>();
        button.onClick.AddListener(() => onClick());
        return button;
    }

    private static TextMeshProUGUI MakeText(Transform parent, string content, Vector2 position, Vector2 size, float fontSize)
    {
        var text = new GameObject("Text").AddComponent<TextMeshProUGUI>();
        text.transform.SetParent(parent, false);
        text.text          = content;
        text.fontSize      = fontSize;
        text.color         = SalpiconTheme.Ink;
        text.alignment     = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        text.rectTransform.sizeDelta        = size;
        text.rectTransform.anchoredPosition = position;
        return text;
    }

    private static void Stretch(RectTransform rect, Transform parent)
    {
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
}
