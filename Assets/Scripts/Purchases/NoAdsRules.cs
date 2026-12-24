using System.Collections.Generic;

/// <summary>What happened with a purchase or restore, as the player needs to hear it.</summary>
public enum PurchaseOutcome
{
    Bought,
    Restored,
    NothingToRestore,
    Cancelled,
    Pending,
    Failed,
    StoreUnavailable,
}

/// <summary>
/// Store-independent rules of "Quitar anuncios" (no Unity IAP types, so EditMode tests
/// can cover them without a store). PurchaseService translates store events into these.
/// </summary>
public static class NoAdsRules
{
    /// <summary>
    /// Play Console product ID (non-consumable / "in-app product"). Never rename it after
    /// the first sale: owners' receipts point at this ID.
    /// </summary>
    public const string ProductId = "remove_ads";

    /// <summary>True if any of the bought product IDs is "Quitar anuncios".</summary>
    public static bool ContainsNoAds(IEnumerable<string> productIds)
    {
        if (productIds == null) return false;
        foreach (string id in productIds)
            if (id == ProductId) return true;
        return false;
    }

    /// <summary>
    /// Outcome of a restore. Only an explicit restore reports NothingToRestore: the silent
    /// fetch at launch must not show a message when the player never bought anything.
    /// </summary>
    public static PurchaseOutcome RestoreOutcome(bool foundNoAds) =>
        foundNoAds ? PurchaseOutcome.Restored : PurchaseOutcome.NothingToRestore;

    /// <summary>Spanish text for the purchase panel (the game is Spanish only).</summary>
    public static string Message(PurchaseOutcome outcome) => outcome switch
    {
        PurchaseOutcome.Bought => "¡Gracias! Ya no vas a ver anuncios.",
        PurchaseOutcome.Restored => "Compra restaurada: ya no vas a ver anuncios.",
        PurchaseOutcome.NothingToRestore => "No encontramos compras para restaurar en esta cuenta.",
        PurchaseOutcome.Cancelled => "Compra cancelada.",
        // Google "pending" payments (cash, some cards): granted later when they clear.
        PurchaseOutcome.Pending => "Pago pendiente: los anuncios se quitan cuando se apruebe.",
        PurchaseOutcome.StoreUnavailable => "La tienda no está disponible ahora. Probá más tarde.",
        _ => "No se pudo completar la compra. Probá de nuevo.",
    };

    /// <summary>Label of the buy button; price comes localized from the store when known.</summary>
    public static string BuyLabel(string localizedPrice) =>
        string.IsNullOrEmpty(localizedPrice) ? "Comprar" : "Comprar · " + localizedPrice;
}
