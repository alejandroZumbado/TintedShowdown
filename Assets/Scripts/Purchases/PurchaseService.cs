using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_ANDROID
using UnityEngine.Purchasing;
#endif

/// <summary>
/// "Quitar anuncios" through Unity IAP 5 (Google Play on device, Fake Store in the Editor).
/// Flow: Connect -> FetchProducts -> FetchPurchases (re-grants after a reinstall).
/// A purchase arrives in OnPurchasePending: grant + save first, confirm after, because an
/// unconfirmed order is re-delivered at next launch while a confirmed-but-unsaved one is lost.
/// Android only, like the ads: web/Windows/CrazyGames have no ads and no store.
/// </summary>
public class PurchaseService : MonoBehaviour
{
    public static PurchaseService Instance { get; private set; }

    /// <summary>True when this build sells "Quitar anuncios" at all (shows the menu entry).</summary>
    public static bool PurchasesApply =>
#if UNITY_ANDROID
        true;
#else
        false;
#endif

    /// <summary>Store connected and the product fetched: buy button can be enabled.</summary>
    public bool IsReady { get; private set; }

    /// <summary>Store-localized price ("$1.99", "₡1 000"), empty until fetched.</summary>
    public string LocalizedPrice { get; private set; } = "";

    /// <summary>Raised on the main thread with every result worth telling the player.</summary>
    public event Action<PurchaseOutcome> OnOutcome;

    /// <summary>Raised when IsReady/LocalizedPrice change (panel refreshes its buttons).</summary>
    public event Action OnStateChanged;

#if UNITY_ANDROID
    private StoreController _store;
    private bool _restoreRequested;
    private bool _connecting;
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (!PurchasesApply || Instance != null) return;
        var go = new GameObject(nameof(PurchaseService));
        DontDestroyOnLoad(go); // OnDestroy unhooks the handlers that grant + confirm: must outlive scenes
        go.AddComponent<PurchaseService>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
#if UNITY_ANDROID
        CreateStore();
        Connect();
#endif
    }

    /// <summary>
    /// Tries the store again if launch failed (no network, Play Store updating). The panel calls
    /// it when opened, so a bad start doesn't block buying until the app is restarted.
    /// </summary>
    public void EnsureConnected()
    {
#if UNITY_ANDROID
        if (!IsReady && !_connecting) Connect();
#endif
    }

    /// <summary>Starts the Google Play purchase sheet (Fake Store in the Editor).</summary>
    public void BuyNoAds()
    {
#if UNITY_ANDROID
        Product product = IsReady ? _store.GetProductById(NoAdsRules.ProductId) : null;
        if (product == null) { Raise(PurchaseOutcome.StoreUnavailable); return; }
        _store.PurchaseProduct(product);
#endif
    }

    /// <summary>
    /// "Restaurar compras". On Google Play RestoreTransactions is a no-op: owned items come
    /// back through FetchPurchases, so that is what this asks for.
    /// </summary>
    public void Restore()
    {
#if UNITY_ANDROID
        if (!IsReady) { Raise(PurchaseOutcome.StoreUnavailable); return; }
        _restoreRequested = true;
        _store.FetchPurchases();
#endif
    }

#if UNITY_ANDROID
    private void CreateStore()
    {
        _store = UnityIAPServices.StoreController();
        // Every handler before Connect(): a pending order from last session can fire right away.
        _store.OnStoreDisconnected += OnStoreDisconnected;
        _store.OnProductsFetched += OnProductsFetched;
        _store.OnProductsFetchFailed += OnProductsFetchFailed;
        _store.OnPurchasesFetched += OnPurchasesFetched;
        _store.OnPurchasesFetchFailed += OnPurchasesFetchFailed;
        _store.OnPurchasePending += OnPurchasePending;
        _store.OnPurchaseConfirmed += OnPurchaseConfirmed;
        _store.OnPurchaseFailed += OnPurchaseFailed;
        _store.OnPurchaseDeferred += OnPurchaseDeferred;
    }

    private async void Connect()
    {
        _connecting = true;
        try
        {
            await _store.Connect();
        }
        catch (Exception e)
        {
            // No Play Store / no network: the game runs normally, the panel says "no disponible".
            Debug.LogWarning($"[IAP] Connect failed: {e.Message}");
            StoreUnavailable();
            return;
        }
        _store.FetchProducts(new List<ProductDefinition>
        {
            new ProductDefinition(NoAdsRules.ProductId, ProductType.NonConsumable),
        });
    }

    private void OnProductsFetched(List<Product> products)
    {
        Product noAds = products.Find(p => p.definition.id == NoAdsRules.ProductId);
        LocalizedPrice = noAds?.metadata?.localizedPriceString ?? "";
        IsReady = noAds != null;
        Debug.Log($"[IAP] Products fetched, remove_ads={(noAds != null)} price={LocalizedPrice}");
        if (!IsReady) { StoreUnavailable(); return; } // product missing/inactive in Play Console
        _connecting = false;
        OnStateChanged?.Invoke();
        // Needs product details first: Google drops owned purchases it can't match to a product.
        _store.FetchPurchases();
    }

    private void OnPurchasesFetched(Orders orders)
    {
        var ids = new List<string>();
        foreach (ConfirmedOrder order in orders.ConfirmedOrders) AddProductIds(order, ids);
        // Pending ones also arrive one by one in OnPurchasePending, which grants + confirms them.
        foreach (PendingOrder order in orders.PendingOrders) AddProductIds(order, ids);

        bool found = NoAdsRules.ContainsNoAds(ids);
        if (found && !NoAdsEntitlement.IsOwned)
        {
            NoAdsEntitlement.Grant();
            OnStateChanged?.Invoke();
        }
        // Never revoke here: an offline/expired product cache returns a partial list (IAP docs),
        // and wrongly bringing ads back to a payer is worse than missing a refund.
        if (_restoreRequested)
        {
            _restoreRequested = false;
            Raise(NoAdsRules.RestoreOutcome(found || NoAdsEntitlement.IsOwned));
        }
    }

    private void OnPurchasePending(PendingOrder order)
    {
        var ids = new List<string>();
        AddProductIds(order, ids);
        if (NoAdsRules.ContainsNoAds(ids))
        {
            bool wasOwned = NoAdsEntitlement.IsOwned;
            NoAdsEntitlement.Grant(); // saved before confirming (see class summary)
            OnStateChanged?.Invoke();
            if (!wasOwned) Raise(PurchaseOutcome.Bought);
        }
        _store.ConfirmPurchase(order);
    }

    private void OnPurchaseConfirmed(Order order)
    {
        // Already granted in OnPurchasePending; a failed confirm is re-delivered by the store.
        if (order is FailedOrder failed)
            Debug.LogWarning($"[IAP] Confirm failed: {failed.FailureReason} {failed.Details}");
    }

    private void OnPurchaseFailed(FailedOrder order)
    {
        Debug.LogWarning($"[IAP] Purchase failed: {order.FailureReason} {order.Details}");
        // Already owned on this Google account (reinstall whose launch fetch failed): a payer must
        // get the product back, not an error.
        if (order.FailureReason == PurchaseFailureReason.DuplicateTransaction) { Restore(); return; }
        Raise(order.FailureReason == PurchaseFailureReason.UserCancelled
            ? PurchaseOutcome.Cancelled
            : PurchaseOutcome.Failed);
    }

    private void OnPurchaseDeferred(DeferredOrder order) => Raise(PurchaseOutcome.Pending);

    private void OnStoreDisconnected(StoreConnectionFailureDescription failure)
    {
        Debug.LogWarning($"[IAP] Store disconnected: {failure.Message}");
        StoreUnavailable();
    }

    private void OnProductsFetchFailed(ProductFetchFailed failure)
    {
        Debug.LogWarning($"[IAP] Product fetch failed: {failure.FailureReason}");
        StoreUnavailable();
    }

    /// <summary>Can't sell right now: buttons off, panel (if open) says so, EnsureConnected may retry.</summary>
    private void StoreUnavailable()
    {
        _connecting = false;
        IsReady = false;
        OnStateChanged?.Invoke();
        Raise(PurchaseOutcome.StoreUnavailable);
    }

    private void OnPurchasesFetchFailed(PurchasesFetchFailureDescription failure)
    {
        Debug.LogWarning($"[IAP] Purchases fetch failed: {failure.FailureReason} {failure.Message}");
        if (_restoreRequested)
        {
            _restoreRequested = false;
            Raise(PurchaseOutcome.StoreUnavailable);
        }
    }

    private static void AddProductIds(Order order, List<string> ids)
    {
        foreach (CartItem item in order.CartOrdered.Items())
            ids.Add(item.Product.definition.id);
    }

    private void OnDestroy()
    {
        if (_store == null) return;
        _store.OnStoreDisconnected -= OnStoreDisconnected;
        _store.OnProductsFetched -= OnProductsFetched;
        _store.OnProductsFetchFailed -= OnProductsFetchFailed;
        _store.OnPurchasesFetched -= OnPurchasesFetched;
        _store.OnPurchasesFetchFailed -= OnPurchasesFetchFailed;
        _store.OnPurchasePending -= OnPurchasePending;
        _store.OnPurchaseConfirmed -= OnPurchaseConfirmed;
        _store.OnPurchaseFailed -= OnPurchaseFailed;
        _store.OnPurchaseDeferred -= OnPurchaseDeferred;
    }
#endif

    private void Raise(PurchaseOutcome outcome)
    {
        Debug.Log($"[IAP] Outcome: {outcome}");
        OnOutcome?.Invoke(outcome);
    }
}
