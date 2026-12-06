using UnityEngine;

/// <summary>
/// Single source of truth for "did the player buy Quitar anuncios?". Ads code only reads
/// <see cref="IsOwned"/>; the IAP flow (F2.3, PurchaseService) is the only writer.
/// PlayerPrefs is a local cache so the answer is instant/offline; the store receipt
/// (restored by Google Play on reinstall) is the real proof and re-grants it.
/// </summary>
public static class NoAdsEntitlement
{
    private const string OwnedKey = "IAP_NoAdsOwned";

    public static bool IsOwned => PlayerPrefs.GetInt(OwnedKey, 0) == 1;

    /// <summary>Called by the IAP flow after a successful purchase or restore.</summary>
    public static void Grant()
    {
        PlayerPrefs.SetInt(OwnedKey, 1);
        PlayerPrefs.Save();
    }
}
