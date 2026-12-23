using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// "Invitar" overlay: QR + link of the room (or of the game), "Copiar link" and "Compartir"
/// (system share sheet). Built by code over everything (see RuntimeUi).
/// </summary>
public class InvitePanel : MonoBehaviour
{
    private const int SortingOrder = 210; // above LobbyCanvas (100) and the privacy dialog (200)
    private const int QuietZone = 4;      // white modules around the QR, required by the spec for scanning
    private const float FeedbackSeconds = 2f;

    private static InvitePanel _open;

    private string _link;
    private string _shareText;
    private TextMeshProUGUI _feedback;
    private Texture2D _qrTexture;
    private Coroutine _feedbackRoutine;

    /// <summary>Invite to a room: link + QR open the game straight into it.</summary>
    public static void ShowForRoom(string roomCode)
    {
        // On CrazyGames the portal's own invite link (our link would take players off the portal).
        string link = CrazyPortal.InviteLink(roomCode) ?? InviteLink.ForRoom(roomCode);
        Show($"Invitar a la sala {roomCode}", "Escaneen el QR o mándenles el link", link,
             InviteLink.ShareText(roomCode, link));
    }

    /// <summary>Share the game itself (main menu).</summary>
    public static void ShowForGame() =>
        Show("Compartir juego", "Escaneá el QR o mandá el link", InviteLink.GameUrl, InviteLink.GameShareText);

    /// <summary>Closes it if open (room left, match started...).</summary>
    public static void Close()
    {
        if (_open != null) Destroy(_open.gameObject);
    }

    /// <summary>Android back button. Returns true if the panel was open and consumed the press.</summary>
    public static bool HandleBack()
    {
        if (_open == null) return false;
        Close();
        return true;
    }

    private static void Show(string title, string hint, string link, string shareText)
    {
        Close();
        GameObject go = RuntimeUi.CreateOverlayCanvas(nameof(InvitePanel), SortingOrder);
        _open = go.AddComponent<InvitePanel>();
        _open._link = link;
        _open._shareText = shareText;
        _open.Build(title, hint);
    }

    private void Build(string title, string hint)
    {
        var backdrop = new GameObject("Backdrop").AddComponent<Image>(); // also blocks clicks below
        backdrop.color = SalpiconTheme.Paper;
        RuntimeUi.Stretch(backdrop.rectTransform, transform);

        SalpiconTheme.StyleText(RuntimeUi.MakeText(transform, title, new Vector2(0, 420), new Vector2(1600, 100), 60),
                                SalpiconTheme.Ink, 60);
        RuntimeUi.MakeText(transform, hint, new Vector2(0, 340), new Vector2(1400, 60), 32).fontStyle = FontStyles.Bold;

        // QR left, actions right: fits landscape phones (1920x1080 reference, height-matched).
        var qr = new GameObject("QR").AddComponent<RawImage>();
        qr.transform.SetParent(transform, false);
        qr.rectTransform.sizeDelta        = new Vector2(520, 520);
        qr.rectTransform.anchoredPosition = new Vector2(-380, -40);
        _qrTexture = MakeQrTexture(_link);
        qr.texture = _qrTexture;

        TextMeshProUGUI linkText = RuntimeUi.MakeText(transform, _link, new Vector2(330, 130), new Vector2(760, 130), 26);
        linkText.textWrappingMode = TextWrappingModes.Normal;
        linkText.overflowMode = TextOverflowModes.Ellipsis;

        RuntimeUi.MakeButton(transform, "Copiar link", new Vector2(330, 10), new Vector2(520, 96), 34,
                             SalpiconTheme.White, OnCopy);
        // On Editor/Windows there's no share sheet: "Compartir" would only copy again.
        if (NativeShare.HasShareSheet)
            RuntimeUi.MakeButton(transform, "Compartir", new Vector2(330, -110), new Vector2(520, 96), 34,
                                 SalpiconTheme.Yellow, OnShare);
        RuntimeUi.MakeButton(transform, "Cerrar", new Vector2(330, -230), new Vector2(520, 90), 30,
                             SalpiconTheme.White, Close);

        _feedback = RuntimeUi.MakeText(transform, string.Empty, new Vector2(330, -330), new Vector2(760, 60), 30);
        _feedback.fontStyle = FontStyles.Bold;
    }

    private void OnCopy()
    {
        NativeShare.Copy(_link);
        ShowFeedback("¡Link copiado!");
    }

    private void OnShare()
    {
        if (!NativeShare.Share(_shareText, _link)) ShowFeedback("No se pudo compartir: link copiado");
    }

    private void ShowFeedback(string message)
    {
        if (_feedbackRoutine != null) StopCoroutine(_feedbackRoutine); // repeat taps restart the timer
        _feedbackRoutine = StartCoroutine(FeedbackRoutine(message));
    }

    private IEnumerator FeedbackRoutine(string message)
    {
        _feedback.text = message;
        yield return new WaitForSeconds(FeedbackSeconds);
        _feedback.text = string.Empty;
    }

    // One texel per module, Point filtering keeps the edges sharp at any size.
    private static Texture2D MakeQrTexture(string text)
    {
        bool[,] modules = QrCode.Encode(text);
        int n = modules.GetLength(0), size = n + QuietZone * 2;
        var pixels = new Color32[size * size];
        var white = new Color32(255, 255, 255, 255);
        var black = new Color32(0, 0, 0, 255);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int my = y - QuietZone, mx = x - QuietZone;
                bool dark = my >= 0 && mx >= 0 && my < n && mx < n && modules[my, mx];
                // Texture rows go bottom-up, QR rows top-down: flip so it isn't mirrored.
                pixels[(size - 1 - y) * size + x] = dark ? black : white;
            }
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
        };
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }

    private void OnDestroy()
    {
        if (_qrTexture != null) Destroy(_qrTexture);
        if (_open == this) _open = null;
    }
}
