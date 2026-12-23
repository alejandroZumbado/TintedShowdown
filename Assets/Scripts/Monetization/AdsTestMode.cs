/// <summary>
/// Ad test build switch. True only in the APK built by
/// <c>PlatformBuilds.BuildAndroidAdTest</c>, which adds the <c>TS_ADS_TEST</c> scripting
/// define for that one build (never stored in ProjectSettings, so Play/debug builds can't
/// ship it by accident).
///
/// What it changes (AdsService / LobbyUIManager):
///   - no "first session" wait and no frequency cap: every return to the menu tries an ad,
///     so a phone test takes one match instead of two launches + 3 matches + 4 min;
///   - LevelPlay adapter debug logs + integration check in logcat (lines tagged [Ads]);
///   - a "Test anuncios" menu button that opens LevelPlay's Test Suite (per-network
///     load/show of test ads).
/// The safety rule stays: ads still only show after the session is closed.
/// </summary>
public static class AdsTestMode
{
    public static bool On =>
#if TS_ADS_TEST
        true;
#else
        false;
#endif
}
