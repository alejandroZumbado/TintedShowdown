using System.Runtime.CompilerServices;
using UnityEngine;

// Tests reset the flag between runs (Revoke is never called by game code).
[assembly: InternalsVisibleTo("TintedShowdown.Purchases.Tests")]

/// <summary>
/// Single source of truth for "did the player buy Quitar anuncios?". Ads code only reads
/// <see cref="IsOwned"/>; <see cref="PurchaseService"/> is the only writer.
/// PlayerPrefs is a local cache so the answer is instant/offline; the store receipt
/// (restored by Google Play on reinstall) is the real proof and re-grants it.
/// </summary>
public static class NoAdsEntitlement
{
    private const string OwnedKey = "IAP_NoAdsOwned";

    public static bool IsOwned => PlayerPrefs.GetInt(OwnedKey, 0) == 1;

    /// <summary>
    /// Called after a successful purchase or restore. Idempotent, so a purchase the store
    /// re-delivers (app killed before confirm) can't double-grant anything.
    /// Saves before returning: PurchaseService confirms the order only after this.
    /// </summary>
    public static void Grant()
    {
        PlayerPrefs.SetInt(OwnedKey, 1);
        PlayerPrefs.Save();
    }

    /// <summary>Tests only: back to "not bought".</summary>
    internal static void Revoke()
    {
        PlayerPrefs.DeleteKey(OwnedKey);
        PlayerPrefs.Save();
    }
}
