using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// "Quitar anuncios" overlay: price, "Comprar", "Restaurar compras", result message.
/// Opened from the menu corner button (LobbyUIManager). Built by code over everything (RuntimeUi).
/// Only rewarded ads would stay after buying, and only if the player chooses to watch them.
/// </summary>
public class NoAdsPanel : MonoBehaviour
{
    private const int SortingOrder = 210; // same layer as InvitePanel; never open at the same time

    private static NoAdsPanel _open;

    private Button _buyButton;
    private TextMeshProUGUI _buyLabel;
    private Button _restoreButton;
    private TextMeshProUGUI _status;

    /// <summary>Opens the panel (no-op when this build sells nothing).</summary>
    public static void Show()
    {
        if (!PurchaseService.PurchasesApply) return;
        Close();
        GameObject go = RuntimeUi.CreateOverlayCanvas(nameof(NoAdsPanel), SortingOrder);
        _open = go.AddComponent<NoAdsPanel>();
        _open.Build();
    }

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

    private void Build()
    {
        var backdrop = new GameObject("Backdrop").AddComponent<Image>(); // also blocks clicks below
        backdrop.color = SalpiconTheme.Paper;
        RuntimeUi.Stretch(backdrop.rectTransform, transform);

        SalpiconTheme.StyleText(RuntimeUi.MakeText(transform, "Quitar anuncios", new Vector2(0, 380), new Vector2(1600, 100), 60),
                                SalpiconTheme.Ink, 60);
        TextMeshProUGUI body = RuntimeUi.MakeText(transform,
            "Un solo pago y no vuelven los anuncios entre partidas, en este teléfono y en los que uses con tu cuenta de Google.",
            new Vector2(0, 240), new Vector2(1300, 140), 32);
        body.textWrappingMode = TextWrappingModes.Normal;

        _buyButton = RuntimeUi.MakeButton(transform, "Comprar", new Vector2(0, 60), new Vector2(620, 110), 44,
                                          SalpiconTheme.Yellow, OnBuy);
        _buyLabel = _buyButton.GetComponentInChildren<TextMeshProUGUI>();
        _restoreButton = RuntimeUi.MakeButton(transform, "Restaurar compras", new Vector2(0, -80), new Vector2(620, 96), 34,
                                              SalpiconTheme.White, OnRestore);
        RuntimeUi.MakeButton(transform, "Cerrar", new Vector2(0, -210), new Vector2(620, 96), 34, SalpiconTheme.White, Close);

        _status = RuntimeUi.MakeText(transform, "", new Vector2(0, -330), new Vector2(1300, 70), 30);
        _status.fontStyle = FontStyles.Bold;
        _status.textWrappingMode = TextWrappingModes.Normal;

        PurchaseService service = PurchaseService.Instance;
        if (service != null)
        {
            service.OnStateChanged += Refresh;
            service.OnOutcome += ShowOutcome;
        }
        Refresh();
        service?.EnsureConnected(); // after Refresh: a failure replaces "Conectando…"
    }

    private void Refresh()
    {
        PurchaseService service = PurchaseService.Instance;
        bool owned = NoAdsEntitlement.IsOwned;
        bool ready = service != null && service.IsReady;
        _buyButton.interactable = ready && !owned;
        _restoreButton.interactable = ready;
        _buyLabel.text = owned ? "Ya comprado" : NoAdsRules.BuyLabel(ready ? service.LocalizedPrice : "");
        if (!ready && !owned && string.IsNullOrEmpty(_status.text))
            _status.text = "Conectando con la tienda…";
        else if (ready && _status.text == "Conectando con la tienda…")
            _status.text = "";
    }

    private void ShowOutcome(PurchaseOutcome outcome)
    {
        _status.text = NoAdsRules.Message(outcome);
        Refresh();
    }

    private void OnBuy()
    {
        _buyButton.interactable = false; // no double tap while the Play sheet opens
        PurchaseService.Instance?.BuyNoAds();
    }

    private void OnRestore() => PurchaseService.Instance?.Restore();

    private void OnDestroy()
    {
        PurchaseService service = PurchaseService.Instance;
        if (service != null)
        {
            service.OnStateChanged -= Refresh;
            service.OnOutcome -= ShowOutcome;
        }
        if (_open == this) _open = null;
    }
}
