using UnityEngine;
#if UNITY_ANDROID
using Unity.Services.LevelPlay;
#endif

/// <summary>
/// Stores the player's answer about personalized ads and forwards it to LevelPlay.
///
/// One question covers GDPR and CCPA, and it's asked to EVERYONE: telling who is in the
/// EU/California would need geolocation, which is more personal data for no benefit.
///
/// Not covered here:
///   - AdMob/Google demand in the EEA/UK needs a Google-certified consent platform (IAB TCF).
///     This yes/no isn't enough: adding AdMob to LevelPlay means adding Google UMP first.
///   - COPPA is left unset because the game is assumed NOT to target children under 13. If
///     the Play Console target audience ever includes them, SetCOPPA(true) is needed here.
/// </summary>
public static class PrivacyConsent
{
    // Bump the suffix when the ad partners or data uses change: old answers don't cover
    // the new ones, so players must be asked again.
    private const string AnswerKey = "Ads_PrivacyConsent_v1";

    public static bool HasAnswered => PlayerPrefs.HasKey(AnswerKey);

    /// <summary>False until the player explicitly accepts (no answer is never a yes).</summary>
    public static bool IsGranted => PlayerPrefs.GetInt(AnswerKey, 0) == 1;

    public static void Save(bool granted)
    {
        PlayerPrefs.SetInt(AnswerKey, granted ? 1 : 0);
        PlayerPrefs.Save();
    }

#if UNITY_ANDROID
    /// <summary>
    /// Must run before LevelPlay.Init. Safe to call again later: a change applies to future
    /// ad requests, not to an interstitial that is already loaded.
    /// </summary>
    public static void ApplyToSdk()
    {
        LevelPlayPrivacySettings.SetGDPRConsent(IsGranted);
        LevelPlayPrivacySettings.SetCCPA(!IsGranted); // inverted: true = opted OUT of data sale
    }
#endif
}
